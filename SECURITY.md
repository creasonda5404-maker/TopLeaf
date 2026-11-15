# Security policy

## Reporting a vulnerability

Please **do not open a public issue** for security problems. Use GitHub's private reporting:
*Security* tab › *Report a vulnerability* on this repository. We aim to acknowledge reports within 7 days.

Useful details: TopLeaf version, Windows version/build, steps to reproduce, and impact.

## Supported versions

Only the latest release receives fixes.

## What TopLeaf does and doesn't do

- Runs per-user, without administrator rights; installs to `%LOCALAPPDATA%\Programs\TopLeaf`.
- Makes no network connections and collects no telemetry.
- Uses only documented Windows APIs: app bars (`SHAppBarMessage`), power status, Core Audio volume, network
  connectivity, and (optional, opt-in) `UserNotificationListener`.
- Does not inject code, hook other processes, capture the screen, read keystrokes, or modify Windows security settings.
- Optional notification mirroring keeps contents in memory only.

## Verifying a download

Each release includes `SHA256SUMS.txt` and a GitHub build-provenance attestation:

```powershell
Get-FileHash .\TopLeaf-Setup.exe -Algorithm SHA256
gh attestation verify .\TopLeaf-Setup.exe --repo creasonda5404-maker/TopLeaf
```

The installer is currently not code-signed, so SmartScreen may warn. Verify the source and checksum instead of
disabling any protection. Automated scans passing is not a guarantee that software is safe.
