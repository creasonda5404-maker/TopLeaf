using System;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TopLeaf.Core;

namespace TopLeaf.App
{
    /// <summary>Battery via the documented GetSystemPowerStatus API. Nothing is estimated or invented.</summary>
    internal static class PowerReader
    {
        public static BatteryView Read()
        {
            Native.SYSTEM_POWER_STATUS s;
            if (!Native.GetSystemPowerStatus(out s))
                return BatteryView.From(new PowerRaw { ACLineStatus = 255, BatteryFlag = 255, BatteryLifePercent = 255, BatteryLifeTime = -1 });
            return BatteryView.From(new PowerRaw
            {
                ACLineStatus = s.ACLineStatus, BatteryFlag = s.BatteryFlag, BatteryLifePercent = s.BatteryLifePercent,
                SystemStatusFlag = s.SystemStatusFlag, BatteryLifeTime = s.BatteryLifeTime
            });
        }
    }

    /// <summary>
    /// Connection type and internet reachability. Uses Windows' NetworkInformation (connectivity level and signal bars)
    /// when available, else the .NET interface list. It never reads Wi-Fi network names, so no location permission
    /// is needed or requested.
    /// </summary>
    internal static class NetReader
    {
        private static bool _winrtFailed;

        public static NetView Read()
        {
            if (!_winrtFailed)
            {
                try { return ReadWinRt(); }
                catch { _winrtFailed = true; }
            }
            return ReadFallback();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static NetView ReadWinRt()
        {
            var p = Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile();
            if (p == null) return NetView.From(PrimaryKind(), Connectivity.None, null);
            var level = (Connectivity)(int)p.GetNetworkConnectivityLevel();
            NetKind kind = p.IsWlanConnectionProfile ? NetKind.Wifi : p.IsWwanConnectionProfile ? NetKind.Cellular : PrimaryKind();
            int? bars = null;
            if (kind == NetKind.Wifi || kind == NetKind.Cellular)
            {
                byte? b = p.GetSignalBars();
                if (b.HasValue) bars = b.Value;
            }
            return NetView.From(kind, level, bars);
        }

        private static NetKind PrimaryKind()
        {
            try
            {
                foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up) continue;
                    bool hasGateway = n.GetIPProperties().GatewayAddresses.Any(g => g.Address != null && !g.Address.ToString().StartsWith("0.0.0.0"));
                    if (!hasGateway) continue;
                    if (n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) return NetKind.Wifi;
                    if (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet) return NetKind.Ethernet;
                }
            }
            catch { }
            return NetKind.Other;
        }

        private static NetView ReadFallback()
        {
            bool up = false;
            try { up = NetworkInterface.GetIsNetworkAvailable(); } catch { }
            NetKind k = PrimaryKind();
            return NetView.From(k, up && k != NetKind.Other ? Connectivity.Internet : up ? Connectivity.LocalOnly : Connectivity.None, null);
        }
    }

    /// <summary>Master volume of the default playback device through the documented Core Audio COM API.</summary>
    internal sealed class VolumeReader
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumeratorCo { }

        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        }

        [Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int GetChannelCount(out uint count);
            [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
            [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
            [PreserveSig] int GetMasterVolumeLevel(out float db);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
            [PreserveSig] int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
            [PreserveSig] int GetChannelVolumeLevel(uint ch, out float db);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }

        private IAudioEndpointVolume _ep;
        private DateTime _retryAt = DateTime.MinValue;
        private static Guid _ctx = new Guid("7B6E1E5A-2C1B-4A44-9C5F-5E1A6F0C9A11");

        private bool Ensure()
        {
            if (_ep != null) return true;
            if (DateTime.UtcNow < _retryAt) return false;
            try
            {
                var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCo();
                IMMDevice dev;
                if (en.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out dev) != 0 || dev == null) throw new InvalidOperationException("no device");
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                object o;
                if (dev.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out o) != 0) throw new InvalidOperationException("activate");
                _ep = (IAudioEndpointVolume)o;
                return true;
            }
            catch { _ep = null; _retryAt = DateTime.UtcNow.AddSeconds(10); return false; }
        }

        private int _sinceRefresh;

        public VolumeView Read()
        {
            // Re-acquire the default device every ~10 reads so switching speakers/headphones is picked up.
            if (++_sinceRefresh > 10) { _sinceRefresh = 0; Reset(); }
            var v = new VolumeView();
            if (!Ensure()) return v;
            float lvl; bool mute;
            if (_ep.GetMasterVolumeLevelScalar(out lvl) != 0 || _ep.GetMute(out mute) != 0) { Reset(); return v; }
            v.Available = true; v.Level = lvl; v.Muted = mute;
            return v;
        }

        public void SetLevel(double level)
        {
            if (!Ensure()) return;
            _ep.SetMasterVolumeLevelScalar((float)Math.Max(0, Math.Min(1, level)), ref _ctx);
            if (level > 0.001) { bool m; if (_ep.GetMute(out m) == 0 && m) _ep.SetMute(false, ref _ctx); }
        }

        public void SetMute(bool mute)
        {
            if (!Ensure()) return;
            _ep.SetMute(mute, ref _ctx);
        }

        private void Reset()
        {
            if (_ep != null) { try { Marshal.ReleaseComObject(_ep); } catch { } }
            _ep = null;
            _retryAt = DateTime.MinValue;
        }
    }
}
