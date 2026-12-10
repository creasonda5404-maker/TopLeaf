using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace TopLeaf.App
{
    /// <summary>
    /// The "Inverted" look: every pixel of the bar's text and icons shows the exact opposite colour of what is behind
    /// it, updated about 60 times a second. A click-through window shaped like the glyphs holds a Windows magnifier
    /// control (Magnification API, the same one the Windows Magnifier uses) at 1x with a colour-invert matrix; it
    /// leaves TopLeaf's own windows out of what it shows, so it sees the wallpaper or app behind the bar.
    /// Nothing is captured to memory or disk and no other process is touched.
    /// </summary>
    internal sealed class Lens : IDisposable
    {
        private static bool _magOk, _magTried;
        private static WndProc _proc;            // kept alive for the window class
        private static readonly List<Lens> All = new List<Lens>();
        private static DispatcherTimer _tick;
        /// <summary>For the status file: how many lenses are showing, or why there are none.</summary>
        public static string Info { get { int n = 0; foreach (Lens l in All) if (l._shown) n++; return _why ?? (n + "/" + All.Count + " shown"); } }
        private static string _why;

        private readonly IntPtr _host, _mag;
        private Native.RECT _src;
        private bool _shown, _disposed;
        public IntPtr Host { get { return _host; } }

        private Lens(IntPtr host, IntPtr mag) { _host = host; _mag = mag; }

        /// <summary>A new lens, or null when Windows has no magnifier (then the bar keeps its normal colours).</summary>
        public static Lens Create()
        {
            if (!Init()) return null;
            IntPtr hInst = GetModuleHandle(null);
            IntPtr host = CreateWindowEx(WS_EX_LAYERED | WS_EX_TRANSPARENT | Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE,
                ClassName, "TopLeaf|lens", WS_POPUP, -32000, -32000, 1, 1, IntPtr.Zero, IntPtr.Zero, hInst, IntPtr.Zero);
            if (host == IntPtr.Zero) { _why = "host window failed (" + Marshal.GetLastWin32Error() + ")"; return null; }
            SetLayeredWindowAttributes(host, 0, 255, LWA_ALPHA);
            IntPtr mag = CreateWindowEx(0, "Magnifier", "TopLeafLens", WS_CHILD | WS_VISIBLE, 0, 0, 1, 1, host, IntPtr.Zero, hInst, IntPtr.Zero);
            if (mag == IntPtr.Zero) { _why = "magnifier window failed (" + Marshal.GetLastWin32Error() + ")"; DestroyWindow(host); return null; }
            _why = null;
            var t = new MAGTRANSFORM { v = new float[9] };
            t.v[0] = 1; t.v[4] = 1; t.v[8] = 1;
            MagSetWindowTransform(mag, ref t);
            var e = new MAGCOLOREFFECT { v = new float[25] };
            // A pushed inverse: plain 1 - in turns a mid-tone wallpaper (pink, sky, skin) into an equally mid-tone, washed-out
            // colour. Each channel is inverted with extra contrast (S) and then the whole colour is pushed away from the
            // brightness behind it (K): out = A - S*in - K*luma(in), clamped. Light behind gives near-black, dark gives
            // near-white, a colour gives its deep (or bright) complement; only a dead-grey 50% background stays grey.
            // Row = input channel, column = output channel, row 4 = constant.
            const float S = 1.6f, K = 3f, A = 0.5f + 0.5f * S + 0.5f * K;
            float[] luma = { 0.2126f, 0.7152f, 0.0722f };
            for (int i = 0; i < 3; i++)
            {
                for (int o = 0; o < 3; o++) e.v[i * 5 + o] = -K * luma[i] - (i == o ? S : 0f);
                e.v[20 + i] = A;
            }
            e.v[18] = 1; e.v[24] = 1;
            MagSetColorEffect(mag, ref e);
            var l = new Lens(host, mag);
            All.Add(l);
            return l;
        }

        /// <summary>Windows TopLeaf itself owns, which every lens must look through (else it would invert itself).</summary>
        public void Exclude(IList<IntPtr> windows)
        {
            if (_disposed) return;
            var list = new List<IntPtr>();
            foreach (IntPtr h in windows) if (h != IntPtr.Zero && !list.Contains(h)) list.Add(h);
            foreach (Lens l in All) if (!list.Contains(l._host)) list.Add(l._host);
            IntPtr[] a = list.ToArray();
            MagSetWindowFilterList(_mag, MW_FILTERMODE_EXCLUDE, a.Length, a);
        }

        /// <summary>Covers the screen rectangle r, shaped by the given rows of glyph pixels (window coordinates).</summary>
        public void Show(Native.RECT r, List<int[]> runs)
        {
            if (_disposed) return;
            int w = Math.Max(1, r.Right - r.Left), h = Math.Max(1, r.Bottom - r.Top);
            _src = r;
            Native.SetWindowPos(_host, Native.HWND_TOPMOST, r.Left, r.Top, w, h, Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
            Native.SetWindowPos(_mag, IntPtr.Zero, 0, 0, w, h, Native.SWP_NOACTIVATE | Native.SWP_NOZORDER);
            SetWindowRgn(_host, Region(runs), true);  // the system owns the region from here on
            if (!_shown) { ShowWindow(_host, SW_SHOWNOACTIVATE); _shown = true; }
            Pump();
            EnsureTicking();
        }

        public void Hide()
        {
            if (!_shown || _disposed) return;
            ShowWindow(_host, SW_HIDE);
            _shown = false;
        }

        private void Pump()
        {
            MagSetWindowSource(_mag, _src);
            InvalidateRect(_mag, IntPtr.Zero, true);
        }

        private static void EnsureTicking()
        {
            if (_tick == null)
            {
                _tick = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
                _tick.Tick += (s, e) =>
                {
                    bool any = false;
                    foreach (Lens l in All) if (l._shown && !l._disposed) { l.Pump(); any = true; }
                    if (!any) _tick.Stop();
                };
            }
            if (!_tick.IsEnabled) _tick.Start();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            All.Remove(this);
            try { DestroyWindow(_host); } catch { }
        }

        /// <summary>One region from horizontal runs {y, x0, x1} (x1 exclusive).</summary>
        private static IntPtr Region(List<int[]> runs)
        {
            int n = runs == null ? 0 : runs.Count;
            if (n == 0) return CreateRectRgn(0, 0, 0, 0);
            int hdr = 32, size = hdr + n * 16;
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                int l = int.MaxValue, t = int.MaxValue, r = int.MinValue, b = int.MinValue;
                for (int i = 0; i < n; i++)
                {
                    int[] q = runs[i];
                    int off = hdr + i * 16;
                    Marshal.WriteInt32(buf, off, q[1]); Marshal.WriteInt32(buf, off + 4, q[0]);
                    Marshal.WriteInt32(buf, off + 8, q[2]); Marshal.WriteInt32(buf, off + 12, q[0] + 1);
                    l = Math.Min(l, q[1]); t = Math.Min(t, q[0]); r = Math.Max(r, q[2]); b = Math.Max(b, q[0] + 1);
                }
                Marshal.WriteInt32(buf, 0, 32);          // dwSize
                Marshal.WriteInt32(buf, 4, 1);           // RDH_RECTANGLES
                Marshal.WriteInt32(buf, 8, n);           // nCount
                Marshal.WriteInt32(buf, 12, n * 16);     // nRgnSize
                Marshal.WriteInt32(buf, 16, l); Marshal.WriteInt32(buf, 20, t); Marshal.WriteInt32(buf, 24, r); Marshal.WriteInt32(buf, 28, b);
                IntPtr rgn = ExtCreateRegion(IntPtr.Zero, size, buf);
                return rgn != IntPtr.Zero ? rgn : CreateRectRgn(0, 0, 0, 0);
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        private const string ClassName = "TopLeafLensHost";

        private static bool Init()
        {
            if (_magTried) return _magOk;
            _magTried = true;
            try
            {
                if (!MagInitialize()) { _why = "MagInitialize failed"; return false; }
                _proc = DefWindowProc;
                var wc = new WNDCLASSEX { cbSize = Marshal.SizeOf(typeof(WNDCLASSEX)), lpfnWndProc = _proc, hInstance = GetModuleHandle(null), lpszClassName = ClassName };
                if (RegisterClassEx(ref wc) == 0) { _why = "RegisterClassEx failed (" + Marshal.GetLastWin32Error() + ")"; return false; }
                _magOk = true;
            }
            catch (Exception ex) { _magOk = false; _why = ex.GetType().Name + ": " + ex.Message; }
            return _magOk;
        }

        // ------------------------------------------------------------------ Win32

        private const int WS_POPUP = unchecked((int)0x80000000), WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000;
        private const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20;
        private const int LWA_ALPHA = 2, SW_HIDE = 0, SW_SHOWNOACTIVATE = 4, MW_FILTERMODE_EXCLUDE = 0;

        private delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WNDCLASSEX
        {
            public int cbSize; public uint style; public WndProc lpfnWndProc; public int cbClsExtra, cbWndExtra;
            public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string lpszMenuName, lpszClassName; public IntPtr hIconSm;
        }

        [StructLayout(LayoutKind.Sequential)] private struct MAGTRANSFORM { [MarshalAs(UnmanagedType.ByValArray, SizeConst = 9)] public float[] v; }
        [StructLayout(LayoutKind.Sequential)] private struct MAGCOLOREFFECT { [MarshalAs(UnmanagedType.ByValArray, SizeConst = 25)] public float[] v; }

        [DllImport("Magnification.dll")] private static extern bool MagInitialize();
        [DllImport("Magnification.dll")] private static extern bool MagSetWindowSource(IntPtr h, Native.RECT r);
        [DllImport("Magnification.dll")] private static extern bool MagSetWindowTransform(IntPtr h, ref MAGTRANSFORM t);
        [DllImport("Magnification.dll")] private static extern bool MagSetColorEffect(IntPtr h, ref MAGCOLOREFFECT e);
        [DllImport("Magnification.dll")] private static extern bool MagSetWindowFilterList(IntPtr h, int mode, int count, IntPtr[] list);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowEx(int ex, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, int flags);
        [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
        [DllImport("user32.dll")] private static extern bool InvalidateRect(IntPtr h, IntPtr r, bool erase);
        [DllImport("gdi32.dll")] private static extern IntPtr ExtCreateRegion(IntPtr xform, int count, IntPtr data);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string name);
    }
}
