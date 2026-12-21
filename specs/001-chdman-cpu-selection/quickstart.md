# Quickstart Validation Guide

## Prerequisites

- Work on `dev`; never touch `versions/2.7.0`.
- Preserve `versions/DEV/data`.
- Existing P0.4.1 candidates remain in `versions/DEV/chdman-candidates/` (approved binaries must not be recompiled).
- Use disposable synthetic fixtures only; no game images.

## Build staging (DEV newer application without touching production)

```powershell
# Custom staging build modeled on fontes/build.ps1, output to versions/DEV.staging/application
# (no application version bump, no Publish.ps1, no versions/2.7.0 writes)
```

## Selection self-test (simulated + actual hardware)

```powershell
$env:CHDOPT_TEST_CACHE = "$env:TEMP\discforge-p042-cache"
versions/DEV.staging/application/DiscForge-CHD.exe --tool-selection-test "$env:TEMP\selection.json"
```

Expected on current AMD Ryzen 7 5700X:
- simulated cases all pass; Intel/unknown/incompatible/missing-feature/OS-off/fallback cases select Generic as specified;
- actual CPU vendor `AuthenticAMD`, family `25`, model `33`, `selected == "AMD Zen 3"`, `fallback_used == false`, `v4_compatible == true`;
- staged cache contains both `chdman-amd-zen3.exe` and `chdman-x64.exe` with pinned hashes, plus `chd-v4.exe`; no `chdman.exe`.

## Regression and integration tests

```powershell
python BuildTools/Tests/chdman_integration_regression.py `
  --app versions/DEV.staging/application/DiscForge-CHD.exe `
  --fixtures "$env:TEMP\p04-tests" `
  --report versions/DEV/chdman-candidates/p042-test-report.json
```

Covers the 58 prior cases (updated for two variants), selection simulations, real hardware selection, PS1/PS2 v5 and v4, cancel/resume/verify, Unicode/accent/CJK/emoji/space/long paths, output/original integrity, CHD v4 wrapper guard simulation, embedded binary presence/integrity, and DEV/production isolation.

## DEV installation gate

1. Validate staging (58+ tests, selection self-test, production snapshot unchanged).
2. Back up current `versions/DEV/application`; promote staging application; verify `versions/DEV/data` snapshot unchanged.
3. Run post-install direct app, launcher, shortcut launch/close validation.
4. Remove/retain backup after success per checkpoint rule; keep single `DiscForge CHD DEV` shortcut.
5. Verify production 2.7.0 hashes/count/bytes unchanged and no git commit/push/tag/release.
