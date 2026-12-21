# Adversarial Review — Round 4 (P1.3 / P1.4)

Independent read-only verification of Round-3 fixes plus full P1.3/P1.4 scope.

**Totals found: P0=0, P1=1, P2=6, P3=3.** Findings addressed before Round 5:

| ID | Sev | Finding | Fix |
|---|---|---|---|
| F1 | P1 | Prefetch timeout still awaited canceled task without bound | Removed the artificial 15 s timeout/deferred-cleanup branch; prefetch waits use the linked engine/prefetch token and cooperative cancellation checked between extraction chunks; all waits (preview failure, consumption, entry finally, final cleanup) cancel and await the task before proceeding. No post-timeout unbounded re-await remains. |
| F2 | P2 | Timeout cleanup silently leaked workspace and reported non-existent deferred cleanup | Removed `prefetchDeferred`/deferred messages and silent delete swallow; workspace deletion now runs on every path after the prefetch task has terminated, with existing cleanup warning if deletion fails. |
| F3 | P2 | Probe drain abandoned timed-out tasks, blocked pipeline, and deleted workspaces while probes read | Unified per-source probe tracking with linked cancellation; probes are canceled and awaited before any workspace deletion and at session exit (all tracked probes). Removed pipeline `DrainProbesAsync` wait. Prefetch probes now run synchronously on the background prefetch extraction thread (never main pipeline), owned by the prefetch task; no probe task is created for prefetch. |
| F4 | P2 | Probe thresholds did not follow intended schedule; repeated every chunk and skipped final metadata | Threshold now advances from actual written position with doubling step; final completed-entry callback runs after size/CRC validation for every partial candidate. |
| F5 | P2 | Stale startup explicit restore could overwrite new user selection | `RestoreExplicitStartupAsync` captures generation and `explicitSelectionDirty` before background existence checks and discards the continuation if either changed (or closed) before mutating selection. |
| F6 | P2 | Early Pause lost before `StopFile` initialized | Added `pausePending` under `stopLock`; `RequestPause` records pending when `StopFile` is null; `Engine.Run` materializes the stop file at initialization and clears pending state in finally. |
| F7 | P2 | Track-group staging copy not cancellable | Replaced `File.Copy` with existing `CopyCancellable(track, target, Engine.Token)`. |
| F8 | P3 | QueueAnalyzer did not pass cancellation token to `DetectIdentity` | Both `.cue` and `.iso/.bin/.img` calls now pass `false, token`. |
| F9 | P3 | P13 evidence test omitted Round-3 review artifact | Required list updated to `review-round3.md` and final review artifacts. |
| F10 | P3 | Completed malformed tiny RAW entries could emit early metadata | ArchiveReader callback now carries `complete`; probes pass `allowPartialRaw: !complete`, so final validation enforces RAW sector-length constraints. |

G8/MAME remains an external open-blocked compliance item unchanged.
