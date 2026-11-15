# Security report — TopLeaf 1.0.0 (pre-release review, 2026-11-14)

## Scope

Source in this repository, the built `TopLeaf.exe` and `TopLeaf-Setup.exe`, and the GitHub workflows.

## Dependencies and licences

- **Third-party runtime dependencies: none.** No NuGet packages, no bundled binaries, fonts, images or sounds.
- Build uses Windows' in-box .NET Framework 4.8 C# compiler and Windows Runtime metadata (part of Windows).
- CI actions are pinned to full commit SHAs (checkout v7.0.1, upload-artifact v7.0.2, attest-build-provenance v4.2.2,
  codeql-action v4.39.3); Dependabot keeps them current. All MIT-licensed. Licence of the project: MIT.
- Dependency vulnerability scanning: there is no package manifest to scan; Dependabot covers the workflow actions.

## Privileges and attack surface

| Area | Finding |
|---|---|
| Elevation | App and installer manifests request `asInvoker`; installer writes only to HKCU and the user profile (verified: nothing under HKLM). |
| Network | No sockets, HTTP clients or update checks in the code. |
| IPC | Named kernel objects in the `Local\` (per-session) namespace: single-instance mutex and three auto-reset events. `--notify` writes a ≤4 KB text file in the user's own `%LOCALAPPDATA%\TopLeaf\inbox`; contents are only displayed as text. |
| Other processes | Read-only window queries (title, rectangle, z-order) of HeyClicky and Forest Focus; TopLeaf only re-orders its *own* windows. No hooks, no injection, no `SetWindowsHookEx`, no screen capture. |
| Input | `GetAsyncKeyState` is used for the two **mouse buttons only**, and only while a drop-down panel is open, to close it on an outside click. No keyboard state is read. |
| Notifications | Optional `UserNotificationListener` mirroring is off by default, needs in-app consent plus Windows' permission, keeps contents in memory only, and stops when permission is revoked. |
| Desktop changes | App bar reservation through `SHAppBarMessage` (documented). Released on exit, on unhandled exceptions, and by Explorer itself after a forced kill (verified: space restored within 3 s). |
| Startup | Run-key entry only when the user enables it (default off), removed by the uninstaller. |
| Uninstall | Stage-1 copies itself to `%TEMP%`, stage-2 removes files/keys and then deletes its temp copy via `cmd /c del` after a short delay. |
| Rendering | `RenderMode.SoftwareOnly`: no Direct3D device. |

## Automated checks performed locally

- Unit tests: 180/180 passed (logic + simulated hardware configurations).
- Installer test: 25/25 passed (install, self-test, uninstall, options, keep-settings, upgrade over a running copy),
  run from a normal Explorer-launched shell. Note for maintainers: shells started inside an MSIX-packaged app (for
  example an AI coding assistant's terminal) have their HKCU and new AppData folders virtualized by Windows, so
  installer checks run there do not reflect the real system.
- Real-monitor UI test: 26/26 passed (3 displays at 100 %, 225 %, 250 %; never focused in ~900 samples).
- Click-through check: empty bar areas hit the desktop window; centre islands stay above TopLeaf.
- Privacy/secret audit (`tools/privacy-audit.ps1`): no findings in 48 files; built binaries contain no user or machine names.
- Microsoft Defender custom scan of `dist\` (`MpCmdRun -Scan -ScanType 3`): no threats found. (A clean scan is not a guarantee.)

## Not yet performed (needs the published repository)

- GitHub CodeQL, secret scanning and push protection: workflows/config are ready; they run once the repository exists.
- Release workflow (checksums, provenance attestation, Defender scan on the runner) has not run yet.

## Known limitations

- **Unsigned binaries.** SmartScreen may warn on first download. Free OSS signing via SignPath Foundation is the
  planned route; users should verify SHA-256 and the provenance attestation.
- Builds are not bit-for-bit reproducible (legacy compiler without `/deterministic`); provenance attestation is the
  integrity mechanism.
- Windows Do Not Disturb state is not exposed through a documented API to desktop apps; TopLeaf honours fullscreen,
  presentation and quiet-time states plus its own Do Not Disturb switch. Mirrored notifications may therefore appear
  while Windows' DND is on unless TopLeaf's own DND is on too.
