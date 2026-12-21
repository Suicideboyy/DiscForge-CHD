# Feature Specification: P1.0 UI Modernization, Smart Encoder Profiles and Operational Log

**Feature Branch**: `003-p10-ui-profiles-modernization`

**Created**: 2026-12-19

**Status**: Approved for implementation (authorized P1.0 phase)

**Input**: P1.0 — modernizar integralmente a interface WinUI 3 com design escuro premium violeta baseado na imagem de referência (sem controles redundantes ou opções inexistentes), implementar seis perfis inteligentes de conversão (PS1/PS2 desempenho/menor tamanho, legado CHD v4 e manual), transformar o log em painel operacional em tempo real, responsividade adaptativa, persistência e primeira execução seguras, testes não intrusivos isolados, benchmarks com chdman integrado, revisão independente e gate DEV preservando produção 2.7.0.

**Reuse**: Foundational decisions from `specs/001-chdman-cpu-selection/spec.md` and `specs/002-p05-chd-v4-release-readiness/spec.md` (CPU selection, pinned generic v4 wrapper, private disk-backed staging, atomic preferences, permanent Python suite, non-publication policy) remain authoritative unless explicitly extended here.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Modern adaptive workspace (Priority: P1)

A user opens DiscForge CHD and receives a maximized dark premium window with clear header identity, navigation (Conversion, Settings, About), live status, queue count and elapsed time. The workspace presents file origin/destination and queue, conversion profile and effective summary, selected game information, processing controls/progress and a prominent real-time activity log, with compact telemetry secondary to the log.

**Why this priority**: The interface is the primary product surface and must be usable at common Windows display sizes and accessibility settings.

**Independent Test**: Launch the app on an isolated desktop with disposable data root; assert maximized startup; capture real screenshots at 1280x720, 1366x768, 1920x1080, 2560x1440 (and 4K when display allows or simulated effective sizes), simulated DPI 100/125/150/200%, manual resize, EN/PT and high-contrast token validation; verify no clipped controls and three/two/one-column reflow.

**Acceptance Scenarios**:

1. **Given** a normal launch, **When** the main window appears, **Then** it is maximized using the standard Windows caption controls (not exclusive fullscreen) and fills the available work area.
2. **Given** a wide window, **When** the Conversion page is visible, **Then** Files, Conversion and Game Information panels are arranged in three columns with the operational log spanning the lower region.
3. **Given** intermediate or compact widths, **When** the window is resized, **Then** panels reflow to two or one columns with vertical scrolling and every control remains reachable.
4. **Given** Windows high contrast, **When** pages re-render, **Then** semantic tokens resolve to system colours and native focus/help semantics remain intact.
5. **Given** the reference image, **When** controls are implemented, **Then** redundant controls and technically nonexistent options (for example compression level sliders 1–9) are not reproduced.

---

### User Story 2 - Six intelligent conversion profiles (Priority: P1)

A user selects one of six centralized profiles. Effective encoder arguments are derived automatically, shown as an informative summary, and validated against the real bundled `chdman` and v4 wrapper. Manual mode allows only options supported by the selected encoder and format.

**Why this priority**: Correct profiles and encoder arguments are the functional core and must preserve compatibility and data integrity.

**Independent Test**: Unit/self-test assertions for all six profile definitions and exact encoder arguments; synthetic fixture conversions verifying CHD version, `chdman verify`, extraction hash and profile-specific parameters; manual mode validation; profile persistence and mixed-batch compatibility checks.

**Acceptance Scenarios**:

1. **Given** profile 1 (PS1: Performance), **Then** CD uses `createcd`, CHD v5, `cdzs`, hunk `19584`, automatic threads and verification enabled.
2. **Given** profile 2 (PS1: Smallest), **Then** CD uses `createcd`, CHD v5, `cdlz,cdzs,cdzl,cdfl`, initial hunk `19584`, automatic threads and verification enabled.
3. **Given** profile 3 (PS2: Performance), **Then** DVD uses `createdvd`, CHD v5, `zstd`, hunk `4096`; CD uses `createcd`, CHD v5, `cdzs`, hunk `19584`; automatic threads and verification enabled.
4. **Given** profile 4 (PS2: Smallest), **Then** DVD uses `createdvd`, CHD v5, `lzma,zstd,zlib,flac`, initial hunk `4096`; CD uses `createcd`, CHD v5, `cdlz,cdzs,cdzl,cdfl`, initial hunk `19584`; automatic threads and verification enabled.
5. **Given** profile 5 (Legacy), **Then** CD/DVD are detected independently of extension, the integrated generic v4 wrapper produces CHD v4 with DEFLATE and wrapper-supported hunks (CD 9792, DVD 2048), verification is mandatory and a compatibility warning is shown.
6. **Given** profile 6 (Manual), **Then** the user can choose platform Auto/PS1/PS2, media Auto/CD/DVD when needed, CHD v4/v5, compatible codecs, hunk size, processor limit and automatic threads; unsupported combinations are disabled or rejected and only real encoder arguments are used.
7. **Given** a selected profile, **When** the user switches to Manual, **Then** the last manual settings are preserved separately; switching back restores the profile defaults.
8. **Given** a mixed batch, **When** the selected profile cannot process a detected item, **Then** incompatibility is identified before processing with the appropriate profile recommendation and conversion does not start automatically.
9. **Given** first use, **When** media is detected, **Then** the matching performance profile is suggested; existing users have their last profile restored.

