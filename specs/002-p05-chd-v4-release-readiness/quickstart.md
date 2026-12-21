# Quickstart Validation Guide: P0.5

## Build wrapper candidates

```powershell
powershell -ExecutionPolicy Bypass -File BuildTools/ChdV4/build.ps1 `
  -Profile amd-zen3 `
  -MameRoot <src-amd> -Compiler <isolated-msys>/ucrt64/bin/g++.exe `
  -LibraryRoot <src-amd>/build/mingw-gcc/bin/x64/Release `
  -Output versions/DEV/chd-v4-candidates/chd-v4-amd-zen3.exe
powershell -ExecutionPolicy Bypass -File BuildTools/ChdV4/build.ps1 `
  -Profile x64 `
  -MameRoot <src-x64> -Compiler <isolated-msys>/ucrt64/bin/g++.exe `
  -LibraryRoot <src-x64>/build/mingw-gcc/bin/x64/Release `
  -Output versions/DEV/chd-v4-candidates/chd-v4-x64.exe
```

## Benchmark candidates vs current wrapper

```powershell
python BuildTools/ChdV4/benchmark_wrapper.py --runs 5 `
  --current versions/DEV/application/app/...temporary-current-wrapper-or-archived-hash `
  --amd versions/DEV/chd-v4-candidates/chd-v4-amd-zen3.exe `
  --generic versions/DEV/chd-v4-candidates/chd-v4-x64.exe `
  --json versions/DEV/chd-v4-candidates/wrapper-benchmark.json
```

(The current wrapper is archived from the installed DEV app before promotion into a temp validation path.)

## Permanent test suite

```powershell
python BuildTools/Tests/run_suite.py --app versions/DEV.staging/application/DiscForge-CHD.exe `
  --categories unit,integration,security,integrity,compatibility,conversion,cpu-selection,unicode-staging,packaging `
  --report versions/DEV/test-report.json
python BuildTools/Tests/run_suite.py --categories ui-smoke --report versions/DEV/ui-report.json
```

Runner exits 0 for all selected tests passed, 1 for test failures, 2 for configuration/setup errors. Remote CI status stays pending; local workflow syntax/static checks run through the packaging/CI tests.

## DEV gate & production protection

1. Stage release build to `versions/DEV.staging/application` (0 warnings/errors, version 2.7.0).
2. Run suite and wrapper/component/packaging validations against staging.
3. Promote to `versions/DEV/application` with backup, verify `versions/DEV/data` preservation, run direct/launcher/shortcut launch/close, ensure no residual process.
4. Verify production `versions/2.7.0` hashes/count/bytes unchanged; no commit/push/tag/release.
