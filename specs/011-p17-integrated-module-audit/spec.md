# Feature Specification: P1.7 — Integrated Module Audit (M01–M15)

**Branch**: `dev` (no branch created) | **Created**: 2026-12-20 | **Status**: Implementation and validation in progress

**Baseline**: 227/227 tests PASS, DEV gate 44/44, production `versions/2.7.0` and DEV data preserved, version 2.7.0 unchanged, compliance G8/MAME and cover-source licensing open-blocked.

## User Scenarios & Testing

### US1 — Complete module audit without adding features
Every functional component is mapped into M01–M15 and reviewed for logic, redundant I/O/processing, concurrency, lifecycle, caches, indexes, UI responsiveness, logging, integrity, security and idle behaviour. Confirmed defects are fixed structurally (no benchmark changes, no new version, no new features).

### US2 — Incremental analysis correctness and idle discipline
Analysis index detects added split archive volumes and added track-group members, scopes missing-entry cleanup to the analyzed folder/explicit paths, avoids global index copies/stats, never inserts dependency-less probe entries, enforces load-time bounds/trim persistence and records monotonic LRU access. Probe reads stay within one shared byte budget; folder collection tolerates a bad sibling without dropping valid games; CUE comments/REM and track order are handled deterministically.

### US3 — Conversion/runtime robustness
Concurrent in-process engine runs are rejected before shared state mutation; pause requests write once and work even if the stop file cannot be written; custom profiles validate only applicable media; staged tool hash/probe verification is cached safely and stale/corrupt cache files are restored; temporary output publishing validates destinations before writes; log/crash writers stay bounded, open once and close handles; session logs do not hold handles beyond the run.

### US4 — Responsive UI and online/covers/logging hygiene
Window startup shows the shell before loading the analysis index and staging tools; activity log is event-driven (no 150 ms idle timer), uses incremental sliding-window rendering and handles copy/export off the UI thread; issue reports build off the UI thread; stale cover decodes cannot reappear after covers are disabled and unchanged covers are not decoded repeatedly; failure details are logged without leaking local paths; provider 404 index results and cache sizes are corrected; preference migrations preserve future schemas and corrected values persist.

### US5 — Gate preservation, adversarial review and evidence
Existing 44 DEV gate checks remain covered and five P1.7 checks are added (target ≥49); all existing tests plus new P1.7 regressions pass in isolated/background conditions. Each module passes independent adversarial review until P0=P1=P2=P3=0, an independent integrated review converges, evidence is stored under `versions/DEV/p17/`, production hashes are unchanged, changelog remains a single `2.7.0 DEV` entry with exactly 10 EN/PT topics, context stays ≤500 characters, and no commit/push/merge/tag/release is made.

## Requirements
- **FR-001**: Map all modules M01–M15 and audit cross-module interactions; record per-module findings, root causes, fixes, tests and review rounds.
- **FR-002**: Fix confirmed logic/concurrency/index/extraction/cache defects structurally and add focused regression tests.
- **FR-003**: Keep analysis index technical-only, bounded, atomic, recoverable and reusable without unchanged content reads.
- **FR-004**: Keep conversion originals safe, no orphan processes/temp outputs/files, and bounded logging/telemetry with effective idle behaviour.
- **FR-005**: Preserve the 44 existing gate controls, add P1.7 controls, build Release app/Launcher/HostPatcher, validate staging/shortcut/production hashes and DEV data preservation.
- **FR-006**: Keep changelog 10-topic 2.7.0 DEV, Spec Kit v1.5.1 artifacts, context ≤500, no version/master/production changes and no Git publish actions.

## Success Criteria
- All suite tests PASS (≥233), DEV gate PASS (≥49 checks), adversarial reviews converged with P0=P1=P2=P3=0.
- No confirmed open P0–P3 finding remains in the module matrix; cross-module integrated review reports zero open findings.
- Evidence and hashes under `versions/DEV/p17/`; production `versions/2.7.0` and `versions/DEV/data` preserved.
- No commit/push/merge/tag/release, no new benchmarks, no version bump.
