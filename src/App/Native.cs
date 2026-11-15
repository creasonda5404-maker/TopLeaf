using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace TopLeaf.App
{
    /// <summary>
    /// Win32 declarations. Everything here either reads public window/system state or acts on TopLeaf's own windows.
    /// No hooks, no injection, nothing that modifies another process.
    /// </summary>
    internal static class Native
    {
        public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x00000080, WS_EX_NOACTIVATE = 0x08000000, WS_EX_APPWINDOW = 0x00040000, WS_EX_TOPMOST = 0x8;
        public const int WM_MOUSEACTIVATE = 0x0021, MA_NOACTIVATE = 3, WM_DPICHANGED = 0x02E0, WM_DISPLAYCHANGE = 0x007E;
        public const int WM_ACTIVATE = 0x0006, WM_WINDOWPOSCHANGED = 0x0047;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1), HWND_NOTOPMOST = new IntPtr(-2);
        public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;
        public const uint MONITOR_DEFAULTTONEAREST = 2;
        public const uint GW_HWNDNEXT = 2;

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
            public int BatteryLifeTime, BatteryFullLifeTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct APPBARDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public uint uCallbackMessage;
            public uint uEdge;
            public RECT rc;
            public IntPtr lParam;
        }
        public const uint ABM_NEW = 0, ABM_REMOVE = 1, ABM_QUERYPOS = 2, ABM_SETPOS = 3, ABM_ACTIVATE = 6, ABM_WINDOWPOSCHANGED = 9;
        public const uint ABE_TOP = 1;
        public const int ABN_STATECHANGE = 0, ABN_POSCHANGED = 1, ABN_FULLSCREENAPP = 2;

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLong")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr hMon, ref MONITORINFOEX mi);
        [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr hMon, int type, out uint dpiX, out uint dpiY);
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);
        [DllImport("shell32.dll")] public static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string s);
        [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk); // used ONLY for the mouse buttons (1, 2)
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern IntPtr GetTopWindow(IntPtr parent);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        public delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);

        public static IntPtr MonitorAt(int x, int y)
        {
            var p = new POINT { X = x, Y = y };
            return MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST);
        }

        public static MONITORINFOEX MonitorInfo(IntPtr hMon)
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf(typeof(MONITORINFOEX)) };
            GetMonitorInfo(hMon, ref mi);
            return mi;
        }

        public static double ScaleOf(IntPtr hMon)
        {
            try { uint dx, dy; if (GetDpiForMonitor(hMon, 0, out dx, out dy) == 0 && dx > 0) return dx / 96.0; }
            catch { }
            return 1.0;
        }

        /// <summary>Raw SHQueryUserNotificationState (0 on failure). 2 busy, 3 D3D fullscreen, 4 presentation, 5 accepts, 6 quiet time.</summary>
        public static int NotificationState()
        {
            try { int s; return SHQueryUserNotificationState(out s) == 0 ? s : 0; } catch { return 0; }
        }

        public static string Title(IntPtr h)
        {
            var sb = new StringBuilder(160);
            GetWindowText(h, sb, 160);
            return sb.ToString();
        }

        public static string ClassOf(IntPtr h)
        {
            var sb = new StringBuilder(80);
            GetClassName(h, sb, 80);
            return sb.ToString();
        }

        /// <summary>True if the left or right mouse button is currently down (used to close a panel on an outside click).</summary>
        public static bool MouseButtonDown()
        {
            return (GetAsyncKeyState(1) & 0x8000) != 0 || (GetAsyncKeyState(2) & 0x8000) != 0;
        }

        /// <summary>The hwnd among <paramref name="candidates"/> that is lowest in the z-order (TopLeaf goes just beneath it).</summary>
        public static IntPtr LowestInZOrder(ICollection<IntPtr> candidates)
        {
            if (candidates == null || candidates.Count == 0) return IntPtr.Zero;
            var set = new HashSet<IntPtr>(candidates);
            IntPtr last = IntPtr.Zero;
            int guard = 0;
            for (IntPtr h = GetTopWindow(IntPtr.Zero); h != IntPtr.Zero && guard < 5000; h = GetWindow(h, GW_HWNDNEXT), guard++)
            {
                if (set.Contains(h)) last = h;
                if ((GetWindowLong(h, GWL_EXSTYLE) & WS_EX_TOPMOST) == 0) break; // only the topmost band matters
            }
            return last;
        }
    }
}
