# Adversarial Review — Round 2 (P1.1)

Independent read-only review verifying Round-1 dispositions against the fixed tree and
hunting for new issues. **Round-2 totals: P0=0, P1=0, P2=6, P3=9.**

Round-1 items #1–#9, #13, #14 verified fixed for their stated scope; #10 benchmark
metrics still open (P2-5); #11 residual test gaps (P2-6); #12 partially open (P3-5).

## P2 findings (all addressed in the Round-2 fix pass)
- **P2-1** Prefetch CTS lost after consumption; stop-now could block for a full extraction
  and the prefetch OCE branch was unreachable. Fixed: retained `prefetchedCancel`,
  global-token-linked awaits, `Validate(token)`.
- **P2-2** Prefetch abandonment if a report/`Say` throws before the await. Fixed:
  `Say("Entrada")` inside the entry try; entry `finally` cancels/drains before deletion.
- **P2-3** Retry left `explicitQueueFiles` permanently narrowed. Fixed in Round 3 by
  snapshot/restore (see review-round3.md P1-1 for the remaining defect found there).
- **P2-4** GUI limit/policy divergence (512 selectable below 16 GiB; Reset Defaults did
  not re-apply). Fixed: combo revert-on-invalid, `ApplyAtStartup(0)` in RestoreDefaults.
- **P2-5** Benchmark harness lacked CPU/RAM/temp/cancel/integrity metrics and a
  reproducible A/B comparison. Fixed: process-tree sampler, integrity hashes, cancel
  scenario, `--strategies` A/B with rc/integrity checks.
- **P2-6** FR-008/FR-009 test gaps (642 folder scan, failure-interleaved run, archive
  pause, retry-of-retry state). Fixed: `AnalyzeFolder` 642 assertion,
  `p11_failure_interleaved`, `p11_archive_pause`; UI retry-of-retry remains unit-covered
  plus path-tracking on the reporting thread.

## P3 findings
P3-1 CTS disposal on consumed paths (fixed); P3-2 out-of-enum apply gate (fixed);
P3-3 free-space overflow/edge tests (overflow fixed; skip paths guarded); P3-4 stale
policy cache in Limits test + success-only cleanup (fixed: reorder + finally wrapper);
P3-5 localization residue (fixed for new strings; older warnings localized in Round 3);
P3-6 log test coverage for Engine/Pipeline lines (fixed); P3-7 stale Spec Kit docs
(fixed in Round 3 pass); P3-8 fixture `_src` payloads (fixed: TemporaryDirectory);
P3-9 minor robustness items (fallback delete, StartPrefetch anti-leak, final-entry
pause return — all fixed).

**Verdict at Round 2: not converged** (P2/P3 open). Round 3 re-verified the fixes.
