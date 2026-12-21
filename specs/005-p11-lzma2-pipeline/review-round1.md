# Adversarial Review — Round 1 (P1.1)

Independent read-only review of the first P1.1 implementation. Severity scale:
P0 catastrophic (data loss/security), P1 core requirement broken or permanent-suite
regression, P2 significant bug/edge/test gap, P3 minor/docs/i18n polish.

## Findings and dispositions

### P1
1. **Engine log protocol regression (counters).** Changing the per-entry counters line to
   PT (`Sucessos/Existentes/Erros`) broke the raw engine→CLI log protocol asserted by prior
   tests (`Existing: 1`). Disposition: **fixed** — engine emits canonical EN again; the UI
   `TranslateReport` token mapping renders PT/EN composites without changing the protocol.
2. **Prefetch disk-budget false failure.** The prefetch of entry i+1 starts while entry i's
   unpacked image still occupies the sibling temp workspace; its free-space precheck (and a
   possible mid-write disk-full) could fail an otherwise-valid entry. Disposition: **fixed**
   — a failed prefetch is retried once sequentially at its turn (same extractor, sibling
   temp already freed); genuine errors reproduce there with the clear message.
3. **Pause-after-current waits for the in-flight prefetch.** Cleanup awaited the whole
   prefetch extraction, delaying the paused stop. Disposition: **fixed** — prefetch runs
   under its own `CancellationTokenSource`, cancelled on cleanup.
4. **Retry mapping by subset index.** Failed indices were recorded against the retry run's
   subset positions but replayed against the full queue, and never cleared on queue rebuild.
   Disposition: **fixed** — failures are tracked by path (`activeRunPaths`), retry selection
   is by path in queue order, and state clears on queue rebuild.

### P2
5. **512 MiB gate bypass when RAM detection returns 0**, and no defense-in-depth inside
   `ApplyAtStartup`. **Fixed**: reject/gate including RAM=0; apply falls back to auto.
6. **Manual limit not applied before GUI queue analysis** (only at Engine start).
   **Fixed**: applied on preference load and on combo change, before analyses open archives.
7. **Abandoned prefetch task when preview fails** (workspace deleted under a running
   extraction). **Fixed**: preview failures drain the prefetch task before rethrowing.
8. **Loop-top cancellation escaped `Run()`** as an unhandled OCE (wrong UI result/severity).
   **Fixed**: outer catch returns the cancelled result (2).
9. **`DriveInfo` unguarded / negative totals** in the space precheck. **Fixed**: guarded
   lookup (skip when unknowable), negative totals skip, margin = total + 10% + 64 MiB.
10. **Benchmark harness gaps** (no reduced priority — placeholder code). **Fixed** for
    priority (`BELOW_NORMAL_PRIORITY_CLASS`); CPU/RAM/temp-peak metrics remain
    evidence-limited and are documented as such in the final report (no invented numbers).
11. **Test gaps**: +1-byte boundary and dict64-small untested in-app; retry tested by index;
    pause test ISO-only without leftover/counter assertions. **Fixed**: boundary cases
    added to `P11Tests.Limits`, retry by path, pause test asserts counters + no `native-*`
    leftovers. Archive-prefetch pause race remains covered by code path + full suite
    conversion/cancel regressions rather than a dedicated timing race test (recorded).

### P3
12. Process-wide apply flag non-atomic under hypothetical concurrent runs (single-run app;
    noted, no change). Manual-validation and migration/warning strings localized (fixed).
13. `MachineInfo` GC fallback added. Plan margin wording aligned with implementation.
14. Leftover fixture workdirs removed; `P11Tests.Limits` cleans its workdir on success.
    `tasks.md`/spec wording updated at convergence. Dead `lzma2-dict64-small` fixture now used.

**Round-1 totals (as reported): P0=0, P1=4, P2=7, P3=3 groups.** All P1/P2 items addressed
above; P3 items fixed or explicitly accepted with rationale. Round 2 re-review required
after rebuild + full-suite + real-file validation.
