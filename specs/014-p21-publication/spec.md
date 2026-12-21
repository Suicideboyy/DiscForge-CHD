# Feature Specification: P2.1 — Official 2.8.0 Publication

**Branch**: `dev` → consolidated to `master` | **Created**: 2026-12-21 | **Status**: In progress

**Baseline**: 245/245 tests PASS, DEV gate 65/65, P2.0 candidate/evidence available under `versions/2.8.0/` and `versions/DEV/p20/`.

## User Scenarios & Testing

### US1 — Objective compliance policy
Formalize a permanent policy in `AGENTS.md`: DEV is independent from publication gates; verified components are not re-audited while version/license/distribution are unchanged; component updates require incremental review only; license texts/notices/mandatory materials are included automatically by packaging; publication is blocked only for concrete noncompliance or an unmet mandatory requirement. Apply it to MAME/chdman, the legacy CHD v4 wrapper and other third-party components, and determine metadata/cover-source permissions for the on-demand, non-bundled features actually used. Keep legitimate license checks.

### US2 — Git consolidation
Review and commit the P2.0/P2.1 changes with English documentation, source, scripts, tests and licenses; no personal data, games, logs, DEV installs or temporary artifacts. Push `dev` and consolidate into `master` without force push or history rewriting.

### US3 — Release 2.8.0
Publish tag `v2.8.0` and release `DiscForge CHD 2.8.0` with portable ZIP, manifest, source ZIP, separate corresponding-source ZIP and `SHA256.txt`; clean-new-install package only; exact commit/tag/asset correspondence; English release notes with the 10 consolidated topics.

### US4 — GitHub Pages
Enable Pages from `master /docs`; validate live Home, Features, Download, Documentation, Changelog and About pages, English content, responsive dark violet design, 2.8.0 download links, checksum/size, clean screenshots and no broken links; update repository homepage and description.

### US5 — Local production and DEV
Download/verify the published ZIP, install 2.8.0 as production while preserving `versions/2.7.0` artifacts and valid user data/preferences, update the existing production shortcut `CHDForge.lnk`, validate maximized startup; preserve and validate the separate DEV install and `DiscForge CHD DEV` shortcut.

### US6 — Final validation
Run the regression suite and pertinent gates, independent devil's-advocate review with convergence P0=P1=P2=P3=0, background/isolated-desktop tests, verify repository/tag/release/Pages/production/DEV, and deliver the final report. Do not start a new version.

## Requirements
- **FR-001**: Add permanent compliance policy to `AGENTS.md`; update COMPONENTS/SBOM/MAME notice/THIRD-PARTY/docs to verified status with objective checks.
- **FR-002**: Ensure packaging automatically includes all licenses/notices and publication verification checks concrete source/license materials; remove artificial open-blocked guards while retaining real failure checks.
- **FR-003**: Commit/push reviewed changes on `dev`; consolidate into `master` via authorized `Publish.ps1 -Stable` flow; no force push/tag overwrite.
- **FR-004**: Publish `v2.8.0` release assets and English notes; verify checksums/hashes/contents.
- **FR-005**: Enable GitHub Pages (`master /docs`), validate all pages live and update repo description/homepage.
- **FR-006**: Install verified published 2.8.0 as local production, update `CHDForge.lnk`, preserve 2.7.0 and user data; validate DEV shortcut.
- **FR-007**: Regression suite (245 tests), P2.1 release validation, independent adversarial review converged.
- **FR-008**: Maintain Spec Kit artifacts under `specs/014-p21-publication/` with `context.txt` ≤500 characters.

## Success Criteria
- Public release URL, tag `v2.8.0`, all five assets published and verified; Pages live and valid; repo homepage set.
- Production `versions/2.8.0/application` matches published ZIP; `CHDForge.lnk` starts 2.8.0 maximized; `versions/2.7.0` and user data unchanged; DEV and shortcut preserved.
- Compliance status cleared with objective evidence; 245/245 tests PASS; review P0=P1=P2=P3=0; no leftover wrong-version artifacts.
