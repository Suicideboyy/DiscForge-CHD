# Quickstart Validation: P1.2

```powershell
dotnet build fontes/DiscForge-CHD.csproj -c Release -r win-x64 --no-restore -v minimal
python -B BuildTools/Tests/build_staging.py
python -B BuildTools/Tests/run_suite.py --categories unit,integration,security,integrity,compatibility,conversion,cpu-selection,unicode-staging,packaging,ui-smoke --app versions/DEV.staging/application/DiscForge-CHD.exe
python -B BuildTools/Tests/generate_p101_evidence.py --app versions/DEV.staging/application/DiscForge-CHD.exe
python -B BuildTools/Tests/validate_dev.py
```

Separate live probes (respecting provider limits; not part of suite):
`versions/DEV.staging/application/DiscForge-CHD.exe --p12-live SLUS-20001 PS2 probe.json`
`versions/DEV.staging/application/DiscForge-CHD.exe --cover-test SLUS-21296 cover.jpg`

Mock self-tests: `DiscForge-CHD.exe --p12-test <case> <out.json>` for `serials`, `identification`, `lookup_success`, `title_search`, `failures`, `coalesce_cache`, `covers`, `lookup_session`, `on_demand_queue`, `offline_boundary`, `preferences_options`.
