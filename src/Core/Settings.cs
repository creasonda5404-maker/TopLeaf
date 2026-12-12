using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace TopLeaf.Core
{
    [DataContract]
    public sealed class DisplayPrefs
    {
        [DataMember] public bool Enabled = true;        // show TopLeaf on this display
        [DataMember] public double CenterHalfDip;       // 0 = automatic centre space; otherwise half-width in DIP
        [DataMember] public bool ReserveSpace = true;   // keep maximized windows below the bar on this display
    }

    [DataContract]
    public sealed class AppSettings
    {
        [DataMember] public bool Use24h;
        [DataMember] public bool ShowSeconds;
        [DataMember] public bool ShowAmPm;
        [DataMember] public bool ShowDate;
        [DataMember] public string Theme;          // System | Dark | Light
        [DataMember] public double Opacity;        // panel/card opacity 0.55..1 (1 = solid)
        [DataMember] public double BarTint;        // optional background tint behind the bar, 0 (none, default) .. 0.8
        [DataMember] public int SettingsVersion;   // 2 = bar is fully transparent by default
        [DataMember] public string Motion;         // System | Reduced | Full
        [DataMember] public string Size;           // Compact | Standard | Roomy
        [DataMember] public bool Minimal;          // time only / icons only
        [DataMember] public bool AutoCollapse;     // minimal until hovered
        [DataMember] public bool ShowBatteryPercent;
        [DataMember] public string NoBattery;      // Plug | Hide
        [DataMember] public bool HideInFullscreen;
        [DataMember] public bool Banners;
        [DataMember] public double BannerSeconds;
        [DataMember] public string BannerDisplay;  // Cursor | Primary
        [DataMember] public bool Sound;
        [DataMember] public double SoundVolume;
        [DataMember] public bool BatteryAlerts;
        [DataMember] public bool NetworkAlerts;
        [DataMember] public bool MirrorWindows;    // OFF by default; needs explicit consent
        [DataMember] public string MirrorConsentUtc; // when the user agreed to the disclosure (null = never)
        [DataMember] public bool DoNotDisturb;
        [DataMember] public Dictionary<string, DisplayPrefs> Displays;

        public const int CurrentVersion = 2;

        public AppSettings() { SetDefaults(); SettingsVersion = CurrentVersion; }

        [OnDeserializing] private void OnDeserializing(StreamingContext c) { SetDefaults(); }

        private void SetDefaults()
        {
            Use24h = false; ShowSeconds = false; ShowAmPm = false; ShowDate = true;
            Theme = "System"; Opacity = 0.96; BarTint = 0; SettingsVersion = 0; Motion = "System"; Size = "Standard";
            Minimal = false; AutoCollapse = false; ShowBatteryPercent = true; NoBattery = "Plug";
            HideInFullscreen = true; Banners = true; BannerSeconds = 6; BannerDisplay = "Cursor";
            Sound = false; SoundVolume = 0.5; BatteryAlerts = true; NetworkAlerts = true;
            MirrorWindows = false; MirrorConsentUtc = null; DoNotDisturb = false;
            Displays = new Dictionary<string, DisplayPrefs>();
        }

        public void Normalize()
        {
            if (Theme != "Dark" && Theme != "Light" && Theme != "Vivid" && Theme != "Invert") Theme = "System";
            if (Motion != "Reduced" && Motion != "Full") Motion = "System";
            if (Size != "Compact" && Size != "Roomy") Size = "Standard";
            if (NoBattery != "Hide") NoBattery = "Plug";
            if (BannerDisplay != "Primary") BannerDisplay = "Cursor";
            if (double.IsNaN(Opacity) || Opacity < 0.55) Opacity = 0.55;
            if (Opacity > 1) Opacity = 1;
            if (SettingsVersion < 2) { BarTint = 0; SettingsVersion = CurrentVersion; } // earlier builds defaulted to a frost
            if (double.IsNaN(BarTint) || BarTint < 0) BarTint = 0;
            if (BarTint > 0.8) BarTint = 0.8;
            if (double.IsNaN(BannerSeconds) || BannerSeconds < 3) BannerSeconds = 3;
            if (BannerSeconds > 30) BannerSeconds = 30;
            if (double.IsNaN(SoundVolume) || SoundVolume < 0) SoundVolume = 0;
            if (SoundVolume > 1) SoundVolume = 1;
            if (Displays == null) Displays = new Dictionary<string, DisplayPrefs>();
            foreach (DisplayPrefs p in Displays.Values)
                if (p != null && (double.IsNaN(p.CenterHalfDip) || p.CenterHalfDip < 0 || p.CenterHalfDip > 2000)) p.CenterHalfDip = 0;
            if (MirrorWindows && string.IsNullOrEmpty(MirrorConsentUtc)) MirrorWindows = false; // never on without consent
        }

        public DisplayPrefs For(string key)
        {
            DisplayPrefs p;
            if (key == null) return new DisplayPrefs();
            if (!Displays.TryGetValue(key, out p) || p == null) { p = new DisplayPrefs(); Displays[key] = p; }
            return p;
        }

        public BarSize BarSize { get { return Size == "Compact" ? BarSize.Compact : Size == "Roomy" ? BarSize.Roomy : BarSize.Standard; } }
    }

    /// <summary>When bars hide and banners hold back.</summary>
    public static class QuietPolicy
    {
        // SHQueryUserNotificationState: 2 busy (fullscreen), 3 Direct3D fullscreen, 4 presentation mode, 6 quiet time
        public static bool IsExclusiveFullscreen(int quns) { return quns == 3 || quns == 4; }

        public static BannerSuppression ForBanner(AppSettings s, int quns, bool targetDisplayFullscreen)
        {
            if (!s.Banners) return BannerSuppression.BannersOff;
            if (s.DoNotDisturb || quns == 6) return BannerSuppression.DoNotDisturb;
            if (IsExclusiveFullscreen(quns) || quns == 2 || targetDisplayFullscreen) return BannerSuppression.Fullscreen;
            return BannerSuppression.None;
        }

        public static bool HideBar(AppSettings s, int quns, bool thisDisplayFullscreen)
        {
            if (!s.HideInFullscreen) return false;
            return thisDisplayFullscreen || IsExclusiveFullscreen(quns);
        }
    }

    /// <summary>Crash-safe JSON persistence: write temp file, flush to disk, atomically replace, keep one backup.</summary>
    public static class JsonStore
    {
        public static T Load<T>(string path) where T : class
        {
            T v = TryRead<T>(path);
            return v ?? TryRead<T>(path + ".bak");
        }

        private static T TryRead<T>(string path) where T : class
        {
            try
            {
                if (!File.Exists(path)) return null;
                byte[] bytes = File.ReadAllBytes(path);
                // a file hand-edited in Notepad or saved by Windows PowerShell 5.1 starts with a UTF-8 byte order mark,
                // which the serializer rejects (the app would silently fall back to the backup): skip it
                int skip = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
                if (bytes.Length == skip) return null;
                var ser = new DataContractJsonSerializer(typeof(T), Opts());
                using (var ms = new MemoryStream(bytes, skip, bytes.Length - skip)) return (T)ser.ReadObject(ms);
            }
            catch { return null; }
        }

        private static DataContractJsonSerializerSettings Opts() { return new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }; }

        public static void Save<T>(string path, T value)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            byte[] bytes;
            var ser = new DataContractJsonSerializer(typeof(T), Opts());
            using (var ms = new MemoryStream())
            {
                using (var w = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, false, true, "  "))
                {
                    ser.WriteObject(w, value);
                    w.Flush();
                }
                bytes = ms.ToArray();
            }
            string tmp = path + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }
            if (File.Exists(path))
            {
                try { File.Replace(tmp, path, path + ".bak", true); return; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                File.Copy(path, path + ".bak", true);
                File.Copy(tmp, path, true);
                File.Delete(tmp);
            }
            else File.Move(tmp, path);
        }
    }
}
