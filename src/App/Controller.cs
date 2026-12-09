using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Win32;
using TopLeaf.Core;

namespace TopLeaf.App
{
    /// <summary>The single TopLeaf process: one state, one notification centre, one bar per display.</summary>
    internal sealed class Controller
    {
        public readonly string DataDir;
        private readonly string _settingsPath;
        private readonly bool _testMode;
        public AppSettings Settings = new AppSettings();
        public BatteryView Battery;
        public NetView Net;
        public VolumeView Volume = new VolumeView();
        public readonly VolumeReader VolumeCtl = new VolumeReader();
        public readonly NotificationCenter Notes = new NotificationCenter(() => DateTime.UtcNow);
        public readonly MirrorController Mirror = new MirrorController();
        public readonly List<DisplayBar> Bars = new List<DisplayBar>();
        public bool UserHidden { get; private set; }
        public DateTime? FixedNow; // preview rendering only

        private NotificationMirror _mirror;
        private PanelWindow _panel;
        private BannerStack _banners;
        private SettingsWindow _settingsWin;
        private Tray _tray;
        private DispatcherTimer _slow, _clock, _layoutSoon, _reconcile, _mirrorTimer, _saveSoon;
        private IslandScan _scan = new IslandScan();
        private string _fsDisplay;
        private int _quns, _tick;
        private readonly BatteryAlerts _alerts = new BatteryAlerts();
        private readonly int _pid = Process.GetCurrentProcess().Id;
        private string _lastStatus;
        private readonly HashSet<DisplayBar> _reReserve = new HashSet<DisplayBar>();

        public Controller(string dataDir)
        {
            _testMode = dataDir != null;
            DataDir = dataDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TopLeaf");
            _settingsPath = Path.Combine(DataDir, "settings.json");
        }

        public DateTime LocalNow { get { return FixedNow ?? TimeText.ToLocal(DateTime.UtcNow, TimeZoneInfo.Local); } }

        // ------------------------------------------------------------------ start-up

        public static void LoadStyles(Application app)
        {
            using (Stream s = typeof(Controller).Assembly.GetManifestResourceStream("TopLeaf.Styles.xaml"))
                app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(s));
        }

        public void Run()
        {
            Settings = JsonStore.Load<AppSettings>(_settingsPath) ?? new AppSettings();
            Settings.Normalize();
            Notes.DoNotDisturb = Settings.DoNotDisturb;
            LoadStyles(Application.Current);
            ApplyLook();

            Battery = PowerReader.Read();
            Net = NetReader.Read();
            Volume = VolumeCtl.Read();
            _alerts.Check(Battery); // prime: no alert for the state we start in unless it is already low

            _panel = new PanelWindow(this);
            _banners = new BannerStack(this);
            Notes.Banner += n => _banners.Show(n);
            Notes.Changed += () => { RefreshRight(); if (_panel != null) _panel.RefreshContent(); };

            _layoutSoon = Timer(120, () => { _layoutSoon.Stop(); LayoutAll(); });
            _reconcile = Timer(700, () => { _reconcile.Stop(); Reconcile(); });
            _saveSoon = Timer(400, () => { _saveSoon.Stop(); Save(); });
            _mirrorTimer = Timer(2000, MirrorTick);
            _slow = Timer(1000, SlowTick);
            _clock = new DispatcherTimer(DispatcherPriority.Normal);
            _clock.Tick += (s, e) => ClockTick();

            Reconcile();
            _slow.Start();
            ScheduleClock();

            SystemEvents.DisplaySettingsChanged += (s, e) => OnUi(() => _reconcile.Start());
            SystemEvents.PowerModeChanged += (s, e) => OnUi(() =>
            {
                if (e.Mode == PowerModes.Resume) { _reconcile.Start(); ReadNet(); ScheduleClock(); }
                Battery = PowerReader.Read(); BatteryChanged();
            });
            SystemEvents.TimeChanged += (s, e) => OnUi(() => { TimeZoneInfo.ClearCachedData(); CultureInfo.CurrentCulture.ClearCachedData(); ScheduleClock(); ClockTick(); });
            SystemEvents.UserPreferenceChanged += (s, e) => OnUi(() =>
            {
                // wallpaper or colour changes: re-pick dark/light text per display (Auto mode)
                if (e.Category == UserPreferenceCategory.Desktop || e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.Color) Wallpaper.Invalidate();
                ApplyLook();
                foreach (DisplayBar b in Bars) b.UpdateTone(false);
                LayoutAll();
            });
            NetworkChange.NetworkAddressChanged += (s, e) => OnUi(ReadNet);
            NetworkChange.NetworkAvailabilityChanged += (s, e) => OnUi(ReadNet);

            _tray = new Tray(this);
            _tray.Show();
            if (Settings.MirrorWindows) StartMirror();
        }

