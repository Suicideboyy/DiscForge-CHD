# Analysis — P1.5 + P1.6

## Requirements traceability
- **Cover saving (FR-001)**: `SaveCover` preference/additive migration; `SessionCoverStore` bounded memory-only;
  `GamePanel` stores loaded cover; `EncoderSettings.CoverProvider`; `CoverSidecarWriter` post-promotion atomic
  no-overwrite `.jpg/.png`; logs success/failure; unavailable/invalid never throws; P15 self-test + UI/startup.
- **Cover viewer (FR-002)**: `CoverViewerWindow` owned/foreground via HWND owner; 100% natural size, scroll,
  fit-only downscale; ESC/Close; metadata rows from loaded `GameInfo`; no providers/paths; P15 info/UI tests.
- **Profiles/UI (FR-003)**: scrollable ComboBox; six presets + custom + Manual; always-visible effective settings
  with PS2 CD/DVD; preset edit switches Manual without overwriting; custom create/update/delete/validate/persist;
  existing preferences schema 2 additive; no database; P15 custom/UI/startup tests.
- **Delete originals (FR-004)**: moved to conversion card; removed Settings duplicate; explicit confirmation panel;
  default off; post-verify promotion-only logic preserved; custom profile lacks delete field; regressions + UI.
- **Performance/CHDman (FR-005/006)**: single-origin controls; preference migration preserved; CHDman auto/AMD/generic,
  forced generic, incompatible reason, startup revalidation/fallback, CPUID/OS AVX preserved; MAME/active/reason shown;
  no binary rebuild/replacement; P15 selection/UI tests + existing `--tool-selection-test`.
- **Configuration log (FR-007)**: global + distinct entry CD/DVD config; all required fields; EN/PT localizer;
  no duplicates/sensitive data; P15 log unit + real conversion/UI log checks.
- **P1.5 audit (FR-008)**: fixed cross-thread UI access during async CHDman re-staging; hardened archive paths
  (reserved device names, trailing dots/spaces, invalid chars; trailing directory separators accepted); retry on
  UnauthorizedAccess during atomic preference replacement; custom profile cap; bounded cover memory; no new benchmark.
- **P1.6 docs/compliance (FR-009)**: EN/PT README/USER-GUIDE/THIRD-PARTY/COMPATIBILITY consolidated; MAME binary/source
  archive/key hashes/scripts/flags/legacy wrapper audited; local source-offer draft; COMPONENTS/SBOM/notice updated;
  cover source terms audited with explicit open blockers; compliance remains `open-blocked`.
- **Changelog (FR-010)**: single `2.7.0 DEV` entry with exactly 10 updated topics EN/PT, stable history preserved.
- **Tests/gate (FR-011)**: P15 C# self-tests (7) + Python tests (10 incl isolated UI, startup, docs); historical
  benchmark no-rerun; evidence generator/manifest; updated DEV gate; production/Git/DATA isolation preserved.

## Explicit limitations / external blockers
- GPL-2.0/MAME/CHD redistribution and source-offer availability tied to a real distribution channel + legal review
  remain **open-blocked**; local audits/source bundle are evidence preparation, not legal clearance.
- PSX Data Center and xlenore cover sources have no verified explicit redistribution license; optional local cover
  saving is user-requested personal output and does not resolve provider licensing.
- Emulator runtime compatibility remains documented-only from P1.3 (no authorized bootable media/BIOS; not redone).
