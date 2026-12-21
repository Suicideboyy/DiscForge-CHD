# Quickstart / Validation Guide — P1.3 + P1.4

All commands run from repository root on branch `dev`; no commit/push/merge/tag/release.

## Build staging (Release, locked restore)
`python -B BuildTools/Tests/build_staging.py`
Expected: `BUILD_OK`, 0 warnings, `versions/DEV.staging/application` with app/Launcher/HostPatcher.

## Focused checks
- P1.3 self-tests/evidence: `python -B BuildTools/Tests/generate_p13_evidence.py`
  Runs cases `early_metadata`, `cancel_extraction/prefetch/encoding/verify/post_verify`,
  `preferences_restore`, `changelog`, `settings_translations`, `profile_notes` on isolated data,
  then writes `compatibility-matrix.json`, `cancel-metrics.json`, `changelog-check.json`,
  `early-metadata-evidence.json` under `versions/DEV/p13-p14/`.
- Live metadata-during-extraction UI evidence (isolated desktop, temp fixture):
  `python -B BuildTools/Tests/run_p13_metadata_evidence.py`
  Writes `metadata-during-extraction.json` + `.png` into `versions/DEV/p13-p14/`.
- Evidence + real conversion + representative benchmarks (isolated):
  `python -B BuildTools/Tests/generate_p101_evidence.py --out versions/DEV/p13-p14 --phase P1.3+P1.4`
- Full suite: `python -B BuildTools/Tests/run_suite.py --report <path>`
  Expected: 203 tests PASS (184 baseline + 19 P1.3/P1.4).
- DEV gate: `python -B BuildTools/Tests/validate_dev.py`
  Fail-closed: builds, runs suite, validates evidence/hash link, promotes `versions/DEV/application`
  preserving `versions/DEV/data`, updates single `DiscForge CHD DEV` shortcut, validates startup
  through the actual `.lnk` on an isolated desktop, verifies production 2.7.0 and Git HEAD unchanged.

## Manual isolated UI modes (test seams only)
`DiscForge-CHD.exe --p13-ui-cancel-test <report> cancel|close|metadata <input> <output> <extra>`
with `CHDOPT_DATA_ROOT`, `CHDOPT_TEST_CACHE`, `CHDOPT_TEST_EXTRACT_DELAY_MS`.
`--p13-startup-test <report> [alternateFolder]` validates startup queue restore without auto-start.

## Non-intrusive rules
UI tests run only on an isolated desktop; no real game collection/archives are modified or committed;
production `versions/2.7.0` and prior evidence `versions/DEV/p101` are never overwritten.
