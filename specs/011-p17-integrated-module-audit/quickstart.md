# Quickstart: P1.7 Validation

1. Build staging (Release app, Launcher, HostPatcher):
   `python -B BuildTools/Tests/build_staging.py`
2. Run full permanent suite in background/isolated desktop:
   `python -B BuildTools/Tests/run_suite.py --app versions/DEV.staging/application/DiscForge-CHD.exe --report versions/DEV/p17/suite-report.json`
3. Generate evidence under `versions/DEV/p17/` (compliance/docs/changelog/gate-coverage/module-matrix, isolated UI, real conversion, read-only real-folder validation if present):
   `python -B BuildTools/Tests/generate_p17_evidence.py`
4. Run DEV gate (fail-closed build + suite + evidence + promotion preserving DEV data + shortcut validation + production hash checks):
   `python -B BuildTools/Tests/validate_dev.py`
5. Verify production `versions/2.7.0`, `versions/DEV/data`, changelog 10-topic `2.7.0 DEV`, context ≤500 chars, branch `dev`, HEAD unchanged and no commit/push/tag/release.
