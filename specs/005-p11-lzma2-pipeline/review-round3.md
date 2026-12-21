# Adversarial Review — Round 3 (P1.1)

Independent read-only review of the Round-2 fix pass. **Round-3 totals as reported:
P0=0, P1=1, P2=3, P3=6.** All Round-1/2 items verified fixed except the residuals below.
Fixes for every item were then applied; Round 4 re-verifies.

## P1
- **P1-1 Retry-failed loses the original explicit queue** (next Start fell back to a
  whole-folder scan, ignoring the displayed queue). Fixed: snapshot
  `explicitQueueFiles`/`explicitDisplayFiles` before retry and restore them in the
  `StartAsync` finally (`retryRunActive`).

## P2
- **P2-1 Failed-path tracking gated on UI `running`** vs asynchronous drain. Fixed:
  failures recorded on the reporting thread (`reportedRunIndex`, locked), bounded drain
  before run-state teardown; UI drain remains a backstop via `runEntryIndex`.
- **P2-2 Retry progress/CHD facts mapped subset index into full queue.** Fixed:
  `ResolveDisplayIndex` maps run positions to queue items by path for size/GUI_GAME.
- **P2-3 Benchmark harness residuals** (timeout killed root only; strategy rc/integrity
  unchecked; temp label). Fixed: `taskkill /T` on timeout, rc+integrity stored for A/B,
  destination-tree sampling documented honestly, sampler join widened.

## P3
- **P3-1** Faulted prefetch task could stay unobserved on early entry failure. Fixed:
  entry finally always observes the consumed prefetch task.
- **P3-2** Engine cancellation line classified INFO / unlocalized. Fixed: `Classify`
  maps it (EN/PT) to Warning; `TranslateReport` + pt-BR entry localize it.
- **P3-3** Combo warning bilingual-single-line; `"Auto"` literal unlocalized. Fixed:
  UI-language warning; `ApplyControlLabels` refreshes ComboBox items.
- **P3-4** Stale plan/data-model wording; missing `review-round2.md`. Fixed: docs aligned;
  `review-round2.md` and this file persisted.
- **P3-5** `P11Tests.Queues` cleanup not in finally. Fixed: wrapper with finally delete.
- **P3-6** `p11_archive_pause` lacked counter assertions. Fixed: asserts
  `Successes: 1` / `Errors: 0` in the engine log.

**Status after fixes:** pending Round-4 verification and the formal DEV gate on the
rebuilt staging app. Convergence requires Round 4 to report P0=P1=P2=P3=0.
