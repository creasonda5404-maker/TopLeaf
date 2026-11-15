# Release checklist

1. [ ] `main` is green: CI, CodeQL (no open high/critical alerts), Dependabot PRs reviewed.
2. [ ] Version bumped in **both** `src/App/Program.cs` and `installer/Setup.cs` (`Version = "x.y.z"`), plus
       `AssemblyVersion`/`AssemblyFileVersion`, and `CHANGELOG.md` updated.
3. [ ] Local checks on a real PC:
   - `.\build.ps1 -RunTests` — all unit checks pass
   - `.\tests\install-test.ps1` — install / self-test / uninstall pass
   - `.\tests\ui-test.ps1` — on at least two displays with different scaling, if available
   - `.\tools\privacy-audit.ps1 -Extra <your name>,<your machine>` — no findings
4. [ ] Changes reviewed and merged to `main` through a pull request.
5. [ ] Tag the reviewed commit: `git tag -s vX.Y.Z` (or `-a`) and `git push origin vX.Y.Z`.
6. [ ] The *Release* workflow builds from the tag, runs tests, audit and installer test, a Defender scan where the
       runner supports it, writes `SHA256SUMS.txt`, creates a provenance attestation and publishes the release.
7. [ ] Download the published `TopLeaf-Setup.exe` on a clean account and verify:
       `Get-FileHash` matches `SHA256SUMS.txt`, and `gh attestation verify TopLeaf-Setup.exe --repo creasonda5404-maker/TopLeaf` passes.
8. [ ] Install, launch, uninstall once from the published file.
9. [ ] Never upload release assets by hand.
