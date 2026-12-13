using System;
using Microsoft.Win32;

namespace VideoWallpaper
{
    /// <summary>
    /// Daftar/hapus aplikasi dari startup Windows (HKCU\...\Run, tanpa perlu admin).
    /// Juga memperhatikan status "Disabled" yang bisa diatur lewat Task Manager / Settings > Apps > Startup.
    /// </summary>
    public static class AutoStart
    {
        const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovedPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string Name = "VideoWallpaper";

        static string Command => $"\"{System.Windows.Forms.Application.ExecutablePath}\" --tray";

        public static bool IsEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunPath))
                    if (!(key?.GetValue(Name) is string)) return false;
                return !IsDisabledByWindows();
            }
            catch { return false; }
        }

        /// <summary>Byte pertama ganjil (mis. 03) = dimatikan pengguna lewat Task Manager.</summary>
        static bool IsDisabledByWindows()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(ApprovedPath))
                return key?.GetValue(Name) is byte[] b && b.Length > 0 && (b[0] & 1) == 1;
        }

        public static bool Set(bool enabled)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunPath))
                {
                    if (enabled) key.SetValue(Name, Command);
                    else key.DeleteValue(Name, false);
                }
                // Bersihkan tanda "Disabled" dari Task Manager agar benar-benar ikut jalan.
                using (var key = Registry.CurrentUser.OpenSubKey(ApprovedPath, true))
                    key?.DeleteValue(Name, false);
                return IsEnabled() == enabled;
            }
            catch { return false; }
        }

        /// <summary>Jika startup aktif tetapi file exe sudah dipindah, perbarui path-nya.</summary>
        public static void RefreshPath()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunPath, true))
                {
                    if (key?.GetValue(Name) is string cur && !string.Equals(cur, Command, StringComparison.OrdinalIgnoreCase))
                        key.SetValue(Name, Command);
                }
            }
            catch { }
        }
    }
}
