<div align="center">

# 🌿 TopLeaf

**A calm, iPhone/iPad-inspired status bar for the top of every Windows 11 display.**
Time and calendar on the left. Battery, network, volume and notifications on the right.
The centre stays free for your own island apps.

[![Download TopLeaf for Windows](https://img.shields.io/badge/Download-TopLeaf--Setup.exe-A7D39F?style=for-the-badge&logo=windows&logoColor=0A130D&labelColor=0B120E)](../../releases/latest)

Free · open source (MIT) · no account · no ads · no telemetry · no admin rights

![TopLeaf on a light wallpaper: a slim bar with the time top-left, islands in the centre, network, volume, battery and notifications top-right, with the calendar and two notification banners open](docs/images/preview-light.png)

</div>

> TopLeaf uses original artwork and only takes design inspiration from mobile status bars. It is not affiliated with Apple or Microsoft.

## Install

1. Open the [latest release](../../releases/latest).
2. Download **`TopLeaf-Setup.exe`**.
3. Double-click it and follow the short setup (it installs for your Windows account only — no administrator prompt).
4. TopLeaf starts. Find it later in the Start menu.

**Requirements:** Windows 11 (Windows 10 version 1809 or later also works) and .NET Framework 4.8, which Windows already includes.
Setup works **offline**: nothing is downloaded during installation and no other software is bundled.

**What Setup changes:** it copies TopLeaf to `%LOCALAPPDATA%\Programs\TopLeaf`, adds a Start-menu shortcut and an entry in
*Settings › Apps › Installed apps*. A desktop shortcut and *Launch when I sign in* are **off unless you tick them**.

### "Windows protected your PC" (SmartScreen)

The installer is **not code-signed yet** (a trusted certificate costs money; we are applying for free open-source signing,
see below). Windows may therefore show a SmartScreen warning for a new download. Before choosing *More info › Run anyway*,
make sure the file really came from this repository's Releases page and check its integrity:

```powershell
Get-FileHash .\TopLeaf-Setup.exe -Algorithm SHA256   # compare with SHA256SUMS.txt from the same release
gh attestation verify .\TopLeaf-Setup.exe --repo creasonda5404-maker/TopLeaf   # proves it was built by this repo's release workflow
```

Never turn off Microsoft Defender or SmartScreen to install TopLeaf. Passing automated scans does not guarantee that any
software is free of problems; if something looks wrong, don't run it and [report it](SECURITY.md).

### Uninstall

*Settings › Apps › Installed apps › TopLeaf › Uninstall.* This closes TopLeaf (giving the screen strip back), removes its
files, shortcuts, sign-in entry and settings. Tick *Keep my TopLeaf settings* if you plan to reinstall.

## What it does

| Where | What |
|---|---|
| **Top-left** | Time (12/24-hour, optional seconds and AM/PM) and date. Click for a calendar that drops down from the top, with month navigation and *Today*. No calendar account needed. |
| **Top-centre** | Left free. TopLeaf measures the space used by centre "island" apps (such as HeyClicky's notch and the Forest Focus study timer) from their window positions and keeps clear of them. You can also set a fixed centre space per display. |
| **Top-right** | Battery level and charging state (real Windows data; desktops without a battery show a plug or nothing — never a made-up percentage), Wi-Fi/Ethernet and internet state, volume, and a bell with an unread count. Each opens a small panel with quick controls and a shortcut to the matching Windows Settings page. |
| **Notifications** | TopLeaf's own notices (low battery, charging, connection lost/back, and `TopLeaf.exe --notify "Title" "Text"` for your scripts) slide down from the top-right corner, on one display only, and collect in a notification centre. Optional gentle sound and Do Not Disturb. |
| **Every display** | One bar per active display, one shared process. Mixed DPI (100–250 %+), negative coordinates, portrait screens, hot-plugging and mirrored displays are handled; settings are stored per display. |

**One slim bar, no background:** the bar is fully transparent by default, so your wallpaper shows through seamlessly.
*Auto* picks dark or light text per display to contrast with that display's wallpaper, and adds a soft glyph halo only
when the wallpaper would otherwise make text hard to read. An optional faint tint can be switched on in Settings.
Hovering shows a soft highlight only under the pointer. Empty parts of the bar are click-through.

![On a dark wallpaper TopLeaf switches to light text](docs/images/preview-dark.png)

### Optional: mirror Windows notifications

Off by default and only enabled after you read and accept a short disclosure in Settings. TopLeaf then uses Microsoft's
documented `UserNotificationListener` API, which Windows controls under *Settings › Privacy & security › Notifications*,
to read the notifications Windows already shows you (app name, title, text) and display a copy at the top-right.

- Copies stay in memory only — never written to disk, never sent anywhere — and are cleared when you turn it off.
- **Windows' own toast usually still appears at the bottom-right too.** TopLeaf does not and will not hide it, because
  that would need unsupported Explorer hooks. Tip: in *Settings › System › Notifications* you can turn off banners for
  an app while keeping it in the notification centre; TopLeaf will still mirror it.
- Unpackaged desktop apps don't get instant change events from this API, so TopLeaf checks every 2 seconds while the
  feature is on. Clicking a mirrored banner can't open the original app.
- If you revoke the permission in Windows, mirroring stops immediately and mirrored copies are discarded.

## What Windows can and cannot do

- **Top taskbar:** Windows 11 has no supported setting to move the taskbar to the top (Microsoft documents that option
  for Windows 10 only). TopLeaf never moves, hides or patches the taskbar. Use TopLeaf on top and the taskbar at the
  bottom; optionally turn on *Automatically hide the taskbar* in *Settings › Personalization › Taskbar › Taskbar behaviors*.
- **System tray icons** can't be relocated individually to the top.
- **Native notifications** can't be moved to the top through any supported API — TopLeaf can only *mirror* them (above).
- **Reserved strip:** TopLeaf reserves a slim strip at the top of each display with the documented app-bar API
  (`SHAppBarMessage`, the same mechanism the taskbar uses), so maximized windows sit below it. Turn this off per
  display in Settings. If TopLeaf is closed or crashes, Windows gives the space back (verified with a forced kill).
- **Wi-Fi network names** aren't shown: reading them requires location permission on Windows 11, which TopLeaf doesn't ask for.

## Safety and privacy by design

- Runs as a normal user process. No services, scheduled tasks, drivers, admin rights or shell extensions.
- No DLL injection, no hooks into Explorer or other apps, no taskbar patching, no keylogging, no screen capture.
  HeyClicky and Forest Focus are only *observed* (window title and rectangle); nothing in them is changed.
- Bars, panels and banners never take keyboard focus (no-activate windows) and don't cover the screen: each window is
  exactly the size of what it shows. Fullscreen games, videos and presentations hide the bar on that display.
- Software rendering only (no GPU device), nothing animates while idle; typically ~0.1 % CPU and ~90 MB RAM.
- No network access at all. Settings live in `%LOCALAPPDATA%\TopLeaf\settings.json`.

## Build from source

Needs only Windows (the C# compiler that ships with .NET Framework 4.8). No SDK, NuGet or downloads.

```powershell
git clone https://github.com/creasonda5404-maker/TopLeaf.git
cd TopLeaf
powershell -ExecutionPolicy Bypass -File .\build.ps1 -RunTests   # dist\TopLeaf.exe and dist\TopLeaf-Setup.exe
.\tests\install-test.ps1   # real per-user install/uninstall test
.\tests\ui-test.ps1        # drives the app on your real monitors (moves the mouse briefly)
```

Builds use Windows' legacy C# compiler, which is not bit-for-bit reproducible. Instead, every release is built by
[`release.yml`](.github/workflows/release.yml) from a tagged commit and published with SHA-256 checksums and a GitHub
build-provenance attestation, so you can verify exactly which commit and workflow produced it.

## Code signing

TopLeaf is unsigned today. Free code signing for open-source projects is available from the
[SignPath Foundation](https://signpath.org/) after review; we intend to apply once the project has a public release
history. Paid options (e.g. Azure Trusted Signing) are not used, to keep TopLeaf at $0.

## Contributing & security

See [CONTRIBUTING.md](CONTRIBUTING.md) and [SECURITY.md](SECURITY.md). Changes are listed in [CHANGELOG.md](CHANGELOG.md).

## License

[MIT](LICENSE). Third-party notices: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
