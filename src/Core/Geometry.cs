using System;
using System.Collections.Generic;
using System.Linq;

namespace TopLeaf.Core
{
    /// <summary>Rectangle in physical (device) pixels of the virtual desktop. Coordinates may be negative.</summary>
    public struct PxRect
    {
        public int L, T, R, B;
        public PxRect(int l, int t, int r, int b) { L = l; T = t; R = r; B = b; }
        public int W { get { return R - L; } }
        public int H { get { return B - T; } }
        public bool IsEmpty { get { return R <= L || B <= T; } }
        public double CenterX { get { return (L + R) / 2.0; } }
        public double CenterY { get { return (T + B) / 2.0; } }
        public bool Intersects(PxRect o) { return L < o.R && R > o.L && T < o.B && B > o.T; }
        public bool Contains(PxRect o) { return o.L >= L && o.R <= R && o.T >= T && o.B <= B; }
        public bool Contains(double x, double y) { return x >= L && x < R && y >= T && y < B; }
        public PxRect Union(PxRect o)
        {
            if (IsEmpty) return o;
            if (o.IsEmpty) return this;
            return new PxRect(Math.Min(L, o.L), Math.Min(T, o.T), Math.Max(R, o.R), Math.Max(B, o.B));
        }
        public PxRect Inflate(int dx, int dy) { return new PxRect(L - dx, T - dy, R + dx, B + dy); }
        public override string ToString() { return "(" + L + "," + T + "," + R + "," + B + ")"; }
    }

    /// <summary>One logical display (an HMONITOR). Physically mirrored screens appear as a single display.</summary>
    public sealed class DisplayInfo
    {
        public string Key;      // stable identifier (monitor device interface path when available)
        public string Name;     // \\.\DISPLAYn
        public PxRect Bounds;
        public PxRect Work;     // usable area (excludes taskbar and app bars)
        public double Scale = 1.0; // DPI / 96
        public bool Primary;
        public override string ToString() { return Name + " " + Bounds + " @" + (int)Math.Round(Scale * 100) + "%"; }
    }

    /// <summary>Pure display math (no Win32, no WPF) so it can be tested with simulated monitor layouts.</summary>
    public static class DisplayLayout
    {
        public static int ToPx(double dip, double scale) { return (int)Math.Round(dip * scale); }

        /// <summary>Which display a point belongs to (nearest by distance if it is in no display).</summary>
        public static DisplayInfo DisplayAt(IList<DisplayInfo> displays, double x, double y)
        {
            DisplayInfo best = null;
            double bestD = double.MaxValue;
            foreach (DisplayInfo d in displays)
            {
                if (d.Bounds.Contains(x, y)) return d;
                double dx = Math.Max(Math.Max(d.Bounds.L - x, 0), x - d.Bounds.R);
                double dy = Math.Max(Math.Max(d.Bounds.T - y, 0), y - d.Bounds.B);
                double dist = dx * dx + dy * dy;
                if (dist < bestD) { bestD = dist; best = d; }
            }
            return best;
        }

        /// <summary>Remove duplicates (mirrored outputs reported with identical bounds) and give each a unique key.</summary>
        public static List<DisplayInfo> Normalize(IEnumerable<DisplayInfo> raw)
        {
            var result = new List<DisplayInfo>();
            var keys = new HashSet<string>();
            foreach (DisplayInfo d in raw)
            {
                if (d.Bounds.IsEmpty) continue;
                if (result.Any(x => x.Bounds.L == d.Bounds.L && x.Bounds.T == d.Bounds.T && x.Bounds.R == d.Bounds.R && x.Bounds.B == d.Bounds.B)) continue;
                string k = string.IsNullOrEmpty(d.Key) ? d.Name : d.Key;
                if (string.IsNullOrEmpty(k)) k = "display@" + d.Bounds;
                string unique = k;
                int n = 2;
                while (keys.Contains(unique)) unique = k + "#" + n++;
                keys.Add(unique);
                d.Key = unique;
                result.Add(d);
            }
            return result;
        }

        /// <summary>Diff of displays by key: which bars to create, remove, or just re-place.</summary>
        public static void Reconcile(IEnumerable<string> existing, IList<DisplayInfo> current,
                                     out List<DisplayInfo> add, out List<string> remove, out List<DisplayInfo> keep)
        {
            var ex = new HashSet<string>(existing);
            add = current.Where(d => !ex.Contains(d.Key)).ToList();
            keep = current.Where(d => ex.Contains(d.Key)).ToList();
            var cur = new HashSet<string>(current.Select(d => d.Key));
            remove = ex.Where(k => !cur.Contains(k)).ToList();
        }
    }
}
