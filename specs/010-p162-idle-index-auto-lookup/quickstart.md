# Quickstart Validation: P1.6.2

```powershell
# Build Release app/Launcher/HostPatcher (staging only)
python -B BuildTools/Tests/build_staging.py

# P162 self-tests
.\versions\DEV.staging\application\DiscForge-CHD.exe --p162-test index_lifecycle $env:TEMP\p162-lifecycle.json
.\versions\DEV.staging\application\DiscForge-CHD.exe --p162-test index_recovery_bounds $env:TEMP\p162-recovery.json
.\versions\DEV.staging\application\DiscForge-CHD.exe --p162-test analysis_gate_cancel $env:TEMP\p162-gate.json

# Read-only real-folder validation (isolated desktop/data root; never modifies the collection)
python -B BuildTools/Tests/validate_p162_real.py --out versions/DEV/p162/real-validation.json

# Generate P162 evidence and run DEV gate
python -B BuildTools/Tests/generate_p162_evidence.py
python -B BuildTools/Tests/validate_dev.py
```

Expected user-visible observations:
- First real analysis (~642 files) reads each file once; reopen with same isolated data root reports 0 content reads, 642 reused entries, unchanged index signature, 0 idle read/write bytes.
- Selecting at least five real games consecutively automatically identifies metadata and loads covers; Retry is never clicked; no conversion starts.
- Status shows analysis/probe/query activity and only becomes Ready when idle; logs end with `Application idle.`.