        private DispatcherTimer Timer(double ms, Action a)
        {
            var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += (s, e) => { try { a(); } catch (Exception ex) { Program.Log(ex); } };
            return t;
        }

        private static void OnUi(Action a)
        {
            Application app = Application.Current;
            if (app != null) app.Dispatcher.BeginInvoke(new Action(() => { try { a(); } catch (Exception ex) { Program.Log(ex); } }));
        }

        private void ApplyLook()
        {
            Theme.Apply(Application.Current.Resources, Settings.Theme, Settings.Opacity);
            TopLeaf.App.Ui.ReducedMotion = Settings.Motion == "Reduced" || (Settings.Motion == "System" && !SystemParameters.ClientAreaAnimation);
        }

        // ------------------------------------------------------------------ displays

        public void Reconcile()
        {
            List<DisplayInfo> current = Displays.Enumerate();
            List<DisplayInfo> add; List<string> remove; List<DisplayInfo> keep;
            DisplayLayout.Reconcile(Bars.Select(b => b.Display.Key), current, out add, out remove, out keep);
            foreach (string k in remove)
            {
                DisplayBar b = Bars.First(x => x.Display.Key == k);
                if (_panel.Bar == b) _panel.Dismiss();
                _banners.HideOn(b);
                b.Close();
                Bars.Remove(b);
            }
            foreach (DisplayInfo d in keep) { DisplayBar b = Bars.First(x => x.Display.Key == d.Key); b.Display = d; b.UpdateTone(false); }
            foreach (DisplayInfo d in add) Bars.Add(new DisplayBar(this, d));
            _scan = Displays.ScanIslands();
            LayoutAll();
            WriteStatus(true);
        }

        public void LayoutSoon() { if (_layoutSoon != null) { _layoutSoon.Stop(); _layoutSoon.Start(); } }

        public void ReserveSoon(DisplayBar b)
        {
            _reReserve.Add(b);
            OnUi(() =>
            {
                foreach (DisplayBar x in _reReserve.ToList()) if (Bars.Contains(x)) x.ReReserve();
                _reReserve.Clear();
            });
        }

        public void LayoutAll()
        {
            foreach (DisplayBar b in Bars)
            {
                DisplayPrefs p = Settings.For(b.Display.Key);
                if (UserHidden || !p.Enabled) { b.Disable(); continue; }
                bool fsHere = _fsDisplay == b.Display.Name || b.AppBarFullscreen;
                bool hide = QuietPolicy.HideBar(Settings, _quns, fsHere);
                b.Layout(_scan, hide);
                if (hide) _banners.HideOn(b);
            }
            if (_panel != null && _panel.IsVisible) { if (_panel.Bar == null || _panel.Bar.HiddenForFullscreen || !Bars.Contains(_panel.Bar)) _panel.Dismiss(); else _panel.Resize(); }
        }

        /// <summary>True while a fullscreen app or game covers this display (the Inverted look pauses then).</summary>
        public bool FullscreenOn(DisplayBar b)
        {
            return _fsDisplay == b.Display.Name || b.AppBarFullscreen || QuietPolicy.IsExclusiveFullscreen(_quns);
        }

        /// <summary>Every TopLeaf bar window, for the inverted lenses to look through.</summary>
        public List<IntPtr> OwnBarWindows()
        {
            var l = new List<IntPtr>();
            foreach (DisplayBar b in Bars) { l.Add(b.Left.Hwnd); l.Add(b.Right.Hwnd); }
            return l;
        }

        private void Restack()
        {
            IntPtr below = Native.LowestInZOrder(_scan.AllHwnds());
            foreach (DisplayBar b in Bars) b.Restack(below);
        }

        // ------------------------------------------------------------------ ticks

        private void ScheduleClock()
        {
            _clock.Stop();
            _clock.Interval = TimeText.UntilNextTick(DateTime.UtcNow, Settings.ShowSeconds);
            _clock.Start();
        }

        private void ClockTick()
        {
            ScheduleClock();
            foreach (DisplayBar b in Bars) if (b.Left.IsVisible) b.Left.Refresh();
            if (Settings.ShowSeconds) { if (DateTime.UtcNow.Second == 0) LayoutAll(); }
            else LayoutAll();
            if (_panel.IsVisible) _panel.RefreshContent();
        }

