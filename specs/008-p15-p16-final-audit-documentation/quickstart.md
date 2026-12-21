# Quickstart / Validation Guide — P1.5 + P1.6

All commands run from repository root on branch `dev`; no commit/push/merge/tag/release.

## Build staging (Release, locked restore)
`python -B BuildTools/Tests/build_staging.py`
Expected: `BUILD_OK`, 0 warnings, `versions/DEV.staging/application` with app/Launcher/HostPatcher.

## Focused self-tests
`DiscForge-CHD.exe --p15-test <case> <report.json>`:
`cover_sidecar`, `custom_profiles`, `chdman_selection`, `configuration_log`, `audit_paths`,
`viewer_info`, `preferences`.

## Isolated UI tests
- `--p15-ui-test <report.json> <fixture-root>` validates dropdown/effective settings,
  preset-to-Manual, custom create/update/delete, main-panel delete confirmation, Performance/
  CHDman preference, owned 100%/fit/ESC cover viewer and a real PS1 conversion (isolated desktop).
- Existing `--ui-smoke`, `--p13-ui-cancel-test`, `--p13-startup-test` regressions cover UI,
  cancellation/close and startup restore (including new preferences/custom profile).

## Evidence + full suite + DEV gate
- `python -B BuildTools/Tests/generate_p15_evidence.py`
  Writes compliance/docs/changelog audits, isolated P15 UI + smoke screenshots, a functional
  64 MB real conversion report (not a benchmark) and `evidence-manifest.json` under
  `versions/DEV/p15-p16/`; syncs local source-bundle licenses/offer material/checksums.
- Historical representative benchmark artifacts are validated without rerun
  (`p101_representative_benchmark_report`, gate historical check); no new benchmark is run.
- `python -B BuildTools/Tests/run_suite.py --report <path>`
  Expected: 213 tests PASS (203 baseline + 10 P1.5/P1.6).
- `python -B BuildTools/Tests/validate_dev.py`
  Fail-closed: builds, runs suite, validates P15 evidence/link, promotes `versions/DEV/application`
  preserving `versions/DEV/data`, updates single `DiscForge CHD DEV` shortcut, validates startup
  through actual `.lnk` on isolated desktop, verifies production 2.7.0 and Git HEAD unchanged.

## Non-intrusive rules
UI tests run only on an isolated desktop; no real game collection/archives modified or committed;
production `versions/2.7.0`, DEV data and prior evidence directories are not overwritten.
