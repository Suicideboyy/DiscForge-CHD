# Feature Specification: P1.3 + P1.4 — CHD Compatibility, Usability and Critical Fixes

**Branch**: `dev` (no branch created) | **Created**: 2026-12-20 | **Status**: Implementation in progress (DEV only)

**Baseline**: 184/184 tests PASS, DEV gate 30/30, production 2.7.0 intact, G8/MAME open-blocked.

## User Scenarios & Testing

### US1 — Stop Now cancels end-to-end without freezing/corrupting (P1)
As the owner clicks Stop Now (or closes the window) during extraction/prefetch/encoding/verification/cleanup, the UI remains responsive, logs cancellation/process-stop/cleanup immediately, terminates only owned helper processes asynchronously, cancels the linked prefetch, deletes temporaries/pending outputs, preserves originals and previously verified CHDs, leaves no orphan process, allows starting another conversion, and allows normal window close.
**Independent Test**: P13 unit/integration self-tests for extraction/prefetch/encoding/verification/post-verify cancellation; isolated-desktop UI cancel/restart and window-close tests; process orphan checks.

### US2 — Metadata/covers load during decompression as soon as serial is known (P1)
When archive decompression exposes a bounded disc header (`SYSTEM.CNF`/PVD) in the first 64 KiB of an extracted ISO/BIN/IMG entry, the engine emits an early `GUI_GAME` with platform/serial/title while extraction is still running; the panel starts online lookup/cover asynchronously without extra extraction/read, blocking conversion or waiting HTTP in the pipeline; stale lookups cancel on selection change. Formats without early serial wait until the appropriate pipeline stage (e.g. CHD after chdman extraction).
**Independent Test**: `p13_early_metadata_during_extraction` timestamp assertion (early GUI_GAME between extraction start and conversion start; single extraction; source unchanged), P12 panel/query state tests, live metadata-during-extraction isolated-desktop evidence screenshot/timestamps.

### US3 — Automatic queue restoration on startup (P1)
With valid saved origin (or persisted explicit file selection), startup restores input/output, reports analysis progress in background, rebuilds queue from currently existing files, does not auto-start conversion, ignores stale results if origin changes, reports unavailable paths without deleting preferences, keeps fresh install empty. Explicit files take precedence when applicable.
**Independent Test**: isolated-desktop startup tests for empty folder, missing paths/preferences preservation, explicit files, 642 and 5000 entries, input change during analysis; p10 UI regression updated.

### US4 — P1.3 CHD compatibility validation (P1)
Audit six profiles (v4/v5, codecs, PS1/PS2 CD/DVD, multi-track/audio, DuckStation/PCSX2/RetroArch/legacy readers) using official docs/source; generate compatibility matrix separating tested locally (chdman conversion/verify/info/extract) from documented emulator support and unknown/partial; improve profile descriptions/limitations; do not change codecs/hunks/binaries.
**Independent Test**: docs/COMPATIBILITY.md EN/PT + compatibility-matrix.json + P13 profile notes/catalog audit + existing real profile conversion tests.

### US5 — P1.4 Settings/usability/accessibility/localization (P1)
Reorganize settings into General, Conversion, Metadata and covers, Advanced; remove duplicate/ineffective options; improve help/validation; preserve approved visual identity/responsive maximized startup/keyboard/accessibility; keep online-first and no local catalogs; persist/migrate preferences including explicit files; review PT/EN.
**Independent Test**: isolated UI smoke accessibility/responsive/persistence; P13 translations/preferences; visual screenshots.

### US6 — Residual audit & changelog 2.7.0 DEV (P1)
Verify PSX Data Center/xlenore conditions/limitations; remove proven-obsolete DEV data residues (old local catalogs, WebView2 cache, stale tool staging caches) preserving preferences/logs/reports and quantify freed space; consolidate in-app changelog to a single "2.7.0 DEV" entry with exactly 10 user-facing topics in EN/PT, preserving stable 2.7.0 history and numeric version.
**Independent Test**: residual-cleanup.json + P13 cleanup/changelog tests; docs/licenses notes.

