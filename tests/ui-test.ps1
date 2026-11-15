# Real-monitor UI test for TopLeaf. Runs the built app with a throw-away profile on THIS PC's real displays.
# Clicks only inside TopLeaf's own windows (and, for the outside-click check, on the bare desktop if that is what
# is under the pointer). The mouse pointer is restored afterwards. Nothing else is changed.
param([string]$Exe = (Join-Path $PSScriptRoot '..\dist\TopLeaf.exe'))
$ErrorActionPreference = 'Stop'
$Exe = (Resolve-Path $Exe).Path
$data = Join-Path ([IO.Path]::GetTempPath()) ('TopLeafUiTest-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force $data | Out-Null
$script:pass = 0; $script:fail = 0
function Check($name, [bool]$ok, $detail = '') {
    if ($ok) { $script:pass++; Write-Host "  PASS  $name" } else { $script:fail++; Write-Host "  FAIL  $name   $detail" }
}

Add-Type @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Text;
public static class U {
  [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rr, B; }
  [StructLayout(LayoutKind.Sequential)] public struct P { public int X, Y; }
  [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out P p);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, IntPtr e);
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(P p);
  [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint f);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  public delegate bool EP(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EP p, IntPtr l);
  public static void Aware() { SetThreadDpiAwarenessContext((IntPtr)(-4)); }
  public static R NoClick;
  public static void Click(int x, int y) {
    if (x >= NoClick.L && x < NoClick.Rr && y >= NoClick.T && y < NoClick.B) throw new InvalidOperationException("refusing to click inside HeyClicky's notch window");
    Aware(); SetCursorPos(x, y); System.Threading.Thread.Sleep(120); mouse_event(2, 0, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(40); mouse_event(4, 0, 0, 0, IntPtr.Zero); }
  public static string Under(int x, int y) { Aware(); var p = new P { X = x, Y = y }; IntPtr h = GetAncestor(WindowFromPoint(p), 2); var c = new StringBuilder(80); GetClassName(h, c, 80); uint pid; GetWindowThreadProcessId(h, out pid); return c + "|" + pid; }
  public static List<string> Windows(int pid) {
    Aware(); var l = new List<string>();
    EnumWindows((h, x) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) { var s = new StringBuilder(200); GetWindowText(h, s, 200); R r; GetWindowRect(h, out r); l.Add(s + "=" + r.L + "," + r.T + "," + r.Rr + "," + r.B); } return true; }, IntPtr.Zero);
    return l; }
  public static uint ForegroundPid() { uint p; GetWindowThreadProcessId(GetForegroundWindow(), out p); return p; }
}
'@
[U]::Aware()
function Rect($s) { $a = $s -split ','; [pscustomobject]@{ L = [int]$a[0]; T = [int]$a[1]; R = [int]$a[2]; B = [int]$a[3] } }
function Win($title) { [U]::Windows($script:proc.Id) | Where-Object { $_ -like "$title=*" } | ForEach-Object { Rect ($_ -split '=')[1] } }
function Status { Get-Content (Join-Path $data 'status.txt') }

$orig = New-Object U+P; [U]::GetCursorPos([ref]$orig) | Out-Null
Write-Host "Launching $Exe (test profile $data)"
$script:proc = Start-Process $Exe -ArgumentList "--data-dir=$data" -PassThru
# Foreground watcher: TopLeaf must never become the foreground (focused) window.
$watch = Start-Job -ArgumentList $script:proc.Id -ScriptBlock {
    param($tlPid)
    Add-Type 'using System; using System.Runtime.InteropServices; public static class F { [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint p); public static uint Pid() { uint p; GetWindowThreadProcessId(GetForegroundWindow(), out p); return p; } }'
    $hits = 0; $n = 0
    $end = (Get-Date).AddSeconds(55)
    while ((Get-Date) -lt $end) { $n++; if ([F]::Pid() -eq $tlPid) { $hits++ }; Start-Sleep -Milliseconds 50 }
    "$n $hits"
}
Start-Sleep -Seconds 7

