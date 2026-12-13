using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace VideoWallpaper
{
    public enum SwitchMode { OnVideoEnd = 0, Interval = 1 }
    public enum MonitorMode { AllMonitors = 0, PrimaryOnly = 1 }
    public enum FitMode { Fill = 0, Fit = 1 }   // Fill = penuhi layar (crop), Fit = pas (letterbox)

    [DataContract]
    public sealed class AppSettings
    {
        [DataMember] public List<string> Videos { get; set; } = new List<string>();
        [DataMember] public SwitchMode SwitchMode { get; set; } = SwitchMode.OnVideoEnd;
        [DataMember] public double IntervalMinutes { get; set; } = 5;
        [DataMember] public bool Shuffle { get; set; }
        [DataMember] public bool Fade { get; set; }
        [DataMember] public bool Muted { get; set; } = true;
        [DataMember] public int Volume { get; set; } = 50;
        [DataMember] public FitMode FitMode { get; set; } = FitMode.Fill;
        [DataMember] public MonitorMode MonitorMode { get; set; } = MonitorMode.AllMonitors;
        [DataMember] public bool PauseWhenCovered { get; set; } = true;
        [DataMember] public bool PlayOnLaunch { get; set; } = true;
        [DataMember] public int LastIndex { get; set; }

        [OnDeserializing]
        void OnDeserializing(StreamingContext c)
        {
            // DataContract tidak menjalankan initializer: isi nilai default dulu.
            Videos = new List<string>(); IntervalMinutes = 5; Muted = true; Volume = 50;
            PauseWhenCovered = true; PlayOnLaunch = true;
        }

        public static string Folder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VideoWallpaper");

        static string FilePath => Path.Combine(Folder, "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    using (var fs = File.OpenRead(FilePath))
                    {
                        var s = (AppSettings?)new DataContractJsonSerializer(typeof(AppSettings)).ReadObject(fs);
                        if (s != null) { if (s.Videos == null) s.Videos = new List<string>(); return s; }
                    }
                }
            }
            catch { /* file rusak: pakai default */ }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                using (var fs = File.Create(FilePath))
                    new DataContractJsonSerializer(typeof(AppSettings)).WriteObject(fs, this);
            }
            catch { }
        }
    }
}
