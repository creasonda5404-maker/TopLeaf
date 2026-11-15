# Real installer test on this PC (per-user; no admin). Installs, runs, and uninstalls TopLeaf with the silent
# switches, checking every file, shortcut and registry entry it promises to create and remove.
param([string]$Setup = (Join-Path $PSScriptRoot '..\dist\TopLeaf-Setup.exe'))
$ErrorActionPreference = 'Stop'
$Setup = (Resolve-Path $Setup).Path
$script:pass = 0; $script:fail = 0
function Check($name, [bool]$ok, $detail = '') { if ($ok) { $script:pass++; Write-Host "  PASS  $name" } else { $script:fail++; Write-Host "  FAIL  $name   $detail" } }

$dir = Join-Path $env:LOCALAPPDATA 'Programs\TopLeaf'
$data = Join-Path $env:LOCALAPPDATA 'TopLeaf'
$uk = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\TopLeaf'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$lnk = Join-Path ([Environment]::GetFolderPath('Programs')) 'TopLeaf.lnk'
$desk = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'TopLeaf.lnk'
$log = Join-Path ([IO.Path]::GetTempPath()) 'TopLeaf-install-test.log'
Remove-Item $log -ErrorAction SilentlyContinue
function RunKeyValue { (Get-ItemProperty $run -ErrorAction SilentlyContinue).TopLeaf }
function Wait-Gone([scriptblock]$cond, [int]$sec = 20) { $end = (Get-Date).AddSeconds($sec); while ((& $cond) -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 300 } }
function Uninstall([string]$extra = '') {
    $q = (Get-ItemProperty $uk).QuietUninstallString
    $exe = ($q -split '"')[1]
    $p = Start-Process $exe -ArgumentList (@('/uninstall', '/silent', "/log=$log") + ($extra -split ' ' | Where-Object { $_ })) -PassThru -Wait
    Wait-Gone { (Test-Path $uk) -or (Test-Path (Join-Path $dir 'TopLeaf.exe')) -or (Test-Path (Join-Path $dir 'Uninstall TopLeaf.exe')) }
    Start-Sleep -Seconds 1
}

$hadRun = [bool](RunKeyValue)
Write-Host "== Installer manifest"
$bytes = [IO.File]::ReadAllBytes($Setup); $txt = [Text.Encoding]::UTF8.GetString($bytes)
Check 'Setup requests asInvoker (no admin prompt)' ($txt.Contains('level="asInvoker"'))
Check 'Setup is a single self-contained exe' ((Get-Item $Setup).Length -gt 100KB)

Write-Host "`n== Silent install (defaults)"
Start-Process $Setup -ArgumentList '/silent', '/nolaunch', "/log=$log" -Wait
foreach ($f in 'TopLeaf.exe', 'TopLeaf.exe.config', 'LICENSE.txt', 'Uninstall TopLeaf.exe') { Check "file $f" (Test-Path (Join-Path $dir $f)) }
$k = Get-ItemProperty $uk -ErrorAction SilentlyContinue
Check 'Installed apps entry (HKCU)' ($k -and $k.DisplayName -eq 'TopLeaf' -and $k.DisplayVersion -eq '1.0.0')
Check 'uninstall strings point into install folder' ($k.UninstallString -like "*$dir*" -and $k.QuietUninstallString -like '*/silent*')
Check 'Start menu shortcut' (Test-Path $lnk)
Check 'no desktop shortcut by default' (-not (Test-Path $desk))
Check 'no launch-at-sign-in by default' ($hadRun -or -not (RunKeyValue))
Check 'nothing written to HKLM' (-not (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\TopLeaf'))

Write-Host "`n== Installed app runs (self-test, separate test profile)"
$tdata = Join-Path ([IO.Path]::GetTempPath()) ('TopLeafSelf-' + [Guid]::NewGuid().ToString('N').Substring(0, 6))
$p = Start-Process (Join-Path $dir 'TopLeaf.exe') -ArgumentList "--data-dir=$tdata", '--selftest' -PassThru -Wait
Check "self-test exit code 0 ($(Get-Content (Join-Path $tdata 'selftest.txt') -ErrorAction SilentlyContinue))" ($p.ExitCode -eq 0)
Remove-Item $tdata -Recurse -Force -ErrorAction SilentlyContinue

Write-Host "`n== Silent uninstall removes everything (settings too)"
New-Item -ItemType Directory -Force $data | Out-Null
$hadData = Test-Path (Join-Path $data 'settings.json')
if (-not $hadData) { '{}' | Set-Content (Join-Path $data 'settings.json') }
Uninstall
Check 'install folder removed' (-not (Test-Path $dir))
Check 'Installed apps entry removed' (-not (Test-Path $uk))
Check 'Start menu shortcut removed' (-not (Test-Path $lnk))
Check 'settings removed (default)' (-not (Test-Path $data))
Check 'uninstaller temp copy cleaned up' (@(Get-ChildItem ([IO.Path]::GetTempPath()) -Filter 'TopLeaf-uninstall-*.exe' -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -gt (Get-Date).AddMinutes(-2) }).Count -le 1)

Write-Host "`n== Options: launch at sign-in + desktop shortcut, then keep settings"
Start-Process $Setup -ArgumentList '/silent', '/nolaunch', '/startup', '/desktop', "/log=$log" -Wait
Check 'launch-at-sign-in only when chosen' ([bool](RunKeyValue) -and (RunKeyValue) -like '*TopLeaf.exe*--startup*')
Check 'desktop shortcut only when chosen' (Test-Path $desk)
New-Item -ItemType Directory -Force $data | Out-Null
'{"Use24h":true}' | Set-Content (Join-Path $data 'settings.json')
Uninstall '/keepsettings'
Check 'Run entry removed on uninstall' (-not (RunKeyValue))
Check 'desktop shortcut removed' (-not (Test-Path $desk))
Check 'settings kept when asked' (Test-Path (Join-Path $data 'settings.json'))
Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue

Write-Host "`n== Reinstall over a running copy"
Start-Process $Setup -ArgumentList '/silent', '/nolaunch', "/log=$log" -Wait
$tdata = Join-Path ([IO.Path]::GetTempPath()) ('TopLeafRun-' + [Guid]::NewGuid().ToString('N').Substring(0, 6))
$app = Start-Process (Join-Path $dir 'TopLeaf.exe') -ArgumentList "--data-dir=$tdata" -PassThru
Start-Sleep -Seconds 4
Start-Process $Setup -ArgumentList '/silent', '/nolaunch', "/log=$log" -Wait
Check 'upgrade closes the running test copy and replaces files' ($app.HasExited -and (Test-Path (Join-Path $dir 'TopLeaf.exe')))
Remove-Item $tdata -Recurse -Force -ErrorAction SilentlyContinue
Uninstall
Check 'clean after final uninstall' (-not (Test-Path $dir) -and -not (Test-Path $uk) -and -not (Test-Path $lnk))
Write-Host "`nINSTALLER TEST: $($script:pass) passed, $($script:fail) failed"
exit $script:fail
