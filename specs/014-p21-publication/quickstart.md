# Quickstart: P2.1 publication

## Pre-publication validation

1. Run `python -B BuildTools/Tests/verify_compliance.py repo --repo-root . --require-bundle`.
2. Build locked DEV staging with `python -B BuildTools/Tests/build_staging.py` and confirm 0 errors/0 warnings.
3. Run `python -B BuildTools/Tests/run_suite.py --app versions/DEV.staging/application/DiscForge-CHD.exe --report versions/DEV/p21/suite-report.json` (245 tests).
4. Run `ci_checks.py` syntax/components/package against the staged application.
5. Promote DEV preserving `versions/DEV/data`, update `DiscForge CHD DEV.lnk` and validate startup through the real shortcut on an isolated desktop.

## Git and release

1. Commit/push all reviewed changes on `dev` with the release message.
2. Switch to `master`; if its tooling is older than the release (first bootstrap), merge `origin/dev` into clean `master` with a normal non-force merge first so the current `Publish.ps1`/`Directory.Build.props`/compliance files are present, then run `./Publish.ps1 -Stable`.
3. The stable flow merges, runs objective compliance verification, builds the clean portable package, updates `docs/download.html`, generates the separate corresponding-source archive, commits release metadata, creates source ZIP/checksums, verifies the release, tags `v2.8.0`, pushes atomically and creates GitHub Release `DiscForge CHD 2.8.0` with five assets.
4. Never overwrite tags, force push or publish without explicit authorization.
5. After publication, return to `dev`, fast-forward it to `master` (`git merge --ff-only master`) and push `dev` non-force (`git push origin dev`) so `dev`, `master`, `origin/master`, `origin/dev` and the release tag match; then run `python -B BuildTools/Tests/validate_p21.py`.

## Pages and local production

1. Enable GitHub Pages from `master` `/docs` and set repository homepage/description.
2. Validate live Home/Features/Download/Documentation/Changelog/About pages and 2.8.0 links/checksum.
3. Download the published portable ZIP, verify `SHA256.txt`, install `versions/2.8.0/application`, preserve `versions/2.7.0`, user data and DEV, update `CHDForge.lnk` and validate isolated maximized startup.
4. Record evidence under `versions/DEV/p21/` (ignored) and run `validate_p21.py`.
