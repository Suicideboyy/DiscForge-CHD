# Independent adversarial review — Round 1

Two read-only independent reviews were executed on 2026-12-20/21: a devil's-advocate requirements audit and a technical/safety review of the P2.0 changes, build scripts and evidence pipeline. Neither reviewer modified files, ran Publish.ps1 or performed commits.

## Findings and fixes

### P0 — none

### P1

- **P1-1 Stale PT-BR documentation in the portable ZIP** — the package had been built before PT-BR documentation updates, and `release-check` only listed packaged names. Fixed by rebuilding the final package from the final tree, comparing packaged `USER-GUIDE.txt` and every `documentation/` file byte-for-byte against repository sources (`packagedDocsMatchRepo`), and re-running all evidence.
- **P1-2 Broken relative links inside packaged PT-BR docs** — repo-relative `../../README.md`, `../../SOURCE.md`, `../../PUBLISHING.md`, `../../TESTS.txt`, `../../CONTRIBUTING.md` and `../../RELEASE.md` pointed outside the portable layout. Fixed by pointing repository-only/English docs to their GitHub master URLs and keeping packaged local user docs relative; added a packaged-document relative-link validator (`packagedDocsLinksOk`).
- **P1-3 Missing local `-source.zip` asset and checksum** — advertised source asset was only created at future publication. Fixed by generating `DiscForge-CHD-2.8.0-source.zip` from the intended current Git files, including it in `SHA256.txt` and validating required/excluded files; documented the difference between `-Stable -BuildOnly` and full publication.
- **P1-4 Download page checksum could become stale on future `Publish.ps1 -Stable`** — fixed by patching `docs/download.html` SHA-256/size from the final package before the release commit/tag and re-checking `COMPONENTS.json` compliance after merge/build before any push.
- **P1-5 `specs/README.md` status contradicted convergence** — updated 013 row to `Completed`; status reconciled with convergence evidence.
- **P1-6 Full suite/gate evidence not yet present at review time** — completed by the final 245-test suite and 65-check gate run with evidence under `versions/DEV/p20/`.

### P2

- **P2-1 `validate_p20.py` gate-coverage false failure** — `p20_gate_coverage_preserved` subtracted the 10 post-promotion historical checks from `set(checks)` before they had run, making the gate impossible to pass. Fixed by excluding the explicit post-promotion set (those checks are still required later in the same gate and verified after promotion).
- **P2-2 Stale `Plotly-LICENSE.txt` in corresponding-source archive** — copying the maintainer bundle left the retired Plotly license in `licenses/`. Fixed by rebuilding the archive `licenses/` directory from current `fontes/licenses/` only; the regenerated 29-file archive was verified against its `SHA256SUMS.txt` and no Plotly license remains.
- **P2-3 Publication dependency on untracked source bundle** — documented that the maintainer-local bundle is required outside Git; `make_corresponding_source.py` accepts `--bundle` or `CHDOPT_SOURCE_BUNDLE` with a clear fail-closed error when unavailable.
- **P2-4 SHA-256 manifest/asset mismatch** — removed non-uploaded `RELEASE.md` from `SHA256.txt`; local evidence now includes zip, manifest, corresponding-source and source archive exactly matching the planned release asset set.
- **P2-5 Cleanup evidence trusted stale helper data** — `cleanup_report` now actually removes/verifies `versions/DEV/p11` and obsolete `application.previous`, records actual measurements and relies on recorded removal only when the target is verified absent.

### P3

- **P3-1 Hardcoded release metadata in evidence** — `P18Tests` now reports actual version/stage/display/assembly/file/product/changelog fields and `release-check.json` uses those values.
- **P3-2 Stale derived release artifacts on rebuild** — `fontes/build.ps1` removes known derived ZIP/manifest/source/corresponding/SHA/release files before rebuilding.
- **P3-3 Direct write of corresponding-source archive** — now written to a temporary sibling file then atomically replaced with `os.replace`.
- **P3-4 Promotion exception could bypass report/candidate cleanup** — promotion failure now restores/cleans up before recording failures and returning through fail-closed reporting.
- **P3-5 Precision/asymmetry wording** — README clarifies six predefined profiles are five presets plus Manual; PUBLISHING clarifies the packaged English/Brazilian Portuguese end-user documentation set. `versions/2.8.0/application` remains intentionally as the clean staging tree beside the ZIP (mirroring the existing distribution layout).

## Additional verification

- No private paths, credentials, games, user preferences or DEV data were found in intended Git candidates or in the portable ZIP.
- Production `versions/2.7.0` and DEV data were only read/snapshotted, never modified by the evidence/validation logic.
- UI/evidence processes run on isolated desktops or via headless Edge with temporary profiles; no active desktop input or display changes were performed.
- Compliance remains `open-blocked`; Publish.ps1 is fail-closed.

**Round 1 verdict:** P0=0, P1=6, P2=5, P3=5 — all findings addressed in the final fixes; independent post-fix verification is recorded in Round 2.
