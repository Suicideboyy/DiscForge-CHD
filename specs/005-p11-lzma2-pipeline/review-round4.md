# Adversarial Review — Round 4 (P1.1 Convergence Check)

**Round-4 totals as reported: P0=0, P1=1, P2=2, P3=5.** All Round-3 items verified
fixed except P2-1 (drain/locking residuals). Fixes for every Round-4 item were then
applied; Round 5 re-verifies.

## P1
- **`--p11-test` CLI routing required 4 arguments**, so the fixture-less permanent-suite
  cases (`policy`, `log`, `retry`, `queues`, invoked with 3 arguments as documented)
  fell through to the GUI launch path and never produced a result. Fixed:
  `Program.cs` accepts `>=3` arguments and defaults the fixture directory to empty.

## P2
- **Bounded drain blocked the UI thread** (`Thread.Sleep` in `StartAsync` finally while
  the drain callback was queued on the same dispatcher: always burned 2 s, never
  drained). Fixed: asynchronous `await Task.Delay(25)` yield loop (bounded 20×25 ms);
  failure recording no longer depends on the drain (reporting-thread tracking).
- **Unsynchronized `failedQueuePaths` enumeration** raced reporting-thread mutation.
  Fixed: `SnapshotFailedPaths()` under `retryTrackLock`; all readers/writers locked.

## P3
- Preview-failure drain now cancels the prefetch CTS before awaiting.
- Benchmark overlap branch gained timeout tree-kill on both processes; strategies
  store rc/integrity (Round-3 pass); cancel scenario watches the engine temp tree.
- Test coverage: cancellation WARN classification + EN/PT rendering asserted;
  `EnsureFreeSpace` negative/overflow edge paths asserted directly.
- Docs: `ManualChoicesMiB`/`ResolveBytes` identifiers aligned; CLI form documented.
- Language-switch transient: extraction-limit ComboBox refresh is suppression-guarded
  and `SelectedIndex < 0` events are ignored by the handler.

**Status after fixes:** Round 5 verification + formal DEV gate on the rebuilt staging
app required for convergence (P0=P1=P2=P3=0).
