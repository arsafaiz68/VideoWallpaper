using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace VideoWallpaper
{
    /// <summary>Jendela pengaturan: playlist, slideshow, tampilan, suara, dan kontrol.</summary>
    public sealed class MainForm : Form
    {
        static readonly HashSet<string> VideoExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm", ".mpg", ".mpeg", ".3gp", ".ts", ".m2ts" };

        static readonly Color Accent = Color.FromArgb(79, 70, 229);
        static readonly Color Muted = Color.FromArgb(107, 114, 128);

        readonly AppSettings s;
        readonly WallpaperEngine eng;
        bool loading, allowClose, tipShown;
        public Action<string>? TrayTip;

        // Kontrol
        readonly ListView list = new ListView();
        readonly Label emptyHint = new Label();
        readonly Label status = new Label();
        Button btnStart = null!, btnPrev = null!, btnPause = null!, btnNext = null!, btnStop = null!;
        readonly RadioButton rbOnEnd = new RadioButton(), rbInterval = new RadioButton();
        readonly NumericUpDown numInterval = new NumericUpDown();
        readonly CheckBox cbShuffle = new CheckBox(), cbFade = new CheckBox(), cbMute = new CheckBox(),
                          cbCovered = new CheckBox(), cbAutoStart = new CheckBox(), cbPlayOnLaunch = new CheckBox();
        readonly ComboBox cmbFit = new ComboBox(), cmbMonitor = new ComboBox();
        readonly TrackBar trkVolume = new TrackBar();
        Font boldFont = null!;

        public MainForm(AppSettings settings, WallpaperEngine engine)
        {
            s = settings;
            eng = engine;

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Video Wallpaper";
            Icon = Program.AppIcon;
            Font = new Font("Segoe UI", 9.75F);
            boldFont = new Font(Font, FontStyle.Bold);
            BackColor = Color.FromArgb(244, 245, 247);
            Size = new Size(980, 680);
            MinimumSize = new Size(820, 580);
            StartPosition = FormStartPosition.CenterScreen;

            BuildUi();
            LoadSettingsToUi();
            foreach (var v in s.Videos) list.Items.Add(MakeItem(v));
            eng.StateChanged += RefreshState;
            RefreshState();
        }

        // ================= Tata letak =================

        void BuildUi()
        {
            SuspendLayout();

            // ---- Area playlist (Fill) ----
            var middle = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 10, 8) };

            list.Dock = DockStyle.Fill;
            list.View = View.Details;
            list.FullRowSelect = true;
            list.HideSelection = false;
            list.AllowDrop = true;
            list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            list.Columns.Add("Video", 260);
            list.Columns.Add("Folder", 320);
            list.DoubleClick += (a, b) => { if (list.SelectedIndices.Count > 0) eng.PlayIndex(list.SelectedIndices[0]); };
            list.KeyDown += (a, e) => { if (e.KeyCode == Keys.Delete) RemoveSelected(); };
            list.DragEnter += (a, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            list.DragDrop += (a, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] p) AddPaths(p); };

            emptyHint.Text = "Belum ada video.\nKlik \"Tambah video\" atau seret file ke sini.";
            emptyHint.ForeColor = Color.FromArgb(156, 163, 175);
            emptyHint.BackColor = SystemColors.Window;
            emptyHint.TextAlign = ContentAlignment.MiddleCenter;
            emptyHint.AutoSize = false;
            emptyHint.Size = new Size(320, 60);
            emptyHint.AllowDrop = true;
            emptyHint.DragEnter += (a, e) => e.Effect = DragDropEffects.Copy;
            emptyHint.DragDrop += (a, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] p) AddPaths(p); };
            emptyHint.Click += (a, b) => AddFiles();
            list.Controls.Add(emptyHint);
            list.Resize += (a, b) => CenterHint();

            var tip = new Label
            {
                Dock = DockStyle.Bottom, AutoSize = false, Height = 26, ForeColor = Muted,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = "Tip: seret file/folder video ke daftar. Klik dua kali sebuah video untuk langsung memutarnya."
            };

            var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 4) };
            tools.Controls.Add(MakeButton("+ Tambah video", (a, b) => AddFiles()));
            tools.Controls.Add(MakeButton("+ Tambah folder", (a, b) => AddFolder()));
            tools.Controls.Add(MakeButton("Hapus", (a, b) => RemoveSelected()));
            tools.Controls.Add(MakeButton("Naik", (a, b) => MoveSelected(-1)));
            tools.Controls.Add(MakeButton("Turun", (a, b) => MoveSelected(+1)));
            tools.Controls.Add(MakeButton("Kosongkan", (a, b) =>
            {
                if (list.Items.Count == 0) return;
                if (MessageBox.Show(this, "Kosongkan seluruh playlist?", "Video Wallpaper",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                { list.Items.Clear(); SyncPlaylist(); }
            }));

            var title = new Label
            {
                Dock = DockStyle.Top, Text = "Playlist video", Height = 28, AutoSize = false,
                Font = new Font("Segoe UI", 11F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft
            };

            middle.Controls.Add(list);
            middle.Controls.Add(tip);
            middle.Controls.Add(tools);
            middle.Controls.Add(title);

            // ---- Panel pengaturan (kanan) ----
            var right = new FlowLayoutPanel
            {
                Dock = DockStyle.Right, Width = 340, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, AutoScroll = true, Padding = new Padding(6, 12, 12, 8)
            };

            // Slideshow
            rbOnEnd.Text = "Ganti video saat video selesai";
            rbOnEnd.AutoSize = true;
            rbInterval.Text = "Ganti setiap";
            rbInterval.AutoSize = true;
            rbInterval.Margin = new Padding(3, 6, 0, 3);
            numInterval.DecimalPlaces = 1;
            numInterval.Minimum = 0.1M;
            numInterval.Maximum = 1440;
            numInterval.Increment = 0.5M;
            numInterval.Width = 64;
            var intervalRow = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, WrapContents = false };
            intervalRow.Controls.Add(rbInterval);
            intervalRow.Controls.Add(numInterval);
            intervalRow.Controls.Add(new Label { Text = "menit", AutoSize = true, Margin = new Padding(4, 7, 0, 0) });
            cbShuffle.Text = "Acak urutan (shuffle)";
            cbFade.Text = "Efek transisi fade (eksperimental)";
            right.Controls.Add(MakeGroup("Slideshow", rbOnEnd, intervalRow,
                Hint("Dalam mode waktu, video diulang (loop) sampai waktunya berganti. 0.5 menit = 30 detik."),
                cbShuffle, cbFade));

            // Tampilan
            cmbFit.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbFit.Items.AddRange(new object[] { "Penuhi layar (dipotong bila perlu)", "Pas di layar (ada bingkai hitam)" });
            cmbFit.Width = 290;
            cmbMonitor.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbMonitor.Items.AddRange(new object[] { "Semua monitor (video sama)", "Monitor utama saja" });
            cmbMonitor.Width = 290;
            right.Controls.Add(MakeGroup("Tampilan",
                new Label { Text = "Mode isi layar", AutoSize = true, Margin = new Padding(3, 3, 3, 0) }, cmbFit,
                new Label { Text = "Monitor", AutoSize = true, Margin = new Padding(3, 8, 3, 0) }, cmbMonitor));

            // Suara
            cbMute.Text = "Bisukan suara video";
            trkVolume.Minimum = 0;
            trkVolume.Maximum = 100;
            trkVolume.TickFrequency = 10;
            trkVolume.Width = 220;
            var volRow = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, WrapContents = false };
            volRow.Controls.Add(new Label { Text = "Volume", AutoSize = true, Margin = new Padding(3, 8, 6, 0) });
            volRow.Controls.Add(trkVolume);
            right.Controls.Add(MakeGroup("Suara", cbMute, volRow));

            // Lainnya
            cbCovered.Text = "Jeda saat ada jendela fullscreen/maximize";
            cbAutoStart.Text = "Jalankan otomatis saat Windows mulai";
            cbAutoStart.Font = boldFont;
            cbPlayOnLaunch.Text = "Langsung pasang wallpaper saat dibuka manual";
            right.Controls.Add(MakeGroup("Startup Windows", cbAutoStart,
                Hint("Jika aktif, setelah PC dinyalakan/restart aplikasi berjalan di tray dan " +
                     "wallpaper video langsung diputar (playlist terakhir).")));
            right.Controls.Add(MakeGroup("Lainnya", cbCovered,
                Hint("Menghemat CPU/GPU & baterai saat desktop tidak terlihat."),
                cbPlayOnLaunch,
                Hint("Menutup jendela ini tidak menghentikan wallpaper; aplikasi tetap berjalan di system tray. " +
                     "Pilih \"Keluar\" dari menu ikon tray untuk menutup sepenuhnya.")));

            // ---- Bar kontrol bawah ----
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 58, BackColor = Color.White, Padding = new Padding(14, 10, 14, 8) };
            var ctrl = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false };
            btnStart = MakeButton("Pasang Wallpaper", (a, b) =>
            {
                int idx = list.SelectedIndices.Count > 0 ? list.SelectedIndices[0] : -1;
                if (eng.IsRunning && idx >= 0) eng.PlayIndex(idx);
                else if (!eng.IsRunning) eng.Start(idx);
            });
            btnStart.BackColor = Accent;
            btnStart.ForeColor = Color.White;
            btnStart.FlatAppearance.BorderColor = Accent;
            btnStart.Font = boldFont;
            btnPrev = MakeButton("Sebelumnya", (a, b) => eng.Previous());
            btnPause = MakeButton("Jeda", (a, b) => eng.TogglePause());
            btnNext = MakeButton("Berikutnya", (a, b) => eng.Next());
            btnStop = MakeButton("Hentikan", (a, b) => eng.Stop());
            ctrl.Controls.AddRange(new Control[] { btnStart, btnPrev, btnPause, btnNext, btnStop });
            status.Dock = DockStyle.Fill;
            status.AutoEllipsis = true;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.Padding = new Padding(10, 0, 0, 0);
            bottom.Controls.Add(status);
            bottom.Controls.Add(ctrl);
            bottom.Paint += (a, e) => e.Graphics.DrawLine(new Pen(Color.FromArgb(226, 229, 234)), 0, 0, bottom.Width, 0);

            // ---- Header ----
            var header = new Panel { Dock = DockStyle.Top, Height = 68, BackColor = Color.FromArgb(30, 27, 75) };
            header.Controls.Add(new Label
            {
                Text = "Video Wallpaper", ForeColor = Color.White, AutoSize = true,
                Font = new Font("Segoe UI", 15F, FontStyle.Bold), Location = new Point(16, 8)
            });
            header.Controls.Add(new Label
            {
                Text = "Jadikan video sebagai wallpaper desktop, lengkap dengan playlist & slideshow",
                ForeColor = Color.FromArgb(199, 210, 254), AutoSize = true, Location = new Point(19, 40)
            });

            Controls.Add(middle);
            Controls.Add(right);
            Controls.Add(bottom);
            Controls.Add(header);

            // ---- Event pengaturan ----
            rbOnEnd.CheckedChanged += (a, b) => SlideChanged();
            rbInterval.CheckedChanged += (a, b) => SlideChanged();
            numInterval.ValueChanged += (a, b) => { if (!loading && !rbInterval.Checked) rbInterval.Checked = true; SlideChanged(); };
            cbShuffle.CheckedChanged += (a, b) => { if (loading) return; s.Shuffle = cbShuffle.Checked; s.Save(); eng.PlaylistChanged(); };
            cbFade.CheckedChanged += (a, b) => { if (loading) return; s.Fade = cbFade.Checked; s.Save(); eng.Reattach(); };
            cmbFit.SelectedIndexChanged += (a, b) => AudioVisualChanged();
            cbMute.CheckedChanged += (a, b) => AudioVisualChanged();
            trkVolume.ValueChanged += (a, b) => AudioVisualChanged();
            cmbMonitor.SelectedIndexChanged += (a, b) =>
            {
                if (loading) return;
                s.MonitorMode = (MonitorMode)cmbMonitor.SelectedIndex;
                s.Save();
                eng.Reattach();
            };
            cbCovered.CheckedChanged += (a, b) => { if (loading) return; s.PauseWhenCovered = cbCovered.Checked; s.Save(); };
            cbAutoStart.CheckedChanged += (a, b) =>
            {
                if (loading) return;
                bool want = cbAutoStart.Checked;
                if (!AutoStart.Set(want))
                {
                    MessageBox.Show(this, "Gagal mengubah pengaturan startup Windows.", "Video Wallpaper",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    loading = true; cbAutoStart.Checked = AutoStart.IsEnabled(); loading = false;
                    return;
                }
                if (want && s.Videos.Count == 0)
                    TrayTip?.Invoke("Startup aktif. Tambahkan video ke playlist agar wallpaper diputar saat Windows mulai.");
            };
            // Sinkronkan lagi saat jendela dibuka (mungkin diubah dari menu tray / Task Manager).
            VisibleChanged += (a, b) =>
            {
                if (!Visible) return;
                loading = true; cbAutoStart.Checked = AutoStart.IsEnabled(); loading = false;
            };
            cbPlayOnLaunch.CheckedChanged += (a, b) => { if (loading) return; s.PlayOnLaunch = cbPlayOnLaunch.Checked; s.Save(); };

            ResumeLayout(true);
        }

        Button MakeButton(string text, EventHandler onClick)
        {
            var b = new Button
            {
                Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Color.White,
                Padding = new Padding(8, 3, 8, 3), Margin = new Padding(0, 0, 6, 4), Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(208, 212, 218);
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(238, 242, 255);
            b.Click += onClick;
            return b;
        }

        static Label Hint(string text) => new Label
        {
            Text = text, AutoSize = true, MaximumSize = new Size(285, 0), ForeColor = Muted,
            Font = new Font("Segoe UI", 8.5F), Margin = new Padding(20, 0, 3, 6)
        };

        GroupBox MakeGroup(string title, params Control[] children)
        {
            var flow = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, Location = new Point(8, 22), BackColor = Color.White
            };
            foreach (var c in children)
            {
                if (c is CheckBox || c is RadioButton) c.AutoSize = true;
                flow.Controls.Add(c);
            }
            var g = new GroupBox
            {
                Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.White,
                MinimumSize = new Size(306, 0), Margin = new Padding(0, 0, 0, 10), Padding = new Padding(6, 4, 6, 6)
            };
            g.Controls.Add(flow);
            return g;
        }

        void CenterHint()
        {
            emptyHint.Location = new Point(Math.Max(0, (list.ClientSize.Width - emptyHint.Width) / 2),
                                           Math.Max(30, (list.ClientSize.Height - emptyHint.Height) / 2));
        }

        // ================= Pengaturan <-> UI =================

        void LoadSettingsToUi()
        {
            loading = true;
            rbOnEnd.Checked = s.SwitchMode == SwitchMode.OnVideoEnd;
            rbInterval.Checked = s.SwitchMode == SwitchMode.Interval;
            numInterval.Value = (decimal)Math.Max(0.1, Math.Min(1440, s.IntervalMinutes));
            cbShuffle.Checked = s.Shuffle;
            cbFade.Checked = s.Fade;
            cmbFit.SelectedIndex = (int)s.FitMode;
            cmbMonitor.SelectedIndex = (int)s.MonitorMode;
            cbMute.Checked = s.Muted;
            trkVolume.Value = Math.Max(0, Math.Min(100, s.Volume));
            trkVolume.Enabled = !s.Muted;
            cbCovered.Checked = s.PauseWhenCovered;
            cbAutoStart.Checked = AutoStart.IsEnabled();
            cbPlayOnLaunch.Checked = s.PlayOnLaunch;
            loading = false;
        }

        void SlideChanged()
        {
            if (loading) return;
            s.SwitchMode = rbInterval.Checked ? SwitchMode.Interval : SwitchMode.OnVideoEnd;
            s.IntervalMinutes = (double)numInterval.Value;
            s.Save();
            eng.SlideSettingsChanged();
        }

        void AudioVisualChanged()
        {
            if (loading) return;
            s.FitMode = (FitMode)Math.Max(0, cmbFit.SelectedIndex);
            s.Muted = cbMute.Checked;
            s.Volume = trkVolume.Value;
            trkVolume.Enabled = !s.Muted;
            s.Save();
            eng.ApplyAudioVisual();
        }

        // ================= Playlist =================

        static ListViewItem MakeItem(string path)
        {
            var it = new ListViewItem(Path.GetFileName(path)) { Tag = path };
            it.SubItems.Add(Path.GetDirectoryName(path) ?? "");
            return it;
        }

        void AddFiles()
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "Pilih video",
                Multiselect = true,
                Filter = "File video|" + string.Join(";", VideoExts.Select(x => "*" + x)) + "|Semua file|*.*"
            })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK) AddPaths(dlg.FileNames);
            }
        }

        void AddFolder()
        {
            using (var dlg = new FolderBrowserDialog
            {
                Description = "Pilih folder berisi video (subfolder ikut ditambahkan)",
                ShowNewFolderButton = false
            })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK) AddPaths(new[] { dlg.SelectedPath });
            }
        }

        static void CollectVideos(string dir, List<string> into, int depth)
        {
            try
            {
                into.AddRange(Directory.GetFiles(dir)
                    .Where(f => VideoExts.Contains(Path.GetExtension(f)))
                    .OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase));
                if (depth < 8)
                    foreach (var sub in Directory.GetDirectories(dir).OrderBy(d => d, StringComparer.CurrentCultureIgnoreCase))
                        CollectVideos(sub, into, depth + 1);
            }
            catch { /* folder tidak bisa diakses: lewati */ }
        }

        void AddPaths(IEnumerable<string> paths)
        {
            var found = new List<string>();
            foreach (var p in paths)
            {
                if (Directory.Exists(p)) CollectVideos(p, found, 0);
                else if (File.Exists(p)) found.Add(p);
            }

            var existing = new HashSet<string>(list.Items.Cast<ListViewItem>().Select(i => (string)i.Tag),
                                               StringComparer.OrdinalIgnoreCase);
            int added = 0;
            list.BeginUpdate();
            foreach (var f in found)
                if (existing.Add(f)) { list.Items.Add(MakeItem(f)); added++; }
            list.EndUpdate();

            if (added > 0) SyncPlaylist();
            else if (found.Count == 0)
                MessageBox.Show(this, "Tidak ada file video yang ditemukan.", "Video Wallpaper",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void RemoveSelected()
        {
            if (list.SelectedItems.Count == 0) return;
            foreach (var it in list.SelectedItems.Cast<ListViewItem>().ToList()) list.Items.Remove(it);
            SyncPlaylist();
        }

        void MoveSelected(int dir)
        {
            if (list.SelectedItems.Count != 1) return;
            var it = list.SelectedItems[0];
            int i = it.Index, j = i + dir;
            if (j < 0 || j >= list.Items.Count) return;
            list.Items.RemoveAt(i);
            list.Items.Insert(j, it);
            it.Selected = true;
            it.EnsureVisible();
            SyncPlaylist();
        }

        void SyncPlaylist()
        {
            s.Videos = list.Items.Cast<ListViewItem>().Select(i => (string)i.Tag).ToList();
            s.Save();
            eng.PlaylistChanged();
            RefreshState();
        }

        // ================= Status =================

        void RefreshState()
        {
            emptyHint.Visible = list.Items.Count == 0;
            CenterHint();

            for (int i = 0; i < list.Items.Count; i++)
            {
                var it = list.Items[i];
                bool playing = eng.IsRunning && i == eng.CurrentIndex;
                string name = Path.GetFileName((string)it.Tag);
                string want = playing ? "►  " + name : name;
                if (it.Text != want)
                {
                    it.Text = want;
                    it.Font = playing ? boldFont : Font;
                    it.ForeColor = playing ? Accent : SystemColors.WindowText;
                }
            }

            bool run = eng.IsRunning;
            btnPrev.Enabled = btnNext.Enabled = run && list.Items.Count > 1;
            btnPause.Enabled = btnStop.Enabled = run;
            btnPause.Text = eng.IsPaused ? "Lanjutkan" : "Jeda";
            btnStart.Text = run ? "Putar yang dipilih" : "Pasang Wallpaper";

            if (!run)
            {
                status.Text = eng.LastError ?? "Wallpaper video tidak aktif.";
                status.ForeColor = eng.LastError != null ? Color.Firebrick : Muted;
                return;
            }
            string state = eng.IsPaused ? "Dijeda" : eng.IsAutoPaused ? "Dijeda otomatis (desktop tertutup jendela)" : "Memutar";
            status.ForeColor = Color.FromArgb(31, 41, 55);
            status.Text = state + ":  " + Path.GetFileName(eng.CurrentFile ?? "") +
                          "   (" + (eng.CurrentIndex + 1) + "/" + list.Items.Count + ")";
        }

        // ================= Tutup ke tray =================

        public void AllowClose()
        {
            allowClose = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!allowClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                if (!tipShown)
                {
                    tipShown = true;
                    TrayTip?.Invoke("Aplikasi tetap berjalan di sini. Klik ikon untuk membuka, klik kanan untuk menu.");
                }
            }
            base.OnFormClosing(e);
        }
    }
}
