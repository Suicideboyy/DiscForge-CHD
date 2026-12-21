# Implementation Plan: P1.8

## 1. Details window
- `CoverViewerInfo`: default zoom 200%, aspect-preserving `DisplaySize`, multi-column thresholds, additional safe metadata rows (volume label, cover source) without paths/URLs.
- `CoverViewerWindow`: left scrollable enlarged cover, compact header with icon and Close, prominent title/subtitle, right scrollable metadata grid reflowing 1–3 columns, ESC handled, Fit button and fit state/logic removed, owned window sizing based on 200% cover, test snapshot accessor.

## 2. Icons
- New `AppIcons` central enum/glyphs, font resolution preferring `SegoeIcons.ttf` (Segoe Fluent Icons) then `segmdl2.ttf` (Segoe MDL2 Assets), DPI-crisp uniform box metrics, shared icon+label rows/buttons; preserve app logo.
- Replace every SymbolIcon across headings, navigation, actions, files/folders, processing, telemetry, log buttons, game status badge and queue validity indicators.

## 3. Progress model and engine
- `ProgressEvent` + `ProgressTracker`: weights for preparation/extraction/conversion/verification/promotion/cleanup, no-extraction variant, monotonic stage base/floor, indeterminate stages, queue integration, result counts, cancelled partial progress, speed/ETA gating only when measurable and not paused/cancelled/cleanup.
- `ConversionSession`/`ToolRunner`/`ArchiveReader`: emit base64 JSON `GUI_PROGRESS` events (kept out of logs) while preserving legacy `Etapa:` compatibility; measurable tool/archive/copy fractions; explicit stage transitions and entry-end outcomes after cleanup.
- `ModernProgressBar`: indeterminate visual state and accessible status.
- `MainWindow`: parse events, display stage/file/total/bars/counts/elapsed/ETA/speed, clear stale values on pause/cancel/cleanup, feed telemetry from tracker, preserve final completion only after entry cleanup.

## 4. Log
- `ActivityEntry.Stage`, `ActivityLog` stage inference and EN/PT textual tags, file-log stage tags, colour/token mapping (INFO light, STEP violet, OK green, WARN amber, ERROR red) and new persistence token; panel renders times discretely, bold severity/important messages, stage tags, entry/stage spacing, wrapped text and persisted auto-scroll preserving reading offset and jumping to latest on re-enable while remaining event-driven.

## 5. Version and docs
- Root `Directory.Build.props` with `DiscForgeVersion=2.8.0` (SDK-generated AssemblyVersion/FileVersion 2.8.0.0, ProductVersion 2.8.0, no source revision suffix); `AssemblyInfo.cs` retains only platform attribute; `AppInfo` derives numeric version and exposes `2.8.0 DEV`; manifest 2.8.0.0; scripts read props; Launcher/HostPatcher inherit props.
- Update active EN/PT README, USER-GUIDE, PUBLISHING/SOURCE/THIRD-PARTY docs, dev status, changelog `DiscForge CHD 2.8.0 DEV` with exactly 10 topics preserving stable history.

## 6. Tests/evidence/gate
- `P18Tests.cs` cases details_icons, progress_model, progress_engine, log_flow, version_changelog; `MainWindow.P18.cs` isolated UI evidence; `suite/test_p18.py` 8 tests.
- `generate_p18_evidence.py` under `versions/DEV/p18/` (compliance/docs/changelog/version/gate coverage, P162+P18 UI, read-only real validation, 64 MB real conversion captures, manifest).
- Update `validate_dev.py` to P1.8 phase/evidence, preserve all 49 P1.7 checks with updated 2.8.0 DEV changelog/version, add 6 P1.8 checks (target ≥55).
- Spec Kit 1.5.1 artifacts under `specs/012-p18-details-icons-progress-log-version/`; independent adversarial review rounds to P0=P1=P2=P3=0; context ≤500 chars.
