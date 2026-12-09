using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TopLeaf.Core;

namespace TopLeaf.App
{
    internal enum PanelKind { None, Calendar, Battery, Network, Volume, Notifications }

    /// <summary>
    /// One side of the bar on a display: clock and date on the left, status icons on the right. Text and icons sit
    /// directly on the bar (no container). The window is exactly the size of its group, so it never covers anything
    /// else; a near-invisible fill makes the whole group clickable, and a soft highlight appears only on hover.
    /// </summary>
    internal sealed class CapsuleWindow : TopWindow
    {
        private readonly Controller _c;
        private readonly DisplayBar _bar;
        public readonly bool IsLeft;
        private readonly Grid _root;
        private readonly Border _hover;
        private readonly StackPanel _row;
        private readonly TranslateTransform _shift = new TranslateTransform();
        private ResourceDictionary _tone;
        private System.Windows.Media.Effects.Effect _halo;
        // left
        private TextBlock _time, _date;
        // right
        private Border _battItem, _netItem, _volItem, _bellItem;
        private BatteryIcon _batt;
        private TextBlock _pct, _vol, _bell, _badgeText;
        private WifiIcon _wifi;
        private EthernetIcon _eth;
        private Border _badge;
        private int _level;
        public bool Hovered { get; private set; }
        // Inverted look: the glyphs themselves turn invisible (still clickable) and a lens shaped like them shows the
        // inverse of what is behind, per pixel
        private bool _invertWanted, _inverted, _lensQueued;
        private Lens _lens;