### US7 — Regression, adversarial review, build/DEV gate (P1)
Expand suite with regressions for all three owner issues, compatibility, settings, accessibility, persistence, changelog. Independent adversarial review focused on cancellation/concurrency/deadlocks/close/async metadata/queue restore loops to P0=P1=P2=P3=0. Release app/Launcher/HostPatcher zero warnings; staging validated and promoted preserving DEV data; single shortcut validated isolated/maximized; production hash baseline untouched; evidence under versions/DEV/p13-p14 without overwriting prior evidence; no commit/push/merge/tag/release/version change; do not start P1.5.

## Functional Requirements
- **FR-001**: Stop Now and window-close cancellation MUST be cooperative/non-blocking on UI thread; heavy process-tree termination async with bounded wait/escalation; only owned tree; immediate UI/log stages; cleanup/preserve originals/verified outputs; no orphans/partials; restart allowed; normal close works.
- **FR-002**: Archive decompression exposes early identification once a bounded partial disc header is available, emits early GUI_GAME asynchronously while extraction continues, triggers existing debounced/cancellable online lookup/cover in panel, no extra extraction/read, no pipeline blocking.
- **FR-003**: Persist explicit file selections additively; restore valid origin/explicit queue in background on startup; progress, stale-analysis discard, missing-path notices without erasing prefs, fresh empty, no auto-start.
- **FR-004**: Compatibility matrix and profile descriptions distinguish tested vs documented vs unknown/partial; official docs/source referenced; no codec/hunk/binary changes.
- **FR-005**: Settings organized General/Conversion/Metadata and covers/Advanced; no redundant/ineffective options; validations/messages/prefs migration/accessibility/EN-PT preserved/improved.
- **FR-006**: Online-first architecture preserved; no local game DB/catalog/persistent covers; PSX Data Center/xlenore conditions/limitations documented.
- **FR-007**: Audit/clean obsolete DEV data residues preserving valid data/preferences; evidence under versions/DEV/p13-p14, previous evidence untouched.
- **FR-008**: Changelog single "2.7.0 DEV" entry exactly 10 topics EN/PT; stable history/version preserved.
- **FR-009**: Permanent suite expanded with mock/isolated tests; non-intrusive rules mandatory; no live service dependency; production/DEV isolation; final gate 30/30; no unauthorized Git/release actions.

## Success Criteria
- SC-001: Cancellation tests across extraction/prefetch/encoding/verification/late cleanup and UI close/restart pass; cancel callback <250ms; completion latency reported; no orphans/leftovers/partial/output corruption.
- SC-002: Early GUI_GAME timestamps show metadata/cover query initiated during extraction; single extraction; live evidence screenshot during extraction.
- SC-003: Startup restore tests for empty, missing, explicit, 642, 5000 and changed input pass; no auto-start; prefs never erased on missing.
- SC-004: Compatibility matrix EN/PT and JSON cover six profiles/emulators/evidence categories; profile catalog exact unchanged.
- SC-005: Settings UI grouped/accessible/localized; changelog exactly 10 topics; residual cleanup freed space recorded and prefs preserved.
- SC-006: Full suite PASS (>184), independent review P0=P1=P2=P3=0, Release zero warnings, DEV gate 30/30, production 571 files intact, single shortcut isolated/maximized, no commits/push.

## Assumptions
- Emulator runtime validation is documented-only because no authorized bootable homebrew/BIOS is present and BIOS/commercial games must not be downloaded; installed emulator binaries are identified read-only.
- Existing P1.0–P1.2 behavior/benchmarks are reused; no unnecessary reruns of real owner game archives or large benchmarks.
- G8/MAME remains an external open-blocked compliance item.
