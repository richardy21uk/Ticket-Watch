using System;
using System.Runtime.InteropServices;
using System.Text;

namespace TicketWatch
{
    /// <summary>When to check next (pure, unit-tested).</summary>
    public static class Schedule
    {
        /// <summary>
        /// Milliseconds until the next check. With randomise on, the interval varies by up to 2 minutes
        /// either way (at most 20% of it), e.g. 15 min -> 13-17 min, 5 min -> 4-6 min.
        /// </summary>
        public static int NextIntervalMs(int minutes, bool randomise, Random rng)
        {
            int baseMs = Math.Max(1, minutes) * 60000;
            if (!randomise) return baseMs;
            int spread = Math.Min(120000, baseMs / 5);
            return baseMs - spread + rng.Next(spread * 2 + 1);
        }

        /// <summary>Does a window rectangle cover the whole monitor (i.e. a full-screen or borderless full-screen app)?</summary>
        public static bool CoversMonitor(int wl, int wt, int wr, int wb, int ml, int mt, int mr, int mb)
        {
            return wl <= ml && wt <= mt && wr >= mr && wb >= mb;
        }
    }

    /// <summary>Is a full-screen game or app in the foreground? (Windows only.)</summary>
    static class FullScreen
    {
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

        const int QUNS_BUSY = 2, QUNS_RUNNING_D3D_FULL_SCREEN = 3, QUNS_PRESENTATION_MODE = 4;

        public static bool Active()
        {
            try
            {
                int state;
                if (SHQueryUserNotificationState(out state) == 0 &&
                    (state == QUNS_RUNNING_D3D_FULL_SCREEN || state == QUNS_BUSY || state == QUNS_PRESENTATION_MODE)) return true;

                // borderless "full-screen windowed" games: the foreground window covers its whole monitor
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == GetShellWindow() || fg == GetDesktopWindow()) return false;
                uint pid;
                GetWindowThreadProcessId(fg, out pid);
                if (pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id) return false;
                var cls = new StringBuilder(64);
                GetClassName(fg, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd") return false;   // desktop / taskbar
                RECT w;
                if (!GetWindowRect(fg, out w)) return false;
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (!GetMonitorInfo(MonitorFromWindow(fg, 2 /* nearest */), ref mi)) return false;
                return Schedule.CoversMonitor(w.L, w.T, w.R, w.B, mi.rcMonitor.L, mi.rcMonitor.T, mi.rcMonitor.R, mi.rcMonitor.B);
            }
            catch { return false; }
        }
    }
}
