# Contributing to TopLeaf

Thanks for helping! TopLeaf aims to stay small, calm, safe and dependency-free.

## Ground rules

- **No new dependencies** (NuGet packages, downloaded binaries, fonts or images you don't own). TopLeaf builds with the
  C# compiler that ships with Windows. If a dependency seems essential, open an issue first.
- **Supported Windows APIs only.** No DLL injection, Explorer/taskbar patching, global keyboard hooks, screen capture,
  undocumented APIs, or anything that needs administrator rights.
- **Never steal focus.** Bar, panel and banner windows must stay no-activate. Only windows the user explicitly opens
  (Settings) may activate.
- **Privacy:** no network calls, no telemetry, no logging of notification contents.
- **Original artwork only.** Don't contribute Apple (or other proprietary) assets, icons or screenshots.
- C# 5 language level (the in-box compiler). Keep pure logic in `src/Core` with unit tests in `tests/Tests.cs`.

## Workflow

1. Fork, create a branch.
2. `powershell -ExecutionPolicy Bypass -File .\build.ps1 -RunTests` — all checks must pass.
3. If you touched UI or placement, run `tests\ui-test.ps1` on your monitors and say which setup you used in the PR.
4. Run `tools\privacy-audit.ps1` before pushing.
5. Open a pull request describing what changed and how you tested it. Mark simulated vs real-hardware testing clearly.

CI runs for pull requests with a read-only token and no secrets.

## Releases

Maintainers follow [docs/RELEASE-CHECKLIST.md](docs/RELEASE-CHECKLIST.md). Release files are only ever built by the
release workflow from a tag.
