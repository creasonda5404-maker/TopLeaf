# Privacy and secret audit. Fails (exit 1) if any file that would be published contains a credential pattern,
# a personal path, an e-mail address, or one of the extra terms given (for example your user and computer name).
#   .\tools\privacy-audit.ps1                      # current user name and computer name are always checked
#   .\tools\privacy-audit.ps1 -Extra 'term1','term2'
param([string[]]$Extra = @())
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    $files = @()
    if (Test-Path (Join-Path $root '.git')) { $files = @(git ls-files --cached --others --exclude-standard) }
    if ($files.Count -eq 0) { $files = Get-ChildItem -Recurse -File | Where-Object { $_.FullName -notmatch '\\(dist|obj|\.git)\\' } | ForEach-Object { Resolve-Path -Relative $_.FullName } }
    $files = $files | ForEach-Object { $_ -replace '^\.\\', '' } | Where-Object { $_ -and (Test-Path $_) }

    $patterns = [ordered]@{
        'GitHub token'          = '(ghp|gho|ghu|ghs|ghr)_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}'
        'AWS key'               = 'AKIA[0-9A-Z]{16}'
        'Slack token'           = 'xox[abprs]-[A-Za-z0-9-]{10,}'
        'Private key'           = '-----BEGIN [A-Z ]*PRIVATE KEY-----'
        'Generic API key'       = '(?i)(api[_-]?key|secret|password|passwd|token)\s*[:=]\s*["''][^"''\s]{8,}["'']'
        'OpenAI/Anthropic key'  = 'sk-(ant-)?[A-Za-z0-9_-]{20,}'
        'Personal Windows path' = '(?i)[A-Z]:\\Users\\(?!Public\\|runneradmin\\|<)[A-Za-z0-9._-]+'
        'E-mail address'        = '[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}'
    }
    $allowEmail = '(?i)noreply@|@example\.(com|org)|@users\.noreply\.github\.com'
    $Extra = @($Extra | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() }) # "-File" passes lists as one string
    $terms = @($env:USERNAME, $env:COMPUTERNAME) + $Extra | Where-Object { $_ -and $_.Length -ge 3 -and $_ -notin @('runneradmin', 'runner') } | Select-Object -Unique

    $findings = @()
    foreach ($f in $files) {
        $item = Get-Item $f
        if ($item.Length -gt 5MB) { continue }
        $bytes = [IO.File]::ReadAllBytes($item.FullName)
        $text = [Text.Encoding]::UTF8.GetString($bytes)
        $isBinary = $bytes.Length -gt 0 -and ($bytes[0..([Math]::Min(4096, $bytes.Length) - 1)] -contains 0)
        if (-not $isBinary) {
            foreach ($k in $patterns.Keys) {
                foreach ($m in [regex]::Matches($text, $patterns[$k])) {
                    if ($k -eq 'E-mail address' -and $m.Value -match $allowEmail) { continue }
                    if ($f -like 'tools\privacy-audit.ps1') { continue } # this file contains the patterns themselves
                    $line = ($text.Substring(0, $m.Index) -split "`n").Count
                    $findings += "$f`:$line  [$k]"
                }
            }
        }
        $hay = if ($isBinary) { [Text.Encoding]::Unicode.GetString($bytes) + [Text.Encoding]::ASCII.GetString($bytes) } else { $text }
        foreach ($t in $terms) { if ($hay.IndexOf($t, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $findings += "$f  [private term #$([array]::IndexOf($terms, $t) + 1)]" } }
    }
    Write-Host "Privacy/secret audit: scanned $($files.Count) file(s), $($terms.Count) private term(s), $($patterns.Count) pattern(s)."
    if ($findings.Count) { $findings | ForEach-Object { Write-Host "  FINDING  $_" }; exit 1 }
    Write-Host '  No findings.'
    exit 0
}
finally { Pop-Location }
