# Writes SHA256SUMS.txt for release files, or verifies downloaded files against it.
#   .\tools\checksums.ps1 -Files dist\TopLeaf-Setup.exe -Out dist\SHA256SUMS.txt
#   .\tools\checksums.ps1 -Verify path\to\SHA256SUMS.txt     (run in the folder holding the downloads)
param([string[]]$Files, [string]$Out, [string]$Verify)
$ErrorActionPreference = 'Stop'
if ($Verify) {
    $dir = Split-Path (Resolve-Path $Verify) -Parent
    $bad = 0
    foreach ($line in Get-Content $Verify) {
        if ($line -notmatch '^([0-9a-f]{64})\s+\*?(.+)$') { continue }
        $path = Join-Path $dir $Matches[2]
        if (-not (Test-Path $path)) { Write-Host "MISSING  $($Matches[2])"; $bad++; continue }
        $h = (Get-FileHash $path -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($h -eq $Matches[1]) { Write-Host "OK       $($Matches[2])" } else { Write-Host "MISMATCH $($Matches[2])"; $bad++ }
    }
    exit $bad
}
$lines = foreach ($f in $Files) { '{0}  {1}' -f (Get-FileHash $f -Algorithm SHA256).Hash.ToLowerInvariant(), (Split-Path $f -Leaf) }
Set-Content -Path $Out -Value $lines -Encoding ascii
Get-Content $Out
