# Changelog

All notable changes to TopLeaf. Format based on [Keep a Changelog](https://keepachangelog.com/); versions follow
[Semantic Versioning](https://semver.org/).

## [1.0.0] - 2026-11-14

### Added
- One slim status bar (28-34 DIP) on every display: time and date top-left; network, volume, battery and
  notifications top-right; fully transparent by default (optional tint), no containers. Auto text colour per display
  for contrast with its wallpaper (read via IDesktopWallpaper, no screen capture) with a glyph halo only when needed,
  hover highlights only under the pointer, click-through empty areas, responsive hiding of secondary icons on narrow displays, minimal and
  auto-collapse modes, reduced-motion support.
- Drop-down panels: calendar with month navigation, battery details, network state, volume slider and mute,
  notification centre with Do Not Disturb.
- Top-right notification banners on one display at a time, with optional gentle sound; low-battery, charging and
  connection notices; `--notify` for scripts.
- Optional, opt-in mirroring of Windows notifications via `UserNotificationListener` (in-memory only).
- Automatic centre exclusion for HeyClicky's notch and Forest Focus islands, with per-display manual override.
- Reserved top strip via the Windows app-bar API (per display, can be turned off).
- Per-user installer `TopLeaf-Setup.exe` with clean uninstall from Installed apps.
- Unit tests (logic, simulated monitors/battery/network), real-monitor UI test, installer test, privacy audit,
  CI, CodeQL and a release workflow with checksums and build provenance.
