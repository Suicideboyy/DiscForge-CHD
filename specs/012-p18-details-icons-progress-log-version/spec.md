# Feature Specification: P1.8 — Details Window, Icons, Global Progress, Log, Version 2.8.0

**Branch**: `dev` (no branch created) | **Created**: 2026-12-20 | **Status**: Implementation and validation in progress

**Baseline**: 233/233 tests PASS, DEV gate 49/49, production `versions/2.7.0` and DEV data preserved, compliance G8/MAME and cover-source licensing open-blocked.

## User Scenarios & Testing

### US1 — Enlarged game details window
Clicking the loaded cover opens an owned foreground window with the cover enlarged on the left (default 200% of its natural size, aspect ratio preserved, scrollable), a prominent title and a multi-column metadata grid on the right showing all available loaded information. The obsolete Fit to window control is removed, ESC closes the window and no new online downloads occur.

### US2 — Consistent icon system
All application icons are audited and standardized with a centralized vector font (Segoe Fluent Icons with Segoe MDL2 Assets fallback), consistent optical sizes, square DPI-crisp slots, text alignment and contrast for navigation, conversion, settings, files/folders, processing, log, telemetry, actions and states. Logo and identity are preserved; no new icon library is added.

### US3 — Complete current-file and queue progress
The current-file bar represents the complete entry cycle (preparation, extraction, conversion, verification, promotion, cleanup) without resetting between stages. The total queue bar integrates the current entry and reports finished, current, remaining, successful, existing and failed counts. The interface shows current stage, file/total, file %, total %, elapsed, ETA when calculable and effective speed; unmeasurable stages are indeterminate; pause, cancellation and cleanup clear stale speed/ETA; bars, status, log and telemetry stay synchronized.

### US4 — Modernized event-driven log
Auto-scroll is enabled by default, persisted, follows new entries immediately, preserves reading position when disabled and returns to the latest entry when re-enabled. Messages use accessible INFO/STEP/OK/WARN/ERROR tokens and textual processing stage tags [ANALYSIS]/[EXTRACTION]/[CONVERSION]/[VERIFICATION]/[COVER]/[CLEANUP] (localized PT-BR) without relying on colour alone; filters, copy and export are preserved and no idle polling timer is reintroduced.

### US5 — Version 2.8.0 and changelog
The active version is centralized as 2.8.0 in `Directory.Build.props` and reflected in AssemblyVersion/FileVersion/ProductVersion, BuildInfo, manifest, Launcher, HostPatcher, scripts, UI/About/logs as `2.8.0 DEV`, and development documentation. Preferences, profiles, technical index and data are preserved; historical 2.7.0 references stay intact. The provisional 2.7.0 DEV changelog is replaced by `DiscForge CHD 2.8.0 DEV` with exactly 10 consolidated PT-BR/EN topics preserving stable history.

### US6 — Tests, adversarial review and DEV checkpoint
New tests cover the details window/200%, icons at DPI scales, entry/queue progress, transitions, pause/cancel/completion, auto-scroll on/off, log colours/filters/dynamic updates, centralized version and 2.8.0 DEV changelog. Adversarial review converges to P0=P1=P2=P3=0. Release app/Launcher/HostPatcher compile with zero errors/warnings, the complete suite passes, all 49 prior gate checks are preserved with P1.8 additions, DEV is promoted preserving data and production 2.7.0, the single `DiscForge CHD DEV` shortcut is validated, evidence is stored under `versions/DEV/p18/`, context stays ≤500 chars and no commit/push/merge/tag/release or benchmark is performed.

## Requirements
- **FR-001**: Reorganize CoverViewerWindow per US1; remove Fit to window code/button; default zoom 200%.
- **FR-002**: Centralize and audit icons per US2 with fallback, DPI metrics, contrast and no new package.
- **FR-003**: Implement structured engine progress events and ProgressTracker per US3, including indeterminacy and clearing stale speed/ETA.
- **FR-004**: Modernize log auto-scroll, severity colours/tokens, stage tags, wrapping and dynamic updates per US4.
- **FR-005**: Centralize version 2.8.0 and update manifests/scripts/UI/docs/logs/changelog per US5 without altering historical 2.7.0 references or user data.
- **FR-006**: Add regression/UI/engine tests, independent adversarial review, P1.8 evidence and DEV gate update preserving all 49 existing controls.

## Success Criteria
- Full suite PASS (≥241 tests), DEV gate PASS (≥55 checks), adversarial reviews converge P0=P1=P2=P3=0.
- DEV app version confirmed `2.8.0 DEV`, single shortcut validated on isolated desktop, production `versions/2.7.0` and DEV data preserved.
- Evidence under `versions/DEV/p18/` includes UI/detail/progress/log/changelog screenshots and real conversion captures; compliance blockers documented as open-blocked.
- No commit/push/merge/tag/release and no benchmarks.
