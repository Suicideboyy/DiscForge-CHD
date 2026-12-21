# Research: P1.7 Integrated Audit

## Audit method
Four independent read-only module sweeps (M01/02/15, M03/04/05, M06–M09, M10–M14) plus direct implementation review of risky cross-module paths (analysis index, archive probing, tool staging, engine lifecycle, cover decode races and log writers). Every finding was validated against a concrete failure scenario before changing code; intentional/documented behaviour (PS1 keeps smaller existing CHD as documented in USER-GUIDE) was preserved rather than changed.

## Key root-cause patterns
1. **Missing negative dependencies in incremental cache**: `AnalysisIndex.TryReuse` only checked recorded dependencies, so newly added `.7z.002`/track files never invalidated cached entries. Fix: record expected-next missing dependency sentinels (`Size=-1`) for split volumes and numbered track groups; bump analyzer version to `p17-1` so existing entries rebuild.
2. **Unbounded global index scans/copies**: each scan cloned all entries and `File.Exists` on every indexed path. Fix: scoped `PathsUnderNotIn(folderRoot, planned)` and explicit pre-invalid path removal; no global snapshot/stats.
3. **Shared mutable static state**: `Engine.Run` reused/disposed a shared CTS and stop file unconditionally; `BundledTools.Stage` partially published state; CrashReporter/log writers reopened files per line. Fixes: exclusive active-run guard, idempotent stop-file + in-process pause flag, atomic immutable tool state snapshot, persistent single-open bounded writers with coalesced flush/prune.
4. **UI-thread blocking and idle timers**: startup index/tool staging, issue-report compression, log export/copy, per-keystroke drive probing and a 150 ms log timer. Fixes: background runtime preparation awaited by analysis/selection changes, `Task.Run` report/export/probe, debounced space check, event-driven coalesced log panel with incremental window rendering.
5. **Media/profile mismatch**: custom profile validation validated only selected media, while `EncoderSettings.Validate` validated both CD/DVD for PS2. Fix: shared media-requirement calculation in `EncoderSettings.Validate`.
6. **Staging/link and ordering**: temp outputs written before destination link validation; path restoration shortened prefixes; staged tool cache hash comparison was case-sensitive so cached binaries were rewritten each Stage. Fixes: destination preflight/link checks and duplicate detection, single-pass longest-first path restore, case-insensitive pinned hash comparison with per-process stamp-verified hash/probe caches.
7. **Cover/log races**: asynchronous cover decode could reappear after disabling covers; ActivityLog Close disposed signal while writer alive; provider 404 index responses not cached. Fixes: monotonically guarded cover decode requests + render cache, safe writer signal disposal only after thread exit, negative empty index cache entry and accurate byte estimates.

## Verification approach
No new benchmarks. Regression tests are deterministic, non-graphical CLI self-tests plus isolated-desktop suite tests; real-folder validation is read-only under isolated data and evidence roots. Existing 44 gate checks are preserved and five P1.7 checks added.
