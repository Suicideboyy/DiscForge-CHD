# Contributing to DiscForge CHD

Thank you for interest in improving DiscForge CHD. The project values careful, reviewable changes that preserve file safety, compatibility and the existing architecture.

## Ground rules

- Work on the `dev` branch. Never rewrite tags or force-push, and do not merge to `master` or publish releases without explicit owner authorization.
- Do not commit game images, BIOS files, saved covers, temporary files, logs, personal data, credentials or local paths. Use synthetic fixtures and isolated test roots.
- Preserve original inputs, verification-before-promotion, archive safety validation and the SharpCompress-only extraction architecture. Do not add `7z.exe`/`7z.dll` dependencies or RAM-drive requirements.
- Keep metadata/covers online-first on demand with attribution and bounded memory-only session caches; never add a bundled game catalog or persistent cover store.
- Keep the interface accessible in English and Brazilian Portuguese, with localized resources and no private paths or secrets in logs/reports.
- Update the relevant tests, documentation and Spec Kit artifacts when behavior changes. Keep `specs/` context files within 500 characters.
- Run the appropriate checks before proposing a change:

```powershell
dotnet restore fontes/DiscForge-CHD.csproj -p:RestoreLockedMode=true
python BuildTools/Tests/build_staging.py
python -B BuildTools/Tests/run_suite.py --categories unit,integration,security,integrity,compatibility,conversion,cpu-selection,unicode-staging,packaging
python -B BuildTools/Tests/ci_checks.py syntax
python -B BuildTools/Tests/ci_checks.py components
```

## Pull requests and issues

- Describe the problem, the change and the validation performed. Include the affected files and any known limitations.
- UI tests must be non-intrusive: run them on an isolated desktop and never move the mouse, take focus or change display settings.
- Report bugs through GitHub Issues or the in-app diagnostic report (review logs before sending).

Third-party components and license obligations are documented in `THIRD-PARTY.md`; do not remove notices or license files.
