# Requirements Checklist: P1.1

## Root cause and extraction fix
- [x] SharpCompress version confirmed (0.50.12 pinned, lockfile untouched).
- [x] Default 64 MiB LZMA2 limit origin documented (upstream 0.50.9 hardening).
- [x] Owner error reproduced before implementation on BOTH owner files (byte-exact message) and synthetically (LZMA2 dict 128 MiB).
- [x] Boundary proven: 67,108,864 fails, 67,108,865 fails, 134,217,727 fails, 134,217,728 succeeds → real 128 MiB need, not off-by-one.
- [x] Process-wide, bounded, RAM-proportional policy applied once at startup before any archive is opened (all entry points).
- [x] Manual advanced option validated (Auto/64/128/256/512 MiB; 512 needs ≥16 GiB), persisted, documented EN/PT; default Auto.
- [x] No infinite limit, no per-request toggling, no silent fallback extractor, no second extraction library/binary.
- [x] Clear bilingual limit-exceeded message with configured limit and reported need, explicitly not claiming corruption.

## Pipeline / extraction hardening
- [x] Streaming extraction kept; single reused buffer; validation before writes; immediate disposal.
- [x] Destination free-space precheck (declared total + 10% + 64 MiB, guarded, overflow-safe, injectable).
- [x] Controlled pre-extraction (depth 1, archives only) adopted on measured +38.5% overlap gain; budget documented.
- [x] No concurrent CHDman processes; CHDman threads unchanged; all six profiles and CHDman selection untouched.
- [x] Staging → verified promotion → optional deletion policy untouched; deletion OFF in all tests.
- [x] Pause-after-current, resume, stop-now and cancel distinguished; remaining-count guidance; sources preserved.
- [x] Failed-entry tracking by path + Retry failed(N) restoring prior explicit queue; queue rebuild clears state.

## Logging
- [x] Engine canonical EN protocol preserved; UI token rendering consistent EN/PT (no mixed composites).
- [x] Start line no longer duplicates profile/binary context; migration success INFO; pause completion INFO; stop-now WARN; cancellation classified WARN.
- [x] Extraction redundant “SharpCompress” line removed; memory limit + pipeline strategy logged.

## Tests and evidence
- [x] Permanent suite: 163 prior + 9 P1.1 tests (policy, limits incl. +1 boundary, log, retry, queues 100/642/1000/5000 + folder 642, archive matrix, failure-interleaved, archive pause, pause/resume).
- [x] Real owner files validated read-only in DEV staging: Batman extraction + ISO→CHD verify; Champions full 7z→CHD→verify (source SHA-256 unchanged, no temp leftovers).
- [x] BEFORE × AFTER benchmarks ≥3 reps with integrity/CPU/RAM/cancel; strategies A vs B reproducible.

## Safety / scope
- [x] Non-intrusive testing rule honored (background, isolated desktop, reduced priority; no real 642-file run).
- [x] Production versions/2.7.0 untouched; version remains 2.7.0; no commit/push/merge/tag/release.
- [x] G8/MAME external blocker remains open-blocked.
