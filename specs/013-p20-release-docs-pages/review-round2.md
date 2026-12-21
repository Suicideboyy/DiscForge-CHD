# Independent adversarial review — Round 2

Post-fix re-review performed on 2026-12-21 against the final working tree and regenerated artifacts.

## Resolution verification

- **P1-1/P1-2 (packaged PT docs/links)**: final portable ZIP was rebuilt after all documentation edits; `release-check.json` confirms `packagedDocsMatchRepo=true`, `packagedDocsLinksOk=true`, `packagedBrokenLinks=[]`, and 576 manifest entries match ZIP entries and hashes. No `DEV` label or private path appears in packaged docs.
- **P1-3/P1-4 (source asset / future checksum)**: `DiscForge-CHD-2.8.0-source.zip` exists and is included with the portable ZIP, manifest and corresponding-source archive in `SHA256.txt`; `Publish.ps1` refreshes `docs/download.html` from the built package and re-checks `COMPONENTS.json` before publication; publication remains fail-closed while `open-blocked`.
- **P1-5/P1-6 (spec status and full validation)**: `specs/README.md` marks 013 Completed; final suite/gate evidence is written under `versions/DEV/p20/` (see convergence).
- **P2-1**: `validate_p20.py` excludes the explicit ten post-promotion checks from pre-mutation p18 coverage while still executing and verifying them after promotion.
- **P2-2**: regenerated corresponding-source archive (29 files) contains the current license set, no stale `Plotly-LICENSE.txt`, exact MAME archive, wrapper/chdman scripts, notices and `SOURCE-OFFER.md`; all sources listed in `SHA256SUMS.txt` verify and its hash is recorded in `release-check.json`/`SHA256.txt`.
- **P2-3**: maintainer-local bundle requirement is documented with `CHDOPT_SOURCE_BUNDLE`/`--bundle` and clear fail-closed error; no untracked source is required inside Git.
- **P2-4**: checksum/asset sets are aligned; evidence SHA map has exactly zip, manifest, corresponding and source.
- **P2-5**: cleanup now removes/verifies actual paths and reports p11 and previous backup removals (736 files, 16,371,766,286 bytes total freed in evidence, plus successful post-promotion backup/staging cleanup in gate report).
- **P3-1..P3-5**: release metadata is populated from `P18Tests` fields; build script removes stale derived artifacts; corresponding ZIP uses temp + atomic replace; promotion failure rollback is reported; profile/documentation wording clarified; staging `application/` is intentional.

## Safety / integrity verification

- Portable package: 576 files, 103,468,594 bytes, SHA-256 `1af66a38cb1815a56e931a4c4d27a4d4011a3f0f34b2b9b5b1368e0d9095e1c0`; manifest and `SHA256.txt` verified; no source/tests/fixtures/user data/private paths/stored covers/corresponding-source files inside the ZIP.
- Fresh isolated install: extracted outside the repository, maximized first run, empty origin/destination, default settings, six predefined profiles, automatic CHDman selection, isolated data root and no DEV heritage; passed.
- GitHub Pages: six static pages, dependency-free CSS, dark violet responsive accessible theme; six headless Edge non-blank screenshots; local and release-asset links valid; download checksum matches the final package; three real 2.8.0 UI screenshots match captured hashes.
- Non-intrusive testing: suite/evidence use isolated desktops, isolated data/cache roots and headless Edge; only the required single `DiscForge CHD DEV` shortcut update targets the owner desktop. Production `versions/2.7.0` is snapshot/hash-verified and never modified; DEV data metadata is snapshot-checked.

**Round 2 verdict:** P0=0 P1=0 P2=0 P3=0 — all Round 1 findings resolved; no new blocking defects found.