        private void SlowTick()
        {
            _tick++;
            string sig = _scan.Signature();
            _scan = Displays.ScanIslands();
            _quns = Native.NotificationState();
            string fs = Displays.FullscreenDisplayName(_pid);
            VolumeView v = VolumeCtl.Read();
            bool volChanged = v.Available != Volume.Available || v.Muted != Volume.Muted || Math.Abs(v.Level - Volume.Level) > 0.004;
            Volume = v;
            if (_tick % 15 == 0) { Battery = PowerReader.Read(); BatteryChanged(); }
            if (Settings.Theme == "Vivid" && _tick % 2 == 0) foreach (DisplayBar b in Bars) b.UpdateTone(false);   // live wallpapers move
            if (_tick % 30 == 0) ReadNet();
            if (sig != _scan.Signature() || fs != _fsDisplay || _tick % 5 == 0)
            {
                _fsDisplay = fs;
                LayoutAll();
            }
            else if (volChanged) RefreshRight();
            if (_tick % 2 == 0) Restack();
            if (_panel.IsVisible && (volChanged || _tick % 5 == 0)) _panel.RefreshContent();
            if (_tick % 5 == 0) WriteStatus(false);
        }

        private void BatteryChanged()
        {
            RefreshRight();
            if (Settings.BatteryAlerts)
            {
                string msg = _alerts.Check(Battery);
                if (msg != null) PostOwn(msg.StartsWith("Charging") ? "Charging" : "Battery low", msg, msg.StartsWith("Charging") ? "" : "");
            }
            else _alerts.Check(Battery);
        }

        private void ReadNet()
        {
            NetView before = Net;
            Net = NetReader.Read();
            RefreshRight();
            if (Settings.NetworkAlerts && NetView.IsNotableChange(before, Net))
                PostOwn(Net.Level == Connectivity.Internet ? "Back online" : "Offline", Net.Description, Net.Kind == NetKind.Ethernet ? "" : "");
        }

        public void RefreshVolumeNow()
        {
            Volume = VolumeCtl.Read();
            RefreshRight();
            if (_panel.IsVisible) _panel.RefreshContent();
        }

        private void RefreshRight()
        {
            foreach (DisplayBar b in Bars) if (b.Right.IsVisible) b.Right.Refresh();
        }

        // ------------------------------------------------------------------ panels, banners, notes

        public bool IsOwnWindow(IntPtr h)
        {
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            return pid == _pid;
        }

        public void TogglePanel(DisplayBar bar, PanelKind kind, PxRect anchor)
        {
            if (_panel.IsOpenFor(bar, kind)) { _panel.Dismiss(); return; }
            _panel.Open(bar, kind);
        }

        public void OpenNotificationCentre(DisplayBar bar)
        {
            if (bar == null)
            {
                Native.POINT p; Native.GetCursorPos(out p);
                DisplayInfo d = DisplayLayout.DisplayAt(Bars.Select(b => b.Display).ToList(), p.X, p.Y);
                bar = Bars.FirstOrDefault(b => b.Display == d && b.Right.IsVisible) ?? Bars.FirstOrDefault(b => b.Right.IsVisible);
            }
            if (bar == null) return;
            if (!_panel.IsOpenFor(bar, PanelKind.Notifications)) _panel.Open(bar, PanelKind.Notifications);
        }

        /// <summary>The single display that gets a banner (pointer display or main display, skipping fullscreen ones).</summary>
        public DisplayBar BannerDisplay()
        {
            var usable = Bars.Where(b => !b.HiddenForFullscreen && Settings.For(b.Display.Key).Enabled && !UserHidden).ToList();
            if (usable.Count == 0) return null;
            Native.POINT p; Native.GetCursorPos(out p);
            DisplayInfo d = BannerTarget.Choose(usable.Select(b => b.Display).ToList(), Settings.BannerDisplay, p.X, p.Y, null);
            return usable.FirstOrDefault(b => b.Display == d);
        }

        public void PostOwn(string title, string body, string glyph)
        {
            Post(new Note { Source = "TopLeaf", Title = title, Body = body, Glyph = glyph ?? "" });
        }

