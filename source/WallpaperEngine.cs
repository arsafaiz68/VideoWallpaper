using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace VideoWallpaper
{
    /// <summary>Mengatur pemutar di tiap monitor, urutan playlist, slideshow, dan jeda otomatis.</summary>
    public sealed class WallpaperEngine
    {
        readonly AppSettings s;
        readonly List<PlayerForm> players = new List<PlayerForm>();
        readonly List<int> order = new List<int>();
        readonly Random rng = new Random();
        readonly Timer slideTimer = new Timer();
        readonly Timer coverTimer = new Timer { Interval = 1500 };
        readonly Timer reattachTimer = new Timer { Interval = 2000 };
        readonly MsgWindow msgWindow;
        int pos = -1;
        int failCount;
        bool userPaused, autoPaused;

        public bool IsRunning => players.Count > 0;
        public bool IsPaused => userPaused;
        public bool IsAutoPaused => autoPaused;
        public string? CurrentFile { get; private set; }
        public int CurrentIndex { get; private set; } = -1;
        public string? LastError { get; private set; }
        public event Action? StateChanged;

        public WallpaperEngine(AppSettings settings)
        {
            s = settings;
            slideTimer.Tick += (a, b) => Next();
            coverTimer.Tick += (a, b) => CheckCovered();
            reattachTimer.Tick += (a, b) => { reattachTimer.Stop(); if (IsRunning) Reattach(); };

            // Pasang ulang otomatis jika Explorer restart atau susunan monitor/resolusi berubah.
            msgWindow = new MsgWindow(ScheduleReattach);
            var ctx = SynchronizationContext.Current;
            SystemEvents.DisplaySettingsChanged += (a, b) =>
            {
                if (ctx != null) ctx.Post(_ => ScheduleReattach(), null); else ScheduleReattach();
            };
        }

        void ScheduleReattach()
        {
            if (!IsRunning) return;
            reattachTimer.Stop();
            reattachTimer.Start();
        }

        void Changed() => StateChanged?.Invoke();

        // ---------------- Kontrol utama ----------------

        public bool Start(int index = -1)
        {
            LastError = null;
            int n = s.Videos.Count;
            if (n == 0) { LastError = "Playlist masih kosong. Tambahkan video dulu."; Changed(); return false; }

            if (!IsRunning && !CreatePlayers()) return false;

            userPaused = false;
            int start = index >= 0 && index < n ? index : (s.LastIndex >= 0 && s.LastIndex < n ? s.LastIndex : 0);
            RebuildOrder(start);
            LoadCurrent();
            coverTimer.Start();
            return true;
        }

        public void Stop()
        {
            slideTimer.Stop();
            coverTimer.Stop();
            reattachTimer.Stop();
            foreach (var p in players) p.Shutdown();
            players.Clear();
            userPaused = autoPaused = false;
            CurrentFile = null;
            CurrentIndex = -1;
            DesktopHost.RefreshWallpaper();
            s.Save();
            Changed();
        }

        public void Next()
        {
            if (!IsRunning || order.Count == 0) return;
            pos++;
            if (pos >= order.Count)
            {
                if (s.Shuffle && order.Count > 1)
                {
                    int last = order[order.Count - 1];
                    var candidates = Enumerable.Range(0, s.Videos.Count).Where(i => i != last).ToList();
                    RebuildOrder(candidates[rng.Next(candidates.Count)]);
                }
                else pos = 0;
            }
            LoadCurrent();
        }

        public void Previous()
        {
            if (!IsRunning || order.Count == 0) return;
            pos--;
            if (pos < 0) pos = order.Count - 1;
            LoadCurrent();
        }

        public void PlayIndex(int index)
        {
            if (index < 0 || index >= s.Videos.Count) return;
            if (!IsRunning) { Start(index); return; }
            if (userPaused) { userPaused = false; ApplyPlayState(); }
            RebuildOrder(index);
            LoadCurrent();
        }

        public void TogglePause()
        {
            if (!IsRunning) return;
            userPaused = !userPaused;
            ApplyPlayState();
        }

        // ---------------- Dipanggil saat pengaturan berubah ----------------

        public void ApplyAudioVisual()
        {
            foreach (var p in players)
            {
                p.ApplyAudio(s.Muted, s.Volume);
                p.SetFit(s.FitMode);
            }
        }

        public void SlideSettingsChanged()
        {
            if (!IsRunning) return;
            if (players.Count > 0) players[0].SetLoop(MasterShouldLoop);
            RestartSlideTimer();
        }

        public void PlaylistChanged()
        {
            if (!IsRunning) return;
            int n = s.Videos.Count;
            if (n == 0) { Stop(); return; }

            int keep = CurrentFile != null ? s.Videos.IndexOf(CurrentFile) : -1;
            if (keep >= 0)
            {
                RebuildOrder(keep);
                CurrentIndex = keep;
                s.LastIndex = keep;
                SlideSettingsChanged();
                Changed();
            }
            else
            {
                RebuildOrder(Math.Max(0, Math.Min(CurrentIndex, n - 1)));
                LoadCurrent();
            }
        }

        public void Reattach()
        {
            if (!IsRunning) return;
            foreach (var p in players) p.Shutdown();
            players.Clear();
            if (!CreatePlayers()) { Stop(); return; }
            if (order.Count > 0) LoadCurrent();
        }

        // ---------------- Internal ----------------

        bool MasterShouldLoop => !(s.SwitchMode == SwitchMode.OnVideoEnd && s.Videos.Count > 1);

        bool CreatePlayers()
        {
            var host = DesktopHost.Find();
            if (host.Parent == IntPtr.Zero)
            {
                LastError = "Tidak dapat menemukan jendela desktop (Explorer). Coba lagi sebentar.";
                Changed();
                return false;
            }

            var screens = s.MonitorMode == MonitorMode.PrimaryOnly
                ? new[] { Screen.PrimaryScreen }
                : Screen.AllScreens.OrderByDescending(x => x.Primary).ToArray();

            bool first = true;
            foreach (var sc in screens)
            {
                var p = new PlayerForm(first);
                if (first)
                {
                    p.Ended += OnMasterEnded;
                    p.Failed += OnMasterFailed;
                    p.Opened += () => failCount = 0;
                }
                players.Add(p);
                p.AttachTo(host, sc.Bounds, s.Fade);
                first = false;
            }
            ApplyAudioVisual();
            return true;
        }

        void RebuildOrder(int startIndex)
        {
            order.Clear();
            int n = s.Videos.Count;
            if (s.Shuffle)
            {
                order.Add(startIndex);
                order.AddRange(Enumerable.Range(0, n).Where(i => i != startIndex).OrderBy(_ => rng.Next()));
            }
            else order.AddRange(Enumerable.Range(0, n));
            pos = Math.Max(0, order.IndexOf(startIndex));
        }

        void LoadCurrent()
        {
            if (order.Count == 0 || pos < 0 || pos >= order.Count) { Stop(); return; }
            CurrentIndex = order[pos];
            CurrentFile = s.Videos[CurrentIndex];
            s.LastIndex = CurrentIndex;

            if (!File.Exists(CurrentFile)) { OnMasterFailed("File tidak ditemukan"); return; }

            bool play = !userPaused && !autoPaused;
            for (int i = 0; i < players.Count; i++)
                players[i].LoadVideo(CurrentFile, play, i == 0 ? MasterShouldLoop : true, s.Fade);
            RestartSlideTimer();
            Changed();
        }

        void RestartSlideTimer()
        {
            slideTimer.Stop();
            if (s.SwitchMode == SwitchMode.Interval && s.Videos.Count > 1 && !userPaused && !autoPaused)
            {
                double ms = Math.Max(0.1, s.IntervalMinutes) * 60000.0;
                slideTimer.Interval = (int)Math.Min(int.MaxValue, ms);
                slideTimer.Start();
            }
        }

        void OnMasterEnded()
        {
            if (s.SwitchMode == SwitchMode.OnVideoEnd && s.Videos.Count > 1) Next();
            else foreach (var p in players) p.Restart();
        }

        void OnMasterFailed(string reason)
        {
            failCount++;
            if (failCount >= Math.Max(1, s.Videos.Count))
            {
                string name = Path.GetFileName(CurrentFile ?? "");
                Stop();
                LastError = "Tidak ada video yang bisa diputar (" + name + ": " + reason + "). " +
                            "Pastikan formatnya didukung Windows, mis. MP4 (H.264).";
                failCount = 0;
                Changed();
                return;
            }
            Next();
        }

        void ApplyPlayState()
        {
            bool play = !userPaused && !autoPaused;
            foreach (var p in players) { if (play) p.Resume(); else p.Pause(); }
            if (play) RestartSlideTimer(); else slideTimer.Stop();
            Changed();
        }

        void CheckCovered()
        {
            bool covered = s.PauseWhenCovered && DesktopHost.IsDesktopCovered();
            if (covered != autoPaused)
            {
                autoPaused = covered;
                ApplyPlayState();
            }
        }

        /// <summary>Jendela tersembunyi untuk menerima pesan broadcast "TaskbarCreated" (Explorer restart).</summary>
        sealed class MsgWindow : NativeWindow
        {
            readonly int taskbarCreated;
            readonly Action onExplorerRestart;

            public MsgWindow(Action onRestart)
            {
                onExplorerRestart = onRestart;
                taskbarCreated = RegisterWindowMessage("TaskbarCreated");
                CreateHandle(new CreateParams { Caption = "VideoWallpaperMsg" });
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == taskbarCreated) onExplorerRestart();
                base.WndProc(ref m);
            }

            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            static extern int RegisterWindowMessage(string msg);
        }
    }
}
