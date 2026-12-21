# Feature Specification: P2.0 — Clean 2.8.0 Release, Documentation and GitHub Pages

**Branch**: `dev` (no branch created) | **Created**: 2026-12-20 | **Status**: Implementation and validation in progress

**Baseline**: 241/241 tests PASS, DEV gate 55/55, production `versions/2.7.0` preserved, G8/MAME and cover-source licensing open-blocked.

## User Scenarios & Testing

### US1 — Clean repository tree
Review all modified, new and removed files; remove temporary/obsolete residues, private paths and test leftovers; review `.gitignore`; consolidate completed Spec Kit specs under an index while preserving `.specify`, constitution and operational structure; ensure no credentials, private paths, personal data, games, logs or owner preferences enter Git.

### US2 — Clean 2.8.0 release candidate
Build from current source in staging separate from `versions/DEV` and production. The end-user portable ZIP contains only the compiled app, required runtime files, end-user documentation and licenses/notices. It excludes source code, developer tools, tests/fixtures, DEV preferences, custom profiles, operation history, logs, analysis index, stored covers, personal paths and game data. Validate a simulated fresh installation on an isolated desktop.

### US3 — Final versioning
`Directory.Build.props` centralizes version 2.8.0 and stage. Stable candidate identifies as `DiscForge CHD 2.8.0` with no DEV suffix; DEV installation remains `2.8.0 DEV`. Preserve historical 2.7.0 references and production `versions/2.7.0`.

### US4 — Public documentation modernization
Rewrite `README.md` and update every public document in English: banner/logo with existing visual identity, real 2.8.0 screenshots, concise features, download, quick start, profiles, compatibility, requirements, build instructions, licenses and contributions. Avoid excess badges, outdated screenshots, internal development notes, broken links and unsupported claims. Preserve Brazilian Portuguese app support and secondary PT-BR docs.

### US5 — GitHub Pages modernization
Current repository has no GitHub Pages site enabled. Create a dependency-free static site under `docs/` (Home, Features, Download, Documentation, Changelog, About) with modern dark violet theme, responsive layout, readable typography, simple navigation, real 2.8.0 screenshots, accessibility and fast loading. No fictitious content or nonexistent assets; validate links, local assets, headless renders and screenshots.

### US6 — Release notes, changelog and compliance
Publish English 2.8.0 release notes and changelog with exactly the 10 consolidated topics while preserving previous stable history. Refresh THIRD-PARTY, COMPONENTS, SBOM, MAME notice, corresponding-source archive and build instructions. Keep publication blocked while G8/MAME legal review and cover-source permissions remain unresolved; `Publish.ps1` enforces the block. Do not declare compliance resolved without evidence.

### US7 — Publication preparation and validation
Review full diff versus 2.7.0, prepare commit plan/message and release publication plan, keep release ZIP out of Git. Run independent adversarial review to P0=P1=P2=P3=0, full suite, clean build, package validation, fresh-install test, links/pages/screenshot checks, production integrity and DEV shortcut validation. Do not commit, push, merge, tag or publish the release before owner approval.

## Requirements
- **FR-001**: Clean repository residues/private paths; update `.gitignore`; consolidate completed specs via index without breaking operational structure.
- **FR-002**: Stage-specific versioning (`2.8.0` stable, `2.8.0 DEV` development) from `Directory.Build.props`; no DEV identifier in stable package/UI/docs.
- **FR-003**: Generate clean portable ZIP, `SHA256.txt`, file manifest, English release notes and separate corresponding-source archive under ignored `versions/`.
- **FR-004**: Modernize README and all public docs in English with real 2.8.0 screenshots and valid links.
- **FR-005**: Create static GitHub Pages site in `docs/`; validate accessibility, links, assets and render screenshots.
- **FR-006**: Update changelog/release notes with the 10 consolidated topics; preserve previous history.
- **FR-007**: Refresh compliance and provenance documentation; block publication while open blockers remain.
- **FR-008**: Extend tests and gate evidence while preserving all 241 tests and 55 existing gate checks; validate fresh install, production and DEV shortcut.

## Success Criteria
- Full suite PASS (≥241 tests; all old test IDs preserved), P2.0 gate PASS with all 55 prior checks preserved + new release/docs/pages/compliance checks.
- Independent adversarial review converged P0=P1=P2=P3=0.
- Stable package SHA-256/size recorded; fresh isolated install passes maximized/default/empty/profiles/CHDman/no-heritage/independence checks.
- Documentation/pages links and real 2.8.0 screenshots validated; production `versions/2.7.0` byte-identical; `DiscForge CHD DEV` shortcut validated.
- No commit/push/merge/tag/release until owner approval; compliance blockers explicitly open.
