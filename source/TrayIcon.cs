using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace VideoWallpaper
{
    /// <summary>Ikon di system tray (pojok kanan bawah) beserta menu klik kanannya.</summary>
    public sealed class TrayIcon : IDisposable
    {
        readonly NotifyIcon icon;

        public TrayIcon(WallpaperEngine engine, Action showMain, Action exitApp)
        {
            icon = new NotifyIcon
            {
                Icon = Program.AppIcon,
                Text = "Video Wallpaper",
                Visible = true
            };

            var menu = new ContextMenuStrip();
            menu.Items.Add("Buka pengaturan", null, (a, b) => showMain());
            menu.Items.Add(new ToolStripSeparator());
            var miNext = new ToolStripMenuItem("Video berikutnya", null, (a, b) => engine.Next());
            var miPrev = new ToolStripMenuItem("Video sebelumnya", null, (a, b) => engine.Previous());
            var miPause = new ToolStripMenuItem("Jeda", null, (a, b) => engine.TogglePause());
            var miStartStop = new ToolStripMenuItem("Hentikan wallpaper", null, (a, b) =>
            {
                if (engine.IsRunning) engine.Stop(); else engine.Start();
            });
            var miAutoStart = new ToolStripMenuItem("Jalankan saat Windows mulai", null, (a, b) =>
            {
                bool want = !AutoStart.IsEnabled();
                if (AutoStart.Set(want))
                    ShowTip(want ? "Startup aktif: wallpaper akan otomatis jalan setelah restart."
                                 : "Startup dimatikan.");
            });
            menu.Items.AddRange(new ToolStripItem[] { miNext, miPrev, miPause, miStartStop, new ToolStripSeparator(),
                miAutoStart, new ToolStripSeparator() });
            menu.Items.Add("Keluar", null, (a, b) => exitApp());

            menu.Opening += (a, b) =>
            {
                miAutoStart.Checked = AutoStart.IsEnabled();
                miNext.Enabled = miPrev.Enabled = miPause.Enabled = engine.IsRunning;
                miPause.Text = engine.IsPaused ? "Lanjutkan" : "Jeda";
                miStartStop.Text = engine.IsRunning ? "Hentikan wallpaper" : "Pasang wallpaper";
            };
            icon.ContextMenuStrip = menu;
            icon.MouseClick += (a, e) => { if (e.Button == MouseButtons.Left) showMain(); };

            engine.StateChanged += () =>
            {
                string t = engine.IsRunning && engine.CurrentFile != null
                    ? "Video Wallpaper - " + Path.GetFileName(engine.CurrentFile)
                    : "Video Wallpaper (tidak aktif)";
                icon.Text = t.Length > 63 ? t.Substring(0, 60) + "..." : t;
            };
        }

        public void ShowTip(string text) =>
            icon.ShowBalloonTip(3000, "Video Wallpaper", text, ToolTipIcon.Info);

        public void Dispose()
        {
            icon.Visible = false;
            icon.Dispose();
        }
    }
}
