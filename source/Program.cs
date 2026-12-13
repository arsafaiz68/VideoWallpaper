using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace VideoWallpaper
{
    static class Program
    {
        public static Icon AppIcon { get; private set; } = SystemIcons.Application;

        static WallpaperEngine engine = null!;
        static AppSettings settings = null!;
        static MainForm main = null!;
        static TrayIcon tray = null!;
        static EventWaitHandle? showSignal;
        static bool exiting;

        [STAThread]
        static void Main(string[] args)
        {
            // Hanya satu instance. Jika sudah berjalan, minta instance lama menampilkan jendelanya.
            using (var mutex = new Mutex(true, "VideoWallpaper_SingleInstance", out bool created))
            {
                if (!created)
                {
                    try { EventWaitHandle.OpenExisting("VideoWallpaper_Show").Set(); } catch { }
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
                Application.ThreadException += (a, e) =>
                    MessageBox.Show("Terjadi kesalahan:\n" + e.Exception.Message, "Video Wallpaper",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);

                try { AppIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application; } catch { }

                settings = AppSettings.Load();
                engine = new WallpaperEngine(settings);
                main = new MainForm(settings, engine);
                tray = new TrayIcon(engine, ShowMain, ExitApp);
                main.TrayTip = tray.ShowTip;

                var ctx = SynchronizationContext.Current!;
                showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "VideoWallpaper_Show");
                new Thread(() =>
                {
                    while (showSignal.WaitOne())
                    {
                        if (exiting) break;
                        ctx.Post(_ => ShowMain(), null);
                    }
                }) { IsBackground = true }.Start();

                AutoStart.RefreshPath();

                // --tray = dijalankan otomatis oleh Windows saat login.
                bool trayOnly = args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
                if (!trayOnly) main.Show();

                // Saat autostart, wallpaper selalu dipasang (itulah tujuan autostart).
                if ((trayOnly || settings.PlayOnLaunch) && settings.Videos.Count > 0)
                    StartWhenDesktopReady(trayOnly);

                Application.Run();
                GC.KeepAlive(mutex);
            }
        }

        /// <summary>
        /// Setelah restart, Explorer/desktop belum tentu siap. Coba pasang wallpaper berulang
        /// (tiap 3 detik, maksimal ~2 menit) sampai berhasil.
        /// </summary>
        static void StartWhenDesktopReady(bool atLogin)
        {
            int tries = 0;
            var t = new System.Windows.Forms.Timer { Interval = atLogin ? 5000 : 300 };
            t.Tick += (a, b) =>
            {
                t.Interval = 3000;
                tries++;
                if (exiting || engine.IsRunning) { t.Stop(); t.Dispose(); return; }
                if (engine.Start() || settings.Videos.Count == 0 || tries >= 40)
                {
                    t.Stop(); t.Dispose();
                    if (!engine.IsRunning && atLogin && engine.LastError != null)
                        tray.ShowTip("Wallpaper gagal dipasang otomatis: " + engine.LastError);
                }
            };
            t.Start();
        }

        static void ShowMain()
        {
            main.Show();
            if (main.WindowState == FormWindowState.Minimized) main.WindowState = FormWindowState.Normal;
            main.Activate();
        }

        static void ExitApp()
        {
            exiting = true;
            engine.Stop();
            settings.Save();
            tray.Dispose();
            main.AllowClose();
            showSignal?.Set();
            Application.ExitThread();
        }
    }
}
