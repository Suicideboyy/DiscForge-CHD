# Adversarial Review — Round 5 (P1.1)

Independent read-only convergence check. All Round-4 items verified fixed (CLI routing
`--p11-test` ≥3 args; async bounded drain; locked `failedQueuePaths`; preview-cancel;
benchmark tree-kills/watch dir; cancellation WARN tests; `EnsureFreeSpace` edges;
identifier docs; language-switch suppression). **Round-5 totals as reported: P0=0, P1=0,
P2=1, P3=4.** Fixes applied in fix pass 5:

## P2
- **Mid-conversion queue analysis / unsynchronized `activeRunPaths`.** Analysis, debounce
  tick, folder setter, explicit-file setter and drop handling now return while `running`;
  `StartAsync` stops the debounce timer and bumps `analysisGeneration`; every
  `activeRunPaths` write/read goes through `SetActiveRunPaths`/`ActiveRunPathAt` under
  `retryTrackLock`. Fixed.

## P3
- Retry button refresh is O(F+Q) using a one-time queue-path HashSet and skips work while
  `running` (collapsed; refreshed in the `StartAsync` finally). Fixed.
- `P11Tests.Limits` edge assertions now actually detect regressions: negative total with
  injected zero free space must not throw; near-MaxValue total with free space MaxValue−1
  must throw with the saturated `long.MaxValue` requirement. Fixed.
- Spec Kit process artifacts added: `checklists/requirements.md`,
  `checklists/requirements-quality.md`, `analysis.md`, `convergence.md`; `context.txt`
  maintained ≤500 chars and updated only with validated status. Fixed.
- UI diagnostics now include `extractionLimitCombo` and `retryFailed` in accessibility
  and help-text assertions, assert the localized Auto/Automático label at startup, and
  cover the new controls in the language-switch rebuild. Fixed.

**Status:** pending final rebuild → evidence regeneration → full suite → DEV gate →
Round 6 confirmation for P0=P1=P2=P3=0.
