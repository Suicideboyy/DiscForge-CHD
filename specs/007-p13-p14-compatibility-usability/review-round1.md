# Adversarial Review — Round 1 (P1.3 / P1.4)

Independent read-only adversarial review focused on the three owner issues: Stop Now/window-close cancellation, early metadata during extraction, and automatic startup queue restore.

**Totals found: P0=0, P1=3, P2=8, P3=4.** All findings were addressed before Round 2:

| ID | Sev | Finding | Fix |
|---|---|---|---|
| C1-01 | P1 | Stop Now/close before `Engine.Run` created the token was lost | `Engine.CancelNow` records a pending cancellation when no CTS exists; `Engine.Run` creates the CTS before validation/staging, consumes pending cancellation immediately (returns 2) and clears stale pending state in `finally`; UI guards stop/close with `engineActive`. |
| C1-02 | P2 | Stop/pause during post-engine report drain overwrote completed UI state | `engineActive` becomes false immediately after `Task.Run(Engine.Run)`; Stop Now/Pause requests are ignored after engine completion, stop/stopNow disabled and close during drain allowed. |
| C1-03 | P2 | Unprotected pending temp delete could mask cancellation/leave `.chdopt-*.tmp` | Pending delete now bounded-retries sharing/access failures, never masks cancellation, and logs a warning if still locked. |
| C1-04 | P2 | Consumed prefetch await unbounded; timed-out cleanup leaked workspace/CTS | Per-entry prefetch wait is bounded (15 s); timeout schedules deferred workspace deletion + CTS disposal on task completion and skips deletion under a live writer. `CleanupPrefetchAsync` uses the same deferred cleanup. |
| C1-05 | P2 | Multi-output staged commit could split CUE/BIN on cancellation | Cancellation is checked during temp copy/hash and before publishing; the verified output set is then moved as one non-cancelable critical section. |
| C1-06 | P3 | Process-tree kill skipped descendants when parent exited; unobserved timeout/reader tasks | Added per-invocation Windows Job Object (`ChildProcessJob.Invocation`) with `TerminateJobObject` on Stop Now and KILL_ON_JOB_CLOSE; `StopProcessTreeAsync` terminates the job even if the direct process exited, retains tree-kill escalation, observes timed-out exit tasks and ignores late readers via captured run token. |
| C1-07 | P3 | Late reader output could leak into restarted run | `ToolRunner` captures the run token; late `Emit` is ignored after cancellation; `pendingReports` is cleared at run start. |
| C2-01 | P1 | Early metadata deterministically failed for `.bin`/`.img` entries | `MediaFiles.ReadRawMode` opens with `FileShare.ReadWrite|Delete` and supports `allowPartial` probing of the still-growing 64 KiB prefix; early probe passes `allowPartialRaw: true`; added RAW2352 `.bin` early-metadata regression in `P13Tests`. |
| C2-02 | P2 | TOCTOU could emit stale early GUI_GAME after `EndEntryProbe`/convert/cleanup | Early `Say`/`Show` publication now happens inside the generation/active-source lock, so `EndEntryProbe` cannot race it. |
| C2-03 | P2 | Unbounded fire-and-forget probe tasks; disposed global token risk | At most one current-entry probe task is scheduled at a time, captures the run token locally, and session `finally` drains both entry/prefetch probes (bounded) before `Engine.Run` disposes the CTS. |
| C2-04 | P2 | Prefetched archives extracted silently with no early metadata probe | Prefetch reader now receives a partial-disc callback that probes/caches identity for the next archive; at its turn the stored early `GUI_GAME` is published before conversion without a second extraction/read. |
| C2-05 | P3 | Early probe fired before validation for tiny/corrupt entries | Probes during extraction only while `written < entry.Size`; small entries are probed only after size/CRC validation. (Large ZIP entries still emit provisional EXTRACTING metadata at 64 KiB because CRC is only known at stream end; conversion/verification rejects corrupt archives and never publishes output.) |
| C3-01 | P1 | Stale analysis not cancelled; duplicate/concurrent scans and chdman helpers | `AnalyzeQueueAsync` cancels superseded analysis CTS, passes the token through `QueueAnalyzer` (folder/file loops and `ReadChdInfo` kills its helper on cancel), stops pending debounce before direct analysis, and logs errors only for the current generation. |
| C3-02 | P2 | All-missing explicit files fell back to whole-folder scan | `StartStartupQueueRestore` returns after preserving/reporting missing explicit files when saved explicit list is non-empty and none exist; no folder scan/start. Added regression in `test_p13.py`. |
| C3-03 | P3 | `analysisPending` could stay true when debounce tick skipped while running | Tick clears pending state and refreshes Start/Retry when running; cancelled current analysis also clears pending. |
| C3-04 | P3 | Duplicate missing-path startup warnings/dead field | Removed duplicate warning emission in `StartStartupQueueRestore` (ApplyLoadedPreferences already reports each missing path once) and removed unused `preservedMissingExplicitFiles`. |

G8/MAME remains an external open-blocked compliance item unchanged.
