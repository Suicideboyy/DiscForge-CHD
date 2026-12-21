# Adversarial Review — Round 5 (P1.3 / P1.4)

Independent read-only verification of Round-4 fixes plus full scope.

**Totals found: P0=0, P1=0, P2=1, P3=1.** Both findings fixed:

| ID | Sev | Finding | Fix |
|---|---|---|---|
| R5-P2-1 | P2 | Stale `pausePending` could be set after `Engine.Run` finally cleared `StopFile` and poison the next run | Added `runActive` lifecycle under `stopLock`: `Engine.PrepareRun` clears `pausePending` and marks active; `RequestPause` ignores requests when no run is active; `Engine.Run` finally and `StartAsync` finally (`FinishPreparedRun`) clear both states. |
| R5-P3-1 | P3 | Prefetch workspace deletion failures were swallowed silently in `CleanupPrefetchAsync` and `StartPrefetch` catch | Both paths now emit the standard temporary-cleanup warning via `Say`/`CrashReporter.Write` with nested guards so cleanup diagnostics cannot themselves throw. |

Round-4 F1–F10 otherwise verified pass (F2 residual closed by R5-P3-1; F6 residual closed by R5-P2-1). G8/MAME remains an external open-blocked compliance item unchanged.
