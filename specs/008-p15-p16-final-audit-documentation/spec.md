# Feature Specification: P1.5 + P1.6 — Final Technical Audit, Documentation and Conformance

**Feature Branch**: `dev` (no branch created)

**Created**: 2026-12-20

**Status**: Implementation in progress (DEV only)

**Baseline**: 203/203 tests PASS, DEV gate 36/36, production 2.7.0 intact, G8/MAME open-blocked.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Save the loaded cover next to the verified CHD (Priority: P1)

The owner enables "Save game cover next to the CHD file" in Settings > Metadata and covers. When a CHD is successfully verified and promoted, the cover already obtained during identification is written atomically beside it with the same base name and real JPEG/PNG extension. Cover unavailability or write failure is logged and never interrupts conversion; the option is off by default, persisted, and is not a permanent cover cache.

**Independent Test**: P15 self-tests convert a synthetic disc with an injected in-memory cover provider (JPEG and PNG), verify sidecar name/bytes/format, no-overwrite behavior, atomic cleanup, default-off and unavailability paths; isolated UI test verifies the checkbox and persistence.

**Acceptance Scenarios**:
1. Given the option off (default), when conversion succeeds, then no cover file is written.
2. Given the option on and a loaded JPEG/PNG cover, when the CHD is verified and promoted, then the same-base cover is saved atomically with `.jpg`/`.png` and logged.
3. Given an existing sidecar or unavailable cover, when conversion succeeds, then the existing file is preserved or the failure is logged and conversion still succeeds.

---

### User Story 2 - Enlarged cover viewer (Priority: P1)

Clicking the cover in the game information panel opens an owned foreground window over the main window showing the cover at 100% original resolution (no artificial upscaling), with scroll and fit-to-window, and all available metadata (title, serial, platform, region, year, developer, publisher, languages and others). It reuses already loaded content with no new online queries, closes with ESC and does not interfere with conversion.

**Independent Test**: P15 metadata/fit unit checks and isolated-desktop UI open/ESC-close/owner/image-size test.

**Acceptance Scenarios**:
1. Given a loaded cover and metadata, when the cover is clicked, then an owned foreground window opens at 100% size and shows facts.
2. Given an image larger than the window, when opened, then scrollbars allow full view and Fit toggles downscaling without enlarging.
3. Given the viewer open, when ESC is pressed, then only the viewer closes and conversion continues.

---

### User Story 3 - Scrollable profile menu, always-visible effective settings and custom profiles (Priority: P1)

The six predefined profiles remain available through a scrollable dropdown. Effective compression settings (media when identified, CHD version, codecs, hunk size, verification, wrapper/command) are always visible, distinguishing PS2 CD and DVD parameters. Editing a predefined profile switches to Manual and never overwrites the preset. Users can create, edit, delete, validate, persist and reselect named custom profiles in the same dropdown using existing preferences, with no separate database.

**Independent Test**: P15 self-tests validate names/parameters/persistence/security; isolated UI test exercises dropdown, preset-to-manual transition, custom create/update/delete/reload.

**Acceptance Scenarios**:
1. Given PS2 Performance selected, when effective settings are viewed, then CD and DVD versions, codecs, hunks, verification and media detection are shown.
2. Given a predefined profile, when any parameter changes, then mode becomes Manual and the preset remains unchanged.
3. Given valid custom name/parameters, when saved, then it persists, appears in the dropdown and can be edited/deleted.

---

### User Story 4 - Delete originals on main panel with explicit confirmation (Priority: P1)

The delete-originals option moves beside profiles/parameters on the main panel and is removed from Settings. It remains off by default, requires explicit confirmation to enable, runs only after conversion, verification and promotion succeed, preserves originals on failure/cancel, and custom profiles cannot enable it.

**Independent Test**: P15 UI confirmation test and existing delete/cancel/corrupt-archive regression tests.

**Acceptance Scenarios**:
1. Given enabled preference, when restored, then main-panel control reflects it and Settings has no duplicate.
2. Given the option unchecked, when the user checks it, then a confirmation appears and it remains off until confirmed.
3. Given a custom profile selecting, then delete state is unchanged.

---

### User Story 5 - Settings > Performance and CHDman selection (Priority: P1)

Threads (auto/manual), extraction memory policy, CHDman binary selection and custom path live only under Settings > Performance; preferences migrate unchanged. CHDman offers Automatic (recommended), AMD Zen 3 optimized and Generic x64; Automatic selects AMD only on verified compatible CPUs, users may force generic, incompatible CPUs expose only generic with the reason, manual choice persists, compatibility is revalidated each startup with safe fallback, existing CPUID/OS AVX validation is preserved, and MAME version, active binary and reason are displayed.

**Independent Test**: P15 selection self-tests (compatible/incompatible/forced/fallback/OS AVX/startup revalidation) and UI preference/persistence checks.

