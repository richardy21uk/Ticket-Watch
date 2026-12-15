using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace TicketWatch
{
    static class Paths
    {
        public const string AppName = "TicketWatch";
        public static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);
        public static readonly string LocalDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);
        public static readonly string ProfileDir = Path.Combine(LocalDir, "WebView2");
        public static readonly string LibDir = Path.Combine(LocalDir, "lib");
        public static readonly string CfgPath = Path.Combine(DataDir, "settings.json");
        public static readonly string LogPath = Path.Combine(DataDir, "history.log");
        public static readonly string ResetFlag = Path.Combine(DataDir, "reset-profile.flag");
        public static readonly string HistoryPath = Path.Combine(DataDir, "ticket-history.json");
        public static string ExePath { get { return Application.ExecutablePath; } }
        public static string ExeDir { get { return Path.GetDirectoryName(Application.ExecutablePath); } }
    }

    static class Log
    {
        const int MaxLines = 1000;
        static int writes;

        public static void Write(string msg)
        {
            try
            {
                Directory.CreateDirectory(Paths.DataDir);
                File.AppendAllText(Paths.LogPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + msg + Environment.NewLine,
                    Encoding.UTF8);
                if (++writes % 50 == 0) Trim();
            }
            catch { }
        }

        /// <summary>Keep only the newest 1000 lines.</summary>
        public static void Trim()
        {
            try
            {
                if (!File.Exists(Paths.LogPath)) return;
                var lines = File.ReadAllLines(Paths.LogPath, Encoding.UTF8);
                if (lines.Length > MaxLines)
                    File.WriteAllLines(Paths.LogPath, lines.Skip(lines.Length - MaxLines).ToArray(), Encoding.UTF8);
            }
            catch { }
        }
    }

    /// <summary>One watched page: a ticket list (auto-detected) or one status the user pointed at.</summary>
    sealed class Watch
    {
        public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Name = "";
        public string Site = "other";
        public string Url = "";
        public string Mode = "auto";        // "auto" | "picked"
        public string PickPath = "";
        public string LastStatus = "";      // summary line
        public string LastStatuses = "";    // "key=status;key=status"
        public string LastChecked = "";
        public string LastActivity = "";    // "key=details;..." - other row details, to spot new replies
        public string LastRecent = "";      // "key=ticks;..." - latest possible time of the "... ago" shown, to spot new replies
        public string KeepWhenClosed = "";

        /// <summary>Every ticket on this watched page is closed/resolved.</summary>
        public bool AllClosed
        {
            get { return Mode == "picked" ? TicketParser.IsClosed(LastStatus) : TicketParser.AllClosed(Tickets.FromStatusString(LastStatuses)); }
        }

        /// <summary>Offer to stop watching it (closed, and you haven't said to keep it).</summary>
        public bool OfferRemove { get { return AllClosed && KeepWhenClosed != "1"; } }  // "1" = you chose to keep watching after its tickets closed (asked again if one reopens)
        public string Naming = "";          // "2" = tickets named by the 3.5 rules (see TicketParser.LooksRenamed)

        // runtime only (not saved)
        [NonSerialized] public string State = "Watching";   // Watching | LoggedOut | Error
        [NonSerialized] public int FailCount;
        [NonSerialized] public string LastError = "";

        public SiteProfile Profile { get { return Sites.Get(Site); } }

        static readonly string[] Saved = { "Id", "Name", "Site", "Url", "Mode", "PickPath", "LastStatus", "LastStatuses", "LastChecked", "LastActivity", "LastRecent", "Naming", "KeepWhenClosed" };

        public Dictionary<string, object> ToDict()
        {
            var d = new Dictionary<string, object>();
            foreach (var n in Saved) d[n] = typeof(Watch).GetField(n).GetValue(this);
            return d;
        }

        public static Watch FromDict(IDictionary<string, object> d)
        {
            var w = new Watch();
            foreach (var n in Saved)
            {
                object v;
                if (d.TryGetValue(n, out v) && v != null) typeof(Watch).GetField(n).SetValue(w, Convert.ToString(v, CultureInfo.InvariantCulture));
            }
            if (w.Mode != "picked") w.Mode = "auto";
            return w;
        }
    }

    /// <summary>Settings, stored as JSON in %APPDATA%\TicketWatch\settings.json (same file as earlier versions).</summary>
    sealed class Config
    {
        public string TicketUrl = "";          // pre-3.0 single ticket; migrated into Watches
        public int IntervalMinutes = 15;
        public bool Paused = false;
        public bool NotifyEveryCheck = false;

        public bool HornOnChange = true;
        public bool HornOnEveryCheck = false;
        public bool QuietHours = true;
        public int QuietStart = 23;
        public int QuietEnd = 8;

        public string DiscordWebhook = "";
        public bool DiscordSetByUser = false;
        public string DiscordUserId = BuildDefaults.DiscordUserId;
        public bool DiscordOnChange = true;
        public bool DiscordOnProblems = true;
        public bool DiscordEveryCheck = false;
        public bool DailyPost = true;
        public int DailyPostHour = 12;
        public string LastDailyPost = "";
        public bool DiscordTipShown = false;
        public string NtfyServer = "https://ntfy.sh";
        public string NtfyTopic = "";
        public string TelegramToken = "";
        public string TelegramChatId = "";
        public string PushoverUser = "";
        public string PushoverToken = "";

        public string SoundChange = "foghorn";     // see Sounds.BuiltIn, "custom" or "none"
        public string SoundEvery = "chime";
        public string SoundCustomPath = "";
        public int Volume = 80;                    // percent
        public string Theme = "system";            // system | light | dark
        public bool UpdateCheck = false;           // opt-in
        public string LastUpdateCheck = "";

        public bool KeepBrowser = false;
        public bool AlertOnActivity = true;
        public string Language = "";               // "" = same as Windows, else a code from L.Languages
        public bool ModernNotifications = true;    // Windows 10/11 notifications with buttons (installed copy), else tray balloons        // alert on a new reply/update even when the status stays the same
        public bool InstallOffered = false;        // the first-run "Set up TicketWatch" window has been shown
        public bool KeepIconVisible = true;        // keep the tray icon next to the clock (Windows 11)
        public string UpdateInstalledDeclined = "";   // version the user said "not now" to updating the installed copy
        public bool RandomiseChecks = true;        // vary each interval by up to +/-2 minutes
        public bool SkipFullScreen = true;         // postpone scheduled checks while a full-screen app runs
        public bool LightChecks = true;            // hidden browser skips images, fonts and video
        public string LastStatus = "";         // pre-3.0
        public string LastStatuses = "";       // pre-3.0
        public string LastChecked = "";        // most recent check of anything

        [NonSerialized] public List<Watch> Watches = new List<Watch>();

        static IEnumerable<FieldInfo> Fields()
        {
            return typeof(Config).GetFields(BindingFlags.Public | BindingFlags.Instance).Where(f => !f.IsNotSerialized);
        }

        public static Config Load()
        {
            var c = new Config();
            try
            {
                if (File.Exists(Paths.CfgPath))
                {
                    var d = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }
                        .Deserialize<Dictionary<string, object>>(File.ReadAllText(Paths.CfgPath, Encoding.UTF8));
                    if (d != null)
                    {
                        foreach (var f in Fields())
                        {
                            object v;
                            if (!d.TryGetValue(f.Name, out v) || v == null) continue;
                            try
                            {
                                if (f.FieldType == typeof(string)) f.SetValue(c, Convert.ToString(v, CultureInfo.InvariantCulture));
                                else if (f.FieldType == typeof(int)) f.SetValue(c, Convert.ToInt32(v, CultureInfo.InvariantCulture));
                                else if (f.FieldType == typeof(bool)) f.SetValue(c, Convert.ToBoolean(v, CultureInfo.InvariantCulture));
                            }
                            catch { }
                        }
                        object ws;
                        if (d.TryGetValue("Watches", out ws) && ws is System.Collections.IEnumerable)
                            foreach (var item in (System.Collections.IEnumerable)ws)
                            {
                                var wd = item as IDictionary<string, object>;
                                if (wd != null) { var w = Watch.FromDict(wd); if (w.Url.Length > 0) c.Watches.Add(w); }
                            }
                    }
                }
            }
            catch (Exception ex) { Log.Write("Settings file unreadable, using defaults: " + ex.Message); }

            // Upgrade from 1.x/2.0: one Blizzard ticket page -> first watch.
            if (c.Watches.Count == 0 && !string.IsNullOrEmpty(c.TicketUrl))
            {
                var p = Sites.ForUrl(c.TicketUrl);
                c.Watches.Add(new Watch
                {
                    Name = p.Key == "other" ? L.T("My tickets") : p.Name.Split(' ')[0],
                    Site = p.Key, Url = c.TicketUrl, Mode = "auto",
                    LastStatus = c.LastStatus, LastStatuses = c.LastStatuses, LastChecked = c.LastChecked
                });
                Log.Write("Upgraded settings: your ticket page is now the first watched ticket.");
            }
            c.TicketUrl = ""; c.LastStatus = ""; c.LastStatuses = "";

            if (!App.Intervals.Contains(c.IntervalMinutes)) c.IntervalMinutes = 15;
            c.QuietStart = Clamp(c.QuietStart, 0, 23);
            c.QuietEnd = Clamp(c.QuietEnd, 0, 23);
            c.DailyPostHour = Clamp(c.DailyPostHour, 0, 23);
            c.Volume = Clamp(c.Volume, 0, 100);
            if (!Sounds.IsKnown(c.SoundChange)) c.SoundChange = "foghorn";
            if (!Sounds.IsKnown(c.SoundEvery)) c.SoundEvery = "chime";
            if (c.Theme != "light" && c.Theme != "dark") c.Theme = "system";
            if (string.IsNullOrEmpty(c.NtfyServer)) c.NtfyServer = "https://ntfy.sh";
            if (string.IsNullOrEmpty(c.DiscordWebhook) && !c.DiscordSetByUser) c.DiscordWebhook = BuildDefaults.DiscordWebhook;
            return c;
        }

        /// <summary>A copy for trying out settings (e.g. "Test" buttons) before they're saved.</summary>
        public Config Clone() { var c = (Config)MemberwiseClone(); c.Watches = new List<Watch>(Watches); return c; }

        static int Clamp(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }

        public void Save()
        {
            try
            {
                var d = new Dictionary<string, object>();
                foreach (var f in Fields()) d[f.Name] = f.GetValue(this);
                d["Watches"] = Watches.Select(w => (object)w.ToDict()).ToArray();
                Directory.CreateDirectory(Paths.DataDir);
                string tmp = Paths.CfgPath + ".tmp";
                File.WriteAllText(tmp, new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(d), new UTF8Encoding(false));
                if (File.Exists(Paths.CfgPath)) File.Replace(tmp, Paths.CfgPath, null);
                else File.Move(tmp, Paths.CfgPath);
            }
            catch (Exception ex) { Log.Write("Could not save settings: " + ex.Message); }
        }
    }

    sealed class WebView2MissingException : Exception { }

    /// <summary>
    /// Microsoft's WebView2 .NET SDK, loaded at run time (downloaded once from nuget.org into
    /// %LOCALAPPDATA%\TicketWatch\lib) and driven by reflection, so the exe is one file.
    /// </summary>
    static class Wv2
    {
        static Type webViewType, propsType;
        static MethodInfo ensureMethod;

        static string CoreDll { get { return Path.Combine(Paths.LibDir, "Microsoft.Web.WebView2.Core.dll"); } }
        static string FormsDll { get { return Path.Combine(Paths.LibDir, "Microsoft.Web.WebView2.WinForms.dll"); } }
        static string LoaderDll { get { return Path.Combine(Paths.LibDir, "WebView2Loader.dll"); } }

        static bool Present()
        {
            return File.Exists(CoreDll) && File.Exists(FormsDll) && File.Exists(LoaderDll);
        }

        /// <summary>Downloads (first run only, with a small "setting up" window) and loads the SDK.</summary>
        public static void EnsureLoaded()
        {
            Directory.CreateDirectory(Paths.LibDir);
            if (!Present()) ReuseOldLib();
            if (!Present())
            {
                using (var splash = new SetupSplash())
                {
                    splash.Show();
                    var job = Task.Run(() => Download());
                    while (!job.IsCompleted) { Application.DoEvents(); Thread.Sleep(30); }
                    splash.Close();
                    if (job.IsFaulted) throw new Exception("Couldn't download the WebView2 component from nuget.org: " +
                                                          job.Exception.GetBaseException().Message);
                }
            }

            Environment.SetEnvironmentVariable("PATH", Paths.LibDir + ";" + Environment.GetEnvironmentVariable("PATH"));
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                string p = Path.Combine(Paths.LibDir, new AssemblyName(e.Name).Name + ".dll");
                return File.Exists(p) ? Assembly.LoadFrom(p) : null;
            };
            var core = Assembly.LoadFrom(CoreDll);
            var forms = Assembly.LoadFrom(FormsDll);

            var envType = core.GetType("Microsoft.Web.WebView2.Core.CoreWebView2Environment", true);
            try
            {
                var m = envType.GetMethod("SetLoaderDllFolderPath", new[] { typeof(string) });
                if (m != null) m.Invoke(null, new object[] { Paths.LibDir });
            }
            catch { }

            webViewType = forms.GetType("Microsoft.Web.WebView2.WinForms.WebView2", true);
            propsType = forms.GetType("Microsoft.Web.WebView2.WinForms.CoreWebView2CreationProperties", true);
            ensureMethod = webViewType.GetMethods().First(mi => mi.Name == "EnsureCoreWebView2Async" && mi.GetParameters().Length == 1);

            // Is the Edge WebView2 Runtime installed? (It always is on Windows 11.)
            var ver = envType.GetMethod("GetAvailableBrowserVersionString", new[] { typeof(string) });
            if (ver != null)
            {
                try { ver.Invoke(null, new object[] { null }); }
                catch (TargetInvocationException) { throw new WebView2MissingException(); }
            }
        }

        /// <summary>If the old PowerShell version's lib folder sits next to the exe, reuse it.</summary>
        static void ReuseOldLib()
        {
            try
            {
                string old = Path.Combine(Paths.ExeDir, "lib");
                string[] names = { "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll", "WebView2Loader.dll" };
                if (!Environment.Is64BitProcess || !names.All(n => File.Exists(Path.Combine(old, n)))) return;
                foreach (var n in names) File.Copy(Path.Combine(old, n), Path.Combine(Paths.LibDir, n), true);
            }
            catch { }
        }

        static void Download()
        {
            Log.Write("Downloading WebView2 component from nuget.org (first run only)...");
            string arch = Environment.Is64BitProcess ? "win-x64" : "win-x86";
            string tmp = Path.Combine(Path.GetTempPath(), "TicketWatch_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                string pkg = Path.Combine(tmp, "webview2.zip");
                using (var wc = new WebClient()) wc.DownloadFile("https://www.nuget.org/api/v2/package/Microsoft.Web.WebView2", pkg);
                string x = Path.Combine(tmp, "x");
                ZipFile.ExtractToDirectory(pkg, x);
                var lib = new DirectoryInfo(Path.Combine(x, "lib")).GetDirectories()
                    .Where(d => d.Name.StartsWith("net4", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(d => d.Name, StringComparer.Ordinal).FirstOrDefault();
                if (lib == null) throw new Exception("WebView2 package layout not recognised (no lib\\net4x folder).");
                File.Copy(Path.Combine(lib.FullName, "Microsoft.Web.WebView2.Core.dll"), CoreDll, true);
                File.Copy(Path.Combine(lib.FullName, "Microsoft.Web.WebView2.WinForms.dll"), FormsDll, true);
                File.Copy(Path.Combine(x, "runtimes", arch, "native", "WebView2Loader.dll"), LoaderDll, true);
                Log.Write("WebView2 component installed.");
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch { }
            }
        }

        public static Control NewWebView()
        {
            var wv = (Control)Activator.CreateInstance(webViewType);
            object props = Activator.CreateInstance(propsType);
            propsType.GetProperty("UserDataFolder").SetValue(props, Paths.ProfileDir, null);
            webViewType.GetProperty("CreationProperties").SetValue(wv, props, null);
            return wv;
        }

        /// <summary>Starts the browser inside the control (control must be on a shown form).</summary>
        public static Task InitAsync(Control wv)
        {
            return (Task)ensureMethod.Invoke(wv, new object[] { null });
        }

        public static object Core(Control wv)
        {
            return webViewType.GetProperty("CoreWebView2").GetValue(wv, null);
        }

        public static Uri Source(Control wv)
        {
            return webViewType.GetProperty("Source").GetValue(wv, null) as Uri;
        }

        public static void Navigate(object core, string url)
        {
            core.GetType().GetMethod("Navigate", new[] { typeof(string) }).Invoke(core, new object[] { url });
        }

        /// <summary>Lighter checks: the hidden browser doesn't download images, fonts or video
        /// (ticket statuses are text). Falls back silently to normal loading if this SDK lacks the API.</summary>
        public static void BlockHeavyContent(object core)
        {
            try
            {
                var coreType = core.GetType();
                var ctxType = coreType.Assembly.GetType("Microsoft.Web.WebView2.Core.CoreWebView2WebResourceContext", true);
                var add = coreType.GetMethods().First(m => m.Name == "AddWebResourceRequestedFilter" && m.GetParameters().Length == 2);
                foreach (var name in new[] { "Image", "Font", "Media" }) add.Invoke(core, new object[] { "*", Enum.Parse(ctxType, name) });
                object env = coreType.GetProperty("Environment").GetValue(core, null);
                var create = env.GetType().GetMethod("CreateWebResourceResponse");
                Subscribe(core, "WebResourceRequested", (s, e) =>
                {
                    object resp = create.Invoke(env, new object[] { null, 403, "Blocked by TicketWatch (lighter checks)", "" });
                    e.GetType().GetProperty("Response").SetValue(e, resp, null);
                });
            }
            catch (Exception ex) { Log.Write("Lighter checks unavailable, loading pages normally: " + ex.GetBaseException().Message); }
        }

        public static void NavigateToString(object core, string html)
        {
            core.GetType().GetMethod("NavigateToString", new[] { typeof(string) }).Invoke(core, new object[] { html });
        }

        public static Task<string> ExecuteScriptAsync(object core, string js)
        {
            return (Task<string>)core.GetType().GetMethod("ExecuteScriptAsync", new[] { typeof(string) }).Invoke(core, new object[] { js });
        }

        public static void TrySet(object target, string property, object value)
        {
            try
            {
                var p = target.GetType().GetProperty(property);
                if (p != null && p.CanWrite) p.SetValue(target, value, null);
            }
            catch { }
        }

        /// <summary>Subscribe to a WebView2 event without compile-time types.</summary>
        public static void Subscribe(object target, string eventName, Action<object, object> handler)
        {
            var ei = target.GetType().GetEvent(eventName);
            if (ei == null) throw new MissingMemberException(target.GetType().Name, eventName);
            var relay = new Relay { Handler = handler };
            var d = Delegate.CreateDelegate(ei.EventHandlerType, relay, typeof(Relay).GetMethod("Invoke"));
            ei.AddEventHandler(target, d);
        }

        public sealed class Relay
        {
            public Action<object, object> Handler;
            public void Invoke(object sender, object args)
            {
                try { Handler(sender, args); } catch (Exception ex) { Log.Write("Browser event error: " + ex.Message); }
            }
        }
    }

    /// <summary>Off-screen window that never takes focus (won't minimise a full-screen game).</summary>
    class QuietForm : Form
    {
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 /* WS_EX_NOACTIVATE */ | 0x00000080 /* WS_EX_TOOLWINDOW */;
                return cp;
            }
        }
    }

    /// <summary>A hidden browser used for one check (or kept between checks in keep-browser mode).</summary>
    sealed class BrowserHost : IDisposable
    {
        public Form Form;
        public Control View;
        public object Core;
        public volatile bool NavDone;
        bool disposed;

        public static async Task<BrowserHost> CreateHiddenAsync(bool light)
        {
            var h = new BrowserHost();
            var f = new QuietForm
            {
                ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-32000, -32000),
                Size = new Size(1280, 900),
                Text = "TicketWatch checker"
            };
            h.Form = f;
            try
            {
                h.View = Wv2.NewWebView();
                h.View.Dock = DockStyle.Fill;
                h.View.TabStop = false;
                f.Controls.Add(h.View);
                f.Show();
                await Wv2.InitAsync(h.View);
                h.Core = Wv2.Core(h.View);
                Wv2.TrySet(h.Core, "IsMuted", true);
                if (light) Wv2.BlockHeavyContent(h.Core);
                Wv2.Subscribe(h.Core, "NavigationCompleted", (s, e) => h.NavDone = true);
                return h;
            }
            catch
            {
                h.Dispose();
                throw;
            }
        }

        public bool IsAlive { get { return !disposed && Form != null && !Form.IsDisposed && Core != null; } }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { Form.Close(); Form.Dispose(); } catch { }
        }
    }

    sealed class SetupSplash : Form
    {
        public SetupSplash()
        {
            L.ApplyDirection(this);
            Text = "TicketWatch";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = MinimizeBox = false;
            ClientSize = new Size(380, 90);
            Controls.Add(new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 10f),
                Text = L.T("Setting up TicketWatch (first run only)...\nDownloading the browser component.").Replace("\n", "\r\n")
            });
        }
    }

    static class Native
    {
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr hIcon);
    }
}
