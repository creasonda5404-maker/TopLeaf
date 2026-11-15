using System;

namespace TopLeaf.Core
{
    /// <summary>Raw fields of Win32 SYSTEM_POWER_STATUS (GetSystemPowerStatus).</summary>
    public struct PowerRaw
    {
        public byte ACLineStatus;       // 0 offline, 1 online, 255 unknown
        public byte BatteryFlag;        // 1 high, 2 low, 4 critical, 8 charging, 128 no system battery, 255 unknown
        public byte BatteryLifePercent; // 0-100, 255 unknown
        public byte SystemStatusFlag;   // 1 = battery saver on
        public int BatteryLifeTime;     // seconds remaining, -1 unknown
    }

    public enum PowerKind { OnBattery, Charging, PluggedIn, AcOnly, Unknown }

    /// <summary>What the battery indicator shows. A percentage is only ever shown when Windows reports one.</summary>
    public sealed class BatteryView
    {
        public PowerKind Kind;
        public int? Percent;
        public bool Saver, Low, Critical, OnAc;
        public int? MinutesLeft;
        public string Label;       // short text next to the icon, e.g. "74%" (empty when unknown)
        public string Description; // full sentence for the panel and screen readers

        public bool HasBattery { get { return Kind != PowerKind.AcOnly; } }

        public static BatteryView From(PowerRaw r)
        {
            var v = new BatteryView();
            bool noBattery = r.BatteryFlag != 255 && (r.BatteryFlag & 128) != 0;
            v.OnAc = r.ACLineStatus == 1;
            v.Saver = (r.SystemStatusFlag & 1) != 0;
            if (noBattery)
            {
                v.Kind = PowerKind.AcOnly;
                v.Label = "";
                v.Description = "Plugged in (this PC has no battery)";
                return v;
            }
            if (r.BatteryLifePercent <= 100) v.Percent = r.BatteryLifePercent;
            bool charging = r.BatteryFlag != 255 && (r.BatteryFlag & 8) != 0;
            if (charging) v.Kind = PowerKind.Charging;
            else if (r.ACLineStatus == 1) v.Kind = PowerKind.PluggedIn;
            else if (r.ACLineStatus == 0) v.Kind = PowerKind.OnBattery;
            else v.Kind = v.Percent.HasValue ? PowerKind.OnBattery : PowerKind.Unknown;
            if (r.BatteryFlag == 255 && !v.Percent.HasValue) v.Kind = PowerKind.Unknown;

            if (v.Percent.HasValue && v.Kind == PowerKind.OnBattery)
            {
                v.Critical = v.Percent.Value <= 5 || (r.BatteryFlag != 255 && (r.BatteryFlag & 4) != 0);
                v.Low = v.Critical || v.Percent.Value <= 20;
            }
            if (v.Kind == PowerKind.OnBattery && r.BatteryLifeTime > 0) v.MinutesLeft = r.BatteryLifeTime / 60;

            v.Label = v.Percent.HasValue ? v.Percent.Value + "%" : "";
            string pct = v.Percent.HasValue ? v.Percent.Value + "%" : "Battery level unknown";
            switch (v.Kind)
            {
                case PowerKind.Charging: v.Description = pct + ", charging"; break;
                case PowerKind.PluggedIn: v.Description = pct + (v.Percent == 100 ? ", fully charged" : ", plugged in, not charging"); break;
                case PowerKind.OnBattery:
                    v.Description = pct + " on battery";
                    if (v.MinutesLeft.HasValue) v.Description += ", about " + FormatDuration(v.MinutesLeft.Value) + " left";
                    break;
                default: v.Description = "Battery status unavailable"; break;
            }
            if (v.Saver) v.Description += " · Energy saver on";
            return v;
        }

        public static string FormatDuration(int minutes)
        {
            if (minutes < 60) return minutes + " min";
            return (minutes / 60) + " h " + (minutes % 60).ToString("00") + " min";
        }
    }

    public enum NetKind { None, Wifi, Ethernet, Cellular, Other }

    /// <summary>0 none, 1 local network only, 2 captive/constrained, 3 internet (NetworkConnectivityLevel order).</summary>
    public enum Connectivity { None = 0, LocalOnly = 1, Constrained = 2, Internet = 3 }

    public sealed class NetView
    {
        public NetKind Kind;
        public Connectivity Level;
        public int? Bars;          // 0-5 Wi-Fi/cellular bars when Windows provides them
        public string Description;

        public bool Connected { get { return Kind != NetKind.None && Level != Connectivity.None; } }

        public static NetView From(NetKind kind, Connectivity level, int? bars)
        {
            var v = new NetView { Kind = level == Connectivity.None ? NetKind.None : kind, Level = level, Bars = bars };
            if (v.Bars.HasValue) v.Bars = Math.Max(0, Math.Min(5, v.Bars.Value));
            string what = kind == NetKind.Wifi ? "Wi-Fi" : kind == NetKind.Ethernet ? "Ethernet" : kind == NetKind.Cellular ? "Cellular" : "Network";
            if (v.Kind == NetKind.None) v.Description = "Not connected";
            else if (level == Connectivity.Internet) v.Description = what + " · Connected";
            else if (level == Connectivity.Constrained) v.Description = what + " · Sign-in may be required";
            else v.Description = what + " · No internet";
            return v;
        }

        /// <summary>True when the change is worth a gentle TopLeaf notification (lost or regained internet).</summary>
        public static bool IsNotableChange(NetView before, NetView after)
        {
            if (before == null || after == null) return false;
            bool a = before.Level == Connectivity.Internet, b = after.Level == Connectivity.Internet;
            return a != b;
        }
    }

    public sealed class VolumeView
    {
        public bool Available;
        public double Level; // 0..1
        public bool Muted;

        /// <summary>Segoe Fluent Icons glyph: Mute, Volume0..Volume3.</summary>
        public string Glyph
        {
            get
            {
                if (!Available || Muted || Level <= 0.001) return "";
                if (Level < 0.34) return "";
                if (Level < 0.67) return "";
                return "";
            }
        }

        public string Description
        {
            get
            {
                if (!Available) return "No audio output device";
                if (Muted) return "Muted";
                return "Volume " + (int)Math.Round(Level * 100) + "%";
            }
        }
    }

    /// <summary>Battery thresholds that produce a TopLeaf notification, each at most once per discharge.</summary>
    public sealed class BatteryAlerts
    {
        private bool _warned20, _warned10, _wasOnBattery;
        public string Check(BatteryView v)
        {
            if (v == null || !v.HasBattery || !v.Percent.HasValue) return null;
            if (v.Kind != PowerKind.OnBattery)
            {
                string msg = null;
                if (_wasOnBattery && v.Kind == PowerKind.Charging) msg = "Charging · " + v.Percent.Value + "%";
                _warned20 = _warned10 = false; _wasOnBattery = false;
                return msg;
            }
            _wasOnBattery = true;
            int p = v.Percent.Value;
            if (p <= 10 && !_warned10) { _warned10 = _warned20 = true; return "Battery at " + p + "%. Plug in soon."; }
            if (p <= 20 && !_warned20) { _warned20 = true; return "Battery at " + p + "%"; }
            return null;
        }
    }
}
