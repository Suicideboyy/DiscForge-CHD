# Quickstart: P2.0 validation

```powershell
# 1. Validate syntax and components
python -B BuildTools/Tests/ci_checks.py syntax
python -B BuildTools/Tests/ci_checks.py components

# 2. Build DEV staging and run the complete suite
python -B BuildTools/Tests/build_staging.py
python -B BuildTools/Tests/run_suite.py --report versions/DEV/p20/suite-report.json

# 3. Build the stable 2.8.0 candidate package and corresponding source
./fontes/build.ps1
python -B BuildTools/Tests/make_corresponding_source.py --version 2.8.0

# 4. Generate P2.0 evidence (fresh install, screenshots, docs/pages/links, cleanup)
python -B BuildTools/Tests/generate_p20_evidence.py

# 5. Run the P2.0 gate (preserves the 55 P1.8 checks and promotes DEV)
python -B BuildTools/Tests/validate_p20.py
```

Never run `Publish.ps1 -Stable`, commit, push, tag or publish while G8/MAME and cover-source compliance remain `open-blocked` or before owner approval.
