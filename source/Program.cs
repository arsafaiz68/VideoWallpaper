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

                bool trayOnly = args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
                if (!trayOnly) main.Show();

                if (settings.PlayOnLaunch && settings.Videos.Count > 0)
                {
                    // Saat login Windows, beri waktu Explorer siap dulu.
                    var t = new System.Windows.Forms.Timer { Interval = trayOnly ? 4000 : 300 };
                    t.Tick += (a, b) => { t.Stop(); t.Dispose(); engine.Start(); };
                    t.Start();
                }

                Application.Run();
                GC.KeepAlive(mutex);
            }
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