---

### User Story 3 - Operational real-time activity log (Priority: P1)

The log is always visible by default and serves as an operational panel showing timestamped, severity-classified events for file, profile, active `chdman` variant, extraction, analysis, compression, verification, completion, cancellation, skipped/existing items, warnings and errors.

**Why this priority**: Transparency and diagnosability are essential for long conversions and incident reporting.

**Independent Test**: Log protocol test through app CLI and UI smoke; assert timestamps, severity classes, profile/variant/current file, all processing stages, warning/error highlighting, complete file log, bounded visible buffer, filtering, copy/export, autoscroll and non-blocking UI updates during a synthetic intensive report.

**Acceptance Scenarios**:

1. **Given** the app starts, **Then** the log panel is visible, not collapsed, tall enough for multiple messages and vertically resizable where viable.
2. **Given** a conversion, **Then** events include timestamps, current file, profile, encoder variant, extraction, analysis, compression, verification and completion; stdout and stderr are captured.
3. **Given** warnings, errors, cancellations or skipped/existing operations, **Then** they are highlighted and recorded.
4. **Given** the log toolbar, **Then** the user can copy the log, export it, filter by severity and toggle automatic scrolling; the complete record is preserved in a file while the UI buffer stays bounded.
5. **Given** a high-frequency burst of engine reports, **Then** UI updates are batched/throttled, no UI freeze occurs and the visual buffer remains controlled.

---

### User Story 4 - Files, queue, game facts and processing controls (Priority: P1)

The user can drag and drop files/folders or browse to choose origin/destination; the queue shows processing items, sizes, validity and destination free space. The selected item's game information displays cover, title, serial, platform, media type, original format, original size and CHD size when available. Processing exposes Start, Pause (graceful stop after current, the real supported behavior), Stop, Open destination, global and individual progress, current step, elapsed time and speed.

**Why this priority**: This is the primary task workflow and must preserve existing conversion, archive, integrity and security behavior.

**Independent Test**: UI/fixture tests covering picker-independent queue analysis, drag-drop handler logic, queue selection updating game facts, destination free-space reporting, progress/elapsed/speed updates, graceful stop and immediate cancellation preserving originals.

**Acceptance Scenarios**:

1. **Given** a disc image with any supported extension, **Then** CD/DVD and PS1/PS2 are detected from content, not extension assumptions; PS2 is not assumed to be DVD.
2. **Given** a selected queue item, **Then** the game panel shows its available facts and updates during/after conversion including CHD size.
3. **Given** a destination drive, **Then** available space is shown and updated; invalid or missing paths are reported.
4. **Given** conversion running, **Then** Start is disabled, graceful Pause finishes/verifies the current item, Stop cancels and removes temporary files and preserves originals.
5. **Given** a failure or verification failure, **Then** original files are never deleted even if deletion was enabled.

---

### User Story 5 - Persistence, first run, safety and isolation (Priority: P1)

New installations start with empty origin/destination and no example or personal paths; the original-deletion option defaults off. After user choice, paths, last profile, manual settings and preferences persist atomically. Subsequent launches restore paths and report missing/unavailable paths without enqueueing old files or auto-starting conversions.

**Why this priority**: User trust, data safety and predictable startup are mandatory.

**Independent Test**: Isolated first-run UI smoke with empty data root; restart with same disposable data root verifying restored paths/profile/manual settings and missing-path notice; atomic/concurrent preference regression; production snapshot unchanged; DEV data preserved.

**Acceptance Scenarios**:

1. **Given** a fresh data root, **When** the app starts, **Then** origin and destination are empty, no folders are auto-filled and deletion is off.
2. **Given** user selections, **When** the app closes or saves, **Then** paths/profile/manual/preferences are written atomically and restored next launch.
3. **Given** persisted paths no longer exist, **When** the app starts, **Then** it reports them as missing/unavailable, leaves fields usable and does not enqueue or convert old files.
4. **Given** any test or automation, **When** launched, **Then** it runs in background or on a private isolated desktop and never touches the user's active desktop, pointer, keyboard, focus, display settings or production 2.7.0.

