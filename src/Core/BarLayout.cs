using System;
using System.Collections.Generic;

namespace TopLeaf.Core
{
    public enum BarSize { Compact, Standard, Roomy }

    /// <summary>Text colour choice for the bar from the wallpaper's luminance behind it (WCAG contrast comparison).</summary>
    public static class TopLeafTone
    {
        /// <summary>True = dark forest text (light wallpaper); false = cream text (dark wallpaper).</summary>
        public static bool DarkText(double wallpaperLuminance, double tint)
        {
            double l = wallpaperLuminance * (1 - tint) + 0.9 * tint; // the light frost brightens what's behind dark text
            double withDark = (l + 0.05) / (0.017 + 0.05), withLight = (0.91 + 0.05) / (wallpaperLuminance + 0.05);
            return withDark >= withLight;
        }

        /// <summary>WCAG contrast ratio of the chosen text colour against the wallpaper (after the optional tint).</summary>
        public static double Contrast(double wallpaperLuminance, double tint, bool darkText)
        {
            if (darkText)
            {
                double l = wallpaperLuminance * (1 - tint) + 0.9 * tint;
                return (l + 0.05) / (0.017 + 0.05);
            }
            double ld = wallpaperLuminance * (1 - tint) + 0.004 * tint;
            return (0.91 + 0.05) / (ld + 0.05);
        }

        /// <summary>A soft halo behind the glyphs only when plain text would be hard to read (contrast below 4.5:1).</summary>
        public static bool NeedsHalo(double wallpaperLuminance, double tint, bool darkText)
        {
            return Contrast(wallpaperLuminance, tint, darkText) < 4.5;
        }
    }

    /// <summary>Sizes in device-independent pixels (1 DIP = 1/96 inch); converted per display with its own DPI.</summary>
    public sealed class BarMetrics
    {
        public double BandDip;      // height of the slim bar (and the strip reserved at the top of the display)
        public double CapsuleHDip;  // height of the left/right groups (= the bar: content is centred in it)
        public double TopDip;       // gap between the top edge and the groups
        public double EdgeDip = 14; // gap from the left/right screen edges
        public double GapDip = 16;  // minimum gap to the centre islands

        public static BarMetrics For(BarSize s)
        {
            switch (s)
            {
                case BarSize.Compact: return new BarMetrics { BandDip = 28, CapsuleHDip = 28, TopDip = 0 };
                case BarSize.Roomy: return new BarMetrics { BandDip = 34, CapsuleHDip = 34, TopDip = 0 };
                default: return new BarMetrics { BandDip = 30, CapsuleHDip = 30, TopDip = 0 };
            }
        }
    }

    /// <summary>Where the two capsules of one display go, and how much of their content fits.</summary>
    public sealed class ClusterPlan
    {
        public PxRect Band;          // the reserved strip
        public PxRect? Exclusion;    // centre area kept free for HeyClicky / Forest Focus
        public PxRect Left, Right;   // empty when hidden
        public int LeftLevel, RightLevel; // 0 = full content, higher = more compact, == count => hidden
    }

    /// <summary>
    /// Pure layout math for the status bar. The centre of each display belongs to the HeyClicky and Forest Focus
    /// islands; TopLeaf only uses the space to their left and right and never draws over them.
    /// </summary>
    public static class BarLayout
    {
        /// <summary>Half-width kept free around HeyClicky's notch centre when no manual value is set.</summary>
        public const double DefaultHeyClickyHalfDip = 200;

        public static PxRect Band(DisplayInfo d, BarMetrics m)
        {
            return new PxRect(d.Bounds.L, d.Bounds.T, d.Bounds.R, d.Bounds.T + DisplayLayout.ToPx(m.BandDip, d.Scale));
        }

        /// <summary>
        /// The centre exclusion zone for one display, from read-only window rectangles:
        ///  - HeyClicky's notch window: its window is much wider than its visible island (it is mostly transparent),
        ///    so a zone of +/- <paramref name="heyClickyHalfDip"/> around its centre is reserved, clipped to the window;
        ///  - every Forest Focus island window that hangs into the band is reserved in full;
        ///  - a manual half-width (&gt; 0) replaces the automatic HeyClicky zone (Forest Focus windows still count).
        /// Returns null when nothing needs protecting on this display.
        /// </summary>
        public static PxRect? Exclusion(DisplayInfo d, PxRect band, PxRect? heyClickyNotch, IEnumerable<PxRect> forestFocusWindows,
                                        double manualHalfDip, double heyClickyHalfDip = DefaultHeyClickyHalfDip)
        {
            var ex = new PxRect();
            if (manualHalfDip > 0)
            {
                int half = DisplayLayout.ToPx(manualHalfDip, d.Scale);
                int cx = (int)Math.Round(d.Bounds.CenterX);
                ex = new PxRect(cx - half, band.T, cx + half, band.B);
            }
            else if (heyClickyNotch.HasValue && OnDisplayAndInBand(d, band, heyClickyNotch.Value))
            {
                PxRect n = heyClickyNotch.Value;
                int half = DisplayLayout.ToPx(heyClickyHalfDip, d.Scale);
                int l = Math.Max(n.L, (int)Math.Round(n.CenterX) - half);
                int r = Math.Min(n.R, (int)Math.Round(n.CenterX) + half);
                if (r > l) ex = new PxRect(l, band.T, r, band.B);
            }
            if (forestFocusWindows != null)
                foreach (PxRect f in forestFocusWindows)
                    if (OnDisplayAndInBand(d, band, f)) ex = ex.Union(new PxRect(f.L, band.T, f.R, band.B));
            if (ex.IsEmpty) return null;
            return new PxRect(Math.Max(ex.L, d.Bounds.L), ex.T, Math.Min(ex.R, d.Bounds.R), ex.B);
        }

