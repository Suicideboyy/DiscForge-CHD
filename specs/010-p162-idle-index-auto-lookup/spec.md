# Feature Specification: P1.6.2 — Idle Disk Elimination, Persistent Incremental Analysis Index and Unified Automatic Lookup

**Branch**: `dev` (no branch created) | **Created**: 2026-12-20 | **Status**: Implementation in progress

**Baseline**: 219/219 tests PASS, DEV gate 35/35 (historical 37/37 gate coverage to be restored/investigated), production 2.7.0 intact, G8/MAME + cover-source licensing open-blocked.

## User Scenarios & Testing

### US1 — Idle application and single technical analysis per unchanged file
When the user opens a restored folder/queue, each archive/disc is inspected for technical identification only once while its path, size and modification time (and associated BIN/CUE or multipart volumes) remain unchanged. The technical index is compact, versioned, atomic, bounded and recoverable; it stores no online metadata, covers or game catalog. Reopening the application restores the queue, reuses valid entries without reopening file contents and analyzes only new/modified files, removing missing references. The application becomes effectively idle after tasks finish.
**Independent test**: self-tests for index validation/recovery/atomic save/capacity/dependencies, isolated UI restore/reopen with synthetic fixtures (unchanged reuse, new, modified, removed, BIN/CUE and multipart volume change), and read-only real-folder reopen with content-read counters equal to zero.

### US2 — Bounded background work with transparent logging and status
Queue analysis runs in background only when needed, analyzes one file/read operation at a time, prioritizes the selected item, prevents simultaneous analysis of the same file, cancels stale work and waits for cancellation/unwind before restarting. Refresh queue is incremental (no blanket invalidation). Closing cancels all analysis/probe work; canceled/incomplete analyses are never persisted as complete. The status never shows Ready while analysis is active. Logs report start/end, reused/new/modified/removed counts, analyzed files, local media/serial identification, online metadata/cover queries, cancellation/failures and final idle state without per-block repetitive spam.
**Independent test**: isolated background test with counters/log capture, concurrent probe/scan single-flight check, refresh incremental assertions, close-during-analysis cancellation/no-index-write and status/log assertions.

### US3 — Automatic metadata and cover lookup for every selected game
Selecting any queue item (not only the first) automatically reuses its technical identification, prioritizes its analysis if not yet analyzed, queries online metadata and loads its cover without encoding, while cancelling obsolete queries on rapid changes. Automatic and manual/retry paths share one lookup flow; the manual button only refreshes/retries. No online requests scale with queue size.
**Independent test**: isolated mock UI selecting 6+ games consecutively with distinct automatic requests/metadata/covers and stale cancellation; live read-only real-folder isolated UI selecting at least 5 games consecutively with real provider metadata and covers; regression test reproducing selection after first game.

### US4 — Gate coverage, DEV evidence and compliance preservation
The DEV gate explains and restores the historical 37-check coverage (no silent loss from P1.6.1) plus P1.6.2 checks, runs the full suite, keeps production 2.7.0 and DEV data intact, promotes the Release app/Launcher/HostPatcher, validates the single `DiscForge CHD DEV` shortcut on an isolated desktop, and records evidence under `versions/DEV/p162/`. Changelog remains one `2.7.0 DEV` entry with exactly 10 EN/PT topics; context stays ≤500 characters; no commit/push/merge/tag/release and no new benchmarks.
**Independent test**: gate report check list/coverage diff, evidence manifest validation, changelog/docs checks, isolated shortcut launch, production baseline/checksum and Git HEAD comparisons.

## Requirements
- **FR-001**: Investigate and fix idle disk activity root causes: startup reanalysis, archive header/partial/solid reads, duplicate/uncancelled tasks, timers/polling or post-analysis operations.
- **FR-002**: Persistent compact/versioned/atomic/bounded/recoverable technical analysis index with normalized path, size, mtime, technical identification, detected serial, state and analyzer version; no online metadata/covers/catalog; include associated BIN/CUE and multipart volume signatures.
- **FR-003**: Restore folder/queue on startup, enumerate metadata only, reuse valid entries without opening unchanged file contents, analyze only new/modified, remove missing references, never hash whole collection and never store canceled/incomplete analysis as complete.
- **FR-004**: Background analysis only when needed, selected item prioritization, per-file single-flight and bounded concurrency, await/cancel prior tasks, no full extraction, cancel/cleanup on close, incremental Refresh queue.
- **FR-005**: Log queue start/end, analyzed/reused/new/modified/removed files, local media/serial identification, online metadata/cover queries, cancellations/failures/cleanup and idle; status reflects active analysis without showing Ready.
- **FR-006**: Automatic metadata+cover lookup for any selected game, unified auto/manual path, stale cancellation, prioritize unanalyzed selected item, retry button only manual/retry, no queue-proportional online requests.
- **FR-007**: Real read-only validation of the owner's local collection folder (private path not published): first analysis, close/reopen reuse with no content reread, new/modified fixture simulation, ≥5 consecutive selections with automatic metadata/covers, disk activity ends; respect provider permissions/rate limits.
- **FR-008**: Explain 37→35 gate reduction, restore full coverage + P1.6.2 checks, regression tests, adversarial/independent review to P0=P1=P2=P3=0, Release app/Launcher/HostPatcher, DEV promotion preserving data, single shortcut validation, evidence `versions/DEV/p162/`, 10-topic `2.7.0 DEV` changelog, context ≤500 chars, preserve production/version/compliance blockers, no commit/push/merge/tag/release, no new benchmarks.

## Success Criteria
- All existing 219 tests plus new P1.6.2 regressions PASS in background/isolated desktop; no P0–P3 findings.
- Reopened unchanged real/synthetic queue reports 0 analyzed files and 0 content reads; modified/new/removed fixture handling is incremental.
- Idle window reports no further content reads/writes and logs final idle state; status never stays Ready during analysis.
- At least 5 consecutive real selections automatically obtain metadata and covers where providers offer them, with no queue-proportional requests.
- DEV gate PASS with restored + expanded check coverage (≥37), production 571 files and DEV data preserved, single shortcut validated, no Git/release actions.

## Assumptions
- "Unchanged" means normalized path + size + last-write UTC ticks match for the file and every stored associated file; full content hashes are explicitly not used.
- The technical index lives under the isolated user data root next to preferences and is not a game catalog; online metadata/covers remain memory-only session caches.
- Real-folder validation is read-only; output/temp/data roots are isolated outside the collection.
