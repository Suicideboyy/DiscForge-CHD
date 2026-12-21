# Review Round 1 — P2.1 independent devil's-advocate

## Scope

Read-only review of active P2.1 changes: objective compliance policy, `verify_compliance.py`, `Publish.ps1`, `fontes/build.ps1`, `make_corresponding_source.py`, `ci_checks.py`, suite tests, licenses/SBOM/notices, docs and expected Git privacy.

## Findings and resolutions

| ID | Severity | Finding | Resolution |
| --- | --- | --- | --- |
| R1-1 | P0/P1 | Stable preflight ran `verify_compliance.py` on the pre-merge master tree, which still held the previous release layout. | `Publish.ps1` now checks `origin/dev` compliance status first, merges `origin/dev` into master, and only then runs full objective repository verification (including the maintainer source bundle) before building. |
| R1-2 | P1 | `fontes/build.ps1` deleted `versions/<version>/application` and derived assets before a successful build. | Builds now run in `versions/<version>/.build-<guid>/application`, validate required licenses, hash `MAME-COPYING-babdfe4.txt`, ZIP readability and manifest, and promote atomically with `application.previous` backup/rollback; failures restore the previous application and `BuildInfo.cs`. |
| R1-3 | P1 | Some tests/validators still asserted phase-time `open-blocked` status. | Active suite tests, `ci_checks.py`, and historical `validate_dev.py` now accept the cleared state or historical phase-time evidence; the frozen P2.0/P1.5 evidence generators and P2.0 validator are explicitly documented as phase-time historical artifacts, not P2.1 publication paths. `test_p15`/`test_p161` allow both recorded historical open-blocked evidence and cleared regeneration. |
| R1-4 | P2 | Repository license verification did not reject unexpected extra files in `fontes/licenses/`. | `verify_compliance.py` now whitelists the exact required license material set and rejects unexpected/unapproved entries (all repository licenses are copied into the package, so verification is exact). |
| R1-5 | P2 | SBOM online-source properties could have retained stale wording while the top-level status changed. | SBOM properties were updated to not-bundled/on-demand verified-for-use wording; `verify_compliance.py` scans the SBOM for any `open-blocked` residue. |
| R1-6 | P3 | `SHA256.txt` used uppercase hashes while the download page used lowercase. | `fontes/build.ps1` and `Publish.ps1` now emit lowercase SHA-256 consistently; parsing accepts either case. |
| R1-7 | P3 | A failed release verification could leave a local tag blocking retry. | `Publish.ps1` creates the local tag only after all release assets and checksums pass `verify_compliance.py release`, immediately before the atomic push. |

## Follow-up

Round 2 re-reviews the modified scripts, tests and compliance materials for residual issues. Historical phase specs/evidence remain byte-preserved as history; no source or binary changes were made to the stable application beyond P2.0.
