using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using TopLeaf.Core;

namespace TopLeaf.App
{
    /// <summary>
    /// The drop-down panel under a capsule (calendar, battery, network, volume, notifications). One at a time, on the
    /// display whose capsule was clicked. It never takes focus; it closes on an outside click or when another window
    /// comes to the foreground (both checked only while the panel is open).
    /// </summary>
    internal sealed class PanelWindow : TopWindow
    {
        private readonly Controller _c;
        private readonly Border _card;
        private readonly TranslateTransform _slide = new TranslateTransform();
        private readonly DispatcherTimer _watch;
        private bool _wasDown;
        private IntPtr _fgAtOpen;
        private Action _refresh;
        private double _wDip;
        private bool _closing;
        public PanelKind Kind { get; private set; }
        public DisplayBar Bar { get; private set; }

        public PanelWindow(Controller c)
        {
            _c = c;
            Title = "TopLeaf|panel";
            _card = Ui.Card(null, 18, new Thickness(16, 14, 16, 14));
            _card.RenderTransform = _slide;
            var root = new Grid { ClipToBounds = true };
            root.Children.Add(_card);
            Content = root;
            _watch = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(60) };
            _watch.Tick += (s, e) => Watch();
        }

        public bool IsOpenFor(DisplayBar bar, PanelKind k) { return IsVisible && !_closing && Bar == bar && Kind == k; }

        public void Open(DisplayBar bar, PanelKind kind)
        {
            Bar = bar; Kind = kind; _closing = false;
            UIElement content;
            switch (kind)
            {
                case PanelKind.Calendar: content = Panels.Calendar(_c, out _refresh); _wDip = 316; break;
                case PanelKind.Battery: content = Panels.Battery(_c, out _refresh); _wDip = 300; break;
                case PanelKind.Network: content = Panels.Network(_c, out _refresh); _wDip = 300; break;
                case PanelKind.Volume: content = Panels.Volume(_c, out _refresh); _wDip = 300; break;
                default: content = Panels.Notifications(_c, this, out _refresh); _wDip = 360; break;
            }
            _card.Child = content;
            Resize();
            Opacity = 1;
            _card.Opacity = 0;
            ShowQuiet();
            Restack(IntPtr.Zero);
            double h = _card.DesiredSize.Height;
            Ui.Animate(_slide, TranslateTransform.YProperty, 0, 240, null, -Math.Min(28, h * 0.2));
            Ui.Animate(_card, UIElement.OpacityProperty, 1, 200, null, 0);
            _fgAtOpen = Native.GetForegroundWindow();
            _wasDown = Native.MouseButtonDown();
            _watch.Start();
        }

        /// <summary>Re-measures the content and moves the window to the drop-down position under its capsule.</summary>
        public void Resize()
        {
            if (Bar == null) return;
            _card.Measure(new Size(_wDip, double.PositiveInfinity));
            double hDip = Math.Ceiling(_card.DesiredSize.Height) + 2;
            CapsuleWindow anchor = Kind == PanelKind.Calendar ? Bar.Left : Bar.Right;
            PxRect a = anchor.IsVisible ? anchor.Px : (Kind == PanelKind.Calendar ? new PxRect(Bar.Band.L + 10, Bar.Band.T, Bar.Band.L + 200, Bar.Band.B) : new PxRect(Bar.Band.R - 200, Bar.Band.T, Bar.Band.R - 10, Bar.Band.B));
            PxRect r = BarLayout.DropDown(Bar.Display, Bar.Band, a, _wDip, hDip, Kind != PanelKind.Calendar);
            _card.Width = _wDip;
            SetPx(r, IntPtr.Zero);
        }

        public void RefreshContent()
        {
            if (!IsVisible || _closing || _refresh == null) return;
            try { _refresh(); } catch (Exception ex) { Program.Log(ex); }
        }

        public void Dismiss()
        {
            if (!IsVisible || _closing) return;
            _closing = true;
            _watch.Stop();
            Ui.Animate(_card, UIElement.OpacityProperty, 0, 140, () => { if (_closing) { Hide(); _closing = false; _card.Child = null; _refresh = null; } });
            Ui.Animate(_slide, TranslateTransform.YProperty, -10, 140);
        }

