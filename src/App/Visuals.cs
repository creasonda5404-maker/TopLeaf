using System;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace TopLeaf.App
{
    /// <summary>Colour tokens for the dark (near-black / forest) and light themes. Original palette, no Apple assets.</summary>
    internal static class Theme
    {
        public static bool IsLight { get; private set; }

        public static bool SystemPrefersLight()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("SystemUsesLightTheme");
                    return v is int && (int)v == 1;
                }
            }
            catch { return false; }
        }

        public static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        private static SolidColorBrush B(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }
        private static Color WithAlpha(Color c, double a) { return Color.FromArgb((byte)Math.Round(Math.Max(0, Math.Min(1, a)) * 255), c.R, c.G, c.B); }

        public static void Apply(ResourceDictionary r, string mode, double opacity)
        {
            bool light = mode == "Light" || ((mode == "System" || mode == "Vivid" || mode == "Invert") && SystemPrefersLight());
            IsLight = light;
            Color capsule = light ? C("#F3F6F1") : C("#070A08");
            Color capsuleHover = light ? C("#FFFFFF") : C("#111813");
            var cap = new SolidColorBrush(WithAlpha(capsule, opacity)); cap.Freeze();
            var capH = new SolidColorBrush(WithAlpha(capsuleHover, Math.Min(1, opacity + 0.04))); capH.Freeze();
            r["Capsule"] = cap;
            r["CapsuleHover"] = capH;
            var rim = new LinearGradientBrush(light ? C("#30486B4F") : C("#2EA7D39F"), light ? C("#14486B4F") : C("#0AA7D39F"), 90); rim.Freeze();
            r["Rim"] = rim;
            r["Text"] = B(light ? "#13201A" : "#EEF3EA");
            r["Cream"] = r["Text"];
            r["Muted"] = B(light ? "#5B6E5E" : "#97AA94");
            r["Sage"] = B(light ? "#3D7A4C" : "#A7D39F");
            r["Mint"] = B(light ? "#2F6A3E" : "#C8E6BA");
            r["Gold"] = B(light ? "#9A7624" : "#E3C98B");
            r["Warn"] = B(light ? "#B4651E" : "#EDA15E");
            r["Danger"] = B(light ? "#B23B2A" : "#EE7A66");
            r["OnAccent"] = B(light ? "#FFFFFF" : "#0A130D");
            r["Surface"] = B(light ? "#E5EDE2" : "#141D17");
            r["SurfaceHover"] = B(light ? "#D9E5D5" : "#1C2820");
            r["Hairline"] = B(light ? "#1E2F4A36" : "#22A7D39F");
            r["Track"] = B(light ? "#C9D7C6" : "#26352B");
            r["Badge"] = B(light ? "#3D7A4C" : "#A7D39F");
            var panel = new LinearGradientBrush(light ? C("#FAFCF8") : C("#0A0F0C"), light ? C("#EEF4EB") : C("#0F1B14"), 90); panel.Freeze();
            r["PanelBrush"] = panel;
            var banner = new LinearGradientBrush(light ? C("#FBFDFA") : C("#0B110D"), light ? C("#F0F5EE") : C("#101C15"), 90); banner.Freeze();
            r["BannerBrush"] = banner;
            r["TodayText"] = B(light ? "#FFFFFF" : "#0A130D");
        }

        /// <summary>
        /// Colours for the bar on one display. <paramref name="darkText"/> = the bar sits on a light wallpaper, so it
        /// uses deep forest-green text over a faint sage-white frost; otherwise cream text over a faint forest frost.
        /// <paramref name="tint"/> (0..0.8) is how visible the frost is.
        /// </summary>
        public static ResourceDictionary BarTone(bool darkText, double tint)
        {
            var r = new ResourceDictionary();
            if (darkText)
            {
                r["Text"] = B("#15241A"); r["Muted"] = B("#3A4F41"); r["Sage"] = B("#2E6A3E"); r["Gold"] = B("#86661A");
                r["Warn"] = B("#9F5413"); r["Danger"] = B("#A3301C"); r["Badge"] = B("#2E6A3E"); r["OnAccent"] = B("#FFFFFF");
                r["HoverFill"] = B("#1A15241A"); r["HitFill"] = B("#01FFFFFF");
                var t = new SolidColorBrush(WithAlpha(C("#F3F6EF"), tint)); t.Freeze(); r["BarTint"] = t;
            }
            else
            {
                r["Text"] = B("#F1F5EE"); r["Muted"] = B("#BCCBB8"); r["Sage"] = B("#A7D39F"); r["Gold"] = B("#E3C98B");
                r["Warn"] = B("#EDA15E"); r["Danger"] = B("#EE7A66"); r["Badge"] = B("#A7D39F"); r["OnAccent"] = B("#0A130D");
                r["HoverFill"] = B("#24FFFFFF"); r["HitFill"] = B("#01000000");
                var t = new SolidColorBrush(WithAlpha(C("#0D1912"), Math.Min(0.85, tint + 0.12))); t.Freeze(); r["BarTint"] = t;
            }
            return r;
        }

        /// <summary>
        /// "Adaptive colour": like Windows' inverted pointer, but colourful. The text takes the opposite hue of the
        /// wallpaper right behind it (pink flowers -> deep green, blue sky -> warm cream-amber) and its lightness is pushed
        /// until it reaches strong contrast (7:1, at least 4.5:1). Grey backgrounds get the leafy sage hue.
        /// </summary>
        public static ResourceDictionary VividTone(System.Drawing.Color bg, double tint, out bool darkText, out bool halo)
        {
            double br = bg.R / 255.0, bgG = bg.G / 255.0, bb = bg.B / 255.0;
            double h, s, l; ToHsl(br, bgG, bb, out h, out s, out l);
            double lumBg = RelLum(br, bgG, bb);
            double hue = s < 0.12 ? 128 : (h + 180) % 360;               // complementary hue (sage when the background is grey)
            darkText = Ratio(0.0, lumBg) >= Ratio(1.0, lumBg);           // whichever direction can reach more contrast
            Color text = Reach(hue, 0.62, lumBg, darkText, 7.0);
            Color muted = Reach(hue, 0.38, lumBg, darkText, 4.6);
            Color accent = Reach((hue + 28) % 360, 0.7, lumBg, darkText, 4.6);
            halo = Ratio(RelLum(text.R / 255.0, text.G / 255.0, text.B / 255.0), lumBg) < 7.0;
            var r = new ResourceDictionary();
            r["Text"] = Solid(text); r["Muted"] = Solid(muted); r["Sage"] = Solid(accent); r["Badge"] = Solid(accent);
            if (darkText)
            {
                r["Gold"] = B("#86661A"); r["Warn"] = B("#9F5413"); r["Danger"] = B("#A3301C"); r["OnAccent"] = B("#FFFFFF");
                r["HoverFill"] = B("#1A15241A"); r["HitFill"] = B("#01FFFFFF");
                var t = new SolidColorBrush(WithAlpha(C("#F3F6EF"), tint)); t.Freeze(); r["BarTint"] = t;
            }
            else
            {
                r["Gold"] = B("#E3C98B"); r["Warn"] = B("#EDA15E"); r["Danger"] = B("#EE7A66"); r["OnAccent"] = B("#0A130D");
                r["HoverFill"] = B("#24FFFFFF"); r["HitFill"] = B("#01000000");
                var t = new SolidColorBrush(WithAlpha(C("#0D1912"), Math.Min(0.85, tint + 0.12))); t.Freeze(); r["BarTint"] = t;
            }
            return r;
        }

        private static SolidColorBrush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        private static double Ratio(double l1, double l2) { return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05); }

        /// <summary>Walk lightness away from the background until the contrast target is met (or the end of the range).</summary>
        private static Color Reach(double hue, double sat, double lumBg, bool dark, double target)
        {
            Color best = dark ? Colors.Black : Colors.White;
            for (int i = 0; i <= 40; i++)
            {
                double l = dark ? 0.5 - i * 0.0125 : 0.5 + i * 0.0125;
                double r, g, b; FromHsl(hue, sat, l, out r, out g, out b);
                best = Color.FromRgb((byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));
                if (Ratio(RelLum(r, g, b), lumBg) >= target) break;
            }
            return best;
        }

        private static double RelLum(double r, double g, double b)
        {
            Func<double, double> lin = v => v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b);
        }

        private static void ToHsl(double r, double g, double b, out double h, out double s, out double l)
        {
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            l = (max + min) / 2; h = 0; s = 0;
            if (max - min < 1e-6) return;
            double d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0); else if (max == g) h = (b - r) / d + 2; else h = (r - g) / d + 4;
            h *= 60;
        }

        private static void FromHsl(double h, double s, double l, out double r, out double g, out double b)
        {
            double c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = l - c / 2;
            double r1 = 0, g1 = 0, b1 = 0;
            if (h < 60) { r1 = c; g1 = x; } else if (h < 120) { r1 = x; g1 = c; } else if (h < 180) { g1 = c; b1 = x; }
            else if (h < 240) { g1 = x; b1 = c; } else if (h < 300) { r1 = x; b1 = c; } else { r1 = c; b1 = x; }
            r = r1 + m; g = g1 + m; b = b1 + m;
        }

        /// <summary>Dark text when it contrasts better with the wallpaper luminance (WCAG contrast comparison).</summary>
        public static bool DarkTextFor(double wallpaperLuminance, double tint) { return TopLeaf.Core.TopLeafTone.DarkText(wallpaperLuminance, tint); }
    }

    /// <summary>Ethernet port drawn with the same stroke weight as the Wi-Fi icon (original artwork).</summary>
    internal sealed class EthernetIcon : FrameworkElement
    {
        public Brush Stroke = Brushes.White;
        public bool NoInternet;
        public EthernetIcon() { Width = 16; Height = 14; IsHitTestVisible = false; }
        public void Redraw() { InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            try
            {
                var pen = new Pen(Stroke, 1.4) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                var g = new StreamGeometry();
                using (StreamGeometryContext c = g.Open())
                {
                    // port outline with the latch notch at the bottom
                    c.BeginFigure(new Point(2, 2.5), false, true);
                    c.LineTo(new Point(14, 2.5), true, true);
                    c.LineTo(new Point(14, 10), true, true);
                    c.LineTo(new Point(10.5, 10), true, true);
                    c.LineTo(new Point(10.5, 12.5), true, true);
                    c.LineTo(new Point(5.5, 12.5), true, true);
                    c.LineTo(new Point(5.5, 10), true, true);
                    c.LineTo(new Point(2, 10), true, true);
                }
                g.Freeze();
                dc.DrawGeometry(null, pen, g);
                var pin = new Pen(Stroke, 1.1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                for (int i = 0; i < 4; i++) dc.DrawLine(pin, new Point(5 + i * 2, 4.8), new Point(5 + i * 2, 6.6));
                if (NoInternet)
                {
                    dc.DrawLine(pen, new Point(12.5, 11.5), new Point(15.5, 14.5));
                    dc.DrawLine(pen, new Point(15.5, 11.5), new Point(12.5, 14.5));
                }
            }
            catch { }
        }
    }

    /// <summary>Battery drawn as a small horizontal capsule (original artwork).</summary>
    internal sealed class BatteryIcon : FrameworkElement
    {
        public int? Percent;
        public bool Charging, Low, Critical, Saver, AcOnly, Unknown;
        public Brush Stroke = Brushes.White, Fill = Brushes.White, LowFill = Brushes.Orange, CriticalFill = Brushes.Red, ChargeFill = Brushes.LightGreen, SaverFill = Brushes.Gold;

        public BatteryIcon() { Width = 25; Height = 13; SnapsToDevicePixels = true; IsHitTestVisible = false; }

        public void Redraw() { InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            try
            {
                if (AcOnly) { DrawPlug(dc); return; }
                double w = 22, h = 12, t = 1.1, x = 0.5, y = (Height - h) / 2;
                var pen = new Pen(Stroke, t);
                dc.PushOpacity(0.55);
                dc.DrawRoundedRectangle(null, pen, new Rect(x, y, w, h), 3.6, 3.6);
                dc.DrawRoundedRectangle(Stroke, null, new Rect(x + w + 1, y + h / 2 - 2.2, 1.7, 4.4), 0.9, 0.9);
                dc.Pop();
                if (Percent.HasValue && !Unknown)
                {
                    double p = Math.Max(0.06, Math.Min(1, Percent.Value / 100.0));
                    Brush f = Critical ? CriticalFill : Low ? LowFill : Charging ? ChargeFill : Saver ? SaverFill : Fill;
                    dc.DrawRoundedRectangle(f, null, new Rect(x + 2, y + 2, (w - 4) * p, h - 4), 2, 2);
                }
                else
                {
                    var ft = new FormattedText("?", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface("Segoe UI"), 9, Stroke, 1.0);
                    dc.DrawText(ft, new Point(x + w / 2 - ft.Width / 2, y + h / 2 - ft.Height / 2));
                }
                if (Charging)
                {
                    // small bolt in the middle, outlined in the capsule colour so it reads on any fill level
                    var g = new StreamGeometry();
                    using (StreamGeometryContext c = g.Open())
                    {
                        double cx = x + w / 2, cy = y + h / 2;
                        c.BeginFigure(new Point(cx + 1.2, cy - 5.2), true, true);
                        c.LineTo(new Point(cx - 3.2, cy + 0.6), true, false);
                        c.LineTo(new Point(cx - 0.2, cy + 0.6), true, false);
                        c.LineTo(new Point(cx - 1.2, cy + 5.2), true, false);
                        c.LineTo(new Point(cx + 3.2, cy - 0.6), true, false);
                        c.LineTo(new Point(cx + 0.2, cy - 0.6), true, false);
                    }
                    g.Freeze();
                    dc.DrawGeometry(Stroke, new Pen(Background, 1.2), g);
                }
            }
            catch { }
        }

        public Brush Background = Brushes.Black;

        private void DrawPlug(DrawingContext dc)
        {
            var pen = new Pen(Stroke, 1.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            double cy = Height / 2;
            dc.DrawLine(pen, new Point(1, cy), new Point(7, cy));
            dc.DrawRoundedRectangle(Stroke, null, new Rect(7, cy - 4, 8, 8), 2, 2);
            dc.DrawLine(pen, new Point(15, cy - 2.2), new Point(20, cy - 2.2));
            dc.DrawLine(pen, new Point(15, cy + 2.2), new Point(20, cy + 2.2));
        }
    }

    /// <summary>Wi-Fi fan: three arcs and a dot; lit arcs follow the signal bars (original artwork).</summary>
    internal sealed class WifiIcon : FrameworkElement
    {
        public int Lit = 3;           // 0..3 arcs lit
        public bool Disconnected;
        public bool NoInternet;
        public Brush Stroke = Brushes.White;

        public WifiIcon() { Width = 18; Height = 14; IsHitTestVisible = false; }

        public void Redraw() { InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            try
            {
                Point c = new Point(Width / 2, Height - 1.6);
                for (int i = 0; i < 3; i++)
                {
                    double r = 4.4 + i * 3.9;
                    bool on = !Disconnected && i < Lit;
                    var pen = new Pen(Stroke, 1.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    dc.PushOpacity(on ? 1.0 : 0.28);
                    var g = new StreamGeometry();
                    using (StreamGeometryContext ctx = g.Open())
                    {
                        double a0 = -135 * Math.PI / 180, a1 = -45 * Math.PI / 180;
                        ctx.BeginFigure(new Point(c.X + r * Math.Cos(a0), c.Y + r * Math.Sin(a0)), false, false);
                        ctx.ArcTo(new Point(c.X + r * Math.Cos(a1), c.Y + r * Math.Sin(a1)), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                    }
                    g.Freeze();
                    dc.DrawGeometry(null, pen, g);
                    dc.Pop();
                }
                dc.PushOpacity(Disconnected ? 0.28 : 1.0);
                dc.DrawEllipse(Stroke, null, new Point(c.X, c.Y - 0.6), 1.5, 1.5);
                dc.Pop();
                if (NoInternet || Disconnected)
                {
                    var pen = new Pen(Stroke, 1.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    dc.DrawLine(pen, new Point(Width - 4.5, Height - 6), new Point(Width - 0.8, Height - 2.3));
                    dc.DrawLine(pen, new Point(Width - 0.8, Height - 6), new Point(Width - 4.5, Height - 2.3));
                }
            }
            catch { }
        }
    }
}
