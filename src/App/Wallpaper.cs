using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using TopLeaf.Core;

namespace TopLeaf.App
{
    /// <summary>
    /// Decides whether the bar on a display should use dark text (light wallpaper) or light text (dark wallpaper).
    /// Reads only the wallpaper SETTING through Windows' documented IDesktopWallpaper API and samples the top of the
    /// wallpaper image file. It never captures the screen and never changes the wallpaper.
    /// </summary>
    internal static class Wallpaper
    {
        [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")] private class DesktopWallpaperCo { }

        [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDesktopWallpaper
        {
            void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorId, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper); // not used
            [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorId);
            [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
            uint GetMonitorDevicePathCount();
            Native.RECT GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorId);
            void SetBackgroundColor(uint color); // not used
            uint GetBackgroundColor();
        }

        private static readonly Dictionary<string, double> _cache = new Dictionary<string, double>();
        private static readonly Dictionary<string, Color[]> _strips = new Dictionary<string, Color[]>();   // top-strip colours, 96 columns

        public static void Invalidate() { lock (_cache) { _cache.Clear(); _strips.Clear(); } }

        /// <summary>
        /// Average wallpaper colour behind the top strip between x0 and x1 (fractions of the display width), or null if
        /// unknown. Used by "Adaptive colour" so each side of the bar picks its own readable, contrasting colour.
        /// </summary>
        public static Color? TopColor(DisplayInfo d, double x0, double x1)
        {
            try
            {
                var dw = (IDesktopWallpaper)new DesktopWallpaperCo();
                try
                {
                    string id = null;
                    uint n = dw.GetMonitorDevicePathCount();
                    for (uint i = 0; i < n; i++)
                    {
                        string m = dw.GetMonitorDevicePathAt(i);
                        Native.RECT r;
                        try { r = dw.GetMonitorRECT(m); } catch { continue; }
                        if (r.Left == d.Bounds.L && r.Top == d.Bounds.T && r.Right == d.Bounds.R && r.Bottom == d.Bounds.B) { id = m; break; }
                    }
                    string path = null;
                    try { path = dw.GetWallpaper(id); } catch { }
                    if (string.IsNullOrEmpty(path) || !File.Exists(path))
                    {
                        uint c = dw.GetBackgroundColor();
                        return Color.FromArgb((int)(c & 0xFF), (int)((c >> 8) & 0xFF), (int)((c >> 16) & 0xFF));
                    }
                    string key = path + "|" + File.GetLastWriteTimeUtc(path).Ticks + "|" + d.Bounds.W + "x" + d.Bounds.H;
                    Color[] strip;
                    lock (_cache) _strips.TryGetValue(key, out strip);
                    if (strip == null) { strip = SampleStrip(path, d.Bounds.W, d.Bounds.H); lock (_cache) _strips[key] = strip; }
                    int a = Math.Max(0, Math.Min(strip.Length - 1, (int)Math.Floor(x0 * strip.Length)));
                    int b = Math.Max(a + 1, Math.Min(strip.Length, (int)Math.Ceiling(x1 * strip.Length)));
                    double sr = 0, sg = 0, sb = 0;
                    for (int i = a; i < b; i++) { sr += strip[i].R; sg += strip[i].G; sb += strip[i].B; }
                    int k = b - a;
                    return Color.FromArgb((int)(sr / k), (int)(sg / k), (int)(sb / k));
                }
                finally { Marshal.ReleaseComObject(dw); }
            }
            catch { return null; }
        }

        /// <summary>
        /// Average colour actually on screen in a small area of the bar strip (physical px) - works with live / animated
        /// wallpapers (Lively, Wallpaper Engine) that the wallpaper setting can't describe. Only reads a few hundred
        /// pixels beside TopLeaf's own content; nothing is stored.
        /// </summary>
        public static Color? ScreenColor(params int[][] rects)
        {
            try
            {
                long r = 0, g = 0, b = 0, n = 0;
                foreach (int[] q in rects)
                {
                    int w = q[2] - q[0], h = q[3] - q[1];
                    if (w < 4 || h < 2) continue;
                    using (var bmp = new Bitmap(w, h))
                    {
                        using (Graphics gr = Graphics.FromImage(bmp)) gr.CopyFromScreen(q[0], q[1], 0, 0, new Size(w, h));
                        for (int y = 0; y < h; y += 2)
                            for (int x = 0; x < w; x += 3)
                            {
                                Color c = bmp.GetPixel(x, y);
                                r += c.R; g += c.G; b += c.B; n++;
                            }
                    }
                }
                if (n == 0) return null;
                return Color.FromArgb((int)(r / n), (int)(g / n), (int)(b / n));
            }
            catch { return null; }
        }

        /// <summary>Average colour of each of 96 columns of the image region that "Fill" puts behind the top ~5%.</summary>
        private static Color[] SampleStrip(string path, int dispW, int dispH)
        {
            using (var img = Image.FromFile(path))
            {
                // the visible part of the image under Fill, then its top 5 %
                double scale = Math.Max(dispW / (double)img.Width, dispH / (double)img.Height);
                double visW = dispW / scale, visH = dispH / scale;
                var src = new RectangleF((float)((img.Width - visW) / 2), (float)((img.Height - visH) / 2), (float)visW, (float)(visH * 0.05));
                using (var small = new Bitmap(96, 4))
                {
                    using (Graphics g = Graphics.FromImage(small))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                        g.DrawImage(img, new Rectangle(0, 0, 96, 4), src, GraphicsUnit.Pixel);
                    }
                    var cols = new Color[96];
                    for (int x = 0; x < 96; x++)
                    {
                        int r = 0, gg = 0, b = 0;
                        for (int y = 0; y < 4; y++) { Color c = small.GetPixel(x, y); r += c.R; gg += c.G; b += c.B; }
                        cols[x] = Color.FromArgb(r / 4, gg / 4, b / 4);
                    }
                    return cols;
                }
            }
        }

