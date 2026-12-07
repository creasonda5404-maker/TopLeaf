using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using TopLeaf.Core;

namespace TopLeaf.App
{
    /// <summary>What sits in the centre of the displays right now (read-only window queries, no screen capture).</summary>
    internal sealed class IslandScan
    {
        public PxRect? HeyClickyNotch;
        public IntPtr HeyClickyHwnd;
        public readonly List<PxRect> ForestFocus = new List<PxRect>();
        public readonly List<IntPtr> ForestFocusHwnds = new List<IntPtr>();
        public bool HeyClickyRunning, ForestFocusRunning;

        public List<IntPtr> AllHwnds()
        {
            var l = new List<IntPtr>(ForestFocusHwnds);
            if (HeyClickyHwnd != IntPtr.Zero) l.Add(HeyClickyHwnd);
            return l;
        }

        public string Signature()
        {
            string s = HeyClickyNotch.HasValue ? HeyClickyNotch.Value.ToString() : "-";
            foreach (PxRect r in ForestFocus) s += "|" + r;
            return s;
        }
    }

    internal static class Displays
    {
        private delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, ref Native.RECT r, IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplayDevices(string device, uint devNum, ref DISPLAY_DEVICE dd, uint flags);

        /// <summary>All active logical displays (mirrored outputs collapse into one), physical pixels, per-monitor DPI.</summary>
        public static List<DisplayInfo> Enumerate()
        {
            var raw = new List<DisplayInfo>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr hdc, ref Native.RECT r, IntPtr d) =>
            {
                Native.MONITORINFOEX mi = Native.MonitorInfo(h);
                raw.Add(new DisplayInfo
                {
                    Name = mi.szDevice,
                    Key = StableKey(mi.szDevice),
                    Bounds = new PxRect(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom),
                    Work = new PxRect(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom),
                    Scale = Native.ScaleOf(h),
                    Primary = (mi.dwFlags & 1) != 0,
                });
                return true;
            }, IntPtr.Zero);
            return DisplayLayout.Normalize(raw);
        }

        private static string StableKey(string adapterDevice)
        {
            try
            {
                var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
                for (uint i = 0; EnumDisplayDevices(adapterDevice, i, ref dd, 1 /* EDD_GET_DEVICE_INTERFACE_NAME */); i++)
                {
                    if ((dd.StateFlags & 1) != 0 && !string.IsNullOrEmpty(dd.DeviceID)) return dd.DeviceID;
                    dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
                }
            }
            catch { }
            return adapterDevice;
        }

        // ------------------------------------------------------------------ HeyClicky / Forest Focus (read-only)

        private static HashSet<uint> _heyPids = new HashSet<uint>(), _ffPids = new HashSet<uint>();
        private static DateTime _pidsAt = DateTime.MinValue;

        private static void RefreshPids()
        {
            if ((DateTime.UtcNow - _pidsAt).TotalSeconds < 5) return;
            _pidsAt = DateTime.UtcNow;
            _heyPids = Pids("HeyClicky");
            _ffPids = Pids("ForestFocus");
        }

        private static HashSet<uint> Pids(string name)
        {
            var s = new HashSet<uint>();
            try { foreach (Process p in Process.GetProcessesByName(name)) { s.Add((uint)p.Id); p.Dispose(); } } catch { }
            return s;
        }

        /// <summary>
        /// Finds HeyClicky's notch window (title contains "Notch"), Forest Focus's island windows (title starts with
        /// "Forest Focus|") and Friday's island (Screen Guide, title starts with "Friday|"). Only window rectangles are
        /// read; nothing in those apps is touched.
        /// </summary>
        public static IslandScan ScanIslands()
        {
            RefreshPids();
            var scan = new IslandScan { HeyClickyRunning = _heyPids.Count > 0, ForestFocusRunning = _ffPids.Count > 0 };
            Native.EnumWindows((h, l) =>
            {
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                bool hey = _heyPids.Contains(pid), ff = _ffPids.Contains(pid);
                if (!Native.IsWindowVisible(h)) return true;
                string t = Native.Title(h);
                bool friday = t.StartsWith("Friday|", StringComparison.Ordinal);
                if (!hey && !ff && !friday) return true;
                Native.RECT r;
                if (!Native.GetWindowRect(h, out r)) return true;
                var pr = new PxRect(r.Left, r.Top, r.Right, r.Bottom);
                if (pr.IsEmpty) return true;
                if (hey && !scan.HeyClickyNotch.HasValue && t.IndexOf("Notch", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    scan.HeyClickyNotch = pr; scan.HeyClickyHwnd = h;
                }
                else if ((ff && t.StartsWith("Forest Focus|", StringComparison.Ordinal)) || friday)
                {
                    scan.ForestFocus.Add(pr); scan.ForestFocusHwnds.Add(h);
                }
                return true;
            }, IntPtr.Zero);
            return scan;
        }

        // ------------------------------------------------------------------ fullscreen apps, per display

        /// <summary>
        /// The display on which the foreground window covers the whole monitor (fullscreen game or video), or null.
        /// Shell windows, TopLeaf, HeyClicky and Forest Focus are ignored.
        /// </summary>
        public static string FullscreenDisplayName(int ownPid)
        {
            try
            {
                IntPtr fg = Native.GetForegroundWindow();
                if (fg == IntPtr.Zero) return null;
                uint pid;
                Native.GetWindowThreadProcessId(fg, out pid);
                if (pid == ownPid || _heyPids.Contains(pid) || _ffPids.Contains(pid)) return null;
                string c = Native.ClassOf(fg);
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" || c == "Windows.UI.Core.CoreWindow" || c == "XamlExplorerHostIslandWindow") return null;
                Native.RECT r;
                if (!Native.GetWindowRect(fg, out r)) return null;
                IntPtr mon = Native.MonitorFromWindow(fg, Native.MONITOR_DEFAULTTONEAREST);
                Native.MONITORINFOEX mi = Native.MonitorInfo(mon);
                bool covers = r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top && r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom;
                if (!covers) return null;
                bool maximized = (Native.GetWindowLong(fg, Native.GWL_STYLE) & 0x01000000) != 0;
                bool workIsWholeMonitor = mi.rcWork.Left == mi.rcMonitor.Left && mi.rcWork.Top == mi.rcMonitor.Top && mi.rcWork.Right == mi.rcMonitor.Right && mi.rcWork.Bottom == mi.rcMonitor.Bottom;
                if (maximized && workIsWholeMonitor) return null; // maximized + auto-hide taskbar is not "fullscreen"
                return mi.szDevice;
            }
            catch { return null; }
        }
    }
}
