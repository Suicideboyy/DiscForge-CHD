# Adversarial Review — Round 2 (P1.3 / P1.4)

Independent read-only verification of Round-1 fixes plus full P1.3/P1.4 scope.

**Totals found: P0=0, P1=0, P2=4, P3=7.** All findings addressed before Round 3:

| ID | Sev | Finding | Fix |
|---|---|---|---|
| R2-P2-1 | P2 | Per-invocation Job Object assigned after global job failed; parent-exited descendants survived; Assign rejected exited processes | `ToolRunner` now assigns the invocation job exclusively (falling back to app-wide job only when creation/assignment fails); `Invocation.Assign` attempts attachment without rejecting exited handles; `TerminateJobObject`/KILL_ON_JOB_CLOSE now active for each helper. |
| R2-P2-2 | P2 | Stale `cancelPending` could poison next run after Engine.Run finally | Replaced pending flag with `Engine.PrepareRun()` called synchronously by UI immediately before scheduling `Engine.Run`; `CancelNow` only cancels an existing live CTS; idle clicks are no-ops and cannot carry over. |
| R2-P2-3 | P2 | Superseded analyses overlapped (concurrent `chdman info` helpers); archive listing ignored analysis token | `AnalyzeQueueAsync` cancels previous CTS and awaits previous scan task (bounded; refuses overlap if not stopped) before starting new scan; `ArchiveReader.ListAsync` accepts/uses cancellation token; `QueueAnalyzer` token checks reach archive validation. |
| R2-P2-4 | P2 | Preview-failure, normal consumption and cleanup prefetch awaits still unbounded | All prefetch waits go through `WaitPrefetchBoundedAsync` (15 s); timeout schedules tracked deferred cleanup and returns/throws clearly; preview catch, main path, entry finally, final cleanup and normal path cancellation registration handled. |
| R2-P3-1 | P3 | Pending-temp warning `Say` in `finally` could mask cancellation | Warning emission wrapped in try/catch; original exception/cancellation always preserved. |
| R2-P3-2 | P3 | Multi-output publish could split CUE/BIN on non-cancellation I/O failure | Move loop now backs up existing destinations, tracks moved outputs and rolls back in reverse (delete new/restore backup) on any publish error; success deletes backups. |
| R2-P3-3 | P3 | `earlyLock` held across report/log I/O blocking extraction | Added `earlyPublishing` reservation + `Monitor.Wait`; `PublishEarly` runs outside lock; `BeginEntryProbe`/`EndEntryProbe` wait for in-flight publication before advancing generation, preserving stale-event ordering without holding lock over I/O. |
| R2-P3-4 | P3 | Tail reports could overwrite final post-engine UI state | `StartAsync` drains pending reports on the UI thread before setting final status/progress; `ToolRunner` ignores late reader lines after run-token cancellation. |
| R2-P3-5 | P3 | Timed-out probes/deferred prefetch cleanup could outlive run/overlap next run | `DrainProbeAsync` now awaits probe completion (bounded local reads; token captured); deferred prefetch cleanup is tracked via `Engine.TrackDeferredWork` and awaited before any next `Engine.Run` starts. |
| R2-P3-6 | P3 | Missing coverage for raw bin/prefetch/queue-cancel/explicit-missing edges | Added RAW2352 `.bin` early probe, prefetched second-archive early metadata (before encoding), all-missing explicit no-folder-scan regression and dedicated `p13_queue_analysis_cancel_helpers` test (total 203). |
| R2-P3-7 | P3 | Large explicit-list canonicalization ran on UI thread at startup | `StartStartupQueueRestore`/explicit selection no longer canonicalize on UI thread; canonical queue computed inside background `AnalyzeQueueAsync` scan with cancellation token and applied only for current generation. |

G8/MAME remains an external open-blocked compliance item unchanged.