        /// <summary>Relative luminance (0..1) of the wallpaper behind the top strip of <paramref name="d"/>, or null if unknown.</summary>
        public static double? TopLuminance(DisplayInfo d)
        {
            try
            {
                var dw = (IDesktopWallpaper)new DesktopWallpaperCo();
                try
                {
                    string id = null;
                    uint n = dw.GetMonitorDevicePathCount();
                    for (uint i = 0; i < n; i++)
                    {
                        string m = dw.GetMonitorDevicePathAt(i);
                        Native.RECT r;
                        try { r = dw.GetMonitorRECT(m); } catch { continue; }
                        if (r.Left == d.Bounds.L && r.Top == d.Bounds.T && r.Right == d.Bounds.R && r.Bottom == d.Bounds.B) { id = m; break; }
                    }
                    string path = null;
                    try { path = dw.GetWallpaper(id); } catch { }
                    if (string.IsNullOrEmpty(path) || !File.Exists(path))
                    {
                        uint c = dw.GetBackgroundColor(); // COLORREF 0x00BBGGRR
                        return Lum((int)(c & 0xFF), (int)((c >> 8) & 0xFF), (int)((c >> 16) & 0xFF));
                    }
                    string key = path + "|" + File.GetLastWriteTimeUtc(path).Ticks + "|" + d.Bounds.W + "x" + d.Bounds.H;
                    lock (_cache) { double v; if (_cache.TryGetValue(key, out v)) return v; }
                    double l = SampleTop(path, d.Bounds.W, d.Bounds.H);
                    lock (_cache) _cache[key] = l;
                    return l;
                }
                finally { Marshal.ReleaseComObject(dw); }
            }
            catch { return null; }
        }

        /// <summary>Average luminance of the image region that "Fill" places behind the top ~5% of a w x h display.</summary>
        private static double SampleTop(string path, int dispW, int dispH)
        {
            using (var img = Image.FromFile(path))
            using (var small = new Bitmap(96, Math.Max(8, (int)(96.0 * img.Height / img.Width))))
            {
                using (Graphics g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                    g.DrawImage(img, 0, 0, small.Width, small.Height);
                }
                // Fill: the image is scaled to cover the display and centred; work out which rows land in the top strip.
                double scale = Math.Max(dispW / (double)small.Width, dispH / (double)small.Height);
                double visibleH = dispH / scale;
                double top = (small.Height - visibleH) / 2;
                int y0 = Math.Max(0, (int)top), y1 = Math.Min(small.Height, (int)Math.Ceiling(top + visibleH * 0.05) + 1);
                double sum = 0; int count = 0;
                for (int y = y0; y < y1; y++)
                    for (int x = 0; x < small.Width; x++)
                    {
                        Color c = small.GetPixel(x, y);
                        sum += Lum(c.R, c.G, c.B); count++;
                    }
                return count == 0 ? 0.5 : sum / count;
            }
        }

        private static double Lum(int r, int g, int b)
        {
            Func<int, double> lin = v => { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); };
            return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b);
        }
    }
}
