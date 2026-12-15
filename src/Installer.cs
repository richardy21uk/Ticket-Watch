using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace TicketWatch
{
    /// <summary>Per-user install (no admin rights): copies the exe to %LOCALAPPDATA%\Programs\TicketWatch, adds Start menu
    /// (and optionally desktop) shortcuts and an entry in Windows' "Installed apps" list. Also keeps the tray icon visible on Windows 11.</summary>
    static class Installer
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Paths.AppName);
        public static string InstalledExe { get { return Path.Combine(Dir, Paths.AppName + ".exe"); } }
        static string StartMenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Paths.AppName + ".lnk"); } }
        static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Paths.AppName + ".lnk"); } }
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TicketWatch";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string ExitEventName = @"Local\TicketWatch_Exit";

        public static bool IsInstalled { get { return File.Exists(InstalledExe); } }

        public static bool RunningInstalled { get { return SamePath(Paths.ExePath, InstalledExe); } }

        public static bool HasDesktopShortcut { get { return File.Exists(DesktopLink); } }
        public static bool HasStartMenuShortcut { get { return File.Exists(StartMenuLink); } }

        /// <summary>Re-creates the Start menu shortcut with TicketWatch's app ID (needed for modern notifications;
        /// copies installed before 3.5 have a shortcut without it).</summary>
        public static void EnsureStartMenuShortcut()
        {
            try { CreateShortcut(StartMenuLink, InstalledExe); }
            catch (Exception ex) { Log.Write("Couldn't refresh the Start menu shortcut: " + ex.Message); }
        }

        public static bool SamePath(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        /// <summary>Version of the installed copy, or null.</summary>
        public static Version InstalledVersion
        {
            get
            {
                try { return IsInstalled ? AssemblyName.GetAssemblyName(InstalledExe).Version : null; }
                catch { return null; }
            }
        }

        public static Version ThisVersion { get { return Assembly.GetExecutingAssembly().GetName().Version; } }

        /// <summary>True when this exe isn't the installed one and is newer than it.</summary>
        public static bool ThisIsNewerThanInstalled
        {
            get { var v = InstalledVersion; return v != null && !RunningInstalled && ThisVersion > v; }
        }

        /// <summary>Copies this exe into place and creates shortcuts and the uninstall entry. Safe to run again (updates in place).</summary>
        public static void Install(bool desktopShortcut, bool startWithWindows)
        {
            Directory.CreateDirectory(Dir);
            if (!RunningInstalled)
            {
                string tmp = InstalledExe + ".new";
                File.Copy(Paths.ExePath, tmp, true);
                if (File.Exists(InstalledExe)) File.Delete(InstalledExe);
                File.Move(tmp, InstalledExe);
            }
            try { CreateShortcut(StartMenuLink, InstalledExe); }
            catch (Exception ex) { Log.Write("Couldn't create the Start menu shortcut: " + ex.Message); }
            SetDesktopShortcut(desktopShortcut);
            SetStartup(startWithWindows, InstalledExe);

            using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", "TicketWatch");
                k.SetValue("DisplayVersion", ThisVersion.ToString(3));
                k.SetValue("Publisher", "TicketWatch contributors");
                k.SetValue("DisplayIcon", InstalledExe);
                k.SetValue("InstallLocation", Dir);
                k.SetValue("UninstallString", "\"" + InstalledExe + "\" --uninstall");
                k.SetValue("QuietUninstallString", "\"" + InstalledExe + "\" --uninstall");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", (int)(new FileInfo(InstalledExe).Length / 1024), RegistryValueKind.DWord);
                if (Project.HasRepo) k.SetValue("URLInfoAbout", "https://github.com/" + Project.Repo);
            }
            Log.Write("Installed to " + Dir + ".");
        }

        /// <summary>Keeps Windows' "Installed apps" entry showing the running version (after an in-place update).</summary>
        public static void RefreshEntry()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey, true))
                    if (k != null) k.SetValue("DisplayVersion", AssemblyName.GetAssemblyName(InstalledExe).Version.ToString(3));
            }
            catch (Exception ex) { Log.Write("Couldn't update the Installed apps entry: " + ex.Message); }
        }

        public static void SetDesktopShortcut(bool on)
        {
            try
            {
                if (on) CreateShortcut(DesktopLink, IsInstalled ? InstalledExe : Paths.ExePath);
                else if (File.Exists(DesktopLink)) File.Delete(DesktopLink);
            }
            catch (Exception ex) { Log.Write("Couldn't change the desktop shortcut: " + ex.Message); }
        }

        /// <summary>Start with Windows, pointing at the given exe.</summary>
        public static void SetStartup(bool on, string exe)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(Paths.AppName, "\"" + exe + "\"");
                    else if (k.GetValue(Paths.AppName) != null) k.DeleteValue(Paths.AppName);
                }
            }
            catch (Exception ex) { Log.Write("Could not change Start with Windows: " + ex.Message); }
        }

        public static bool StartupEnabled
        {
            get
            {
                try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(Paths.AppName) != null; }
                catch { return false; }
            }
        }

        static void CreateShortcut(string link, string target)
        {
            try { ShellLink.Create(link, target, L.T("Watch your support tickets")); return; }
            catch (Exception ex) { Log.Write("Shortcut with app ID failed, using a plain one: " + ex.Message); }
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) throw new InvalidOperationException("Windows Script Host isn't available");
            object shell = Activator.CreateInstance(t), sc = null;
            try
            {
                sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { link });
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(target) });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "Watch your support tickets" });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
            finally
            {
                if (sc != null) Marshal.FinalReleaseComObject(sc);
                Marshal.FinalReleaseComObject(shell);
            }
        }

        /// <summary>Removes shortcuts, the startup entry and the "Installed apps" entry, then deletes the program folder
        /// (a few seconds later, once TicketWatch has closed). With removeData, settings, history and saved logins go too.</summary>
        public static void Uninstall(bool removeData)
        {
            foreach (var l in new[] { StartMenuLink, DesktopLink })
                try { if (File.Exists(l)) File.Delete(l); } catch { }
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    var v = k == null ? null : k.GetValue(Paths.AppName) as string;
                    if (v != null && (removeData || v.IndexOf(Dir, StringComparison.OrdinalIgnoreCase) >= 0)) k.DeleteValue(Paths.AppName);
                }
            }
            catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey); } catch { }
            LinkHandler.Unregister();

            var folders = new System.Collections.Generic.List<string> { Dir };
            if (removeData) { folders.Add(Paths.DataDir); folders.Add(Paths.LocalDir); }
            string cmd = "ping 127.0.0.1 -n 5 >nul";
            foreach (var f in folders)
            {
                if (!SafeToDelete(f)) { Log.Write("Refusing to delete unexpected folder " + f); continue; }
                cmd += " & rmdir /s /q \"" + f + "\"";
            }
            Log.Write("Uninstalling" + (removeData ? " (and removing data)" : "") + ".");
            Process.Start(new ProcessStartInfo("cmd.exe", "/c " + cmd) { CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
        }

        /// <summary>Only ever delete our own folders: ...\AppData\(Local|Roaming)\[Programs\]TicketWatch.</summary>
        public static bool SafeToDelete(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return false;
            string f = folder.TrimEnd('\\');
            if (!f.EndsWith("\\" + Paths.AppName, StringComparison.OrdinalIgnoreCase)) return false;
            return SamePath(f, Dir) || SamePath(f, Paths.DataDir) || SamePath(f, Paths.LocalDir);
        }

        /// <summary>Asks another running TicketWatch to exit and waits until it has. True if none is left running.</summary>
        public static bool CloseOtherInstance(Mutex mutex, int waitMs)
        {
            try
            {
                using (var ev = EventWaitHandle.OpenExisting(ExitEventName)) ev.Set();
            }
            catch (WaitHandleCannotBeOpenedException) { waitMs = 0; }   // an older TicketWatch that can't be asked to exit
            catch (Exception ex) { Log.Write("Couldn't signal the running TicketWatch: " + ex.Message); waitMs = 0; }
            try { return mutex.WaitOne(waitMs); }
            catch (AbandonedMutexException) { return true; }
        }

        // ------------------------------------------------------------------ tray icon visibility (Windows 11)

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

        /// <summary>Turns a NotifyIconSettings path like "{F1B32785-...}\Programs\TicketWatch\TicketWatch.exe" into a real path.</summary>
        public static string ExpandKnownFolder(string p, Func<Guid, string> resolve = null)
        {
            if (string.IsNullOrEmpty(p)) return p;
            var m = Regex.Match(p, @"^\{([0-9A-Fa-f\-]{36})\}(.*)$");
            if (!m.Success) return Environment.ExpandEnvironmentVariables(p);
            string root = (resolve ?? KnownFolder)(new Guid(m.Groups[1].Value));
            return root == null ? p : root.TrimEnd('\\') + m.Groups[2].Value;
        }

        static string KnownFolder(Guid id)
        {
            IntPtr ptr;
            try
            {
                if (SHGetKnownFolderPath(id, 0, IntPtr.Zero, out ptr) != 0) return null;
                try { return Marshal.PtrToStringUni(ptr); } finally { Marshal.FreeCoTaskMem(ptr); }
            }
            catch { return null; }
        }

        /// <summary>Windows 11 keeps one key per tray icon under HKCU\Control Panel\NotifyIconSettings; IsPromoted=1 shows it
        /// next to the clock instead of under the ^ arrow. Returns false if Windows hasn't registered our icon yet (or on Windows 10).</summary>
        public static bool SetTrayIconVisible(bool visible)
        {
            const string root = @"Control Panel\NotifyIconSettings";
            bool found = false;
            try
            {
                using (var r = Registry.CurrentUser.OpenSubKey(root))
                {
                    if (r == null) return false;
                    foreach (var name in r.GetSubKeyNames())
                    {
                        using (var k = Registry.CurrentUser.OpenSubKey(root + "\\" + name, true))
                        {
                            var exe = k == null ? null : k.GetValue("ExecutablePath") as string;
                            if (exe == null || !SamePath(ExpandKnownFolder(exe), Paths.ExePath)) continue;
                            found = true;
                            object cur = k.GetValue("IsPromoted");
                            int want = visible ? 1 : 0;
                            if (!(cur is int) || (int)cur != want) k.SetValue("IsPromoted", want, RegistryValueKind.DWord);
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Write("Couldn't change tray icon visibility: " + ex.Message); }
            return found;
        }
    }
}
