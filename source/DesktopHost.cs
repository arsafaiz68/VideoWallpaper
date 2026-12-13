using System;
using System.Runtime.InteropServices;
using System.Text;

namespace VideoWallpaper
{
    /// <summary>
    /// Menempelkan jendela ke lapisan wallpaper desktop Windows (di belakang ikon desktop).
    /// Mendukung cara klasik (WorkerW, Windows 7 s/d 11 23H2) dan cara baru Windows 11 24H2+.
    /// </summary>
    public static class DesktopHost
    {
        public sealed class HostInfo
        {
            public IntPtr Parent;          // jendela induk tempat video ditempel
            public IntPtr DefView;         // SHELLDLL_DefView (ikon desktop) – hanya mode 24H2
            public IntPtr InnerWorkerW;    // WorkerW anak Progman – hanya mode 24H2
            public bool Raised;            // true = mode Windows 11 24H2+
        }

        public static HostInfo Find()
        {
            IntPtr progman = FindWindow("Progman", null);
            if (progman == IntPtr.Zero) return new HostInfo();

            // Minta Explorer membuat jendela WorkerW di belakang ikon desktop.
            SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(0x1), SMTO_NORMAL, 1000, out _);
            SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, SMTO_NORMAL, 1000, out _);

            // Windows 11 24H2+: ikon (DefView) & WorkerW tetap menjadi anak Progman.
            IntPtr defInProgman = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            IntPtr innerWorker = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
            if (defInProgman != IntPtr.Zero && innerWorker != IntPtr.Zero)
            {
                return new HostInfo { Parent = progman, DefView = defInProgman, InnerWorkerW = innerWorker, Raised = true };
            }

            // Cara klasik: cari WorkerW top-level yang berada tepat setelah jendela yang memuat DefView.
            IntPtr workerw = IntPtr.Zero;
            EnumWindows((top, _) =>
            {
                IntPtr dv = FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (dv != IntPtr.Zero)
                    workerw = FindWindowEx(IntPtr.Zero, top, "WorkerW", null);
                return true;
            }, IntPtr.Zero);

            return new HostInfo { Parent = workerw != IntPtr.Zero ? workerw : progman };
        }

        public static void Attach(IntPtr hwnd, HostInfo host, bool layered)
        {
            long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            ex |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            ex &= ~WS_EX_APPWINDOW;
            if (host.Raised || layered) ex |= WS_EX_LAYERED;
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(ex));
            if (host.Raised || layered) SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA);
            SetParent(hwnd, host.Parent);
        }

        /// <summary>Posisikan jendela sesuai batas monitor (koordinat layar, piksel fisik).</summary>
        public static void Place(IntPtr hwnd, HostInfo host, System.Drawing.Rectangle screen)
        {
            var pt = new POINT { X = screen.Left, Y = screen.Top };
            MapWindowPoints(IntPtr.Zero, host.Parent, ref pt, 1);

            if (host.Raised)
            {
                // Letakkan tepat di bawah ikon desktop, lalu WorkerW di bawah video.
                SetWindowPos(hwnd, host.DefView, pt.X, pt.Y, screen.Width, screen.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
                if (host.InnerWorkerW != IntPtr.Zero)
                    SetWindowPos(host.InnerWorkerW, hwnd, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
            else
            {
                SetWindowPos(hwnd, IntPtr.Zero, pt.X, pt.Y, screen.Width, screen.Height,
                    SWP_NOACTIVATE | SWP_NOZORDER | SWP_SHOWWINDOW);
            }
        }

        /// <summary>Gambar ulang wallpaper asli Windows (dipakai saat wallpaper video dihentikan).</summary>
        public static void RefreshWallpaper()
        {
            try
            {
                var sb = new StringBuilder(520);
                SystemParametersInfo(SPI_GETDESKWALLPAPER, (uint)sb.Capacity, sb, 0);
                SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, sb.ToString(), 0);
            }
            catch { }
        }

        /// <summary>True bila jendela aktif sedang fullscreen / maximize (desktop tertutup).</summary>
        public static bool IsDesktopCovered()
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == GetShellWindow() || fg == GetDesktopWindow()) return false;
            if (!IsWindowVisible(fg) || IsIconic(fg)) return false;

            var cls = new StringBuilder(256);
            GetClassName(fg, cls, cls.Capacity);
            string c = cls.ToString();
            if (c is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;

            if (IsZoomed(fg)) return true;

            if (!GetWindowRect(fg, out RECT r)) return false;
            IntPtr mon = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(mon, ref mi)) return false;
            return r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top &&
                   r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom;
        }

        // ---------------- Win32 ----------------
        const int GWL_EXSTYLE = -20;
        const long WS_EX_TOOLWINDOW = 0x00000080, WS_EX_APPWINDOW = 0x00040000,
                   WS_EX_NOACTIVATE = 0x08000000, WS_EX_LAYERED = 0x00080000;
        const uint LWA_ALPHA = 0x2;
        const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
        const uint SMTO_NORMAL = 0x0;
        const uint SPI_GETDESKWALLPAPER = 0x0073, SPI_SETDESKWALLPAPER = 0x0014;
        const uint MONITOR_DEFAULTTONEAREST = 2;

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string? cls, string? name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? name);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr child, IntPtr parent);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr64(IntPtr h, int idx);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr64(IntPtr h, int idx, IntPtr v);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong32(IntPtr h, int idx);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] static extern int SetWindowLong32(IntPtr h, int idx, int v);
        static IntPtr GetWindowLongPtr(IntPtr h, int idx) =>
            IntPtr.Size == 8 ? GetWindowLongPtr64(h, idx) : new IntPtr(GetWindowLong32(h, idx));
        static IntPtr SetWindowLongPtr(IntPtr h, int idx, IntPtr v) =>
            IntPtr.Size == 8 ? SetWindowLongPtr64(h, idx, v) : new IntPtr(SetWindowLong32(h, idx, v.ToInt32()));
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("user32.dll")] static extern int MapWindowPoints(IntPtr from, IntPtr to, ref POINT pt, uint count);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(uint a, uint p, StringBuilder v, uint f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(uint a, uint p, string v, uint f);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
    }
}

namespace VideoWallpaper
{
    public static class LayeredAlpha
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        public static void Set(IntPtr hwnd, byte alpha) => SetLayeredWindowAttributes(hwnd, 0, alpha, 0x2);
    }
}
