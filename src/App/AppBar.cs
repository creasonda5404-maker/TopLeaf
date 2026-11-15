using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using TopLeaf.Core;

namespace TopLeaf.App
{
    /// <summary>
    /// Reserves a strip at the top of one display with the documented Windows "application desktop toolbar" API
    /// (SHAppBarMessage), exactly like the taskbar does. Maximized windows then stop below TopLeaf instead of under it.
    /// Removing the app bar (on exit, crash handler, or when the option is switched off) gives the space back.
    /// </summary>
    internal sealed class AppBar : IDisposable
    {
        private static readonly uint CallbackMsg = Native.RegisterWindowMessage("TopLeaf.AppBar.v1");
        private readonly IntPtr _hwnd;
        private readonly HwndSource _src;
        private bool _registered;
        public PxRect Reserved { get; private set; }
        public bool FullscreenApp { get; private set; }
        public event Action PositionChanged;
        public event Action<bool> FullscreenChanged;

        public AppBar(IntPtr hwnd)
        {
            _hwnd = hwnd;
            _src = HwndSource.FromHwnd(hwnd);
            if (_src != null) _src.AddHook(Hook);
        }

        public bool Registered { get { return _registered; } }

        private Native.APPBARDATA Data()
        {
            return new Native.APPBARDATA { cbSize = Marshal.SizeOf(typeof(Native.APPBARDATA)), hWnd = _hwnd, uCallbackMessage = CallbackMsg, uEdge = Native.ABE_TOP };
        }

        /// <summary>Registers (once) and reserves <paramref name="heightPx"/> at the top of <paramref name="monitor"/>. Returns the granted strip.</summary>
        public PxRect Reserve(PxRect monitor, int heightPx)
        {
            Native.APPBARDATA d = Data();
            if (!_registered)
            {
                if (Native.SHAppBarMessage(Native.ABM_NEW, ref d) == IntPtr.Zero) return new PxRect();
                _registered = true;
                AllBars.Track(this);
            }
            d.rc = new Native.RECT { Left = monitor.L, Top = monitor.T, Right = monitor.R, Bottom = monitor.T + heightPx };
            Native.SHAppBarMessage(Native.ABM_QUERYPOS, ref d);
            // The system may move our top edge down (e.g. below another top app bar); keep our height from there.
            d.rc.Bottom = d.rc.Top + heightPx;
            Native.SHAppBarMessage(Native.ABM_SETPOS, ref d);
            Reserved = new PxRect(d.rc.Left, d.rc.Top, d.rc.Right, d.rc.Bottom);
            return Reserved;
        }

        public void Release()
        {
            if (!_registered) return;
            Native.APPBARDATA d = Data();
            try { Native.SHAppBarMessage(Native.ABM_REMOVE, ref d); } catch { }
            _registered = false;
            Reserved = new PxRect();
            AllBars.Untrack(this);
        }

        private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (!_registered) return IntPtr.Zero;
            if (msg == CallbackMsg)
            {
                int code = wParam.ToInt32();
                if (code == Native.ABN_POSCHANGED && PositionChanged != null) PositionChanged();
                else if (code == Native.ABN_FULLSCREENAPP)
                {
                    FullscreenApp = lParam != IntPtr.Zero;
                    if (FullscreenChanged != null) FullscreenChanged(FullscreenApp);
                }
                handled = true;
            }
            else if (msg == Native.WM_ACTIVATE)
            {
                Native.APPBARDATA d = Data();
                Native.SHAppBarMessage(Native.ABM_ACTIVATE, ref d);
            }
            else if (msg == Native.WM_WINDOWPOSCHANGED)
            {
                Native.APPBARDATA d = Data();
                Native.SHAppBarMessage(Native.ABM_WINDOWPOSCHANGED, ref d);
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            Release();
            if (_src != null) _src.RemoveHook(Hook);
        }

        /// <summary>Every registered bar, so the crash handler can give all reserved space back.</summary>
        internal static class AllBars
        {
            private static readonly System.Collections.Generic.List<AppBar> _bars = new System.Collections.Generic.List<AppBar>();
            public static void Track(AppBar b) { lock (_bars) if (!_bars.Contains(b)) _bars.Add(b); }
            public static void Untrack(AppBar b) { lock (_bars) _bars.Remove(b); }
            public static void ReleaseAll()
            {
                AppBar[] copy;
                lock (_bars) copy = _bars.ToArray();
                foreach (AppBar b in copy) { try { b.Release(); } catch { } }
            }
        }
    }
}