---

### Edge Cases

- Mixed PS1/PS2 or CD/DVD batches; unknown media/archives without extractable metadata; missing CUE/tracks; corrupt archives; Unicode/long paths.
- Manual v4 selected with unsupported codec/hunk choices (must be restricted/disabled and explain fixed DEFLATE wrapper behavior).
- Destination inside/equal to input or with insufficient free space; missing persisted paths; disconnected drive.
- Abrupt app termination, cancelled extraction/encoding, disk-full/write failure, concurrent app instances and preference writers.
- Very long engine output or rapid progress lines; filtering while lines arrive; log export failure; clipboard failure.
- Startup maximize on multi-monitor/DPI changes; resizing across breakpoints; high contrast; EN/PT language switch during idle (blocked during run).

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Redesign the WinUI 3 UI using the dark premium violet design system (semantic tokens, soft borders, consistent type scale/spacing, compact accessible controls, hover/focus/selected states) while preserving native high-contrast support and existing functionality.
- **FR-002**: Header MUST show DiscForge CHD identity, Conversion/Settings/About navigation, current status, queue file count and elapsed time; standard Windows caption controls remain functional.
- **FR-003**: Files panel MUST support drag-and-drop and file/folder selection, origin, destination, queue list, original size, destination free space and per-item validity indicators; first run has no paths.
- **FR-004**: Conversion panel MUST offer the six profiles, informative effective summary (command/format/codecs/hunk/threads/verification), platform/media identification, manual settings only when Manual is active, optional original deletion (off by default) after verified success.
- **FR-005**: Game panel MUST show cover, title, serial, platform, media type, original format, original size and CHD size when available for the selected queue item; diagnostics/paths remain out of the display.
- **FR-006**: Processing panel MUST provide Start, Pause (graceful stop after current when supported), Stop, Open destination, global progress, individual progress, current step, elapsed time, speed and log access.
- **FR-007**: Telemetry MUST retain CPU/disk indicators and compact charts; log MUST receive visual priority over telemetry.
- **FR-008**: Centralized profile catalog MUST implement the six profiles with exact commands, CHD versions, codecs, initial hunks, automatic threads and verification described in User Story 2; no fictitious compression-level controls.
- **FR-009**: Legacy profile MUST detect CD/DVD, use the generic x64 v4 wrapper, use DEFLATE/wrapper-supported hunks, enforce verification and show a compatibility warning.
- **FR-010**: Manual profile MUST validate and expose only options supported by selected encoder/format, including platform Auto/PS1/PS2, media Auto/CD/DVD when necessary, CHD v4/v5, compatible codecs, hunk, processor limit and automatic threads.
- **FR-011**: Profiles MUST apply automatically, show effective summary, migrate to Manual preserving manual state, detect CD/DVD/PS1/PS2 by content, suggest the matching performance profile on first use, restore the last profile for existing users, pre-detect mixed-batch incompatibilities with a suitable profile recommendation, and never auto-start conversion.
- **FR-012**: Activity log MUST be visible by default, not collapsed, vertically resizable where viable, timestamped, severity-tagged with highlighted warnings/errors, identify current file/profile/encoder variant, include extraction/analysis/compression/verification/completion steps, record cancellation/skips, capture stdout/stderr, preserve complete file record, bound/throttle visual updates, and offer Copy, Export, severity filter and autoscroll controls.
- **FR-013**: App MUST start maximized (standard window, not exclusive fullscreen) and use adaptive Grid/proportional layouts: three columns wide, two intermediate, progressive compact stacking with vertical scroll; validated at 1280x720, 1366x768, 1920x1080, 2560x1440 and 4K when available, DPI 100/125/150/200% via equivalent width simulation, manual resize and high contrast.
- **FR-014**: Fresh profiles MUST have empty origin/destination, no example/personal paths, no auto-filled folders and deletion off; PreferencesStore atomic persistence MUST save last origin/destination, last profile, manual settings and visual/operational preferences; subsequent starts restore them, notify missing paths, never enqueue old files or auto-start.
- **FR-015**: Preserve CRC32 validation, CHD integrity/verification, original protection, traversal/junction/symlink protection, Unicode staging, CPU selection, generic wrapper fallback, external process control, cancellation/recovery and DEV/production isolation; never delete originals after conversion/verification failure.
- **FR-016**: Benchmarks MUST use real bundled executables and synthetic fixtures with actual arguments `-c/--compression`, `-hs/--hunksize`, `-np/--numprocessors`, recording compression time, decompression/extraction time, verification time, final size, compression ratio, CPU and memory; evaluate alternate hunks for smallest profiles only with proven benefit.
- **FR-017**: Re-run all 140 prior tests and add tests for six profiles, real encoder arguments, CD/DVD detection, PS1/PS2 compatibility, manual mode, profile persistence, first-run empty paths, directory restoration, maximized startup, responsiveness, real-time log, progress, cancellation, accessibility, EN/PT, plus created-vs-restored UI smoke; all non-graphical tests run in background and GUI tests on an isolated desktop with screenshots generated from the actual window/environment.
- **FR-018**: Execute mandatory Spec Kit 1.5.1 workflow/artifacts, independent adversarial reviewer AI, fix all confirmed findings with regression tests and re-review until P0=P1=P2=P3=0 or external blockers are explicitly recorded; update AGENTS.md permanently with non-intrusive testing directives; keep version numbering unchanged, no commit/push/merge/tag/release, preserve production 2.7.0, update DEV under versions/DEV preserving versions/DEV/data, maintain single `DiscForge CHD DEV` shortcut and validate maximized launch/clean exit through it on isolated desktop.

