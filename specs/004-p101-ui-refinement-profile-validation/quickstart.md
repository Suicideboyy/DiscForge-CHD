# Quickstart Validation — P1.0.1

```powershell
# Build DEV staging (locked restore Release app+Launcher+HostPatcher)
python BuildTools\Tests\build_staging.py

# Non-graphical + isolated-desktop full suite
python BuildTools\Tests\run_suite.py --app versions\DEV.staging\application\DiscForge-CHD.exe --report versions\DEV\p101\suite-report.json --keep

# Real conversion isolated UI evidence
python BuildTools\Tests\run_real_conversion_ui.py --app versions\DEV.staging\application\DiscForge-CHD.exe --out versions\DEV\p101\real-conversion

# Representative 64MB fixtures, 3 runs per configuration
python BuildTools\Tests\bench_profiles_representative.py --app versions\DEV.staging\application\DiscForge-CHD.exe --out versions\DEV\p101\profile-benchmarks-representative.json --runs 3 --size-mb 64

# Generate smoke + real-conversion + representative 64MB benchmark evidence and hash manifest
python BuildTools\Tests\generate_p101_evidence.py --app versions\DEV.staging\application\DiscForge-CHD.exe --out versions\DEV\p101 --runs 3 --size-mb 64

# DEV gate (locked build, full suite, hash-verified promotion, DEV data, actual shortcut .lnk launch, baseline production/git)
python BuildTools\Tests\validate_dev.py --repo .
```
Screenshots before: `versions/DEV/p101/before`; after: `versions/DEV/p101/after`; real conversion: `versions/DEV/p101/real-conversion`; manifest: `versions/DEV/p101/evidence-manifest.json`; production baseline: `versions/DEV/p101/production-2.7.0-baseline.json`.
