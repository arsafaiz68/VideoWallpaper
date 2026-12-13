using System;
using Microsoft.Win32;

namespace VideoWallpaper
{
    /// <summary>Daftar/hapus aplikasi dari startup Windows (HKCU\...\Run, tanpa perlu admin).</summary>
    public static class AutoStart
    {
        const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "VideoWallpaper";

        public static bool IsEnabled()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
                return key?.GetValue(Name) is string;
            }
            catch { return false; }
        }

        public static void Set(bool enabled)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(KeyPath, true) ?? Registry.CurrentUser.CreateSubKey(KeyPath);
                if (enabled) key.SetValue(Name, $"\"{System.Windows.Forms.Application.ExecutablePath}\" --tray");
                else key.DeleteValue(Name, false);
            }
            catch { }
        }
    }
}