**Acceptance Scenarios**:
1. Given a compatible Zen 3 CPU and Automatic, then AMD Zen 3 is selected; forcing Generic selects Generic.
2. Given an incompatible CPU, then only Automatic/Generic are offered and the reason explains generic selection.
3. Given a persisted incompatible AMD choice at startup, then selection falls back safely and reports it.

---

### User Story 6 - Effective configuration in conversion log (Priority: P1)

At conversion start the log records actual applied parameters regardless of automatic/predefined/manual/custom mode: profile, detected media, CHDman binary + MAME version, CHD version, codecs, hunk bytes, effective threads, extraction memory limit, verification, pipeline strategy, cover saving and original deletion. When CD/DVD parameters vary per entry, the effective configuration for that entry is logged without duplicate messages, untranslated composites or sensitive data.

**Independent Test**: P15 log builder/self-test + real conversion log assertions and EN/PT translation tests.

---

### User Story 7 - P1.5 final technical audit and P1.6 documentation/conformance (Priority: P1)

An integral audit covers races/deadlocks, cancellation/close, leaks, orphan processes, safe extraction/path traversal, CHD integrity/promotion, original deletion, interruption recovery, large queues, preference persistence, online/TLS/image validation, known dependency vulnerabilities, custom-profile safety and UI state consistency; proven issues are fixed without unnecessary rewrites and without new benchmarks. EN/PT-BR documentation is consolidated (install/use, Performance, presets/custom profiles, CHD compatibility, CHDman selection, metadata/cover saving, licenses/third-party). G8/MAME audit checks licenses, provenance, corresponding source, scripts/flags, redistribution materials, legacy converter and THIRD-PARTY/COMPONENTS/SBOM, plus cover-source usage conditions; unresolved external blockers are recorded rather than declared compliant. Changelog keeps one 2.7.0 DEV entry with exactly 10 EN/PT topics and stable history; independent adversarial review converges P0=P1=P2=P3=0; Release app/Launcher/HostPatcher build with zero warnings; suite/gates pass; DEV promoted preserving data and production hashes; no numeric version change, commit, push, merge, tag or release; no P2.0 start.

## Requirements *(mandatory)*

- **FR-001**: Optional persisted cover saving beside verified/promoted CHD with same basename, real format extension, loaded-cover reuse, post-promotion atomic no-overwrite write, logging, non-blocking failure, no permanent cover cache/DB.
- **FR-002**: Owned foreground cover viewer with 100% image, scroll/fit, ESC close and all available metadata from loaded content without new queries.
- **FR-003**: Scrollable profile dropdown retaining six presets; always-visible effective settings incl. PS2 CD/DVD distinction; editing a preset switches to Manual without overwriting; custom profile create/edit/delete/validate/name/persist/reselect using existing preferences.
- **FR-004**: Delete-originals control moved to main panel, removed from Settings, default off, explicit confirmation, protected timing/behavior, not controllable by custom profiles.
- **FR-005**: Settings > Performance sole home for threads auto/manual, extraction memory policy, CHDman selection/custom path; preference migration preserved; no profile thread overrides.
- **FR-006**: CHDman selection modes/auto/manual/fallback/startup revalidation/version+active binary+reason display preserving existing CPUID and OS AVX checks; no binary rebuild/replacement.
- **FR-007**: Effective configuration log at start and per differing entry, localized EN/PT, no duplicates/sensitive data.
- **FR-008**: P1.5 integral audit with documented proven fixes/hardening; no new benchmarks.
- **FR-009**: P1.6 consolidated EN/PT documentation and G8/MAME/cover-source audit with evidence and explicit remaining external blockers; THIRD-PARTY/COMPONENTS/SBOM accurate; compliance not declared without evidence.
- **FR-010**: Changelog single 2.7.0 DEV entry exactly 10 topics EN/PT preserving stable history.
- **FR-011**: Expand permanent tests (background/isolated desktop, no real collection), independent adversarial review to P0=P1=P2=P3=0, full suite and updated DEV gate PASS, Release app/Launcher/HostPatcher zero warnings, DEV promotion preserving data/single shortcut isolated maximized test/production hashes; evidence under versions/DEV/p15-p16; no commit/push/merge/tag/release/version change/P2.0.

## Success Criteria

- All new P15 tests and existing regressions pass; no P0–P3 issues in final review.
- Cover sidecars follow exact naming/format/atomic/no-overwrite/default-off/availability rules; viewer verified.
- Presets remain exact; custom profiles validate/persist/securely; delete confirmation and Performance single-source preferences verified.
- CHDman selection cases and log configuration verified; EN/PT docs and audit evidence complete with open blockers explicit.
- Release build zero warnings; DEV gate PASS; production 571 files intact; Git HEAD unchanged; numeric version 2.7.0.

## Assumptions

- No new benchmarks or repeated previous benchmarks; existing benchmark artifacts remain historical evidence.
- No emulator runtime/BIOS/commercial game download; cover-source terms are audited from accessible public information and unresolved legal conclusions remain open-blocked.
- Existing P1.0–P1.4 behavior, binaries, codecs and hunks remain unchanged except explicitly requested UI/selection behavior.
