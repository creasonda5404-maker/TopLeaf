using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TopLeaf.Core;

namespace TopLeaf.App
{
    /// <summary>
    /// TopLeaf settings. Unlike the bar and panels this is an ordinary window: it is only ever opened by the user
    /// (tray menu, gear button or Start menu "TopLeaf Settings"), so it may take focus like any app you open.
    /// </summary>
    internal sealed class SettingsWindow : Window
    {
        private readonly Controller _c;
        private readonly StackPanel _body = new StackPanel { Margin = new Thickness(24, 8, 24, 24) };
        private TextBlock _mirrorStatus;
        private Border _consent;

        public SettingsWindow(Controller c)
        {
            _c = c;
            Title = "TopLeaf Settings";
            Width = 560; Height = 760; MinWidth = 460; MinHeight = 400;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = Ui.Font;
            SetResourceReference(BackgroundProperty, "PanelBrush");
            var scroll = new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            Content = scroll;
            Build();
        }

        private AppSettings S { get { return _c.Settings; } }

        private void Changed() { _c.SettingsChanged(); }

        private void Section(string title, string glyph)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 22, 0, 8) };
            TextBlock g = Ui.Glyph(glyph, 14, "Sage");
            g.Margin = new Thickness(0, 0, 8, 0);
            sp.Children.Add(g);
            sp.Children.Add(Ui.Text(title.ToUpperInvariant(), 11.5, "Sage", FontWeights.SemiBold));
            _body.Children.Add(sp);
        }

        private Border Group()
        {
            var b = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 4, 14, 4), BorderThickness = new Thickness(1), Child = new StackPanel() };
            b.SetResourceReference(Border.BackgroundProperty, "Surface");
            b.SetResourceReference(Border.BorderBrushProperty, "Hairline");
            _body.Children.Add(b);
            return b;
        }

        private static void Row(Border group, string label, string sub, UIElement control)
        {
            var g = new Grid { Margin = new Thickness(0, 8, 0, 8) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            t.Children.Add(Ui.Text(label, 13.5, "Text"));
            if (sub != null)
            {
                TextBlock s = Ui.Text(sub, 11.5, "Muted");
                s.TextWrapping = TextWrapping.Wrap; s.TextTrimming = TextTrimming.None;
                t.Children.Add(s);
            }
            g.Children.Add(t);
            if (control != null) { Grid.SetColumn(control, 1); g.Children.Add(control); }
            ((StackPanel)group.Child).Children.Add(g);
        }

        private static void Para(Border group, string text)
        {
            TextBlock t = Ui.Text(text, 12, "Muted");
            t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None;
            t.Margin = new Thickness(0, 6, 0, 6);
            ((StackPanel)group.Child).Children.Add(t);
        }

        private UIElement Choice(string[] values, string[] labels, string current, Action<string> set)
        {
            var wp = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            string group = "g" + Guid.NewGuid().ToString("N");
            for (int i = 0; i < values.Length; i++)
            {
                string v = values[i];
                var r = new RadioButton { Content = labels[i], GroupName = group, IsChecked = v == current, Focusable = false, Margin = new Thickness(0, 4, 6, 4) };
                r.SetResourceReference(StyleProperty, "Chip");
                r.Checked += (s, e) => set(v);
                wp.Children.Add(r);
            }
            return wp;
        }

        private Slider SliderFor(double min, double max, double value, Action<double> set, string name)
        {
            var s = new Slider { Minimum = min, Maximum = max, Value = value, Width = 170, VerticalAlignment = VerticalAlignment.Center };
            s.SetResourceReference(StyleProperty, "SoftSlider");
            System.Windows.Automation.AutomationProperties.SetName(s, name);
            s.ValueChanged += (o, e) => set(s.Value);
            return s;
        }

        private void Build()
        {
            var hero = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            hero.Children.Add(Ui.Text("TopLeaf", 24, "Text", FontWeights.SemiBold));
            TextBlock ver = Ui.Text("  " + Program.Version, 13, "Muted");
            ver.VerticalAlignment = VerticalAlignment.Bottom; ver.Margin = new Thickness(0, 0, 0, 4);
            hero.Children.Add(ver);
            _body.Children.Add(hero);

            Section("Clock", "");
            Border g = Group();
            Row(g, "24-hour time", null, Ui.Switch(S.Use24h, v => { S.Use24h = v; Changed(); }, "24-hour time"));
            Row(g, "Show seconds", null, Ui.Switch(S.ShowSeconds, v => { S.ShowSeconds = v; Changed(); }, "Show seconds"));
            Row(g, "Show AM/PM", "12-hour clock only", Ui.Switch(S.ShowAmPm, v => { S.ShowAmPm = v; Changed(); }, "Show AM/PM"));
            Row(g, "Show the date", null, Ui.Switch(S.ShowDate, v => { S.ShowDate = v; Changed(); }, "Show the date"));

            Section("Appearance", "");
            g = Group();
            Row(g, "Bar text", "Auto picks dark or light text per display to suit its wallpaper.",
                Choice(new[] { "System", "Vivid", "Invert", "Light", "Dark" }, new[] { "Auto", "Adaptive color", "Inverted", "Dark text", "Light text" }, S.Theme, v => { S.Theme = v; Changed(); }));
            Row(g, "Bar height", null, Choice(new[] { "Compact", "Standard", "Roomy" }, new[] { "Slim", "Standard", "Roomy" }, S.Size, v => { S.Size = v; Changed(); }));
            Row(g, "Background tint (optional)", "Off by default: the bar is fully transparent and your wallpaper shows through. Slide right only if you want a faint tint.", SliderFor(0, 80, S.BarTint * 100, v => { S.BarTint = v / 100; Changed(); }, "Background tint"));
            Row(g, "Minimal mode", "Time only on the left; fewer icons on the right.", Ui.Switch(S.Minimal, v => { S.Minimal = v; Changed(); }, "Minimal mode"));
            Row(g, "Auto-collapse", "Stay minimal until you point at the bar.", Ui.Switch(S.AutoCollapse, v => { S.AutoCollapse = v; Changed(); }, "Auto-collapse"));
            Row(g, "Motion", "System follows Windows' animation-effects setting.", Choice(new[] { "System", "Reduced", "Full" }, new[] { "System", "Reduced", "Full" }, S.Motion, v => { S.Motion = v; Changed(); }));

            Section("Status", "");
            g = Group();
            Row(g, "Battery percentage", null, Ui.Switch(S.ShowBatteryPercent, v => { S.ShowBatteryPercent = v; Changed(); }, "Battery percentage"));
            Row(g, "PCs without a battery", "Desktops report no battery; TopLeaf never invents a percentage.",
                Choice(new[] { "Plug", "Hide" }, new[] { "Show plug", "Hide" }, S.NoBattery, v => { S.NoBattery = v; Changed(); }));
            Row(g, "Hide during fullscreen", "Games, videos and presentations get the whole screen.", Ui.Switch(S.HideInFullscreen, v => { S.HideInFullscreen = v; Changed(); }, "Hide during fullscreen"));

            Section("Notifications", "");
            g = Group();
            Row(g, "Top-right banners", null, Ui.Switch(S.Banners, v => { S.Banners = v; Changed(); }, "Top-right banners"));
            Row(g, "Banner duration", null, SliderFor(3, 15, S.BannerSeconds, v => { S.BannerSeconds = Math.Round(v); Changed(); }, "Banner duration"));
            Row(g, "Show banners on", "One display only, never all of them.", Choice(new[] { "Cursor", "Primary" }, new[] { "Display with the pointer", "Main display" }, S.BannerDisplay, v => { S.BannerDisplay = v; Changed(); }));
            Row(g, "Gentle sound", null, Ui.Switch(S.Sound, v => { S.Sound = v; Changed(); if (v) Sound.Play(S.SoundVolume); }, "Gentle sound"));
            Row(g, "Sound volume", null, SliderFor(0, 100, S.SoundVolume * 100, v => { S.SoundVolume = v / 100; Changed(); }, "Sound volume"));
            Row(g, "Low-battery alerts", "At 20% and 10%, once each.", Ui.Switch(S.BatteryAlerts, v => { S.BatteryAlerts = v; Changed(); }, "Low-battery alerts"));
            Row(g, "Connection alerts", "When the internet drops or comes back.", Ui.Switch(S.NetworkAlerts, v => { S.NetworkAlerts = v; Changed(); }, "Connection alerts"));
            Row(g, "Do not disturb", "Banners stay quiet; notes still collect in the notification centre.", Ui.Switch(S.DoNotDisturb, v => _c.SetDoNotDisturb(v), "Do not disturb"));
            Button test = Ui.Button("Send a test notification", "Soft", () => _c.PostOwn("Hello from TopLeaf", "This is how notifications look.", ""));
            Row(g, "Try it", null, test);

            Section("Windows notifications (optional)", "");
            g = Group();
            Para(g, "Off by default. When you turn this on, TopLeaf uses Windows' own UserNotificationListener permission to read the notifications Windows already shows you — the app name, title and text — and shows a copy as a top-right banner.");
            _mirrorStatus = Ui.Text("", 12.5, "Text", FontWeights.SemiBold);
            _mirrorStatus.TextWrapping = TextWrapping.Wrap; _mirrorStatus.TextTrimming = TextTrimming.None;
            ((StackPanel)g.Child).Children.Add(_mirrorStatus);
            var mirrorSwitch = Ui.Switch(S.MirrorWindows, v => { if (v) ShowConsent(); else _c.SetMirroring(false, false); RefreshMirror(); }, "Mirror Windows notifications");
            Row(g, "Mirror Windows notifications", null, mirrorSwitch);
            _consent = BuildConsent(mirrorSwitch);
            ((StackPanel)g.Child).Children.Add(_consent);
            RefreshMirror();

            Section("Displays", "");
            g = Group();
            Para(g, "Every connected display gets its own bar. The centre stays free for HeyClicky and Forest Focus; TopLeaf measures it automatically from their window positions (it never touches those apps). Set a fixed centre space if you'd like more room.");
            foreach (DisplayBar b in _c.Bars)
            {
                DisplayInfo d = b.Display;
                DisplayPrefs p = S.For(d.Key);
                string name = (d.Primary ? "Main display · " : "") + d.Bounds.W + " × " + d.Bounds.H + " at " + (int)Math.Round(d.Scale * 100) + "%";
                var head = Ui.Text(name, 13, "Text", FontWeights.SemiBold);
                head.Margin = new Thickness(0, 10, 0, 0);
                ((StackPanel)g.Child).Children.Add(head);
                Row(g, "Show TopLeaf here", null, Ui.Switch(p.Enabled, v => { p.Enabled = v; Changed(); }, "Show TopLeaf on " + name));
                Row(g, "Keep windows below the bar", "Reserves the strip with Windows' app-bar API, like the taskbar does, so maximized windows don't hide under it.",
                    Ui.Switch(p.ReserveSpace, v => { p.ReserveSpace = v; Changed(); }, "Reserve space on " + name));
                var auto = Ui.Switch(p.CenterHalfDip <= 0, v => { p.CenterHalfDip = v ? 0 : 260; Changed(); }, "Automatic centre space on " + name);
                Row(g, "Automatic centre space", null, auto);
                Row(g, "Fixed centre space", "Used when automatic is off (half-width each side of centre).",
                    SliderFor(80, 900, p.CenterHalfDip > 0 ? p.CenterHalfDip : 260, v => { if (p.CenterHalfDip > 0) { p.CenterHalfDip = Math.Round(v); Changed(); } }, "Fixed centre space on " + name));
            }

            Section("Windows taskbar", "");
            g = Group();
            Para(g, "TopLeaf never moves, hides or changes the Windows taskbar. Two supported ways to use it:");
            Para(g, "A · A native top taskbar: Windows 11 (this build included) has no supported setting to move the taskbar to the top — Microsoft documents that option only for Windows 10. If a future Windows update adds it, it will appear in Settings › Personalization › Taskbar › Taskbar behaviors, and TopLeaf will sit below it.");
            Para(g, "B · TopLeaf on top, taskbar at the bottom (recommended). If you'd like the bottom taskbar out of the way, turn on \"Automatically hide the taskbar\" in Taskbar behaviors. Windows' system-tray icons can't be moved to the top individually.");
            Row(g, "Taskbar settings", null, Ui.Button("Open", "Soft", () => Panels.OpenUri("ms-settings:taskbar")));

            Section("Startup", "");
            g = Group();
            Row(g, "Launch TopLeaf when I sign in", "Off unless you turn it on. Adds a per-user entry you can also see in Settings › Apps › Startup.",
                Ui.Switch(Startup.IsEnabled(), v => Startup.Set(v), "Launch at sign-in"));

            Section("About & privacy", "");
            g = Group();
            Para(g, "Free and open source (MIT licence). No account, no ads, no telemetry, no network calls. Settings are stored only in " + _c.DataDir + ". Notification contents are kept in memory only and are gone when TopLeaf closes.");
            Para(g, "Uninstall any time from Settings › Apps › Installed apps.");
            var buttons = new WrapPanel();
            Button folder = Ui.Button("Open settings folder", "Soft", () => Panels.OpenUri(_c.DataDir));
            folder.Margin = new Thickness(0, 6, 8, 6);
            Button reset = Ui.Button("Reset to defaults", "Soft", () => { _c.ResetSettings(); Close(); });
            reset.Margin = new Thickness(0, 6, 8, 6);
            buttons.Children.Add(folder);
            buttons.Children.Add(reset);
            ((StackPanel)g.Child).Children.Add(buttons);
        }

        private Border BuildConsent(CheckBox sw)
        {
            var sp = new StackPanel();
            var b = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(14), Margin = new Thickness(0, 4, 0, 10), BorderThickness = new Thickness(1), Child = sp, Visibility = Visibility.Collapsed };
            b.SetResourceReference(Border.BackgroundProperty, "PanelBrush");
            b.SetResourceReference(Border.BorderBrushProperty, "Sage");
            sp.Children.Add(Ui.Text("Before you turn this on", 13.5, "Text", FontWeights.SemiBold));
            foreach (string line in new[]
            {
                "• Permission: TopLeaf asks Windows for \"notification access\" (UserNotificationListener). Windows controls it in Settings › Privacy & security › Notifications. If access is off there, TopLeaf reads nothing.",
                "• What is read: the app name, title and text of notifications in Windows' notification list. TopLeaf never opens email accounts, messages or any other app's data.",
                "• Where it goes: nowhere. Copies stay in memory on this PC, are never saved to disk or sent anywhere, and are cleared when you turn this off or quit.",
                "• Windows' own pop-up will usually still appear at the bottom-right too. TopLeaf can't suppress it (that would require unsupported Explorer hacks). To see only TopLeaf's banner, turn off \"Show notification banners\" for an app in Settings › System › Notifications while keeping it in the notification centre.",
                "• TopLeaf checks for new notifications every 2 seconds, because Windows only offers instant updates to Store-packaged apps. Clicking a mirrored banner can't open the original app.",
            })
            {
                TextBlock t = Ui.Text(line, 12, "Muted");
                t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None;
                t.Margin = new Thickness(0, 6, 0, 0);
                sp.Children.Add(t);
            }
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            Button agree = Ui.Button("I understand — turn it on", "Primary", () => { b.Visibility = Visibility.Collapsed; _c.SetMirroring(true, true); RefreshMirror(); });
            Button cancel = Ui.Button("Not now", "Soft", () => { b.Visibility = Visibility.Collapsed; sw.IsChecked = false; });
            cancel.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(agree);
            row.Children.Add(cancel);
            sp.Children.Add(row);
            return b;
        }

        private void ShowConsent()
        {
            if (!string.IsNullOrEmpty(S.MirrorConsentUtc)) { _c.SetMirroring(true, false); return; }
            _consent.Visibility = Visibility.Visible;
        }

        public void RefreshMirror()
        {
            if (_mirrorStatus != null) _mirrorStatus.Text = "Status: " + _c.MirrorSummary();
        }
    }

    /// <summary>Optional per-user "launch at sign-in" (HKCU Run). Off unless the user switches it on.</summary>
    internal static class Startup
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool IsEnabled()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue("TopLeaf") != null;
            }
            catch { return false; }
        }

        public static void Set(bool on)
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue("TopLeaf", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --startup");
                    else if (k.GetValue("TopLeaf") != null) k.DeleteValue("TopLeaf");
                }
            }
            catch (Exception ex) { Program.Log(ex); }
        }
    }
}