        private static bool OnDisplayAndInBand(DisplayInfo d, PxRect band, PxRect w)
        {
            if (w.IsEmpty) return false;
            if (!d.Bounds.Contains(w.CenterX, Math.Max(w.T, d.Bounds.T) + 1)) return false;
            return w.T < band.B && w.B > band.T;
        }

        /// <summary>
        /// Places the capsules. Each side gets the most detailed content level whose width fits between the screen
        /// edge and the exclusion zone (with a gap). If even the smallest level does not fit, that side is hidden.
        /// </summary>
        public static ClusterPlan Plan(DisplayInfo d, BarMetrics m, PxRect band, PxRect? exclusion,
                                       IList<double> leftWidthsDip, IList<double> rightWidthsDip)
        {
            double s = d.Scale;
            int edge = DisplayLayout.ToPx(m.EdgeDip, s), gap = DisplayLayout.ToPx(m.GapDip, s);
            int h = DisplayLayout.ToPx(m.CapsuleHDip, s);
            int top = band.T + DisplayLayout.ToPx(m.TopDip, s);
            int mid = (int)Math.Round(d.Bounds.CenterX);
            int leftMax = exclusion.HasValue ? exclusion.Value.L - gap : mid - gap / 2;
            int rightMin = exclusion.HasValue ? exclusion.Value.R + gap : mid + gap / 2;
            int leftStart = d.Bounds.L + edge, rightEnd = d.Bounds.R - edge;

            var plan = new ClusterPlan { Band = band, Exclusion = exclusion };
            plan.LeftLevel = leftWidthsDip.Count;
            for (int i = 0; i < leftWidthsDip.Count; i++)
            {
                int w = DisplayLayout.ToPx(leftWidthsDip[i], s);
                if (leftStart + w <= leftMax) { plan.LeftLevel = i; plan.Left = new PxRect(leftStart, top, leftStart + w, top + h); break; }
            }
            plan.RightLevel = rightWidthsDip.Count;
            for (int i = 0; i < rightWidthsDip.Count; i++)
            {
                int w = DisplayLayout.ToPx(rightWidthsDip[i], s);
                if (rightEnd - w >= rightMin) { plan.RightLevel = i; plan.Right = new PxRect(rightEnd - w, top, rightEnd, top + h); break; }
            }
            return plan;
        }

        /// <summary>Typical centre of HeyClicky's island below the top edge, in DIP (its window is much larger than the island).</summary>
        public const double HeyClickyIslandCentreDip = 9;

        /// <summary>
        /// Vertical offset (DIP, 0 or negative) that lifts the bar's text toward the centre line of the islands hanging
        /// from the top of this display, so everything reads as one row. Never lifts by more than 3 DIP, so the text
        /// stays comfortably inside the bar; 0 on displays without islands.
        /// </summary>
        public static double IslandShiftDip(DisplayInfo d, PxRect band, BarMetrics m, PxRect? heyClickyNotch, IEnumerable<PxRect> forestFocus)
        {
            double? centre = null;
            if (forestFocus != null)
                foreach (PxRect f in forestFocus)
                    if (OnDisplayAndInBand(d, band, f) && f.H < band.H * 1.2) { centre = (f.CenterY - band.T) / d.Scale; break; }
            if (!centre.HasValue && heyClickyNotch.HasValue && OnDisplayAndInBand(d, band, heyClickyNotch.Value)) centre = HeyClickyIslandCentreDip;
            if (!centre.HasValue) return 0;
            double mid = m.BandDip / 2;
            double target = Math.Max(centre.Value, mid - 3);
            return Math.Min(0, Math.Round(target - mid, 1));
        }

        /// <summary>Panels and banners drop down from the bar, inside the display, never above the band.</summary>
        public static PxRect DropDown(DisplayInfo d, PxRect band, PxRect anchor, double wDip, double hDip, bool alignRight, double gapDip = 6)
        {
            int w = DisplayLayout.ToPx(wDip, d.Scale), h = DisplayLayout.ToPx(hDip, d.Scale);
            int gap = DisplayLayout.ToPx(gapDip, d.Scale);
            int l = alignRight ? anchor.R - w : anchor.L;
            int t = Math.Max(band.B, anchor.B) + gap;
            int edge = DisplayLayout.ToPx(8, d.Scale);
            if (l + w > d.Bounds.R - edge) l = d.Bounds.R - edge - w;
            if (l < d.Bounds.L + edge) l = d.Bounds.L + edge;
            if (t + h > d.Bounds.B - edge) h = Math.Max(DisplayLayout.ToPx(80, d.Scale), d.Bounds.B - edge - t);
            return new PxRect(l, t, l + w, t + h);
        }

        /// <summary>Top-right banner stack position: below the band at the right edge; slot 0 is the newest.</summary>
        public static PxRect BannerSlot(DisplayInfo d, PxRect band, int slot, double wDip, double hDip, double spacingDip = 8)
        {
            int w = DisplayLayout.ToPx(wDip, d.Scale), h = DisplayLayout.ToPx(hDip, d.Scale);
            int edge = DisplayLayout.ToPx(10, d.Scale), sp = DisplayLayout.ToPx(spacingDip, d.Scale);
            int r = d.Bounds.R - edge;
            int t = band.B + DisplayLayout.ToPx(6, d.Scale) + slot * (h + sp);
            return new PxRect(r - w, t, r, t + h);
        }
    }
}
