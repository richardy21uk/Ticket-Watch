using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace TicketWatch
{
    /// <summary>What a notification does when clicked, and its buttons. Links are https:// pages (open in the browser)
    /// or ticketwatch:// links (handled by TicketWatch itself, see <see cref="LinkHandler"/>).</summary>
    public sealed class ToastSpec
    {
        public string Launch;                                  // clicking the notification itself
        public List<KeyValuePair<string, string>> Buttons = new List<KeyValuePair<string, string>>();
        public string Tag;                                     // a newer notification with the same tag replaces the older one

        public ToastSpec Button(string label, string link) { Buttons.Add(new KeyValuePair<string, string>(label, link)); return this; }
    }

    /// <summary>
    /// Windows 10/11 notifications (the kind with buttons that stay in the notification centre). Uses Windows' own
    /// notification API through reflection, so no extra files are needed. Only used for the installed copy, whose
    /// Start menu shortcut carries TicketWatch's app ID - Windows needs that to show them. Anything that fails falls
    /// back to the classic tray balloon.
    /// </summary>
    public static class ModernToasts
    {
        public const string AppId = "TicketWatch.TicketWatch";

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

        static object notifier;
        static Type xmlType, toastType;
        static DateTime nextTry = DateTime.MinValue;

        /// <summary>The notification XML (pure, for tests). Text is escaped; at most 3 buttons.</summary>
        public static string BuildXml(string title, string text, ToastSpec spec)
        {
            var sb = new StringBuilder();
            sb.Append("<toast");
            if (spec != null && !string.IsNullOrEmpty(spec.Launch))
                sb.Append(" activationType=\"protocol\" launch=\"").Append(SecurityElement.Escape(spec.Launch)).Append('"');
            sb.Append("><visual><binding template=\"ToastGeneric\">");
            sb.Append("<text hint-maxLines=\"2\">").Append(SecurityElement.Escape(title ?? "TicketWatch")).Append("</text>");
            foreach (var line in Lines(text, 2))
                sb.Append("<text>").Append(SecurityElement.Escape(line)).Append("</text>");
            sb.Append("</binding></visual>");
            if (spec != null && spec.Buttons.Count > 0)
            {
                sb.Append("<actions>");
                int n = 0;
                foreach (var b in spec.Buttons)
                {
                    if (n++ == 3) break;
                    sb.Append("<action activationType=\"protocol\" content=\"").Append(SecurityElement.Escape(b.Key))
                      .Append("\" arguments=\"").Append(SecurityElement.Escape(b.Value)).Append("\"/>");
                }
                sb.Append("</actions>");
            }
            sb.Append("<audio silent=\"true\"/>");   // TicketWatch plays its own sounds
            sb.Append("</toast>");
            return sb.ToString();
        }

        /// <summary>A notification shows up to 3 text lines: the title plus 2. Extra lines are folded into the last one.</summary>
        static IEnumerable<string> Lines(string text, int max)
        {
            var lines = new List<string>();
            foreach (var l in (text ?? "").Split('\n'))
                if (l.Trim().Length > 0) lines.Add(l.Trim());
            if (lines.Count > max)
            {
                var rest = string.Join("  -  ", lines.GetRange(max - 1, lines.Count - max + 1).ToArray());
                lines.RemoveRange(max - 1, lines.Count - max + 1);
                lines.Add(rest);
            }
            return lines;
        }

        /// <summary>Sets up this process for modern notifications. False if they can't be used here.</summary>
        public static bool Init()
        {
            if (notifier != null) return true;
            if (DateTime.Now < nextTry) return false;
            nextTry = DateTime.Now.AddMinutes(2);   // Windows can take a moment to register a new Start menu shortcut: try again later
            try
            {
                if (!Installer.RunningInstalled || !Installer.HasStartMenuShortcut) return false;
                SetCurrentProcessExplicitAppUserModelID(AppId);
                RegisterAppId();
                var mgr = Type.GetType("Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType=WindowsRuntime", true);
                xmlType = Type.GetType("Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom, ContentType=WindowsRuntime", true);
                toastType = Type.GetType("Windows.UI.Notifications.ToastNotification, Windows.UI.Notifications, ContentType=WindowsRuntime", true);
                var n = mgr.GetMethod("CreateToastNotifier", new[] { typeof(string) }).Invoke(null, new object[] { AppId });
                // 0 = Enabled. Throws if Windows doesn't know the app ID - then the shortcut isn't set up.
                int setting = Convert.ToInt32(n.GetType().GetProperty("Setting").GetValue(n, null));
                if (setting != 0)
                {
                    Log.Write("Windows notifications are turned off for TicketWatch (setting " + setting + ") - using tray balloons.");
                    return false;
                }
                notifier = n;
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("Modern notifications unavailable, using tray balloons: " + ex.GetBaseException().Message);
                return false;
            }
        }

        /// <summary>Shows a notification. False if it couldn't (the caller then shows a tray balloon).</summary>
        public static bool Show(string title, string text, ToastSpec spec)
        {
            if (!Init()) return false;
            try
            {
                object doc = Activator.CreateInstance(xmlType);
                xmlType.GetMethod("LoadXml", new[] { typeof(string) }).Invoke(doc, new object[] { BuildXml(title, text, spec) });
                object toast = Activator.CreateInstance(toastType, doc);
                if (spec != null && !string.IsNullOrEmpty(spec.Tag))
                {
                    toastType.GetProperty("Tag").SetValue(toast, spec.Tag, null);
                    toastType.GetProperty("Group").SetValue(toast, "ticketwatch", null);
                }
                notifier.GetType().GetMethod("Show", new[] { toastType }).Invoke(notifier, new[] { toast });
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("Couldn't show a Windows notification, using a tray balloon: " + ex.GetBaseException().Message);
                notifier = null;
                return false;
            }
        }

        /// <summary>Gives the app ID a name and icon in Windows' notification settings.</summary>
        static void RegisterAppId()
        {
            try
            {
                string png = Path.Combine(Paths.LocalDir, "TicketWatch.png");
                if (!File.Exists(png))
                {
                    Directory.CreateDirectory(Paths.LocalDir);
                    using (var ico = Icon.ExtractAssociatedIcon(Paths.ExePath))
                    using (var bmp = ico.ToBitmap()) bmp.Save(png, ImageFormat.Png);
                }
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\" + AppId))
                {
                    k.SetValue("DisplayName", "TicketWatch");
                    k.SetValue("IconUri", png);
                }
            }
            catch (Exception ex) { Log.Write("Couldn't register the notification icon: " + ex.Message); }
        }
    }

    /// <summary>ticketwatch:// links from notification buttons. Windows starts TicketWatch.exe --url "ticketwatch://...";
    /// a running TicketWatch picks the link up through a small file and a signal.</summary>
    public static class LinkHandler
    {
        public const string Scheme = "ticketwatch";
        public const string SignalName = @"Local\TicketWatch_Link";
        static string RequestFile { get { return Path.Combine(Paths.DataDir, "link-request.txt"); } }

        public static string Open(string url) { return Scheme + "://open?url=" + Uri.EscapeDataString(url ?? ""); }
        public const string Update = Scheme + "://update";
        public static string Remove(string url) { return Scheme + "://remove?url=" + Uri.EscapeDataString(url ?? ""); }
        public static string Settings(string page) { return Scheme + "://settings?page=" + Uri.EscapeDataString(page ?? ""); }

        /// <summary>"ticketwatch://open?url=..." -> ("open", value). Null if it isn't one of ours.</summary>
        public static KeyValuePair<string, string>? Parse(string link)
        {
            if (string.IsNullOrEmpty(link) || !link.StartsWith(Scheme + "://", StringComparison.OrdinalIgnoreCase)) return null;
            string rest = link.Substring(Scheme.Length + 3).TrimEnd('/');
            string action = rest, value = "";
            int q = rest.IndexOf('?');
            if (q >= 0)
            {
                action = rest.Substring(0, q).TrimEnd('/');
                string query = rest.Substring(q + 1);
                int eq = query.IndexOf('=');
                value = eq >= 0 ? Uri.UnescapeDataString(query.Substring(eq + 1)) : "";
            }
            action = action.ToLowerInvariant();
            if (action != "open" && action != "update" && action != "settings" && action != "remove") return null;
            return new KeyValuePair<string, string>(action, value);
        }

        /// <summary>Points ticketwatch:// links at this exe (per user, no admin rights).</summary>
        public static void Register()
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + Scheme))
                {
                    k.SetValue("", "URL:TicketWatch");
                    k.SetValue("URL Protocol", "");
                    using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", "\"" + Paths.ExePath + "\" --url \"%1\"");
                }
            }
            catch (Exception ex) { Log.Write("Couldn't register ticketwatch:// links: " + ex.Message); }
        }

        public static void Unregister()
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + Scheme); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\AppUserModelId\" + ModernToasts.AppId); } catch { }
        }

        /// <summary>Hands a link to the running TicketWatch. False if none is running.</summary>
        public static bool PassToRunning(string link)
        {
            try
            {
                using (var ev = System.Threading.EventWaitHandle.OpenExisting(SignalName))
                {
                    Directory.CreateDirectory(Paths.DataDir);
                    File.WriteAllText(RequestFile, link ?? "", Encoding.UTF8);
                    ev.Set();
                    return true;
                }
            }
            catch { return false; }
        }

        /// <summary>The link waiting for the running TicketWatch (and removes it), or null.</summary>
        public static string TakeRequest()
        {
            try
            {
                if (!File.Exists(RequestFile)) return null;
                string s = File.ReadAllText(RequestFile, Encoding.UTF8).Trim();
                File.Delete(RequestFile);
                return s;
            }
            catch { return null; }
        }
    }

    /// <summary>Start menu shortcuts with TicketWatch's app ID, which Windows needs before it shows modern notifications.</summary>
    static class ShellLink
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class CShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
        interface IPropertyStore
        {
            void GetCount(out uint cProps);
            void GetAt(uint iProp, out PropertyKey pkey);
            void GetValue(ref PropertyKey key, IntPtr pv);
            void SetValue(ref PropertyKey key, ref PropVariant pv);
            void Commit();
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct PropertyKey { public Guid fmtid; public uint pid; }

        [StructLayout(LayoutKind.Explicit, Size = 24)]
        struct PropVariant
        {
            [FieldOffset(0)] public ushort vt;
            [FieldOffset(8)] public IntPtr p;
        }

        /// <summary>Creates or replaces a shortcut to target, carrying TicketWatch's app ID.</summary>
        public static void Create(string link, string target, string description)
        {
            var sl = (IShellLinkW)new CShellLink();
            IntPtr str = IntPtr.Zero;
            try
            {
                sl.SetPath(target);
                sl.SetWorkingDirectory(Path.GetDirectoryName(target));
                sl.SetIconLocation(target, 0);
                sl.SetDescription(description);
                var store = (IPropertyStore)sl;
                var key = new PropertyKey { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };   // PKEY_AppUserModel_ID
                str = Marshal.StringToCoTaskMemUni(ModernToasts.AppId);
                var pv = new PropVariant { vt = 31 /* VT_LPWSTR */, p = str };
                store.SetValue(ref key, ref pv);
                store.Commit();
                ((IPersistFile)sl).Save(link, true);
            }
            finally
            {
                if (str != IntPtr.Zero) Marshal.FreeCoTaskMem(str);
                Marshal.FinalReleaseComObject(sl);
            }
        }
    }
}
