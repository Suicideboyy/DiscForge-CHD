# Quickstart: P1.1 Validation

All commands from repo root on `dev`, PowerShell 7.1+ (`pwsh --version` first). Non-intrusive only (background suites, isolated desktop UI tests, reduced-priority benchmarks, DEV staging only; source deletion OFF; never run the real 642-file queue).

## Build (Release, DEV staging)
```powershell
pwsh -NoProfile -File BuildTools/Tests/build_staging.py   # or the phase build script used by validate_dev.py
```
(Use the existing staging/gate scripts exactly as P1.0.1 did; do not invoke `fontes/build.ps1` outside the authorized DEV checkpoint flow.)

## Focused checks
```powershell
# P1.1 C# self-tests (policy tiers, limits, log rendering, queues, space precheck)
& versions/DEV.staging/application/DiscForge-CHD.exe --p11-test policy <out.json>
# Archive boundary matrix via --archive-test on synthetic fixtures (67,108,864 fails clear / 128MiB ok)
python BuildTools/Tests/run_suite.py --categories unit,integration,security --report versions/DEV/p11/suite-focused.json
```

## Full validation
```powershell
python BuildTools/Tests/run_suite.py --report versions/DEV/p11/suite-full.json
python BuildTools/Tests/validate_dev.py
python BuildTools/Tests/bench_p11_pipeline.py --phase before   # BEFORE implementation
python BuildTools/Tests/bench_p11_pipeline.py --phase after    # AFTER implementation
```

## Real archives (read-only, DEV staging only)
Convert only the two owner files individually via `--run-queue-test`/profile test into `versions/DEV/p11/real/` outputs; assert CHD verify passes, source SHA-256 unchanged, temp cleaned. Never delete sources; `Delete=false` asserted in every test settings object.