        private void Post(Note n)
        {
            DisplayBar target = BannerDisplay();
            BannerSuppression sup = QuietPolicy.ForBanner(Settings, _quns, target == null);
            if (_testMode) Log("note", (n.Mirrored ? "mirrored " : "") + "banner=" + (sup == BannerSuppression.None ? (target == null ? "none" : target.Display.Name) : sup.ToString()));
            Notes.Post(n, sup);
        }

        public void SetDoNotDisturb(bool on)
        {
            Settings.DoNotDisturb = on;
            Notes.DoNotDisturb = on;
            if (on) _banners.DismissAll();
            SaveSoon();
            RefreshRight();
        }

        public void SetHidden(bool hidden)
        {
            UserHidden = hidden;
            if (hidden) { _panel.Dismiss(); _banners.DismissAll(); }
            LayoutAll();
        }

        // ------------------------------------------------------------------ Windows notification mirroring (opt-in)

        public void SetMirroring(bool on, bool consentNow)
        {
            if (on)
            {
                if (consentNow) Settings.MirrorConsentUtc = DateTime.UtcNow.ToString("o");
                if (string.IsNullOrEmpty(Settings.MirrorConsentUtc)) return; // never without consent
                Settings.MirrorWindows = true;
                StartMirror();
            }
            else
            {
                Settings.MirrorWindows = false;
                _mirrorTimer.Stop();
                Mirror.TurnOff();
                Notes.ForgetMirrored();
            }
            SaveSoon();
            if (_settingsWin != null) _settingsWin.RefreshMirror();
        }

        private void StartMirror()
        {
            if (_mirror == null)
            {
                string why;
                _mirror = NotificationMirror.TryCreate(Application.Current.Dispatcher, out why);
                if (_mirror == null) { Mirror.OnUnsupported(why); return; }
            }
            Mirror.BeginRequest();
            _mirror.RequestAccess(r =>
            {
                Mirror.OnAccess(r);
                if (Settings.MirrorWindows) _mirrorTimer.Start();
                if (_settingsWin != null) _settingsWin.RefreshMirror();
                if (_panel.IsVisible) _panel.RefreshContent();
            });
        }

        private void MirrorTick()
        {
            if (_mirror == null || !Settings.MirrorWindows) { _mirrorTimer.Stop(); return; }
            string access = _mirror.Access();
            MirrorStatus before = Mirror.Status;
            if (access != "Allowed")
            {
                if (before != MirrorStatus.Denied) { Mirror.OnAccess(access); Notes.ForgetMirrored(); if (_settingsWin != null) _settingsWin.RefreshMirror(); }
                return; // keep checking quietly; re-allowing in Windows Settings resumes it
            }
            if (before != MirrorStatus.Allowed) { Mirror.OnAccess("Allowed"); if (_settingsWin != null) _settingsWin.RefreshMirror(); }
            _mirror.Poll(items =>
            {
                if (items == null || Mirror.Status != MirrorStatus.Allowed) return;
                List<uint> fresh = Mirror.NewIds(items.Select(i => i.Id));
                foreach (MirroredItem it in items.Where(i => fresh.Contains(i.Id)))
                    Post(new Note { Source = string.IsNullOrEmpty(it.App) ? "Windows" : it.App, Title = it.Title, Body = it.Body, Mirrored = true, Glyph = "" });
            });
        }

        public string MirrorSummary()
        {
            switch (Mirror.Status)
            {
                case MirrorStatus.Allowed: return "Windows notifications: mirrored (copies kept in memory only).";
                case MirrorStatus.Requesting: return "Windows notifications: asking Windows for access…";
                case MirrorStatus.Denied:
                case MirrorStatus.Unsupported:
                case MirrorStatus.Error: return "Windows notifications: " + Mirror.Detail;
                default: return "Windows notifications: not mirrored (optional, in Settings).";
            }
        }

        // ------------------------------------------------------------------ settings

        public void OpenSettings()
        {
            if (_settingsWin == null)
            {
                _settingsWin = new SettingsWindow(this);
                _settingsWin.Closed += (s, e) => _settingsWin = null;
                _settingsWin.Show();
            }
            if (_settingsWin.WindowState == WindowState.Minimized) _settingsWin.WindowState = WindowState.Normal;
            _settingsWin.Activate(); // the user asked for this window, so it may come to the front
        }

        public void SettingsChanged()
        {
            Settings.Normalize();
            ApplyLook();
            Notes.DoNotDisturb = Settings.DoNotDisturb;
            ScheduleClock();
            foreach (DisplayBar b in Bars) { b.UpdateTone(false); b.Left.Refresh(); b.Right.Refresh(); }
            LayoutAll();
            SaveSoon();
        }