Write-Host "`n== Bars on every display (REAL monitors)"
$st = Status
$displays = @($st | Where-Object { $_ -like 'display *' })
Check "status written, $($displays.Count) display(s)" ($displays.Count -ge 1)
$lines = @($st)
for ($i = 0; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -notlike 'display *') { continue }
    $name = ($lines[$i] -split ' ')[1]
    $b = Rect (($lines[$i] -replace '.*bounds=\(([^)]*)\).*', '$1'))
    $band = Rect (($lines[$i + 1] -replace '.*band=\(([^)]*)\).*', '$1'))
    $exl = if ($lines[$i + 1] -match 'exclusion=\(([^)]*)\)') { Rect $Matches[1] } else { $null }
    $l = if ($lines[$i + 2] -match 'left=\(([^)]*)\)') { Rect $Matches[1] } else { $null }
    $r = if ($lines[$i + 2] -match 'right=\(([^)]*)\)') { Rect $Matches[1] } else { $null }
    Check "$name : band at the display's top edge" ($band.T -eq $b.T -and $band.L -eq $b.L -and $band.R -eq $b.R)
    Check "$name : left capsule visible, top-left, inside band" ($l -and $l.L -gt $b.L -and $l.L - $b.L -lt 60 -and $l.T -ge $band.T -and $l.B -le $band.B)
    Check "$name : right capsule visible, top-right, inside band" ($r -and $b.R - $r.R -lt 60 -and $r.R -le $b.R -and $r.T -ge $band.T -and $r.B -le $band.B)
    if ($exl) { Check "$name : capsules clear of the centre islands" ($l.R -lt $exl.L -and $r.L -gt $exl.R) "exclusion=$($exl.L)..$($exl.R)" }
    $wl = Win "TopLeaf|left|$name"
    # Position must match exactly; WPF may round the width down to a whole DIP on fractional scales (<= 3 px).
    Check "$name : real window matches planned rect" ($wl -and $wl.L -eq $l.L -and $wl.T -eq $l.T -and $wl.B -eq $l.B -and ($l.R - $wl.R) -ge 0 -and ($l.R - $wl.R) -le 3) "$($wl.L),$($wl.T),$($wl.R) vs $($l.R)"
}
$hey = ($st | Where-Object { $_ -like 'heyclicky=*' }) -replace 'heyclicky=(\S+).*', '$1'
Write-Host "  INFO  HeyClicky notch window: $hey"

Write-Host "`n== Panels open/close with real clicks"
# Safety: never click on a display that hosts HeyClicky's notch window (a stray click there can wake HeyClicky).
$heyRect = if ($hey -match '^\(([-\d]+,[-\d]+,[-\d]+,[-\d]+)\)$') { Rect $Matches[1] } else { $null }
$candidates = $lines | Where-Object { $_ -like 'display *' } | Where-Object {
    $bb = Rect (($_ -replace '.*bounds=\(([^)]*)\).*', '$1'))
    -not $heyRect -or -not ($heyRect.L -lt $bb.R -and $heyRect.R -gt $bb.L -and $heyRect.T -lt $bb.B -and $heyRect.B -gt $bb.T)
}
$primaryLine = @($candidates | Where-Object { $_ -like '* primary=True' }) + @($candidates) | Select-Object -First 1
if (-not $primaryLine) { Write-Host '  SKIP  click tests: every display hosts HeyClicky'; $primaryLine = $null }
$pname = if ($primaryLine) { ($primaryLine -split ' ')[1] } else { '' }
Write-Host "  INFO  click tests run on $pname (HeyClicky's display is never clicked)"
if ($heyRect) { $nc = New-Object U+R; $nc.L = $heyRect.L; $nc.T = $heyRect.T; $nc.Rr = $heyRect.R; $nc.B = $heyRect.B; [U]::NoClick = $nc }
$pl = Win "TopLeaf|left|$pname"; $pr = Win "TopLeaf|right|$pname"
[U]::Click([int](($pl.L + $pl.R) / 2), [int](($pl.T + $pl.B) / 2)); Start-Sleep -Milliseconds 600
$panel = Win 'TopLeaf|panel'
Check 'click time -> calendar panel opens below the bar' ($panel -and $panel.T -ge $pl.B -and $panel.L -ge $pl.L - 2)
Check 'TopLeaf did not take focus' ([U]::ForegroundPid() -ne $script:proc.Id)
[U]::Click([int](($pl.L + $pl.R) / 2), [int](($pl.T + $pl.B) / 2)); Start-Sleep -Milliseconds 600
Check 'click time again -> panel closes' (-not (Win 'TopLeaf|panel'))
[U]::Click($pr.R - 18, [int](($pr.T + $pr.B) / 2)); Start-Sleep -Milliseconds 600
$panel = Win 'TopLeaf|panel'
Check 'click bell -> notification centre opens, right-aligned' ($panel -and [Math]::Abs($panel.R - $pr.R) -le 3 -and $panel.T -ge $pr.B)
$gapX = $pl.R + 40; $gapY = [int](($pl.T + $pl.B) / 2)
$under = [U]::Under($gapX, $gapY)
if ($under -match '^(Progman|WorkerW)\|') {
    [U]::Click($gapX, $gapY); Start-Sleep -Milliseconds 700
    Check 'click on the bare desktop -> panel closes' (-not (Win 'TopLeaf|panel'))
} else {
    Write-Host "  SKIP  outside-click check (something other than the desktop is under the strip: $under)"
    [U]::Click($pr.R - 18, [int](($pr.T + $pr.B) / 2)); Start-Sleep -Milliseconds 500
}
[U]::Click($pr.L + 30, [int](($pr.T + $pr.B) / 2)); Start-Sleep -Milliseconds 600
$panel = Win 'TopLeaf|panel'
Check 'click battery -> battery panel opens' ($panel -ne $null)
[U]::Click($pr.L + 30, [int](($pr.T + $pr.B) / 2)); Start-Sleep -Milliseconds 500

