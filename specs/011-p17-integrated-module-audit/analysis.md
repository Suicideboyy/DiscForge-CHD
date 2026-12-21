# Analysis: P1.7 Module Audit Root Causes

## Confirmed root causes and structural corrections
- **Index membership gaps**: expected-next split volume and track-group member paths were not represented, so newly arrived dependencies reused stale entries. Added negative sentinel dependencies and analyzer version `p17-1`.
- **Unbounded index work**: every scan deep-copied all entries and stat'ed every path. Replaced with scoped folder removal API and explicit invalid-path removal; load-time size cap and trim persistence added.
- **Profile validation split-brain**: custom profiles validated only the selected media, runtime validated CD+DVD for PS2. Unified media requirement rules.
- **Concurrent engine state**: shared static CTS/stop-file could be disposed/deleted by an overlapping run. Added exclusive active-run guard, idempotent stop-file write and in-process pause signal.
- **Staging integrity/perf**: cached chip binaries were rewritten due to case-sensitive hash compare, full hashing/probing repeated every Stage, destination links checked only after temp writes, path restoration could corrupt longer prefixes, and startup staging/index loading blocked the UI thread. Fixed with code/hash case-insensitive cache keyed by file stamps, destination preflight, longest-first single-pass restore, and background runtime preparation.
- **Extraction boundary**: probe budget was per-read rather than global; CUE reads/timeouts and track ordering/error containment had edge failures. Added shared budget, ordering, exception isolation and cancellation-aware process output drain.
- **UI/log idleness**: 150 ms log timer, per-line file reopen and directory pruning, replay of 600 paragraphs, sync report compression/export/drive checks, stale cover decode and duplicate alias validation. Replaced with event coalescing, single-open/batched writers, sliding-window rendering, incremental async work, decode generation guards and table CRC.
- **Online/preferences lifecycle**: disposed flag publication race, uncached 404 index, underestimated cache bytes, future schema overwrite, unpersisted preference corrections and silent failure details. Fixed with locked disposal state, negative empty index cache, accurate byte estimate, backup/error for newer schema, immediate log/persistence of corrections and detail suffixes.
- **Security/cleanup**: ambiguous mutex casing, EmailDraft uninitialized native cleanup, partial report zip, legacy download host allowlist. Fixed with canonical uppercase root hash, initialization flags, failure deletion and explicit host allowlist.

## Compliance
- All confirmed findings were fixed; intentional documented PS1 smaller-CHD retention preserved.
- G8/MAME and cover-source licensing remain external open-blocked, unchanged and not claimed as legal clearance.
- No version bump, no production/master/Git publish mutation, no new benchmarks; evidence under `versions/DEV/p17/`.