        public void ResetSettings()
        {
            bool mirroring = Settings.MirrorWindows;
            Settings = new AppSettings();
            if (mirroring) SetMirroring(false, false);
            SettingsChanged();
            Save();
        }

        private void SaveSoon() { _saveSoon.Stop(); _saveSoon.Start(); }

        private void Save()
        {
            try { JsonStore.Save(_settingsPath, Settings); }
            catch (Exception ex) { Program.Log(ex); }
        }

        public void EmergencySave()
        {
            AppBar.AllBars.ReleaseAll();
            try { JsonStore.Save(_settingsPath, Settings); } catch { }
        }

        public void HandleInbox()
        {
            string dir = Path.Combine(DataDir, "inbox");
            if (!Directory.Exists(dir)) return;
            foreach (string f in Directory.GetFiles(dir, "*.txt").OrderBy(x => File.GetCreationTimeUtc(x)).Take(20))
            {
                try
                {
                    if (new FileInfo(f).Length <= 4096)
                    {
                        string[] lines = File.ReadAllLines(f, Encoding.UTF8);
                        if (lines.Length > 0) PostOwn(lines[0], string.Join("\n", lines.Skip(1)), null);
                    }
                }
                catch { }
                try { File.Delete(f); } catch { }
            }
        }

        public void Exit()
        {
            try { _slow.Stop(); _clock.Stop(); _mirrorTimer.Stop(); } catch { }
            Save();
            foreach (DisplayBar b in Bars) b.Close();
            Bars.Clear();
            AppBar.AllBars.ReleaseAll();
            if (_tray != null) _tray.Dispose();
            Application.Current.Shutdown();
        }

        // ------------------------------------------------------------------ diagnostics (local file, for the tests)

        private void Log(string kind, string line)
        {
            try { File.AppendAllText(Path.Combine(DataDir, "events.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " " + kind + " " + line + Environment.NewLine); } catch { }
        }

        private bool _statusErrorLogged;

        public void WriteStatus(bool force)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("TopLeaf status");
                sb.AppendLine("quns=" + _quns + " fullscreen=" + (_fsDisplay ?? "-") + " hidden=" + UserHidden + " lens=" + Lens.Info);
                sb.AppendLine("battery=" + (Battery == null ? "-" : Battery.Kind + " " + Battery.Label));
                sb.AppendLine("network=" + (Net == null ? "-" : Net.Kind + " " + Net.Level));
                sb.AppendLine("heyclicky=" + (_scan.HeyClickyNotch.HasValue ? _scan.HeyClickyNotch.Value.ToString() : "-") + " forestfocus=" + string.Join(" ", _scan.ForestFocus.Select(r => r.ToString())));
                foreach (DisplayBar b in Bars)
                {
                    sb.AppendLine("display " + b.Display.Name + " bounds=" + b.Display.Bounds + " scale=" + b.Display.Scale + " primary=" + b.Display.Primary);
                    sb.AppendLine("  band=" + b.Band + " reserved=" + (b.Reserving ? b.Reserved.ToString() : "-") + " exclusion=" + (b.Exclusion.HasValue ? b.Exclusion.Value.ToString() : "-") + " hiddenFs=" + b.HiddenForFullscreen + " darkText=" + b.DarkText + " halo=" + b.Halo + " tint=" + Settings.BarTint + " shift=" + b.ShiftDip + " backdrop=" + (b.Backdrop.IsVisible ? b.Backdrop.Px.ToString() : "hidden") + " vivid=" + (b.VividInfo ?? "-") + " lensL=" + b.Left.LensState + " lensR=" + b.Right.LensState);
                    sb.AppendLine("  left=" + (b.Left.IsVisible ? b.Left.Px.ToString() : "hidden") + " lvl=" + (b.Plan == null ? -1 : b.Plan.LeftLevel)
                                + " right=" + (b.Right.IsVisible ? b.Right.Px.ToString() : "hidden") + " lvl=" + (b.Plan == null ? -1 : b.Plan.RightLevel));
                }
                string s = sb.ToString();
                if (!force && s == _lastStatus) return;
                _lastStatus = s;
                Directory.CreateDirectory(DataDir);
                File.WriteAllText(Path.Combine(DataDir, "status.txt"), DateTime.Now.ToString("s") + Environment.NewLine + s);
            }
            catch (Exception ex) { if (!_statusErrorLogged) { _statusErrorLogged = true; Program.Log(ex); } }
        }
    }
}
