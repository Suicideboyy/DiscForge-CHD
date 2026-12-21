# Adversarial Review — Round 3 (P1.3 / P1.4)

Independent read-only verification of Round-2 fixes plus full P1.3/P1.4 scope.

**Totals found: P0=0, P1=1, P2=3, P3=11.** Findings addressed before Round 4:

| ID | Sev | Finding | Fix |
|---|---|---|---|
| R3-P1-1 | P1 | Deferred prefetch cleanup could outlive run / block next run uncancellably; timeout did not cancel normal path | Removed deferred cross-run cleanup entirely. `WaitPrefetchBoundedAsync` timeout now cancels the prefetch, awaits its cooperative termination, disposes the CTS and cleans the workspace before returning false; all timeout callers treat it as a handled timeout. `Engine.PrepareRun` cancels any prior live CTS; no cross-run deferred wait remains. |
| R3-P2-1 | P2 | Deferred cleanup/probes outlived run and UI reported clean early; late prefetch callback could schedule new probe | No deferred cleanup remains; all probes are tracked per source, a `probesClosed` flag rejects callbacks after teardown, and outer session `finally` closes probes, cancels `probeAbort`, and drains every tracked probe before returning to `Engine.Run`/UI completion. |
| R3-P2-2 | P2 | Probe drain unbounded and probes ignored cancellation during reads; shared slots suppressed later early metadata | `SystemClassifier.DetectIdentity` now accepts a run token checked before/within sector/extent reads; probes use a linked `probeAbort` token; `DrainProbesAsync` awaits with bounded 5 s and observes timed-out tasks; active probes are tracked in per-source dictionaries instead of shared single slots so a stale/slow probe cannot suppress a new entry/archive probe. |
| R3-P2-3 | P2 | Window close became permanently unresponsive after 30 s close loop; duplicate close scheduling race | `CompleteCloseWhenIdleAsync` now keeps polling until closed (warning at 30 s but continues) and all paths use guarded `ScheduleCloseOnce()` preventing duplicate programmatic closes. |
| R3-P3-1 | P3 | Queue analysis timeout path left old scan alive and stale summary | Removed timeout return: a superseded scan is cancelled and fully awaited before the new scan starts; cancellation clears pending state only for current generation. |
| R3-P3-2 | P3 | Invocation job attach for already-exited parent theoretical residual | `Invocation.Assign` attempts attachment regardless of exit state; ToolRunner assigns invocation job immediately after `Start` and falls back to global job only on failure. Verified bundled helpers spawn no descendants; practical orphan risk remains defensive-only. |
| R3-P3-3 | P3 | Staging backup cleanup/rollback failures silent | Backup/rollback delete/restore failures now logged via `CrashReporter.Write`; reverse rollback preserves original destinations. |
| R3-P3-4 | P3 | Stop-file write race could recreate orphan stop file after cleanup | Engine now serializes `StopFile` creation, `RequestPause` write and cleanup deletion under `stopLock`; MainWindow `SignalStop` delegates to `Engine.RequestPause`. |
| R3-P3-5 | P3 | `Process.Start` failure masked by `process.Id` in finally | Track `processId` only after successful start; unregister only when `processId >= 0`. |
| R3-P3-6 | P3 | One-shot 64 KiB probe could miss discs with metadata later | `ArchiveReader` now probes at doubling thresholds (64 KiB, 128 KiB, 256 KiB …) while extraction continues; tiny entries still probe once after size/CRC validation. |
| R3-P3-7 | P3 | Early publication cancellation window after reservation | `PublishEarly` calls now re-check the probe token immediately before emission; `probesClosed` blocks publication after teardown. |
| R3-P3-8 | P3 | Startup explicit filtering on UI thread; duplicates rewritten | `StartStartupQueueRestore` preserves original saved list (including duplicates) and runs existence/full-path filtering inside background `RestoreExplicitStartupAsync` before background queue analysis. |
| R3-P3-9 | P3 | Closing during analysis could update torn-down UI | Cancellation/exception continuations check `closed` before UI updates; `Closed` cancels analysis; closed checks before commit. |
| R3-P3-10 | P3 | Close during report drain tore down UI while StartAsync finalizing | Close requests during running (including drain) defer via `HandleClosingRequest`/`CompleteCloseWhenIdleAsync` until `StartAsync` finalizes; reports are flushed before final status. |
| R3-P3-11 | P3 | New failure paths not fully tested; duplicate predicate | Fixed duplicate prefetch stage predicate in `P13Tests`; existing/new tests cover raw `.bin`, prefetched early metadata, all-missing explicit, queue cancellation, repeated probe path and clean cancellation. Pathological 15 s timeout/rollback-failure paths remain difficult to force deterministically without invasive seams and are reviewed by code inspection. |

G8/MAME remains an external open-blocked compliance item unchanged.