### Key Entities

- **EncoderProfile**: id/kind, localized name/description, per-media variants (command, CHD version, codecs, initial hunk, bounds), automatic threads, verification mandatory, legacy warning flag.
- **EffectiveSettings**: resolved command, CHD version, codecs, hunk, thread count/auto state, verification, wrapper usage, human-readable summary.
- **QueueItem**: source path, display name, kind, size, detected system/media, validity/reason, compatibility result, output estimate/CHD size if available.
- **ActivityEntry**: timestamp, severity, message, optional file/profile/variant/stage context; bounded UI list plus complete file log.
- **SavedPreferences**: input, output, language, last profile, manual profile settings, deletion flag (default false), UI/operational preferences (log filter/autoscroll/height), tool override, schema version.
- **BenchmarkRecord**: profile, media, fixture, runs, encode/extract/verify times, final size, ratio, CPU, peak/working memory, verified integrity.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: App launches maximized with a complete dark premium violet workspace and real screenshots at all required sizes/states; three/two/one-column layouts have zero clipped controls and pass accessibility checks in EN/PT and high contrast.
- **SC-002**: All six profiles resolve to the exact specified real encoder arguments; synthetic CD/DVD/multi-track v5/v4 conversions verify with integrity hashes and expected CHD version/sizes; no fictitious control exists.
- **SC-003**: Log shows all required operational events in real time with timestamps/severity, stays responsive during bursts, preserves a complete file log, and Copy/Export/Filter/Autoscroll work.
- **SC-004**: First-run profile has empty paths and deletion off; restart restores paths/profile/manual settings, reports missing paths, never auto-enqueues or auto-starts.
- **SC-005**: At least 140 prior tests remain PASS plus new P1.0 tests for every listed area; benchmark report records encode/extract/verify time, size, ratio, CPU and memory with real tools.
- **SC-006**: Independent adversarial review reaches P0=0, P1=0, P2=0, P3=0 with evidence; all confirmed findings fixed and regression-tested.
- **SC-007**: Release x64 build (app, Launcher, HostPatcher) has zero errors and zero untreated warnings under locked restore; full suite passes; staging validated; DEV application updated preserving DEV data; shortcut `DiscForge CHD DEV` launches maximized and closes cleanly on isolated desktop.
- **SC-008**: Production `versions/2.7.0` and LocalAppData production state are byte-identical; no commit/push/merge/tag/release; application version remains 2.7.0; all automation is non-intrusive.

## Assumptions

- "Pausar" maps to the engine's genuinely supported graceful stop-after-current behavior; mid-item suspend/resume is not available in `chdman` and is not simulated.
- Reference image is visual direction; options not supported by the real encoder (for example compression level 1–9) are omitted or represented only by valid real arguments.
- DPI 100/125/150/200% validation uses window-size/effective-width simulation inside the isolated desktop because changing real display DPI/global settings is prohibited; 4K is validated by simulated effective layout when no 4K display is present.
- GUI tests run on a private Windows desktop (CreateDesktop/CreateProcess `lpDesktop`) and capture screenshots from the app's own window, so the user's active desktop, mouse, keyboard, focus and apps are never disturbed.
- Application version remains 2.7.0 per explicit P1.0 direction; `Publish.ps1`/commit/tag/push/release are not used.
- Existing P0.5 compliance blocker (source-offer/legal clearance for CHD components) remains recorded as open-blocked and is not a regression of P1.0.
