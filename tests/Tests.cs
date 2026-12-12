using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using TopLeaf.Core;

// Unit tests for TopLeaf's pure logic. Hardware-dependent behaviour is covered separately by tests\ui-test.ps1
// (real monitors) and tests\install-test.ps1 (real installer). Everything here is labelled SIM where it uses a
// simulated monitor / battery / network configuration rather than this PC's real hardware.
internal static class Tests
{
    private static int _pass, _fail;
    private static string _group = "";

    private static void Group(string g) { _group = g; Console.WriteLine(); Console.WriteLine("== " + g); }

    private static void Check(string name, bool ok, string detail = null)
    {
        if (ok) _pass++; else _fail++;
        Console.WriteLine((ok ? "  PASS  " : "  FAIL  ") + name + (ok || detail == null ? "" : "   <- " + detail));
    }

    private static int Main()
    {
        TimeAndDate();
        DaylightSaving();
        Battery();
        Network();
        Volume();
        MultiMonitor();
        MixedDpiAndHotPlug();
        IslandAlignment();
        CenterIslands();
        NotificationPlacementAndDedupe();
        MirrorPermission();
        FullscreenPolicy();
        SettingsAndStorage();
        Console.WriteLine();
        Console.WriteLine(_fail == 0 ? "ALL " + _pass + " CHECKS PASSED" : _fail + " FAILED, " + _pass + " passed");
        return _fail == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------ 1. time and date
    private static void TimeAndDate()
    {
        Group("1 Time and date");
        var us = CultureInfo.GetCultureInfo("en-US");
        var gb = CultureInfo.GetCultureInfo("en-GB");
        var t = new DateTime(2026, 11, 14, 21, 41, 7);
        Check("12-hour iOS style", TimeText.Time(t, false, false, false, us) == "9:41", TimeText.Time(t, false, false, false, us));
        Check("12-hour with AM/PM", TimeText.Time(t, false, false, true, us) == "9:41 PM");
        Check("24-hour", TimeText.Time(t, true, false, false, us) == "21:41");
        Check("24-hour with seconds", TimeText.Time(t, true, true, false, us) == "21:41:07");
        Check("midnight 12h shows 12", TimeText.Time(new DateTime(2026, 1, 1, 0, 5, 0), false, false, true, us) == "12:05 AM");
        Check("midnight 24h shows 0:05", TimeText.Time(new DateTime(2026, 1, 1, 0, 5, 0), true, false, false, us) == "0:05");
        Check("date en-US order", TimeText.Date(t, us) == "Sat Nov 14", TimeText.Date(t, us));
        Check("date en-GB order", TimeText.Date(t, gb) == "Sat 14 Nov", TimeText.Date(t, gb));
        DateTime[,] g = TimeText.MonthGrid(2026, 11, DayOfWeek.Sunday);
        Check("Nov 2026 grid starts Sun Nov 1", g[0, 0] == new DateTime(2026, 11, 1));
        Check("grid contains Nov 30", Enumerable.Range(0, 42).Any(i => g[i / 7, i % 7] == new DateTime(2026, 11, 30)));
        DateTime[,] gm = TimeText.MonthGrid(2026, 11, DayOfWeek.Monday);
        Check("Monday-first grid starts Mon Oct 26", gm[0, 0] == new DateTime(2026, 10, 26));
        DateTime[,] feb = TimeText.MonthGrid(2028, 2, DayOfWeek.Sunday);
        Check("leap year Feb 29 2028 in grid", Enumerable.Range(0, 42).Any(i => feb[i / 7, i % 7] == new DateTime(2028, 2, 29)));
        Check("weekday headers Monday-first", TimeText.WeekdayHeaders(DayOfWeek.Monday, gb)[0].StartsWith("M"));
        Check("ISO week of 2026-11-14 is 46", TimeText.IsoWeek(new DateTime(2026, 11, 14)) == 46);
        Check("ISO week of 2027-01-01 is 53", TimeText.IsoWeek(new DateTime(2027, 1, 1)) == 53);
        var u = new DateTime(2026, 11, 14, 12, 0, 59, 500, DateTimeKind.Utc);
        TimeSpan nm = TimeText.UntilNextTick(u, false), ns = TimeText.UntilNextTick(u, true);
        Check("next minute tick ~0.5 s away", nm.TotalMilliseconds > 500 && nm.TotalMilliseconds < 560, nm.ToString());
        Check("next second tick ~0.5 s away", ns.TotalMilliseconds > 500 && ns.TotalMilliseconds < 560);
        Check("tick delay never exceeds a minute", Enumerable.Range(0, 200).All(i => TimeText.UntilNextTick(u.AddSeconds(i * 7.3), false) <= TimeSpan.FromSeconds(60.1)));
    }

    // ------------------------------------------------------------------ 2. DST / time zones
    private static void DaylightSaving()
    {
        Group("2 Daylight saving and time zones");
        var us = CultureInfo.GetCultureInfo("en-US");
        TimeZoneInfo pac = TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time");
        // Spring forward 2026-03-08 02:00 PST -> 03:00 PDT (10:00 UTC)
        DateTime before = TimeText.ToLocal(new DateTime(2026, 3, 8, 9, 59, 0, DateTimeKind.Utc), pac);
        DateTime after = TimeText.ToLocal(new DateTime(2026, 3, 8, 10, 0, 0, DateTimeKind.Utc), pac);
        Check("spring forward: 1:59 then 3:00", TimeText.Time(before, false, false, false, us) == "1:59" && TimeText.Time(after, false, false, false, us) == "3:00",
              TimeText.Time(before, false, false, false, us) + " / " + TimeText.Time(after, false, false, false, us));
        // Fall back 2026-11-01 02:00 PDT -> 01:00 PST (09:00 UTC): 1:59 appears twice
        DateTime a = TimeText.ToLocal(new DateTime(2026, 11, 1, 8, 59, 0, DateTimeKind.Utc), pac);
        DateTime b = TimeText.ToLocal(new DateTime(2026, 11, 1, 9, 0, 0, DateTimeKind.Utc), pac);
        Check("fall back: 1:59 then 1:00", TimeText.Time(a, false, false, false, us) == "1:59" && TimeText.Time(b, false, false, false, us) == "1:00");
        Check("date stays Nov 1 across fall-back", a.Date == b.Date && a.Day == 1);
        TimeZoneInfo ist = TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");
        Check("half-hour zone (UTC+5:30)", TimeText.Time(TimeText.ToLocal(new DateTime(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc), ist), true, false, false, us) == "17:30");
        TimeZoneInfo nep = TimeZoneInfo.FindSystemTimeZoneById("Nepal Standard Time");
        Check("45-minute zone (UTC+5:45)", TimeText.Time(TimeText.ToLocal(new DateTime(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc), nep), true, false, false, us) == "17:45");
        TimeZoneInfo nz = TimeZoneInfo.FindSystemTimeZoneById("New Zealand Standard Time");
        DateTime nzl = TimeText.ToLocal(new DateTime(2026, 12, 31, 11, 30, 0, DateTimeKind.Utc), nz);
        Check("date line: NZ already in new year", nzl.Year == 2027 && nzl.Month == 1 && nzl.Day == 1);
        // Minute ticks are scheduled on UTC boundaries, which are also local minute boundaries in these zones.
        DateTime tickUtc = new DateTime(2026, 3, 8, 9, 59, 30, DateTimeKind.Utc);
        DateTime fired = tickUtc + TimeText.UntilNextTick(tickUtc, false);
        Check("tick after spring-forward lands on 3:00 local", TimeText.ToLocal(fired, pac).Hour == 3 && TimeText.ToLocal(fired, pac).Minute == 0);
        Check("local minute boundary in +5:45 zone", TimeText.ToLocal(fired, nep).Second == 0);
    }

    // ------------------------------------------------------------------ 3/4. battery
    private static PowerRaw P(byte ac, byte flag, byte pct, byte saver = 0, int life = -1)
    {
        return new PowerRaw { ACLineStatus = ac, BatteryFlag = flag, BatteryLifePercent = pct, SystemStatusFlag = saver, BatteryLifeTime = life };
    }

    private static void Battery()
    {
        Group("3 Battery and charging (SIM power states)");
        BatteryView v = BatteryView.From(P(0, 1, 74, 0, 3 * 3600 + 5 * 60));
        Check("on battery 74%", v.Kind == PowerKind.OnBattery && v.Percent == 74 && v.Label == "74%" && !v.Low);
        Check("time remaining text", v.Description.Contains("3 h 05 min"), v.Description);
        v = BatteryView.From(P(1, 8, 54));
        Check("charging", v.Kind == PowerKind.Charging && v.Description.Contains("charging") && v.OnAc);
        v = BatteryView.From(P(1, 1, 100));
        Check("plugged in, full", v.Kind == PowerKind.PluggedIn && v.Description.Contains("fully charged"));
        v = BatteryView.From(P(1, 1, 80));
        Check("plugged in, not charging (e.g. charge limit)", v.Kind == PowerKind.PluggedIn && v.Description.Contains("not charging"));
        v = BatteryView.From(P(0, 2, 18));
        Check("low at 18%", v.Low && !v.Critical);
        v = BatteryView.From(P(0, 4, 4));
        Check("critical at 4%", v.Critical && v.Low);
        v = BatteryView.From(P(0, 1, 50, 1));
        Check("energy saver flagged", v.Saver && v.Description.Contains("Energy saver"));
        v = BatteryView.From(P(255, 255, 255));
        Check("unknown status: no fabricated percent", v.Kind == PowerKind.Unknown && !v.Percent.HasValue && v.Label == "");
        v = BatteryView.From(P(0, 1, 255));
        Check("unknown percent while on battery: no number", !v.Percent.HasValue && v.Label == "");

        Group("4 AC-only desktops (SIM)");
        v = BatteryView.From(P(1, 128, 255));
        Check("no battery -> AcOnly", v.Kind == PowerKind.AcOnly && !v.HasBattery);
        Check("no battery -> no percentage", !v.Percent.HasValue && v.Label == "");
        Check("no battery description", v.Description.Contains("no battery"));
        v = BatteryView.From(P(1, 128, 100));
        Check("no battery even if percent field says 100", v.Kind == PowerKind.AcOnly && !v.Percent.HasValue);

        var alerts = new BatteryAlerts();
        Check("no alert at 50%", alerts.Check(BatteryView.From(P(0, 1, 50))) == null);
        Check("alert at 20%", alerts.Check(BatteryView.From(P(0, 2, 20))) != null);
        Check("no repeat at 19%", alerts.Check(BatteryView.From(P(0, 2, 19))) == null);
        Check("alert at 10%", alerts.Check(BatteryView.From(P(0, 2, 10))) != null);
        Check("plugging in says charging", (alerts.Check(BatteryView.From(P(1, 8, 10))) ?? "").StartsWith("Charging"));
        Check("re-arms after charging", alerts.Check(BatteryView.From(P(0, 2, 20))) != null);
        Check("AC-only never alerts", new BatteryAlerts().Check(BatteryView.From(P(1, 128, 255))) == null);
    }

    // ------------------------------------------------------------------ 5. network
    private static void Network()
    {
        Group("5 Wi-Fi / network state changes (SIM)");
        NetView wifi = NetView.From(NetKind.Wifi, Connectivity.Internet, 4);
        Check("Wi-Fi connected with bars", wifi.Connected && wifi.Bars == 4 && wifi.Description == "Wi-Fi · Connected");
        NetView eth = NetView.From(NetKind.Ethernet, Connectivity.Internet, null);
        Check("Ethernet connected", eth.Connected && eth.Kind == NetKind.Ethernet);
        NetView local = NetView.From(NetKind.Wifi, Connectivity.LocalOnly, 2);
        Check("Wi-Fi without internet", local.Connected && local.Description.Contains("No internet"));
        NetView captive = NetView.From(NetKind.Wifi, Connectivity.Constrained, 3);
        Check("captive portal", captive.Description.Contains("Sign-in"));
        NetView none = NetView.From(NetKind.Wifi, Connectivity.None, null);
        Check("disconnected", !none.Connected && none.Kind == NetKind.None && none.Description == "Not connected");
        Check("bars clamped to 0..5", NetView.From(NetKind.Wifi, Connectivity.Internet, 9).Bars == 5);
        Check("losing internet is notable", NetView.IsNotableChange(wifi, none));
        Check("regaining internet is notable", NetView.IsNotableChange(none, eth));
        Check("Wi-Fi -> Ethernet with internet is not noisy", !NetView.IsNotableChange(wifi, eth));
        Check("bars changing is not noisy", !NetView.IsNotableChange(wifi, NetView.From(NetKind.Wifi, Connectivity.Internet, 2)));
    }

    private static void Volume()
    {
        Group("Volume indicator");
        Check("muted glyph", new VolumeView { Available = true, Level = 0.5, Muted = true }.Glyph == "\uE74F");
        Check("low glyph", new VolumeView { Available = true, Level = 0.2 }.Glyph == "\uE993");
        Check("high glyph", new VolumeView { Available = true, Level = 0.9 }.Glyph == "\uE995");
        Check("no device", new VolumeView { Available = false }.Description == "No audio output device");
        Check("percent text", new VolumeView { Available = true, Level = 0.42 }.Description == "Volume 42%");
    }

    // ------------------------------------------------------------------ 6-8. displays
    private static DisplayInfo D(string name, int l, int t, int r, int b, double s, bool primary = false, string key = null)
    {
        return new DisplayInfo { Name = name, Key = key ?? ("key-" + name), Bounds = new PxRect(l, t, r, b), Work = new PxRect(l, t, r, b - (int)(48 * s)), Scale = s, Primary = primary };
    }

    // The layout this PC reported while TopLeaf was written (laptop panel, Samsung, tablet display), used as a SIM.
    private static List<DisplayInfo> RealLayout()
    {
        return new List<DisplayInfo>
        {
            D(@"\\.\DISPLAY1", -3840, -2124, 0, 276, 2.5),
            D(@"\\.\DISPLAY6", 0, 0, 1920, 1080, 1.0, true),
            D(@"\\.\DISPLAY10", -216, 1080, 2144, 2720, 2.25),
        };
    }

    private static readonly double[] LeftW = { 170, 64 };          // time+date, time only
    private static readonly double[] RightW = { 150, 112, 92 };   // with %, icons, fewer icons

    private static void MultiMonitor()
    {
        Group("6 Multiple monitor configurations (SIM)");
        List<DisplayInfo> ds = DisplayLayout.Normalize(RealLayout());
        Check("three displays, three bars", ds.Count == 3);
        BarMetrics m = BarMetrics.For(BarSize.Standard);
        foreach (DisplayInfo d in ds)
        {
            PxRect band = BarLayout.Band(d, m);
            ClusterPlan p = BarLayout.Plan(d, m, band, null, LeftW, RightW);
            Check(d.Name + ": band at top of its own display", band.T == d.Bounds.T && band.L == d.Bounds.L && band.R == d.Bounds.R);
            Check(d.Name + ": left capsule inside display, top-left", d.Bounds.Contains(p.Left) && p.Left.L - d.Bounds.L == DisplayLayout.ToPx(14, d.Scale));
            Check(d.Name + ": right capsule inside display, top-right", d.Bounds.Contains(p.Right) && d.Bounds.R - p.Right.R == DisplayLayout.ToPx(14, d.Scale));
            Check(d.Name + ": capsules inside the band", band.Contains(p.Left) && band.Contains(p.Right));
            Check(d.Name + ": full content fits", p.LeftLevel == 0 && p.RightLevel == 0);
        }
        Check("negative coordinates handled (laptop at x<0,y<0)", ds[0].Bounds.L < 0 && BarLayout.Band(ds[0], m).T == -2124);
        // mirrored: two outputs with identical bounds collapse to one bar
        var mirrored = DisplayLayout.Normalize(new[] { D("A", 0, 0, 1920, 1080, 1, true, "same"), D("B", 0, 0, 1920, 1080, 1, false, "same") });
        Check("mirrored displays -> one bar", mirrored.Count == 1);
        var dupKeys = DisplayLayout.Normalize(new[] { D("A", 0, 0, 1920, 1080, 1, true, "k"), D("B", 1920, 0, 3840, 1080, 1, false, "k") });
        Check("same model twice -> unique keys", dupKeys.Count == 2 && dupKeys[0].Key != dupKeys[1].Key);
        // portrait monitor (rotated)
        DisplayInfo portrait = D("P", 1920, -400, 3000, 1520, 1.0);
        ClusterPlan pp = BarLayout.Plan(portrait, m, BarLayout.Band(portrait, m), null, LeftW, RightW);
        Check("portrait 1080 px wide: both capsules fit", pp.LeftLevel == 0 && pp.RightLevel == 0 && !pp.Left.Intersects(pp.Right));
        DisplayInfo tiny = D("T", 0, 0, 640, 480, 2.0);
        ClusterPlan tp = BarLayout.Plan(tiny, m, BarLayout.Band(tiny, m), null, LeftW, RightW);
        Check("very narrow display compacts instead of overlapping", tp.LeftLevel > 0 || tp.RightLevel > 0);
        Check("very narrow display never overlaps left/right", tp.Left.IsEmpty || tp.Right.IsEmpty || !tp.Left.Intersects(tp.Right));
        Check("DisplayAt finds display under point", DisplayLayout.DisplayAt(ds, -100, 0).Name == @"\\.\DISPLAY1");
        Check("DisplayAt nearest for off-screen point", DisplayLayout.DisplayAt(ds, 2500, 200).Name == @"\\.\DISPLAY6");
    }

    private static void IslandAlignment()
    {
        Group("Redesign: one slim bar, islands on the same centre line (SIM)");
        BarMetrics m = BarMetrics.For(BarSize.Standard);
        List<DisplayInfo> ds = DisplayLayout.Normalize(RealLayout());
        DisplayInfo tab = ds[2], sam = ds[1];
        PxRect bandTab = BarLayout.Band(tab, m), bandSam = BarLayout.Band(sam, m);
        var ffLeaf = new PxRect(1040, 1090, 1078, 1114); // Forest Focus compact island measured on the 225% display
        double sh = BarLayout.IslandShiftDip(tab, bandTab, m, new PxRect(41, 1080, 1886, 2540), new[] { ffLeaf });
        Check("text lifted toward the islands' centre line (by at most 3 DIP)", sh < 0 && sh >= -3, sh.ToString());
        Check("no islands on a display -> centred, no shift", BarLayout.IslandShiftDip(sam, bandSam, m, null, new PxRect[0]) == 0);
        Check("HeyClicky only -> small lift", BarLayout.IslandShiftDip(tab, bandTab, m, new PxRect(41, 1080, 1886, 2540), new PxRect[0]) <= 0);
        Check("island below the bar is ignored", BarLayout.IslandShiftDip(sam, bandSam, m, null, new[] { new PxRect(1840, 254, 1875, 276) }) == 0);
        double[] right = { 150, 112, 84, 58 };
        DisplayInfo narrow = D("N", 0, 0, 900, 600, 1.0);
        PxRect ex = new PxRect(260, 0, 760, 30);
        ClusterPlan p = BarLayout.Plan(narrow, m, BarLayout.Band(narrow, m), ex, LeftW, right);
        Check("narrow display: secondary icons hidden before collisions", p.RightLevel > 0 && p.RightLevel < right.Length && p.Right.L >= ex.R);
        Check("narrow display: left group never collides with the islands", p.Left.IsEmpty || p.Left.R <= ex.L);
        Check("dark text on this PC's taupe wallpaper (luminance ~0.29)", TopLeafTone.DarkText(0.29, 0.22));
        Check("light text on a dark wallpaper", !TopLeafTone.DarkText(0.03, 0.22));

        Group("Transparent bar by default");
        var def = new AppSettings();
        Check("default: no background tint at all", def.BarTint == 0 && def.SettingsVersion == AppSettings.CurrentVersion);
        Check("taupe wallpaper, no tint: dark text", TopLeafTone.DarkText(0.29, 0));
        Check("taupe wallpaper, no tint: readable without halo (>= 4.5:1)", !TopLeafTone.NeedsHalo(0.29, 0, true), TopLeafTone.Contrast(0.29, 0, true).ToString("0.00"));
        Check("mid-grey wallpaper: halo added for readability", TopLeafTone.NeedsHalo(0.18, 0, TopLeafTone.DarkText(0.18, 0)));
        Check("dark wallpaper: light text, no halo", !TopLeafTone.DarkText(0.02, 0) && !TopLeafTone.NeedsHalo(0.02, 0, false));
        string dir = Path.Combine(Path.GetTempPath(), "TopLeafMig-" + Guid.NewGuid().ToString("N"));
        try
        {
            string sp = Path.Combine(dir, "settings.json");
            Directory.CreateDirectory(dir);
            File.WriteAllText(sp, "{\"BarTint\":0.22,\"Use24h\":true}"); // saved by an earlier build (frost default)
            AppSettings old = JsonStore.Load<AppSettings>(sp); old.Normalize();
            Check("older settings migrate to a transparent bar", old.BarTint == 0 && old.Use24h && old.SettingsVersion == AppSettings.CurrentVersion);
            File.WriteAllText(sp, "{\"BarTint\":0.3,\"SettingsVersion\":2}"); // user chose a tint in this version
            AppSettings chosen = JsonStore.Load<AppSettings>(sp); chosen.Normalize();
            Check("a tint the user chose is kept", Math.Abs(chosen.BarTint - 0.3) < 1e-9);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    private static void MixedDpiAndHotPlug()
    {
        Group("7 Mixed DPI scaling (SIM 100/150/200/250%)");
        BarMetrics m = BarMetrics.For(BarSize.Standard);
        foreach (double s in new[] { 1.0, 1.5, 2.0, 2.5 })
        {
            DisplayInfo d = D("S" + s, 0, 0, (int)(1600 * s), (int)(900 * s), s);
            PxRect band = BarLayout.Band(d, m);
            ClusterPlan p = BarLayout.Plan(d, m, band, null, LeftW, RightW);
            Check((int)(s * 100) + "%: slim bar = 30 DIP = " + band.H + " px", band.H == (int)Math.Round(30 * s));
            Check((int)(s * 100) + "%: groups fill the bar height (no pills)", p.Left.H == band.H && p.Left.T == band.T);
            Check((int)(s * 100) + "%: same physical proportions", Math.Abs(p.Left.W / s - 170) < 1);
        }
        Check("Slim/Roomy heights stay within 28-34 DIP", BarMetrics.For(BarSize.Compact).BandDip == 28 && BarMetrics.For(BarSize.Roomy).BandDip == 34);

        Group("8 Display connect / disconnect (SIM)");
        var before = DisplayLayout.Normalize(RealLayout());
        var after = DisplayLayout.Normalize(RealLayout().Where(d => d.Name != @"\\.\DISPLAY10"));
        List<DisplayInfo> add; List<string> remove; List<DisplayInfo> keep;
        DisplayLayout.Reconcile(before.Select(d => d.Key), after, out add, out remove, out keep);
        Check("unplug: one bar removed, none orphaned", remove.Count == 1 && add.Count == 0 && keep.Count == 2);
        DisplayLayout.Reconcile(after.Select(d => d.Key), before, out add, out remove, out keep);
        Check("plug back: one bar added", add.Count == 1 && remove.Count == 0);
        var moved = RealLayout(); moved[0].Bounds = new PxRect(1920, 0, 5760, 2400);
        DisplayLayout.Reconcile(before.Select(d => d.Key), DisplayLayout.Normalize(moved), out add, out remove, out keep);
        Check("rearranged displays keep their bars (stable keys)", add.Count == 0 && remove.Count == 0 && keep.Count == 3);
        DisplayLayout.Reconcile(new string[0], new List<DisplayInfo>(), out add, out remove, out keep);
        Check("no displays (all off) -> nothing to create", add.Count == 0);
    }

    // ------------------------------------------------------------------ 9/10. HeyClicky + Forest Focus
    private static void CenterIslands()
    {
        Group("9/10 Compatibility with HeyClicky and Forest Focus (SIM from real window rectangles)");
        BarMetrics m = BarMetrics.For(BarSize.Standard);
        List<DisplayInfo> ds = DisplayLayout.Normalize(RealLayout());
        DisplayInfo sam = ds[1], tab = ds[2];
        // Real rectangles observed on this PC: HeyClicky notch window on the tablet display and Forest Focus pills.
        var heyNotch = new PxRect(41, 1080, 1886, 2540);
        var ffTab = new PxRect(1026, 1076, 1333, 1172);
        var ffSam = new PxRect(971, -6, 1107, 36);
        PxRect bandTab = BarLayout.Band(tab, m);
        PxRect? exTab = BarLayout.Exclusion(tab, bandTab, heyNotch, new[] { ffTab, ffSam }, 0);
        Check("tablet: exclusion found", exTab.HasValue);
        Check("tablet: exclusion covers Forest Focus pill", exTab.Value.L <= ffTab.L && exTab.Value.R >= ffTab.R);
        Check("tablet: exclusion covers HeyClicky centre +/-200 DIP", exTab.Value.L <= heyNotch.CenterX - 200 * 2.25 + 1 && exTab.Value.R >= heyNotch.CenterX + 200 * 2.25 - 1);
        Check("tablet: exclusion does not swallow the whole 1845 px notch window", exTab.Value.W < heyNotch.W);
        ClusterPlan p = BarLayout.Plan(tab, m, bandTab, exTab, LeftW, RightW);
        Check("tablet: left capsule clear of islands (>= 12 DIP gap)", p.Left.IsEmpty || p.Left.R + 27 <= exTab.Value.L);
        Check("tablet: right capsule clear of islands", p.Right.IsEmpty || p.Right.L - 27 >= exTab.Value.R);
        Check("tablet: never intersects HeyClicky zone or FF pill", !p.Left.Intersects(ffTab) && !p.Right.Intersects(ffTab));
        PxRect bandSam = BarLayout.Band(sam, m);
        PxRect? exSam = BarLayout.Exclusion(sam, bandSam, heyNotch, new[] { ffTab, ffSam }, 0);
        Check("Samsung: only its own FF pill counts (HeyClicky is elsewhere)", exSam.HasValue && exSam.Value.L == ffSam.L && exSam.Value.R == ffSam.R);
        PxRect? exNone = BarLayout.Exclusion(ds[0], BarLayout.Band(ds[0], m), heyNotch, new[] { ffTab, ffSam }, 0);
        Check("laptop panel: nothing to avoid", !exNone.HasValue);
        PxRect? manual = BarLayout.Exclusion(sam, bandSam, null, new PxRect[0], 300);
        Check("manual centre space 300 DIP each side", manual.HasValue && manual.Value.W == 600);
        PxRect? manualPlusFf = BarLayout.Exclusion(sam, bandSam, null, new[] { new PxRect(1250, 0, 1400, 36) }, 100);
        Check("manual space still protects Forest Focus", manualPlusFf.Value.R >= 1400);
        // Forest Focus dashboard expanded (372 DIP) on the tablet: right capsule must compact or hide, never overlap.
        var ffDash = new PxRect(1026, 1076, 1026 + (int)(384 * 2.25), 1076 + (int)(524 * 2.25));
        PxRect? exDash = BarLayout.Exclusion(tab, bandTab, heyNotch, new[] { ffDash }, 0);
        ClusterPlan pd = BarLayout.Plan(tab, m, bandTab, exDash, LeftW, RightW);
        Check("FF dashboard open: right capsule compacts/hides, never overlaps", pd.Right.IsEmpty || !pd.Right.Intersects(ffDash));
        // HeyClicky island moved below the band (not hanging from the top): ignored
        PxRect? lowNotch = BarLayout.Exclusion(sam, bandSam, new PxRect(500, 400, 900, 600), new PxRect[0], 0);
        Check("windows not touching the band are ignored", !lowNotch.HasValue);
    }

    // ------------------------------------------------------------------ 11. notifications
    private static void NotificationPlacementAndDedupe()
    {
        Group("11 Notification placement, single display, dedupe");
        List<DisplayInfo> ds = DisplayLayout.Normalize(RealLayout());
        BarMetrics m = BarMetrics.For(BarSize.Standard);
        foreach (DisplayInfo d in ds)
        {
            PxRect band = BarLayout.Band(d, m);
            PxRect s0 = BarLayout.BannerSlot(d, band, 0, 360, 84), s1 = BarLayout.BannerSlot(d, band, 1, 360, 84);
            Check(d.Name + ": banner at top-right below the bar", s0.T >= band.B && s0.R == d.Bounds.R - DisplayLayout.ToPx(10, d.Scale) && d.Bounds.Contains(s0));
            Check(d.Name + ": stacked banners don't overlap", !s0.Intersects(s1) && s1.T > s0.B);
        }
        DisplayInfo atCursor = BannerTarget.Choose(ds, "Cursor", 500, 1500, null);
        Check("banner goes to display under cursor", atCursor.Name == @"\\.\DISPLAY10");
        Check("banner 'Primary' mode", BannerTarget.Choose(ds, "Primary", 500, 1500, null).Primary);
        Check("fullscreen display skipped", BannerTarget.Choose(ds, "Cursor", 500, 1500, new[] { @"\\.\DISPLAY10" }).Name != @"\\.\DISPLAY10");
        Check("all fullscreen -> no banner display", BannerTarget.Choose(ds, "Cursor", 0, 0, ds.Select(d => d.Name).ToList()) == null);

        DateTime now = new DateTime(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc);
        var nc = new NotificationCenter(() => now);
        int banners = 0;
        nc.Banner += n => banners++;
        Check("first post accepted", nc.Post(new Note { Source = "TopLeaf", Title = "Battery at 20%" }, BannerSuppression.None));
        Check("exact duplicate within 10 s rejected", !nc.Post(new Note { Source = "TopLeaf", Title = "Battery at 20%" }, BannerSuppression.None));
        Check("one banner for one note (not one per display)", banners == 1);
        now = now.AddSeconds(11);
        Check("same text later is accepted", nc.Post(new Note { Source = "TopLeaf", Title = "Battery at 20%" }, BannerSuppression.None));
        Check("unread count", nc.Unread == 2);
        nc.Post(new Note { Source = "TopLeaf", Title = "Quiet" }, BannerSuppression.Fullscreen);
        Check("fullscreen: kept in history, no banner", banners == 2 && nc.History.Count == 3);
        nc.DoNotDisturb = true;
        nc.Post(new Note { Source = "TopLeaf", Title = "DND" }, BannerSuppression.None);
        Check("do not disturb: no banner", banners == 2 && nc.Unread == 4);
        nc.MarkAllRead();
        Check("mark all read", nc.Unread == 0);
        for (int i = 0; i < 80; i++) nc.Post(new Note { Source = "x", Title = "n" + i }, BannerSuppression.BannersOff);
        Check("history is bounded (50)", nc.History.Count == 50);
        Check("newest first", nc.History[0].Title == "n79");
        nc.Clear();
        Check("clear", nc.History.Count == 0);
    }

    // ------------------------------------------------------------------ 12. mirroring permission
    private static void MirrorPermission()
    {
        Group("12 Notification mirroring: permission denial / revocation (SIM)");
        var mc = new MirrorController();
        Check("off by default", mc.Status == MirrorStatus.Off);
        Check("off: nothing mirrored", mc.NewIds(new uint[] { 1, 2 }).Count == 0);
        mc.BeginRequest();
        mc.OnAccess("Denied");
        Check("denied -> Denied with guidance", mc.Status == MirrorStatus.Denied && mc.Detail.Contains("Settings"));
        Check("denied: nothing mirrored", mc.NewIds(new uint[] { 1, 2 }).Count == 0);
        mc.BeginRequest();
        mc.OnAccess("Allowed");
        Check("allowed", mc.Status == MirrorStatus.Allowed);
        Check("first poll only primes (no flood of old items)", mc.NewIds(new uint[] { 1, 2, 3 }).Count == 0);
        List<uint> n = mc.NewIds(new uint[] { 1, 2, 3, 4 });
        Check("new notification mirrored once", n.Count == 1 && n[0] == 4);
        Check("not mirrored twice", mc.NewIds(new uint[] { 1, 2, 3, 4 }).Count == 0);
        Check("dismissed ids forgotten", mc.NewIds(new uint[] { 4 }).Count == 0 && mc.NewIds(new uint[] { 4, 5 }).Count == 1);
        mc.OnAccess("Denied"); // user revoked in Windows Settings
        Check("revoked -> stops", mc.Status == MirrorStatus.Denied && mc.NewIds(new uint[] { 9 }).Count == 0);
        mc.OnAccess("Allowed");
        Check("re-allowed re-primes", mc.NewIds(new uint[] { 9, 10 }).Count == 0 && mc.NewIds(new uint[] { 9, 10, 11 }).Count == 1);
        mc.OnUnsupported("needs Windows 10 1809+");
        Check("unsupported", mc.Status == MirrorStatus.Unsupported && mc.NewIds(new uint[] { 12 }).Count == 0);
        var s = new AppSettings { MirrorWindows = true, MirrorConsentUtc = null };
        s.Normalize();
        Check("settings: mirroring can't be on without recorded consent", !s.MirrorWindows);
        var nc = new NotificationCenter(() => DateTime.UtcNow);
        nc.Post(new Note { Source = "App", Title = "m", Mirrored = true }, BannerSuppression.None);
        nc.Post(new Note { Source = "TopLeaf", Title = "own" }, BannerSuppression.None);
        nc.ForgetMirrored();
        Check("turning off forgets mirrored contents", nc.History.Count == 1 && !nc.History[0].Mirrored);
    }

    // ------------------------------------------------------------------ 14. fullscreen
    private static void FullscreenPolicy()
    {
        Group("14 Fullscreen / game behaviour");
        var s = new AppSettings();
        Check("normal desktop: banner shows", QuietPolicy.ForBanner(s, 5, false) == BannerSuppression.None);
        Check("D3D fullscreen game: banner held", QuietPolicy.ForBanner(s, 3, false) == BannerSuppression.Fullscreen);
        Check("presentation mode: banner held", QuietPolicy.ForBanner(s, 4, false) == BannerSuppression.Fullscreen);
        Check("busy (fullscreen app): banner held", QuietPolicy.ForBanner(s, 2, false) == BannerSuppression.Fullscreen);
        Check("fullscreen on target display: held", QuietPolicy.ForBanner(s, 5, true) == BannerSuppression.Fullscreen);
        Check("quiet time: held", QuietPolicy.ForBanner(s, 6, false) == BannerSuppression.DoNotDisturb);
        Check("bar hides on its fullscreen display", QuietPolicy.HideBar(s, 5, true));
        Check("bar stays on other displays", !QuietPolicy.HideBar(s, 5, false));
        Check("exclusive fullscreen hides every bar", QuietPolicy.HideBar(s, 3, false));
        s.HideInFullscreen = false;
        Check("option off: bar stays", !QuietPolicy.HideBar(s, 3, true));
        s.Banners = false;
        Check("banners off", QuietPolicy.ForBanner(s, 5, false) == BannerSuppression.BannersOff);
    }

    // ------------------------------------------------------------------ settings / crash-safe storage
    private static void SettingsAndStorage()
    {
        Group("Settings defaults, per-display prefs, crash-safe storage");
        var s = new AppSettings();
        Check("defaults: 12h, no seconds, date on", !s.Use24h && !s.ShowSeconds && s.ShowDate);
        Check("defaults: mirroring OFF", !s.MirrorWindows && s.MirrorConsentUtc == null);
        Check("defaults: sound off, banners on", !s.Sound && s.Banners);
        Check("defaults: hide in fullscreen", s.HideInFullscreen);
        string dir = Path.Combine(Path.GetTempPath(), "TopLeafTests-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "settings.json");
        try
        {
            s.Use24h = true;
            s.For("monA").CenterHalfDip = 260;
            s.For("monB").Enabled = false;
            JsonStore.Save(path, s);
            var l = JsonStore.Load<AppSettings>(path);
            l.Normalize();
            Check("round trip", l.Use24h && l.For("monA").CenterHalfDip == 260 && !l.For("monB").Enabled);
            Check("unknown display gets defaults", l.For("new").Enabled && l.For("new").CenterHalfDip == 0);
            File.WriteAllText(path, "{ \"Use24h\": tr");
            File.WriteAllText(path + ".bak", "");
            Check("corrupt file -> null (app falls back to defaults)", JsonStore.Load<AppSettings>(path) == null);
            JsonStore.Save(path, new AppSettings { ShowSeconds = true });
            JsonStore.Save(path, new AppSettings { ShowSeconds = false });
            File.WriteAllText(path, "garbage");
            var b = JsonStore.Load<AppSettings>(path);
            Check("corrupt main -> backup used", b != null && b.ShowSeconds);
            File.WriteAllText(path, "{\"Use24h\":true}");
            var partial = JsonStore.Load<AppSettings>(path);
            Check("missing fields get defaults", partial.Use24h && partial.ShowDate && partial.Banners && partial.Displays != null);
            File.WriteAllText(path, "{\"Theme\":\"Invert\"}", new System.Text.UTF8Encoding(true));
            var bom = JsonStore.Load<AppSettings>(path);
            Check("file with a UTF-8 BOM (Notepad, PowerShell 5.1) is read, not swapped for the backup", bom != null && bom.Theme == "Invert");
            var bad = new AppSettings { Opacity = 7, BannerSeconds = -3, Theme = "Neon", Size = "Huge" };
            bad.Normalize();
            Check("out-of-range values clamped", bad.Opacity == 1 && bad.BannerSeconds == 3 && bad.Theme == "System" && bad.Size == "Standard");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
