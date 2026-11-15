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

        public static void Invalidate() { lock (_cache) _cache.Clear(); }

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
