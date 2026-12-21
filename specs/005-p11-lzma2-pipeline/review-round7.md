# Adversarial Review — Round 7 (P1.1)

Independent read-only verification of the Round-6 fix. Most Round-6 elements present
(`analysisPending` set on schedule/entry, Start disabled/early-return while pending,
discard branches clear pending), **Round-6 P2 STILL OPEN** on two residual paths.
**Round-7 totals as reported: P0=0, P1=0, P2=2, P3=1.**

## P2
- **P2-1 Retry-failed click while analysis pending corrupted state.** `StartRetryFailedAsync`
  only checked `running`, then narrowed `explicitQueueFiles` and set `retryRunActive`
  before `StartAsync` returned early on `analysisPending`, so the finally never restored
  them; the button stayed visible during pending analysis. Fixed: `StartRetryFailedAsync`
  guards `analysisPending`; `UpdateRetryButton` collapses and `UpdateStartEnabled`
  disables `retryFailed` while pending/running; schedule/entry/running-discard paths
  refresh the button.
- **P2-2 Debounce did not invalidate in-flight analysis.** Editing the input during an
  in-flight analysis could let the old analysis commit (generation unchanged) and clear
  `analysisPending`, enabling Start against the new input with the old queue. Fixed:
  `ScheduleQueueAnalysis` increments `analysisGeneration`, so any in-flight analysis is
  stale and returns without clearing pending or committing.

## P3
- **P3-1 Spec artifacts stale after Round 6** (`context.txt`, `convergence.md`).
  Fixed in the final documentation pass after the DEV gate.

**Status:** pending final rebuild → evidence → gate → Round 8 zero-finding confirmation.