        public CapsuleWindow(Controller c, DisplayBar bar, bool left)
        {
            _c = c; _bar = bar; IsLeft = left;
            Title = "TopLeaf|" + (left ? "left" : "right") + "|" + bar.Display.Name;
            _root = new Grid { SnapsToDevicePixels = true };
            _root.SetResourceReference(Panel.BackgroundProperty, "HitFill");
            _hover = new Border { CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 3, 0, 3), Background = Brushes.Transparent, IsHitTestVisible = false };
            _row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right, RenderTransform = _shift };
            _root.Children.Add(_hover);
            _root.Children.Add(_row);
            Content = _root;
            if (left) BuildLeft(); else BuildRight();
            _root.MouseEnter += (s, e) => { Hovered = true; _bar.HoverChanged(); };
            _root.MouseLeave += (s, e) => { Hovered = false; _hover.Background = Brushes.Transparent; _bar.HoverChanged(); };
            SizeChanged += (s, e) => LensSoon();
            LocationChanged += (s, e) => LensSoon();
            IsVisibleChanged += (s, e) => LensSoon();
            Closed += (s, e) => { if (_lens != null) { _lens.Dispose(); _lens = null; } };
        }

        /// <summary>Turns the Inverted look on or off for this side.</summary>
        public void SetInvert(bool on)
        {
            if (_invertWanted == on) return;
            _invertWanted = on;
            LensSoon();
        }

        public bool Inverted { get { return _inverted; } }

        private IEnumerable<UIElement> Glyphs()
        {
            if (IsLeft) return new UIElement[] { _time, _date };
            return new UIElement[] { _netItem.Child, _vol, _battItem.Child, _bell };
        }

        private void LensSoon()
        {
            if (_lensQueued || (!_invertWanted && !_inverted)) return;
            _lensQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(UpdateLens));
        }

        /// <summary>Reshapes the lens to the glyphs as they are drawn now (cheap: one small bitmap per change).</summary>
        private void UpdateLens()
        {
            _lensQueued = false;
            bool on = _invertWanted && IsVisible && Hwnd != IntPtr.Zero && !_c.FullscreenOn(_bar);
            if (on && _lens == null) _lens = Lens.Create();
            if (_lens == null) on = false;
            List<int[]> runs = null;
            Native.RECT r = new Native.RECT();
            if (on)
            {
                runs = GlyphRuns(out r);
                if (runs == null) on = false;
            }
            if (on != _inverted)
            {
                _inverted = on;
                foreach (UIElement g in Glyphs()) g.Opacity = on ? 0 : 1;
                _row.Effect = on ? null : _halo;
            }
            LensState = "want=" + _invertWanted + " vis=" + IsVisible + " fs=" + _c.FullscreenOn(_bar) + " lens=" + (_lens != null) + " runs=" + (runs == null ? -1 : runs.Count);
            if (!on) { if (_lens != null) _lens.Hide(); return; }
            _lens.Exclude(_c.OwnBarWindows());
            _lens.Show(r, runs);
            _bar.RestackLens(this);
        }

        public string LensState = "off";
        public IntPtr LensHost { get { return _inverted && _lens != null ? _lens.Host : IntPtr.Zero; } }

        /// <summary>The glyph pixels of this window, as horizontal runs {y, x0, x1} in window pixels; r = the window on screen.</summary>
        private List<int[]> GlyphRuns(out Native.RECT r)
        {
            if (!Native.GetWindowRect(Hwnd, out r)) return null;
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            if (w < 2 || h < 2 || w > 8000 || h > 1000) return null;
            _root.UpdateLayout();
            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            var glyphs = new List<UIElement>(Glyphs());
            System.Windows.Media.Effects.Effect fx = _row.Effect;
            double badge = _badge != null ? _badge.Opacity : 1, hover = _hover.Opacity;
            foreach (UIElement g in glyphs) g.Opacity = 1;
            _row.Effect = null;
            if (_badge != null) _badge.Opacity = 0;   // the unread badge keeps its own colours
            _hover.Opacity = 0;
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96.0 * dpi.DpiScaleX, 96.0 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            bmp.Render(_root);
            foreach (UIElement g in glyphs) g.Opacity = _inverted ? 0 : 1;
            _row.Effect = fx;
            if (_badge != null) _badge.Opacity = badge;
            _hover.Opacity = hover;
            var px = new byte[w * h * 4];
            bmp.CopyPixels(px, w * 4, 0);
            var runs = new List<int[]>();
            for (int y = 0; y < h; y++)
            {
                int start = -1, row = y * w * 4;
                for (int x = 0; x <= w; x++)
                {
                    bool ink = x < w && px[row + x * 4 + 3] >= 90;
                    if (ink && start < 0) start = x;
                    else if (!ink && start >= 0) { runs.Add(new[] { y, start, x }); start = -1; }
                }
            }
            return runs;
        }

        /// <summary>Per-display colours (dark text on light wallpaper or the reverse).</summary>
        public void ApplyTone(ResourceDictionary tone, bool halo, bool darkText)
        {
            if (_tone != null) Resources.MergedDictionaries.Remove(_tone);
            _tone = tone;
            Resources.MergedDictionaries.Add(tone);
            // A soft glyph halo only when the wallpaper would make plain text hard to read; never a background box.
            _halo = halo ? new System.Windows.Media.Effects.DropShadowEffect
            {
                ShadowDepth = 0, BlurRadius = 6, Opacity = 0.55,
                Color = darkText ? Colors.White : Colors.Black, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance
            } : null;
            _row.Effect = _inverted ? null : _halo;
            Refresh();
            LensSoon();
        }

        /// <summary>Moves the content up/down (DIP) so it shares a centre line with the islands on this display.</summary>
        public void SetVerticalShift(double dip)
        {
            if (_shift.Y != dip) LensSoon();
            _shift.Y = dip;
            _hover.RenderTransform = new TranslateTransform(0, dip);
        }

        private void BuildLeft()
        {
            _row.Margin = new Thickness(9, 0, 9, 0);
            _time = Ui.Text("", 14.5, "Text", FontWeights.SemiBold);
            _time.FontFamily = Ui.DisplayFont;
            _date = Ui.Text("", 13.5, "Muted");
            _date.Margin = new Thickness(9, 0, 0, 0);
            _row.Children.Add(_time);
            _row.Children.Add(_date);
            _root.Cursor = Cursors.Hand;
            _root.MouseEnter += (s, e) => _hover.SetResourceReference(Border.BackgroundProperty, "HoverFill");
            _root.MouseLeftButtonUp += (s, e) => _c.TogglePanel(_bar, PanelKind.Calendar, Px);
            System.Windows.Automation.AutomationProperties.SetName(_root, "Clock and calendar");
        }

        private Border Item(UIElement content, PanelKind kind, string name)
        {
            var b = new Border { Child = content, Padding = new Thickness(7, 0, 7, 0), Margin = new Thickness(1, 3, 1, 3), CornerRadius = new CornerRadius(8), MinWidth = 30, Cursor = Cursors.Hand };
            b.SetResourceReference(Border.BackgroundProperty, "HitFill");
            b.MouseEnter += (s, e) => b.SetResourceReference(Border.BackgroundProperty, "HoverFill");
            b.MouseLeave += (s, e) => b.SetResourceReference(Border.BackgroundProperty, "HitFill");
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; _c.TogglePanel(_bar, kind, Px); };
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            return b;
        }

        private void BuildRight()
        {
            _row.Margin = new Thickness(3, 0, 3, 0);
            var netGrid = new Grid { VerticalAlignment = VerticalAlignment.Center };
            _wifi = new WifiIcon();
            _eth = new EthernetIcon();
            netGrid.Children.Add(_wifi);
            netGrid.Children.Add(_eth);
            _netItem = Item(netGrid, PanelKind.Network, "Network");

            _vol = Ui.Glyph("", 14.5, "Text");
            _volItem = Item(_vol, PanelKind.Volume, "Volume");

            var battRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _pct = Ui.Text("", 13, "Text", FontWeights.Medium);
            _pct.Margin = new Thickness(0, 0, 6, 0);
            _batt = new BatteryIcon();
            battRow.Children.Add(_pct);
            battRow.Children.Add(_batt);
            _battItem = Item(battRow, PanelKind.Battery, "Battery");

            var bellGrid = new Grid { VerticalAlignment = VerticalAlignment.Center };
            _bell = Ui.Glyph("", 14.5, "Text");
            _badgeText = new TextBlock { FontSize = 8.5, FontWeight = FontWeights.Bold, FontFamily = Ui.Font, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _badgeText.SetResourceReference(TextBlock.ForegroundProperty, "OnAccent");
            _badge = new Border { MinWidth = 12, Height = 12, CornerRadius = new CornerRadius(6), Padding = new Thickness(3, 0, 3, 0), Child = _badgeText,
                                  HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -5, -7, 0), Visibility = Visibility.Collapsed };
            _badge.SetResourceReference(Border.BackgroundProperty, "Badge");
            bellGrid.Children.Add(_bell);
            bellGrid.Children.Add(_badge);
            _bellItem = Item(bellGrid, PanelKind.Notifications, "Notifications");

            // network, volume, battery, notifications (left to right)
            _row.Children.Add(_netItem);
            _row.Children.Add(_volItem);
            _row.Children.Add(_battItem);
            _row.Children.Add(_bellItem);
        }

        private Brush Res(string key) { return (Brush)FindResource(key); }

        // ------------------------------------------------------------------ content

        public void Refresh()
        {
            AppSettings s = _c.Settings;
            if (IsLeft)
            {
                DateTime now = _c.LocalNow;
                CultureInfo cu = CultureInfo.CurrentCulture;
                string t = TimeText.Time(now, s.Use24h, s.ShowSeconds, s.ShowAmPm, cu);
                if (_time.Text != t) _time.Text = t;
                string d = TimeText.Date(now, cu);
                if (_date.Text != d) _date.Text = d;
                System.Windows.Automation.AutomationProperties.SetHelpText(_root, TimeText.LongDate(now, cu) + ", " + t);
                LensSoon();
                return;
            }
            BatteryView b = _c.Battery;
            bool hideBatt = b != null && !b.HasBattery && s.NoBattery == "Hide";
            _battItem.Visibility = b == null || hideBatt ? Visibility.Collapsed : Visibility.Visible;
            if (b != null)
            {
                _batt.Percent = b.Percent; _batt.Charging = b.Kind == PowerKind.Charging; _batt.Low = b.Low; _batt.Critical = b.Critical;
                _batt.Saver = b.Saver; _batt.AcOnly = !b.HasBattery; _batt.Unknown = b.Kind == PowerKind.Unknown;
                _batt.Stroke = Res("Text"); _batt.Fill = Res("Text"); _batt.LowFill = Res("Warn");
                _batt.CriticalFill = Res("Danger"); _batt.ChargeFill = Res("Sage"); _batt.SaverFill = Res("Gold");
                _batt.Background = Brushes.Transparent;
                _batt.Redraw();
                _battItem.ToolTip = b.Description;
                System.Windows.Automation.AutomationProperties.SetHelpText(_battItem, b.Description);
                if (_pct.Text != b.Label) _pct.Text = b.Label;
            }
            NetView n = _c.Net;
            if (n != null)
            {
                bool eth = n.Kind == NetKind.Ethernet;
                _eth.Visibility = eth ? Visibility.Visible : Visibility.Collapsed;
                _eth.NoInternet = n.Level != Connectivity.Internet;
                _eth.Stroke = Res("Text");
                _eth.Redraw();
                _wifi.Visibility = eth ? Visibility.Collapsed : Visibility.Visible;
                _wifi.Disconnected = !n.Connected;
                _wifi.NoInternet = n.Connected && n.Level != Connectivity.Internet;
                _wifi.Lit = n.Bars.HasValue ? (int)Math.Ceiling(n.Bars.Value * 3.0 / 5.0) : 3;
                _wifi.Stroke = Res("Text");
                _wifi.Redraw();
                _netItem.ToolTip = n.Description;
                System.Windows.Automation.AutomationProperties.SetHelpText(_netItem, n.Description);
            }
            VolumeView v = _c.Volume;
            if (v != null)
            {
                if (_vol.Text != v.Glyph) _vol.Text = v.Glyph;
                _volItem.ToolTip = v.Description;
                _volItem.Opacity = v.Available ? 1 : 0.5;
            }
            int unread = _c.Notes.Unread;
            _badge.Visibility = unread > 0 ? Visibility.Visible : Visibility.Collapsed;
            _badgeText.Text = unread > 9 ? "9+" : unread.ToString();
            _bell.Text = _c.Notes.DoNotDisturb ? "" : ""; // moon while Do Not Disturb is on
            LensSoon();
            _bellItem.ToolTip = (_c.Notes.DoNotDisturb ? "Do not disturb · " : "") + (unread == 0 ? "No new notifications" : unread + " new notification" + (unread == 1 ? "" : "s"));
        }

        /// <summary>Content levels from most to least detailed, starting at <paramref name="start"/>; returns DIP widths.</summary>
        public List<double> MeasureLevels(int start, out int count)
        {
            var w = new List<double>();
            count = IsLeft ? 2 : 4;
            int keep = _level;
            for (int i = start; i < count; i++)
            {
                ApplyLevel(i);
                _row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                w.Add(Math.Ceiling(_row.DesiredSize.Width) + 2);
            }
            ApplyLevel(keep);
            return w;
        }

        /// <summary>
        /// Narrow displays drop secondary items before anything could collide; icons are never shrunk.
        /// Right side: 0 all · 1 without battery % · 2 without volume · 3 without network.
        /// </summary>
        public void ApplyLevel(int level)
        {
            if (_level != level) LensSoon();
            _level = level;
            AppSettings s = _c.Settings;
            if (IsLeft)
            {
                _date.Visibility = level == 0 && s.ShowDate ? Visibility.Visible : Visibility.Collapsed;
                return;
            }
            _pct.Visibility = level == 0 && s.ShowBatteryPercent && !string.IsNullOrEmpty(_pct.Text) ? Visibility.Visible : Visibility.Collapsed;
            _volItem.Visibility = level >= 2 ? Visibility.Collapsed : Visibility.Visible;
            _netItem.Visibility = level >= 3 ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>Preview rendering: takes the content out of its (never shown) window.</summary>
        public FrameworkElement DetachVisual(double heightDip)
        {
            Content = null;
            _root.Height = heightDip;
            return _root;
        }
    }

    /// <summary>
    /// The faint frosted strip behind one display's bar. It is click-through (WS_EX_TRANSPARENT and not hit-testable),
    /// sits under TopLeaf's own groups and under the centre islands, and is hidden when the tint is set to none.
    /// </summary>
    internal sealed class BackdropWindow : TopWindow
    {
        private readonly Border _b = new Border { IsHitTestVisible = false };
        private ResourceDictionary _tone;

        public BackdropWindow(DisplayInfo d)
        {
            Title = "TopLeaf|backdrop|" + d.Name;
            IsHitTestVisible = false;
            _b.SetResourceReference(Border.BackgroundProperty, "BarTint");
            Content = _b;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            int ex = Native.GetWindowLong(Hwnd, Native.GWL_EXSTYLE);
            Native.SetWindowLong(Hwnd, Native.GWL_EXSTYLE, ex | 0x20 /* WS_EX_TRANSPARENT: mouse passes through */);
        }

        public void ApplyTone(ResourceDictionary tone)
        {
            if (_tone != null) Resources.MergedDictionaries.Remove(_tone);
            _tone = tone;
            Resources.MergedDictionaries.Add(tone);
        }
    }

    /// <summary>Everything TopLeaf shows on one display: the frost strip, two groups and (optionally) the reserved strip.</summary>
    internal sealed class DisplayBar
    {
        private readonly Controller _c;
        public DisplayInfo Display;
        public readonly CapsuleWindow Left, Right;
        public readonly BackdropWindow Backdrop;
        private AppBar _appBar;
        private int _reservedFor = -1;
        private PxRect _reservedMonitor;
        private string _toneKey;
        public PxRect Band { get; private set; }
        public PxRect? Exclusion { get; private set; }
        public ClusterPlan Plan { get; private set; }
        public bool HiddenForFullscreen { get; private set; }
        public bool DarkText { get; private set; }
        public bool Halo { get; private set; }
        public string VividInfo { get; private set; }
        public double ShiftDip { get; private set; }
        public bool AppBarFullscreen { get { return _appBar != null && _appBar.FullscreenApp; } }

        public DisplayBar(Controller c, DisplayInfo d)
        {
            _c = c; Display = d;
            Backdrop = new BackdropWindow(d);
            Left = new CapsuleWindow(c, this, true);
            Right = new CapsuleWindow(c, this, false);
            Backdrop.EnsureHandle();
            Left.EnsureHandle();
            Right.EnsureHandle();
            UpdateTone(true);
        }

        public bool Reserving { get { return _appBar != null && _appBar.Registered; } }
        public PxRect Reserved { get { return _appBar == null ? new PxRect() : _appBar.Reserved; } }

        public void HoverChanged()
        {
            if (_c.Settings.AutoCollapse) _c.LayoutSoon();
        }

        /// <summary>Picks dark or light text for this display (Auto follows its wallpaper) and applies the colours.</summary>
        public void UpdateTone(bool force)
        {
            AppSettings s = _c.Settings;
            if (s.Theme == "Vivid" && !_c.FixedNow.HasValue && UpdateVividTone(force)) { Left.SetInvert(false); Right.SetInvert(false); return; }
            bool dark;
            double? lum = _c.FixedNow.HasValue ? (double?)null : Wallpaper.TopLuminance(Display);
            if (s.Theme == "Light") dark = true;
            else if (s.Theme == "Dark") dark = false;
            else dark = lum.HasValue ? Theme.DarkTextFor(lum.Value, s.BarTint) : Theme.SystemPrefersLight();
            // unknown wallpaper (slideshow, solid colour we couldn't read): be safe and add the halo
            bool halo = lum.HasValue ? TopLeafTone.NeedsHalo(lum.Value, s.BarTint, dark) : !_c.FixedNow.HasValue;
            string key = s.Theme + "|" + dark + "|" + halo + "|" + s.BarTint.ToString("0.000", CultureInfo.InvariantCulture);
            if (!force && key == _toneKey) return;
            _toneKey = key;
            DarkText = dark;
            Halo = halo;
            ResourceDictionary tone = Theme.BarTone(dark, s.BarTint);
            bool invert = s.Theme == "Invert" && !_c.FixedNow.HasValue;
            Backdrop.ApplyTone(tone);
            Left.ApplyTone(tone, halo && !invert, dark);
            Right.ApplyTone(tone, halo && !invert, dark);
            Left.SetInvert(invert);
            Right.SetInvert(invert);
        }

        /// <summary>Adaptive colour: each side reads the wallpaper colour right behind it and contrasts with it.</summary>
        private bool UpdateVividTone(bool force)
        {
            double w = Math.Max(1, Display.Bounds.W);
            Func<CapsuleWindow, double, double, double[]> span = (cw, d0, d1) =>
                cw.IsVisible && cw.Px.W > 0 ? new[] { (cw.Px.L - Display.Bounds.L) / w, (cw.Px.R - Display.Bounds.L) / w } : new[] { d0, d1 };
            double[] ls = span(Left, 0.0, 0.09), rs = span(Right, 0.9, 1.0);
            // what is really on screen right beside each side (live wallpapers included), else the wallpaper file
            int t = Band.T + 4, b = Math.Max(Band.T + 6, Band.B - 4), sx0 = Display.Bounds.L, sx1 = Display.Bounds.R;
            int l0 = sx0 + (int)(ls[0] * w), l1 = sx0 + (int)(ls[1] * w), r0 = sx0 + (int)(rs[0] * w), r1 = sx0 + (int)(rs[1] * w);
            System.Drawing.Color? lc = Wallpaper.ScreenColor(new[] { sx0, t, Math.Max(sx0, l0 - 2), b }, new[] { l1 + 6, t, Math.Min(sx1, l1 + 170), b });
            System.Drawing.Color? rc = Wallpaper.ScreenColor(new[] { Math.Max(sx0, r0 - 170), t, r0 - 6, b }, new[] { Math.Min(sx1, r1 + 2), t, sx1, b });
            if (!lc.HasValue) lc = Wallpaper.TopColor(Display, ls[0], ls[1]);
            if (!rc.HasValue) rc = Wallpaper.TopColor(Display, rs[0], rs[1]);
            VividInfo = "L=" + (lc.HasValue ? lc.Value.R + "," + lc.Value.G + "," + lc.Value.B : "?") + " R=" + (rc.HasValue ? rc.Value.R + "," + rc.Value.G + "," + rc.Value.B : "?");
            if (!lc.HasValue || !rc.HasValue) return false;                     // unknown: fall back to Auto
            double tint = _c.Settings.BarTint;
            // coarse buckets so a moving wallpaper doesn't make the text flicker
            Func<System.Drawing.Color, string> q = c => (c.R / 24) + "." + (c.G / 24) + "." + (c.B / 24);
            string key = "vivid|" + q(lc.Value) + "|" + q(rc.Value) + "|" + tint.ToString("0.000", CultureInfo.InvariantCulture);
            if (!force && key == _toneKey) return true;
            _toneKey = key;
            bool dl, hl, dr, hr;
            ResourceDictionary lt = Theme.VividTone(lc.Value, tint, out dl, out hl);
            ResourceDictionary rt = Theme.VividTone(rc.Value, tint, out dr, out hr);
            DarkText = dl; Halo = hl || hr;
            VividInfo += " darkL=" + dl + " darkR=" + dr;
            Backdrop.ApplyTone(lt);
            Left.ApplyTone(lt, hl, dl);
            Right.ApplyTone(rt, hr, dr);
            return true;
        }

        /// <summary>Recomputes the reserved strip, exclusion and group rectangles. Cheap when nothing changed.</summary>
        public void Layout(IslandScan scan, bool hideForFullscreen)
        {
            AppSettings s = _c.Settings;
            DisplayPrefs prefs = s.For(Display.Key);
            BarMetrics m = BarMetrics.For(s.BarSize);
            int bandPx = DisplayLayout.ToPx(m.BandDip, Display.Scale);

            if (prefs.ReserveSpace)
            {
                if (_appBar == null) { _appBar = new AppBar(Left.Hwnd); _appBar.PositionChanged += () => _c.ReserveSoon(this); }
                if (!_appBar.Registered || _reservedFor != bandPx || !Same(_reservedMonitor, Display.Bounds))
                {
                    _appBar.Reserve(Display.Bounds, bandPx);
                    _reservedFor = bandPx; _reservedMonitor = Display.Bounds;
                }
            }
            else ReleaseSpace();

            PxRect band = BarLayout.Band(Display, m);
            if (Reserving && !Reserved.IsEmpty && Reserved.T >= Display.Bounds.T && Reserved.B <= Display.Bounds.B) band = Reserved;
            Band = band;
            Exclusion = BarLayout.Exclusion(Display, band, scan.HeyClickyNotch, scan.ForestFocus, prefs.CenterHalfDip);
            ShiftDip = BarLayout.IslandShiftDip(Display, band, m, scan.HeyClickyNotch, scan.ForestFocus);

            bool collapsed = s.Minimal || (s.AutoCollapse && !Left.Hovered && !Right.Hovered);
            int startL = collapsed ? 1 : 0, startR = collapsed ? 1 : 0;
            int nL, nR;
            Left.Refresh(); Right.Refresh();
            List<double> wl = Left.MeasureLevels(startL, out nL);
            List<double> wr = Right.MeasureLevels(startR, out nR);
            ClusterPlan p = BarLayout.Plan(Display, m, band, Exclusion, wl, wr);
            Plan = p;

            HiddenForFullscreen = hideForFullscreen;
            Left.SetVerticalShift(ShiftDip);
            Right.SetVerticalShift(ShiftDip);
            bool tint = s.BarTint > 0.005 && !hideForFullscreen;
            if (tint) { Backdrop.SetPx(band, IntPtr.Zero); if (!Backdrop.IsVisible) Backdrop.ShowQuiet(); }
            else if (Backdrop.IsVisible) Backdrop.Hide();
            Place(Left, p.Left, p.LeftLevel < wl.Count ? startL + p.LeftLevel : -1, hideForFullscreen);
            Place(Right, p.Right, p.RightLevel < wr.Count ? startR + p.RightLevel : -1, hideForFullscreen);
        }

        public void ReReserve()
        {
            if (_appBar == null || !_appBar.Registered) return;
            PxRect before = _appBar.Reserved;
            _appBar.Reserve(Display.Bounds, _reservedFor);
            if (!Same(before, _appBar.Reserved)) _c.LayoutSoon();
        }

        private static bool Same(PxRect a, PxRect b) { return a.L == b.L && a.T == b.T && a.R == b.R && a.B == b.B; }

        private void Place(CapsuleWindow w, PxRect r, int level, bool hide)
        {
            if (level < 0 || r.IsEmpty || hide)
            {
                if (w.IsVisible) w.Hide();
                return;
            }
            w.ApplyLevel(level);
            w.SetPx(r, IntPtr.Zero);
            if (!w.IsVisible) w.ShowQuiet();
        }

        /// <summary>Groups go just beneath the islands; the frost strip goes beneath the groups.</summary>
        public void Restack(IntPtr below)
        {
            if (Left.IsVisible) Left.Restack(LensAbove(Left, below));
            if (Right.IsVisible) Right.Restack(LensAbove(Right, below));
            if (Backdrop.IsVisible)
            {
                // Left is restacked first, then Right goes above it, so Left is the lower of the two.
                IntPtr after = Left.IsVisible ? Left.Hwnd : Right.IsVisible ? Right.Hwnd : below;
                Backdrop.Restack(after);
            }
        }

        /// <summary>An inverted side's lens goes where the side would go, and the side right beneath it.</summary>
        private static IntPtr LensAbove(CapsuleWindow w, IntPtr below)
        {
            IntPtr lens = w.LensHost;
            if (lens == IntPtr.Zero) return below;
            Native.SetWindowPos(lens, below == IntPtr.Zero ? Native.HWND_TOPMOST : below, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
            return lens;
        }

        /// <summary>A lens that was just shown sits on top of everything; put its side right beneath it.</summary>
        public void RestackLens(CapsuleWindow w)
        {
            IntPtr lens = w.LensHost;
            if (lens != IntPtr.Zero && w.IsVisible) w.Restack(lens);
            if (Backdrop.IsVisible) Backdrop.Restack(Left.IsVisible ? Left.Hwnd : Right.IsVisible ? Right.Hwnd : IntPtr.Zero);
        }

        public void RefreshContent()
        {
            if (Left.IsVisible) Left.Refresh();
            if (Right.IsVisible) Right.Refresh();
        }

        public void Disable()
        {
            ReleaseSpace();
            HiddenForFullscreen = false;
            if (Left.IsVisible) Left.Hide();
            if (Right.IsVisible) Right.Hide();
            if (Backdrop.IsVisible) Backdrop.Hide();
        }

        public void ReleaseSpace()
        {
            if (_appBar != null) _appBar.Release();
            _reservedFor = -1;
        }

        public void Close()
        {
            ReleaseSpace();
            if (_appBar != null) { _appBar.Dispose(); _appBar = null; }
            try { Left.Close(); } catch { }
            try { Right.Close(); } catch { }
            try { Backdrop.Close(); } catch { }
        }
    }
}