        private void Watch()
        {
            if (!IsVisible) { _watch.Stop(); return; }
            IntPtr fg = Native.GetForegroundWindow();
            if (fg != _fgAtOpen && fg != IntPtr.Zero && !_c.IsOwnWindow(fg)) { Dismiss(); return; }
            bool down = Native.MouseButtonDown();
            if (down && !_wasDown)
            {
                Native.POINT p;
                Native.GetCursorPos(out p);
                bool inside = Px.Contains(p.X, p.Y) || (Bar != null && ((Bar.Left.IsVisible && Bar.Left.Px.Contains(p.X, p.Y)) || (Bar.Right.IsVisible && Bar.Right.Px.Contains(p.X, p.Y))));
                if (!inside) Dismiss();
            }
            _wasDown = down;
        }
    }

    internal static class Panels
    {
        public static void OpenUri(string uri)
        {
            try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
            catch (Exception ex) { Program.Log(ex); }
        }

        private static StackPanel Stack() { return new StackPanel(); }

        private static Grid Header(string title, string glyph, UIElement right = null)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            if (glyph != null) { TextBlock gl = Ui.Glyph(glyph, 15, "Sage"); gl.Margin = new Thickness(0, 0, 8, 0); sp.Children.Add(gl); }
            sp.Children.Add(Ui.Text(title, 15, "Text", FontWeights.SemiBold));
            g.Children.Add(sp);
            if (right != null) { Grid.SetColumn(right, 2); g.Children.Add(right); }
            return g;
        }

        private static Button Link(string label, string uri)
        {
            Button b = Ui.Button(label, "Soft", () => OpenUri(uri));
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.Margin = new Thickness(0, 8, 0, 0);
            return b;
        }

        // ------------------------------------------------------------------ calendar

        public static UIElement Calendar(Controller c, out Action refresh)
        {
            DateTime today = c.LocalNow.Date;
            int year = today.Year, month = today.Month;
            CultureInfo cu = CultureInfo.CurrentCulture;
            DayOfWeek first = cu.DateTimeFormat.FirstDayOfWeek;
            var root = Stack();
            var title = Ui.Text("", 15, "Text", FontWeights.SemiBold);
            var nav = new StackPanel { Orientation = Orientation.Horizontal };
            var grid = new UniformGrid7();
            var foot = Ui.Text("", 12, "Muted");
            foot.Margin = new Thickness(2, 10, 0, 0);
            Action draw = null;
            Button todayBtn = Ui.Button("Today", "Soft", () => { year = c.LocalNow.Year; month = c.LocalNow.Month; draw(); });
            todayBtn.Padding = new Thickness(10, 3, 10, 3);
            todayBtn.FontSize = 12;
            todayBtn.Margin = new Thickness(0, 0, 4, 0);
            nav.Children.Add(todayBtn);
            nav.Children.Add(Ui.IconButton("", "Previous month", () => { month--; if (month < 1) { month = 12; year--; } draw(); }));
            nav.Children.Add(Ui.IconButton("", "Next month", () => { month++; if (month > 12) { month = 1; year++; } draw(); }));
            var head = new Grid { Margin = new Thickness(2, 0, 0, 10) };
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(title);
            Grid.SetColumn(nav, 1);
            head.Children.Add(nav);
            root.Children.Add(head);
            root.Children.Add(grid);
            root.Children.Add(foot);
            draw = () =>
            {
                DateTime now = c.LocalNow;
                title.Text = TimeText.MonthTitle(year, month, cu);
                grid.Children.Clear();
                foreach (string h in TimeText.WeekdayHeaders(first, cu))
                {
                    TextBlock t = Ui.Text(h, 11, "Muted", FontWeights.SemiBold);
                    t.HorizontalAlignment = HorizontalAlignment.Center;
                    grid.Children.Add(new Border { Height = 24, Child = t });
                }
                DateTime[,] g = TimeText.MonthGrid(year, month, first);
                for (int r = 0; r < 6; r++)
                    for (int col = 0; col < 7; col++)
                    {
                        DateTime d = g[r, col];
                        bool isToday = d == now.Date, inMonth = d.Month == month;
                        TextBlock t = Ui.Text(d.Day.ToString(cu), 13, isToday ? "TodayText" : inMonth ? "Text" : "Muted", isToday ? FontWeights.Bold : FontWeights.Normal);
                        t.HorizontalAlignment = HorizontalAlignment.Center;
                        if (!inMonth) t.Opacity = 0.45;
                        var cell = new Grid { Height = 34 };
                        if (isToday)
                        {
                            var e = new Ellipse { Width = 30, Height = 30 };
                            e.SetResourceReference(Shape.FillProperty, "Sage");
                            cell.Children.Add(e);
                        }
                        cell.Children.Add(t);
                        System.Windows.Automation.AutomationProperties.SetName(cell, d.ToString("D", cu) + (isToday ? " (today)" : ""));
                        grid.Children.Add(cell);
                    }
                foot.Text = TimeText.LongDate(now, cu) + "  ·  Week " + TimeText.IsoWeek(now);
            };
            draw();
            refresh = () =>
            {
                if (c.LocalNow.Date != today) { today = c.LocalNow.Date; draw(); }
            };
            return root;
        }

        // ------------------------------------------------------------------ battery

        public static UIElement Battery(Controller c, out Action refresh)
        {
            var root = Stack();
            root.Children.Add(Header("Battery", null));
            var big = new BatteryIcon { LayoutTransform = new ScaleTransform(2.2, 2.2), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 0, 0, 0) };
            var pct = Ui.Text("", 30, "Text", FontWeights.SemiBold);
            pct.FontFamily = Ui.DisplayFont;
            pct.Margin = new Thickness(18, 0, 0, 0);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(big);
            row.Children.Add(pct);
            var desc = Ui.Text("", 13, "Muted");
            desc.TextWrapping = TextWrapping.Wrap;
            desc.TextTrimming = TextTrimming.None;
            desc.Margin = new Thickness(0, 12, 0, 4);
            root.Children.Add(row);
            root.Children.Add(desc);
            root.Children.Add(Link("Power & battery settings", "ms-settings:powersleep"));
            refresh = () =>
            {
                BatteryView b = c.Battery;
                if (b == null) return;
                big.Percent = b.Percent; big.Charging = b.Kind == PowerKind.Charging; big.Low = b.Low; big.Critical = b.Critical; big.Saver = b.Saver;
                big.AcOnly = !b.HasBattery; big.Unknown = b.Kind == PowerKind.Unknown;
                big.Stroke = (Brush)root.FindResource("Text"); big.Fill = (Brush)root.FindResource("Text"); big.LowFill = (Brush)root.FindResource("Warn");
                big.CriticalFill = (Brush)root.FindResource("Danger"); big.ChargeFill = (Brush)root.FindResource("Sage"); big.SaverFill = (Brush)root.FindResource("Gold");
                big.Background = (Brush)root.FindResource("Surface");
                big.Redraw();
                pct.Text = b.HasBattery ? (b.Percent.HasValue ? b.Percent.Value + "%" : "—") : "AC";
                desc.Text = b.Description + (b.HasBattery ? "" : ". Battery status isn't shown because Windows reports no battery.");
            };
            refresh();
            return root;
        }

        // ------------------------------------------------------------------ network

        public static UIElement Network(Controller c, out Action refresh)
        {
            var root = Stack();
            root.Children.Add(Header("Network", null));
            var icon = new Grid { Width = 36, Height = 28, HorizontalAlignment = HorizontalAlignment.Left };
            var wifi = new WifiIcon { LayoutTransform = new ScaleTransform(1.8, 1.8) };
            var eth = new EthernetIcon { LayoutTransform = new ScaleTransform(1.8, 1.8) };
            icon.Children.Add(wifi);
            icon.Children.Add(eth);
            var state = Ui.Text("", 15, "Text", FontWeights.SemiBold);
            state.Margin = new Thickness(14, 0, 0, 0);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(icon);
            row.Children.Add(state);
            var note = Ui.Text("TopLeaf shows the connection type and whether the internet is reachable. It doesn't read Wi-Fi network names, so it never needs location access.", 12, "Muted");
            note.TextWrapping = TextWrapping.Wrap;
            note.TextTrimming = TextTrimming.None;
            note.Margin = new Thickness(0, 12, 0, 4);
            root.Children.Add(row);
            root.Children.Add(note);
            Button wifiBtn = Link("Wi-Fi settings", "ms-settings:network-wifi");
            root.Children.Add(wifiBtn);
            root.Children.Add(Link("Network & internet settings", "ms-settings:network-status"));
            refresh = () =>
            {
                NetView n = c.Net;
                if (n == null) return;
                bool isEth = n.Kind == NetKind.Ethernet;
                eth.Visibility = isEth ? Visibility.Visible : Visibility.Collapsed;
                wifi.Visibility = isEth ? Visibility.Collapsed : Visibility.Visible;
                wifi.Disconnected = !n.Connected; wifi.NoInternet = n.Connected && n.Level != Connectivity.Internet;
                wifi.Lit = n.Bars.HasValue ? (int)Math.Ceiling(n.Bars.Value * 3.0 / 5.0) : 3;
                wifi.Stroke = (Brush)root.FindResource("Text");
                wifi.Redraw();
                eth.NoInternet = n.Level != Connectivity.Internet;
                eth.Stroke = (Brush)root.FindResource("Text");
                eth.Redraw();
                state.Text = n.Description;
                wifiBtn.Visibility = isEth ? Visibility.Collapsed : Visibility.Visible;
            };
            refresh();
            return root;
        }

        // ------------------------------------------------------------------ volume

        public static UIElement Volume(Controller c, out Action refresh)
        {
            var root = Stack();
            var pct = Ui.Text("", 13, "Muted");
            root.Children.Add(Header("Sound", null, pct));
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            Button mute = Ui.Button("", "Icon", () => { VolumeView v = c.Volume; if (v != null && v.Available) { c.VolumeCtl.SetMute(!v.Muted); c.RefreshVolumeNow(); } }, "Mute");
            mute.Margin = new Thickness(0, 0, 12, 0);
            var slider = new Slider { Minimum = 0, Maximum = 100, VerticalAlignment = VerticalAlignment.Center };
            slider.SetResourceReference(FrameworkElement.StyleProperty, "SoftSlider");
            System.Windows.Automation.AutomationProperties.SetName(slider, "Volume");
            bool updating = false;
            slider.ValueChanged += (s, e) => { if (!updating) { c.VolumeCtl.SetLevel(slider.Value / 100.0); c.RefreshVolumeNow(); } };
            row.Children.Add(mute);
            Grid.SetColumn(slider, 1);
            row.Children.Add(slider);
            root.Children.Add(row);
            root.Children.Add(Link("Sound settings", "ms-settings:sound"));
            refresh = () =>
            {
                VolumeView v = c.Volume;
                if (v == null) return;
                updating = true;
                if (!slider.IsMouseCaptureWithin) slider.Value = Math.Round(v.Level * 100);
                updating = false;
                slider.IsEnabled = v.Available;
                mute.Content = v.Glyph;
                pct.Text = v.Description;
            };
            refresh();
            return root;
        }

        // ------------------------------------------------------------------ notification centre

        public static UIElement Notifications(Controller c, PanelWindow host, out Action refresh)
        {
            var root = Stack();
            var dndRow = new StackPanel { Orientation = Orientation.Horizontal };
            TextBlock dndLabel = Ui.Text("Do not disturb", 12, "Muted");
            dndLabel.Margin = new Thickness(0, 0, 8, 0);
            dndRow.Children.Add(dndLabel);
            dndRow.Children.Add(Ui.Switch(c.Notes.DoNotDisturb, on => c.SetDoNotDisturb(on), "Do not disturb"));
            root.Children.Add(Header("Notifications", null, dndRow));
            var list = new StackPanel();
            var scroll = new ScrollViewer { Content = list, MaxHeight = 430, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            root.Children.Add(scroll);
            var status = Ui.Text("", 11.5, "Muted");
            status.TextWrapping = TextWrapping.Wrap;
            status.TextTrimming = TextTrimming.None;
            status.Margin = new Thickness(2, 10, 0, 0);
            root.Children.Add(status);
            var foot = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            foot.ColumnDefinitions.Add(new ColumnDefinition());
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Button clear = Ui.Button("Clear all", "Soft", () => c.Notes.Clear());
            clear.HorizontalAlignment = HorizontalAlignment.Left;
            Button gear = Ui.Button("", "Icon", () => { host.Dismiss(); c.OpenSettings(); }, "TopLeaf settings");
            gear.ToolTip = "TopLeaf settings";
            foot.Children.Add(clear);
            Grid.SetColumn(gear, 1);
            foot.Children.Add(gear);
            root.Children.Add(foot);
            int lastCount = -1;
            refresh = () =>
            {
                var notes = c.Notes.History;
                if (notes.Count != lastCount)
                {
                    lastCount = notes.Count;
                    list.Children.Clear();
                    if (notes.Count == 0)
                    {
                        TextBlock e = Ui.Text("No notifications", 13, "Muted");
                        e.HorizontalAlignment = HorizontalAlignment.Center;
                        e.Margin = new Thickness(0, 18, 0, 18);
                        list.Children.Add(e);
                    }
                    foreach (Note n in notes) list.Children.Add(NoteCard(c, n, false, () => c.Notes.Remove(n.Id)));
                    clear.IsEnabled = notes.Count > 0;
                    host.Dispatcher.BeginInvoke(new Action(host.Resize), DispatcherPriority.Loaded);
                }
                status.Text = c.MirrorSummary();
            };
            refresh();
            c.Notes.MarkAllRead();
            return root;
        }

        /// <summary>A notification card, used both in the centre and as a banner.</summary>
        public static Border NoteCard(Controller c, Note n, bool banner, Action close)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var badge = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(9), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 11, 0) };
            badge.SetResourceReference(Border.BackgroundProperty, "Surface");
            badge.Child = Ui.Glyph(n.Glyph ?? "", 15, "Sage");
            g.Children.Add(badge);
            var body = new StackPanel();
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(Ui.Text(n.Source ?? "TopLeaf", 11.5, "Muted", FontWeights.SemiBold));
            top.Children.Add(Ui.Text("  ·  " + Ui.Ago(n.Utc, DateTime.UtcNow), 11.5, "Muted"));
            body.Children.Add(top);
            if (!string.IsNullOrEmpty(n.Title))
            {
                TextBlock t = Ui.Text(n.Title, 13.5, "Text", FontWeights.SemiBold);
                t.Margin = new Thickness(0, 2, 0, 0);
                body.Children.Add(t);
            }
            if (!string.IsNullOrEmpty(n.Body))
            {
                TextBlock b = Ui.Text(n.Body, 12.5, "Muted");
                b.TextWrapping = TextWrapping.Wrap;
                b.TextTrimming = TextTrimming.CharacterEllipsis;
                b.MaxHeight = banner ? 36 : 54;
                b.Margin = new Thickness(0, 2, 0, 0);
                body.Children.Add(b);
            }
            Grid.SetColumn(body, 1);
            g.Children.Add(body);
            Button x = Ui.IconButton("", "Dismiss", close);
            x.FontSize = 10;
            x.Width = 24; x.Height = 24;
            x.VerticalAlignment = VerticalAlignment.Top;
            x.Margin = new Thickness(6, -2, -4, 0);
            Grid.SetColumn(x, 2);
            g.Children.Add(x);
            var card = new Border { Child = g, Padding = banner ? new Thickness(14, 12, 12, 12) : new Thickness(12, 10, 10, 10), CornerRadius = new CornerRadius(banner ? 18 : 14), Margin = banner ? new Thickness(0) : new Thickness(0, 0, 0, 8), BorderThickness = new Thickness(1) };
            card.SetResourceReference(Border.BackgroundProperty, banner ? "BannerBrush" : "Surface");
            card.SetResourceReference(Border.BorderBrushProperty, banner ? "Rim" : "Hairline");
            System.Windows.Automation.AutomationProperties.SetName(card, (n.Source ?? "") + ": " + (n.Title ?? "") + " " + (n.Body ?? ""));
            return card;
        }
    }

    /// <summary>Simple 7-column grid that fills row by row (calendar).</summary>
    internal sealed class UniformGrid7 : System.Windows.Controls.Primitives.UniformGrid
    {
        public UniformGrid7() { Columns = 7; }
    }
}
