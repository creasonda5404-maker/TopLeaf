using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using TopLeaf.Core;

namespace TopLeaf.App
{
    /// <summary>
    /// A small always-on-top TopLeaf window that never takes keyboard focus or activation: WS_EX_NOACTIVATE,
    /// tool window (not in Alt-Tab or the taskbar), and WM_MOUSEACTIVATE answered with MA_NOACTIVATE.
    /// Positioned in physical pixels so it lines up exactly on every display and DPI.
    /// </summary>
    internal class TopWindow : Window
    {
        public IntPtr Hwnd { get; private set; }
        private PxRect _px;
        private bool _hasPx;

        public TopWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            Focusable = false;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            FontFamily = Ui.Font;
            Left = -32000; Top = -32000; Width = 10; Height = 10;
        }

        public IntPtr EnsureHandle()
        {
            if (Hwnd == IntPtr.Zero) Hwnd = new WindowInteropHelper(this).EnsureHandle();
            return Hwnd;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Hwnd = new WindowInteropHelper(this).Handle;
            int ex = Native.GetWindowLong(Hwnd, Native.GWL_EXSTYLE);
            ex = (ex | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW) & ~Native.WS_EX_APPWINDOW;
            Native.SetWindowLong(Hwnd, Native.GWL_EXSTYLE, ex);
            HwndSource src = HwndSource.FromHwnd(Hwnd);
            if (src != null) src.AddHook(Hook);
        }

        private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_MOUSEACTIVATE) { handled = true; return new IntPtr(Native.MA_NOACTIVATE); }
            if (msg == Native.WM_DPICHANGED && _hasPx)
            {
                // WPF rescales the content for the new DPI; afterwards put the window back on our exact pixel rect.
                Dispatcher.BeginInvoke(new Action(() => ApplyPx(IntPtr.Zero, true)));
            }
            return IntPtr.Zero;
        }

        public PxRect Px { get { return _px; } }

        /// <summary>Moves/resizes in physical pixels. <paramref name="insertAfter"/> = Zero keeps the z-order.</summary>
        public void SetPx(PxRect r, IntPtr insertAfter)
        {
            bool same = _hasPx && r.L == _px.L && r.T == _px.T && r.R == _px.R && r.B == _px.B;
            // Note: on fractional scales WPF may round a window's width down to a whole DIP (at most ~2 px narrower).
            // That is harmless (content is measured with slack), so we don't fight it with repeated SetWindowPos calls.
            _px = r; _hasPx = true;
            if (same && insertAfter == IntPtr.Zero) return;
            ApplyPx(insertAfter, false);
        }

        private void ApplyPx(IntPtr insertAfter, bool force)
        {
            EnsureHandle();
            uint f = Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER;
            if (insertAfter == IntPtr.Zero) f |= Native.SWP_NOZORDER;
            Native.SetWindowPos(Hwnd, insertAfter, _px.L, _px.T, Math.Max(1, _px.W), Math.Max(1, _px.H), f);
        }

        public void Restack(IntPtr insertAfter)
        {
            if (Hwnd == IntPtr.Zero) return;
            Native.SetWindowPos(Hwnd, insertAfter == IntPtr.Zero ? Native.HWND_TOPMOST : insertAfter, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }

        /// <summary>Show without activation at the current pixel rect.</summary>
        public void ShowQuiet()
        {
            EnsureHandle();
            if (_hasPx) ApplyPx(IntPtr.Zero, true);
            if (!IsVisible) Show();
        }
    }

    internal static class Ui
    {
        public static readonly FontFamily Font = new FontFamily("Segoe UI Variable Text, Segoe UI, Segoe UI Emoji, Segoe UI Symbol");
        public static readonly FontFamily DisplayFont = new FontFamily("Segoe UI Variable Display, Segoe UI, Segoe UI Emoji");
        public static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        public static bool ReducedMotion;

        public static TextBlock Text(string s, double size, string brush, FontWeight? weight = null)
        {
            var t = new TextBlock { Text = s, FontSize = size, FontFamily = Font, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            if (weight.HasValue) t.FontWeight = weight.Value;
            Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
            return t;
        }

        public static TextBlock Glyph(string g, double size, string brush)
        {
            var t = new TextBlock { Text = g, FontSize = size, FontFamily = IconFont, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return t;
        }

        public static Button Button(string label, string style, Action click, string automationName = null)
        {
            var b = new Button { Content = label, Focusable = false };
            b.SetResourceReference(FrameworkElement.StyleProperty, style);
            b.Click += (s, e) => { try { click(); } catch (Exception ex) { Program.Log(ex); } };
            System.Windows.Automation.AutomationProperties.SetName(b, automationName ?? label);
            return b;
        }

        public static Button IconButton(string glyph, string tip, Action click)
        {
            Button b = Button(glyph, "Bare", click, tip);
            b.ToolTip = tip;
            return b;
        }

        public static CheckBox Switch(bool on, Action<bool> changed, string name)
        {
            var c = new CheckBox { IsChecked = on, Focusable = false, VerticalAlignment = VerticalAlignment.Center };
            c.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
            System.Windows.Automation.AutomationProperties.SetName(c, name);
            c.Checked += (s, e) => changed(true);
            c.Unchecked += (s, e) => changed(false);
            return c;
        }

        public static Duration D(double ms) { return new Duration(TimeSpan.FromMilliseconds(ReducedMotion ? 1 : ms)); }

        public static void Animate(DependencyObject target, DependencyProperty p, double to, double ms, Action done = null, double? from = null)
        {
            var a = new DoubleAnimation(to, D(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            if (from.HasValue) a.From = from.Value;
            if (done != null) a.Completed += (s, e) => done();
            var el = target as IAnimatable;
            if (el != null) el.BeginAnimation(p, a);
        }

        public static Border Card(UIElement child, double radius, Thickness pad)
        {
            var b = new Border { CornerRadius = new CornerRadius(radius), Padding = pad, BorderThickness = new Thickness(1), Child = child };
            b.SetResourceReference(Border.BackgroundProperty, "PanelBrush");
            b.SetResourceReference(Border.BorderBrushProperty, "Rim");
            return b;
        }

        public static string Ago(DateTime utc, DateTime now)
        {
            TimeSpan d = now - utc;
            if (d.TotalSeconds < 45) return "now";
            if (d.TotalMinutes < 60) return (int)d.TotalMinutes + "m ago";
            if (d.TotalHours < 24) return (int)d.TotalHours + "h ago";
            return utc.ToLocalTime().ToString("MMM d");
        }
    }
}
