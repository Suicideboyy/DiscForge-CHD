# Quickstart: P1.8 Validation

1. Build staging (Release app, Launcher, HostPatcher):
   `python -B BuildTools/Tests/build_staging.py`
2. Generate P1.8 evidence under `versions/DEV/p18/` (compliance/docs/changelog/version/gate coverage, P162+P18 isolated UI, read-only real validation, 64 MB real conversion captures, manifest):
   `python -B BuildTools/Tests/generate_p18_evidence.py`
3. Run full permanent suite in background/isolated desktop:
   `python -B BuildTools/Tests/run_suite.py --app versions/DEV.staging/application/DiscForge-CHD.exe --report versions/DEV/p18/suite-report.json`
4. Run DEV gate (fail-closed build + suite + evidence + promotion preserving DEV data + single shortcut validation + production 2.7.0 hash checks):
   `python -B BuildTools/Tests/validate_dev.py`
5. Verify production `versions/2.7.0`, `versions/DEV/data`, version `2.8.0 DEV`, changelog DiscForge CHD 2.8.0 DEV 10 topics, context ≤500 chars, branch `dev`, HEAD unchanged and no commit/push/tag/release.
