# Quickstart Validation — P1.0

## Prerequisites
- Windows x64, .NET SDK 10.0.405 (`global.json`), Python 3.12, locked NuGet restore.
- Existing `fontes/tools` pinned binaries untouched.

## Build DEV staging (no production writes)
```powershell
python BuildTools\Tests\build_staging.py
```
Expected: `BUILD_OK` with `DiscForge-CHD.exe`, `app/DiscForge-CHD.dll`, `app/DiscForge.Launcher.dll`, licenses; zero errors/warnings.

## Run non-graphical tests in background
```powershell
python BuildTools\Tests\run_suite.py --categories unit,integration,security,integrity,compatibility,conversion,cpu-selection,unicode-staging,packaging,ui-smoke --exclude ui-smoke --app versions\DEV.staging\application\DiscForge-CHD.exe --report versions\DEV\p10\report-nonui.json
```
(Or use background process; tests use isolated temp roots.)

## Run UI smoke + screenshots on isolated desktop
```powershell
python BuildTools\Tests\run_suite.py --categories ui-smoke --app versions\DEV.staging\application\DiscForge-CHD.exe --report versions\DEV\p10\report-ui.json
```
The suite invokes `suite/isolated_desktop.py`; no window appears on the active desktop.

## Run profile benchmarks
```powershell
python BuildTools\Tests\bench_profiles.py --app versions\DEV.staging\application\DiscForge-CHD.exe --out versions\DEV\p10\profile-benchmarks.json
```
Expected: six profiles / CD+DVD variants measured with encode/extract/verify times, size/ratio, CPU/memory, integrity true.

## Validate DEV installation and shortcut (isolated desktop)
- Copy staging to `versions/DEV/application` only after staging validation succeeds; preserve `versions/DEV/data`.
- Resolve and launch `DiscForge CHD DEV` shortcut target on private desktop; assert maximized startup and clean shutdown.

## Manual visual review
Open `versions/DEV/p10/after/` screenshots: 1280x720, 1366x768, 1920x1080, 2560x1440, DPI simulations, EN/PT, settings/about, advanced manual, log states.
