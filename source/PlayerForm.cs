using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace VideoWallpaper
{
    /// <summary>Host ActiveX Windows Media Player (bawaan Windows), tanpa file interop tambahan.</summary>
    sealed class WmpHost : AxHost
    {
        public WmpHost() : base("6bf52a52-394a-11d3-b153-00c04f79faa6") { }
    }

    /// <summary>Satu jendela pemutar untuk satu monitor, ditempel di lapisan wallpaper desktop.</summary>
    sealed class PlayerForm : Form
    {
        // Nilai playState Windows Media Player
        const int WmpStopped = 1, WmpPlaying = 3, WmpMediaEnded = 8;

        public bool IsMaster { get; }
        public event Action? Ended;
        public event Action? Opened;
        public event Action<string>? Failed;

        readonly WmpHost host = new WmpHost();
        readonly Timer poll = new Timer { Interval = 250 };
        readonly Timer fadeTimer = new Timer { Interval = 15 };
        dynamic? wmp;
        IntPtr hwnd;
        bool layered;

        FitMode fit = FitMode.Fill;
        int videoW, videoH;
        bool wantPlay = true, opened, endHandled, fadeInPending, loopMode;
        DateTime loadTime = DateTime.MaxValue;
        int alpha = 255, fadeStep;
        Action? fadeDone;

        public PlayerForm(bool isMaster)
        {
            IsMaster = isMaster;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black;
            Text = "VideoWallpaperPlayer";

            ((ISupportInitialize)host).BeginInit();
            Controls.Add(host);
            ((ISupportInitialize)host).EndInit();

            poll.Tick += (s, e) => Poll();
            fadeTimer.Tick += (s, e) => FadeTick();
            Resize += (s, e) => LayoutVideo();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation => true;

        public void AttachTo(DesktopHost.HostInfo h, Rectangle screenBounds, bool useLayered)
        {
            hwnd = Handle;
            layered = useLayered || h.Raised;
            DesktopHost.Attach(hwnd, h, layered);
            Show();
            DesktopHost.Place(hwnd, h, screenBounds);
            EnsureWmp();
            poll.Start();
        }

        void EnsureWmp()
        {
            if (wmp != null) return;
            object? ocx = host.GetOcx();
            if (ocx == null) { host.CreateControl(); ocx = host.GetOcx(); }
            if (ocx == null) throw new InvalidOperationException("Windows Media Player tidak tersedia di Windows ini.");
            wmp = ocx;
            wmp.uiMode = "none";
            wmp.enableContextMenu = false;
            wmp.stretchToFit = true;
            wmp.settings.autoStart = true;
            wmp.settings.enableErrorDialogs = false;
        }

        public void ApplyAudio(bool mute, int volume)
        {
            if (wmp == null) return;
            try
            {
                wmp.settings.mute = !IsMaster || mute;   // hanya monitor utama yang bersuara
                wmp.settings.volume = Math.Max(0, Math.Min(100, volume));
            }
            catch { }
        }

        public void SetFit(FitMode mode)
        {
            fit = mode;
            LayoutVideo();
        }

        void LayoutVideo()
        {
            var cs = ClientSize;
            if (fit == FitMode.Fill && videoW > 0 && videoH > 0 && cs.Width > 0 && cs.Height > 0)
            {
                double sc = Math.Max(cs.Width / (double)videoW, cs.Height / (double)videoH);
                int w = (int)Math.Ceiling(videoW * sc), h = (int)Math.Ceiling(videoH * sc);
                host.SetBounds((cs.Width - w) / 2, (cs.Height - h) / 2, w, h);
            }
            else host.SetBounds(0, 0, cs.Width, cs.Height);
        }

        /// <param name="loop">true = WMP mengulang sendiri; false = laporkan Ended saat selesai.</param>
        public void LoadVideo(string path, bool play, bool loop, bool fade)
        {
            if (fade && layered && opened)
            {
                FadeTo(0, () => DoLoad(path, play, loop, true));
            }
            else DoLoad(path, play, loop, fade && layered);
        }

        void DoLoad(string path, bool play, bool loop, bool fadeIn)
        {
            EnsureWmp();
            wantPlay = play;
            opened = false;
            endHandled = false;
            videoW = videoH = 0;
            fadeInPending = fadeIn;
            if (fadeIn) SetAlpha(0);
            loadTime = DateTime.Now;
            loopMode = loop;
            try
            {
                wmp!.settings.setMode("loop", loop);
                wmp.URL = path;
                wmp.controls.play();
            }
            catch (Exception ex)
            {
                SetAlpha(255);
                if (IsMaster) Failed?.Invoke(ex.Message);
            }
        }

        public void SetLoop(bool loop)
        {
            loopMode = loop;
            endHandled = false;
            try { wmp?.settings.setMode("loop", loop); } catch { }
        }

        void Poll()
        {
            if (wmp == null) return;
            int st;
            try { st = (int)wmp.playState; } catch { return; }

            // Error dari Windows Media Player (format tidak didukung, file rusak, dll.)
            try
            {
                if ((int)wmp.error.errorCount > 0)
                {
                    string desc = (string)wmp.error.get_Item(0).errorDescription;
                    wmp.error.clearErrorQueue();
                    if (!opened)
                    {
                        loadTime = DateTime.MaxValue;
                        SetAlpha(255);
                        if (IsMaster) Failed?.Invoke(desc);
                        return;
                    }
                }
            }
            catch { }

            if (st == WmpPlaying && !opened)
            {
                opened = true;
                loadTime = DateTime.MaxValue;
                try
                {
                    videoW = (int)wmp.currentMedia.imageSourceWidth;
                    videoH = (int)wmp.currentMedia.imageSourceHeight;
                }
                catch { }
                LayoutVideo();
                if (!wantPlay) try { wmp.controls.pause(); } catch { }
                if (fadeInPending) { fadeInPending = false; FadeTo(255, null); }
                if (IsMaster) Opened?.Invoke();
            }
            else if (opened && wantPlay && !loopMode && !endHandled && (st == WmpMediaEnded || st == WmpStopped))
            {
                endHandled = true;
                if (IsMaster) Ended?.Invoke(); else Restart();
            }
            else if (!opened && (DateTime.Now - loadTime).TotalSeconds > 20)
            {
                loadTime = DateTime.MaxValue;
                SetAlpha(255);
                if (IsMaster) Failed?.Invoke("Video tidak mulai diputar (timeout).");
            }
        }

        public void Restart()
        {
            if (wmp == null) return;
            try
            {
                endHandled = false;
                wmp.controls.currentPosition = 0.0;
                if (wantPlay) wmp.controls.play();
            }
            catch { }
        }

        public void Pause()
        {
            wantPlay = false;
            try { wmp?.controls.pause(); } catch { }
        }

        public void Resume()
        {
            wantPlay = true;
            endHandled = false;
            try { wmp?.controls.play(); } catch { }
        }

        // ---------- Fade (lewat alpha jendela layered) ----------
        void SetAlpha(int a)
        {
            alpha = a;
            if (layered && hwnd != IntPtr.Zero) LayeredAlpha.Set(hwnd, (byte)a);
        }

        void FadeTo(int target, Action? done)
        {
            fadeTimer.Stop();
            fadeDone = done;
            fadeStep = target > alpha ? 17 : -17;
            fadeTarget = target;
            fadeTimer.Start();
        }

        int fadeTarget;
        void FadeTick()
        {
            int next = alpha + fadeStep;
            if ((fadeStep > 0 && next >= fadeTarget) || (fadeStep < 0 && next <= fadeTarget))
            {
                fadeTimer.Stop();
                SetAlpha(fadeTarget);
                var d = fadeDone; fadeDone = null;
                d?.Invoke();
            }
            else SetAlpha(next);
        }

        public void Shutdown()
        {
            poll.Stop();
            fadeTimer.Stop();
            try { wmp?.controls.stop(); wmp?.close(); } catch { }
            wmp = null;
            Close();
            Dispose();
        }
    }
}
