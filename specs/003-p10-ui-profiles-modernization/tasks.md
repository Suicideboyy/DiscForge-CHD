# Tasks: P1.0 UI Modernization, Smart Encoder Profiles and Operational Log

**Input**: `specs/003-p10-ui-profiles-modernization/` (spec, plan, research, data-model, contracts)

## Phase 1: Setup

- [x] T001 Verify dev branch state, Spec Kit 1.5.1 CLI, existing 140-test baseline, and capture pre-change screenshots on an isolated desktop into `versions/DEV/p10/before/`.
- [x] T002 Add permanent non-intrusive testing directives to `AGENTS.md` and create Spec Kit P1.0 artifacts/feature pointer.
- [x] T003 [P] Add `BuildTools/Tests/suite/isolated_desktop.py` private-desktop launcher and shortcut resolver.

## Phase 2: Foundational models/services

- [x] T004 [P] Create `fontes/Configuration/EncoderProfiles.cs` with centralized six-profile catalog, exact variants, summaries, validation and manual resolution.
- [x] T005 [P] Extend `fontes/Configuration/EncoderSettings.cs` for profile/queue/force-media/manual thread fields while preserving defaults for existing CLI tests.
- [x] T006 [P] Create `fontes/Models/QueueItem.cs` and `fontes/Models/ActivityEntry.cs`.
- [x] T007 Create `fontes/Processing/QueueAnalyzer.cs` (content-based PS1/PS2 CD/DVD detection, validity, compatibility, free space helpers).
- [x] T008 Create `fontes/Services/ActivityLog.cs` and `fontes/Desktop/ActivityLogPanel.cs` (background complete file log, bounded UI buffer, throttle, copy/export/filter/autoscroll).
- [x] T009 Update `ConversionSession*` to support explicit queue files/per-entry roots/canonical CUE handling and emit profile/variant/analysis/completion/cancellation/step events; keep stdout/stderr capture and forwarding.

## Phase 3: UI modernization and profiles (US1/US2/US4)

- [x] T010 Update `VisualTheme.cs` palette/tokens to dark premium violet while mapping high contrast to system colours; add independent contrast checks and align telemetry assets.
- [x] T011 Rewrite `MainWindow.Layout.cs`/`MainWindow.Controls.cs`/`MainWindow.Panels.cs`/`MainWindow.Events.cs` for maximized startup, header identity/nav/status, 3/2/1-column adaptive Grid, processing panel, full-width resizable log and compact telemetry.
- [x] T012 Rebuild Files/Queue panel (drag-drop files/folders, pickers, canonical CUE/tracks, origin/destination/free space, queue list/validity/selection) and native Game Information panel facts.
- [x] T013 Rebuild Conversion panel with six profiles, effective summary, manual-only supported controls, state preservation across language rebuild, legacy warning and delete-original default off.
- [x] T014 Wire profile suggestion/restoration, pre-run mixed-batch compatibility (Manual recommendation for mixed PS1+PS2), effective settings, Start/Pause/Stop/Open destination, progress/step/elapsed/speed and GUI_GAME queue mapping.

## Phase 4: Persistence, first run, safety (US5)

- [x] T015 Extend `SavedPreferences` to v2 with legacy field migration, empty first-run paths, deletion off, profile/manual/visual prefs, atomic saves, missing-path notices across language rebuild and no auto-enqueue/auto-start.
- [x] T016 Preserve DEV/production isolation, original protection, CRC32/verify, link/traversal/Unicode/staging/cancellation behavior and add canned output-loss regressions.

## Phase 5: Tests, benchmarks, diagnostics

- [x] T017 [P] Add `BuildTools/Tests/suite/test_p10.py` covering six profiles, real encoder args, CD/DVD capacity edges, PS1/PS2 compatibility, manual override/restrictions, persistence/migration, first-run/restore paths, maximized startup, responsiveness/overflow, real-time log/coalesced burst, progress, cancellation, accessibility/high contrast simulation, EN/PT and canonical explicit CUE queue; wire isolated UI smoke for prior and new UI tests.
- [x] T018 [P] Add `BuildTools/Tests/bench_profiles.py` real-tool synthetic benchmarks (encode/wrapper/verify/extract time, final size, ratio, CPU, peak memory, alternate-hunk decisions) with recorded resource limits.
- [x] T019 Rewrite `MainWindow.Diagnostics.cs` to validate P1.0 layout/log/profiles/accessibility/overflow/HC simulation at required sizes/DPI simulations and capture real screenshots; preserve prior report keys.
- [x] T020 Extend `Program.cs` with deterministic `--p10-test`, `--queue-test`, `--queue-files-test`, `--profile-test`, `--manual-test`, `--run-queue-test` helpers.

## Phase 6: Review, convergence, DEV gate

- [x] T021 Build staging with locked restore Release (app, Launcher, HostPatcher): zero errors/untreated warnings; run full prior+new test suite with UI on isolated desktop.
- [x] T022 Independent adversarial review Rounds 1–4 executed; 15+6+4 findings fixed with regressions; Round 4 approved P0=P1=P2=P3=0.
- [x] T023 Spec Kit analysis/convergence/checklists/context updated after actual review/gate; report/benchmark/screenshots recorded under `versions/DEV/p10/`.
- [x] T024 DEV gate PASS 20/20: Release locked build zero warnings/errors; 159/159 suite; staging promoted to `versions/DEV/application` preserving `versions/DEV/data` (228 files) and previous build backup; single `DiscForge CHD DEV` shortcut validated on isolated desktop (maximized, clean exit); production 2.7.0 byte-identical; no commit/push/tag/release.
- [x] T025 Final report produced with artifacts, before/after screenshots, profile matrix, benchmarks, test results, responsiveness/persistence validation, non-intrusive method, review rounds/fixes/final, build/DEV/shortcut/production/Git status and context ≤500 chars.
