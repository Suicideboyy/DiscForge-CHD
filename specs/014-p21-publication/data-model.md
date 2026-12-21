# Data Model: P2.1

- **Compliance status**: `COMPONENTS.json` and `SBOM.json` `complianceStatus: cleared`; objective fields list verified binary hashes, upstream source commit/archive, license texts/notices, corresponding-source asset, on-demand/no-bundling metadata/cover usage, and incremental-review policy.
- **Release `v2.8.0`**: Git tag at release commit; assets:
  - `DiscForge-CHD-2.8.0-win-x64.zip` (portable clean package)
  - `DiscForge-CHD-2.8.0-manifest.txt`
  - `DiscForge-CHD-2.8.0-source.zip`
  - `DiscForge-CHD-2.8.0-corresponding-source.zip`
  - `SHA256.txt`
- **Published package** (versions/2.8.0/application): extracted from verified release ZIP; production shortcut `CHDForge.lnk` points to its `DiscForge-CHD.exe`; previous `versions/2.7.0` preserved.
- **Pages**: source `master /docs`; live URLs `/DiscForge-CHD/` and six page files plus assets/screenshots.
- **Validation evidence**: `versions/DEV/p21/release-validation.json`, `published-assets/` checksums, API metadata, live Pages checks, production/DEV startup reports, `specs/014-p21-publication/convergence.md`.
- **Context**: `specs/014-p21-publication/context.txt` ≤500 chars.
