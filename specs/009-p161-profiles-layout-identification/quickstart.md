# Quickstart / Validation — P1.6.1

All commands from repo root on `dev`; no commit/push/merge/tag/release; no new benchmarks.

## Build
`python -B BuildTools/Tests/build_staging.py` → Release locked app/Launcher/HostPatcher, 0 warnings.

## Self-tests
`DiscForge-CHD.exe --p161-test <archive_probe|metadata_region_fallback|layout_preferences> <report.json>`.

## Isolated UI (mock transport, no network)
Fixtures: `BuildTools/Tests/p161_fixtures.py` (`build_ui_fixtures`, `write_preferences`).
`DiscForge-CHD.exe --p161-ui-test <report.json> <fixtures-dir> [screenshots-dir]` on isolated desktop with
isolated `CHDOPT_DATA_ROOT`/`CHDOPT_TEST_CACHE`.

## Evidence / suite / gate
`python -B BuildTools/Tests/generate_p161_evidence.py` → `versions/DEV/p161/` (MAME/cover audits, docs/changelog,
P161 UI + screenshots, UI smoke 21 screenshots, functional 64 MB real conversion, manifest).
`python -B BuildTools/Tests/run_suite.py --report <path>` → expect 219/219 PASS.
`python -B BuildTools/Tests/validate_dev.py` → fail-closed build/suite/evidence/promotion/shortcut/production checks.