Write-Host "`n== Banner from the top right, on ONE display"
[U]::SetCursorPos($orig.X, $orig.Y) | Out-Null
Start-Process $Exe -ArgumentList "--data-dir=$data", '--notify', 'UI test', 'Banner placement check' -Wait
Start-Sleep -Milliseconds 900
$banners = @(Win 'TopLeaf|banner')
Check 'exactly one banner window' ($banners.Count -eq 1) "count=$($banners.Count)"
$ev = Get-Content (Join-Path $data 'events.log') -ErrorAction SilentlyContinue | Select-Object -Last 1
$target = ($ev -replace '.*banner=(\S+).*', '$1')
$tl = $lines | Where-Object { $_ -like "display $target *" } | Select-Object -First 1
if ($tl -and $banners.Count -eq 1) {
    $tb = Rect (($tl -replace '.*bounds=\(([^)]*)\).*', '$1'))
    $bn = $banners[0]
    Check "banner on the pointer's display ($target), top-right corner" ($bn.R -le $tb.R -and $tb.R - $bn.R -lt 40 -and $bn.T -gt $tb.T -and $bn.T - $tb.T -lt 150)
} else { Check 'banner target logged' $false $ev }

Write-Host "`n== Idle cost"
$p = Get-Process -Id $script:proc.Id
$c0 = $p.TotalProcessorTime.TotalMilliseconds; Start-Sleep -Seconds 10; $p.Refresh()
$cpu = ($p.TotalProcessorTime.TotalMilliseconds - $c0) / 10000 / [Environment]::ProcessorCount * 100
Write-Host ("  INFO  CPU {0:N3}% of all cores over 10 s, working set {1:N0} MB" -f $cpu, ($p.WorkingSet64 / 1MB))
Check 'idle CPU under 1%' ($cpu -lt 1)

Write-Host "`n== Focus and exit"
$res = Receive-Job $watch -Wait
$parts = "$res".Trim() -split ' '
Check "never focused ($($parts[0]) samples at 50 ms, $($parts[1]) hits)" ([int]$parts[1] -eq 0)
Start-Process $Exe -ArgumentList "--data-dir=$data", '--exit' -Wait
Start-Sleep -Seconds 3
Check 'graceful --exit' ($script:proc.HasExited)
$err = Join-Path $data 'error.log'
Check 'no errors logged' (-not (Test-Path $err)) $(if (Test-Path $err) { Get-Content $err -Raw })
[U]::SetCursorPos($orig.X, $orig.Y) | Out-Null
Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "`nREAL-MONITOR UI TEST: $($script:pass) passed, $($script:fail) failed"
exit $script:fail
