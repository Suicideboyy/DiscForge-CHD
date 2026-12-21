# Implementation Plan: P1.7 Integrated Module Audit

## 1. Inventory and module map
- **M01** Initialization/lifecycle: Program, MainWindow startup/close, Engine run guard/pause.
- **M02** Preferences/persistence/storage: AppPreferences, PreferencesStore, AppPaths, FileSystemPaths, FileSnapshot.
- **M03** Discovery/queue/index: QueueAnalyzer, IncrementalQueueAnalyzer, AnalysisIndex, AnalysisIoGate.
- **M04** Inspection/identification: MediaFiles, SystemClassifier, OutputNaming, QueueAnalyzer classification.
- **M05** Extraction: ArchiveReader, ArchiveInspector, ArchiveVolumes, ExtractionMemoryPolicy.
- **M06** Conversion engine/pre-extraction: ConversionSession (+partials), Engine.
- **M07** CHDman/processes/CPU: BundledTools, ToolRunner, ChildProcessJob, ChdmanSelector, ToolStaging.
- **M08** Profiles/parameters: EncoderProfiles, EncoderSettings, CustomConversionProfile.
- **M09** Verification/promotion/delete/recovery: ConversionSession output publish/delete, ToolStaging commit, CoverSidecarWriter.
- **M10** Online metadata: OnlineMetadataService, PsxDataCenterProvider, OnlineRequestExecutor, LookupSession, SessionCache, HttpData.
- **M11** Covers/cache/viewer/save: CoverService, CoverImageValidator, SessionCoverStore, CoverViewerWindow, GamePanel covers.
- **M12** UI/events/navigation/responsiveness: MainWindow.*, GamePanel, ActivityLogPanel, Panels/Settings/Layout.
- **M13** Log/progress/telemetry: ActivityLog, CrashReporter, TelemetryPanel, SystemPerformance, reporting.
- **M14** Launcher/HostPatcher/distribution: BuildTools/Launcher, HostPatcher, packaging scripts.
- **M15** Dependencies/security/exceptions: HttpData allowlists, EmailDraft, IssueReport, AppPaths mutex, package manifests.

## 2. Per-module cycle
For each M01–M15: map dependencies → full code audit → root causes → severity P0–P3 → structural fixes → targeted regression tests → validate → independent adversarial review → fix → repeat until P0=P1=P2=P3=0. Reopen previously approved modules if a later change affects them.

## 3. Main structural changes
- AnalysisIndex: analyzer version `p17-1`, missing-next volume/track dependency sentinels, scoped removed-path API, load-size bound/trim persistence, monotonic access, order-insensitive dependency compare, race-safe reuse, failed-save pruning rollback, decline probe updates without existing dependencies.
- Queue/extraction: shared 512 KiB probe budget; empty temp guard; per-subtree/file skip instead of whole-folder abort; deterministic lowest-track representative and exception containment; cached CUE text and single raw-mode probe; CUE REM/comment parsing; ReadChdInfo cancellation/observer safety; ArchiveVolumes normalization/order; bounded queue dedupe.
- Engine/tools: exclusive active-run guard, idempotent stop-file/pause with in-process signal, atomic BundledTools state publication, single-open hash and probe caches with case-insensitive expected hash comparison, stale-leftover cleanup, ProbeStartup timeout drain, preflight destination validation before staging temp writes, longest-first path restoration, JSON/schema media validation.
- Logging/UI: single-open bounded CrashReporter with one prune pass, event-driven coalesced ActivityLogPanel without idle timer, sliding-window paragraph updates, batched ActivityLog writer with blocking wait, lock-free export reading and async panel copy/export, closed session log, async startup preparation, debounced space probe, reset-defaults UI refresh, cover decode request generation, unique cover store aliases, table CRC32, failure-detail logs, future-schema preference backup, persisted extraction-limit correction, staged-path skip on unchanged focus loss.
- Online: disposed flag published under lock; 404 index negative cache; accurate index byte estimate; legacy download host allowlist and IOException contract.

## 4. Verification and artifacts
- New `fontes/Infrastructure/P17Tests.cs` + `BuildTools/Tests/suite/test_p17.py` (6 suite tests).
- Update `validate_dev.py` to evidence `versions/DEV/p17/`, preserve all 44 checks and add 5 P1.7 checks (target ≥49).
- Generate evidence with `BuildTools/Tests/generate_p17_evidence.py`; build staging; run full isolated/background suite; run DEV gate (promote by full hash preserving DEV data; update single `DiscForge CHD DEV` shortcut; verify production hashes).
- Spec Kit artifacts under `specs/011-p17-integrated-module-audit/`; module matrix under `versions/DEV/p17/`.
- No version bump, no commit/push/merge/tag/release, no benchmarks, no P2.0 work.
