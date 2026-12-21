# Data Model: P1.7 Audit Entities

## Module matrix record
- `module`: `M01`…`M15`.
- `name`: module responsibility summary.
- `problemsFound` / `problemsFixed`: counts of confirmed findings (all listed findings fixed).
- `severity`: `{P0, P1, P2, P3}` remaining open counts after convergence (all zero).
- `rootCauses`: short concrete root-cause statements.
- `fixes`: structural corrections applied.
- `tests`: new/existing regression controls covering the fixes.
- `reviewRounds`: count of independent adversarial review rounds (≥2 per module).

## Analysis index dependency sentinels
- `AnalysisDependency`: `{p, s, m}` normalized path, size, last-write UTC ticks.
- Missing expected next split volume (`.7z.002`, `.part02.rar`, `.r00`) or next numbered track (`(Track NN).bin`) is stored with `s = -1`.
- Reuse requires every recorded dependency to match; a sentinel invalidates when the file appears.
- Index schema `v=1`, analyzer version `p17-1`, bounded 20,000 entries / 8 MiB, atomic save with rollback of in-memory pruning on failure.

## Runtime/persistence states
- `BundledTools.ToolState`: immutable snapshot `{Tools, Selection, PreparationError}` published atomically only after verification/probe success; hash/probe caches keyed by normalized path + size + last-write ticks (+ expected hash).
- `AppPreferences`: schema 2; future schema `>2` is backed up as `.unsupported-vN.json` and defaults returned with explicit error; corrected CHDman/extraction-limit preferences persist atomically.
- `Engine`: `activeRuns` exclusive guard; `PauseRequested` combines stop-file presence and in-process signal; at most one stop-file write per run.
- `ActivityLog`: ring 10,000, visible 600, event `EntryAdded`, batched writer flush, blocking wait, lock-free export read; `CrashReporter`: single open session writer, 2 MB cap, 32 KB line cap, one prune pass (keeps newest 4 historical + current).
- `GamePanel`: `coverRenderRequest` guard cancels stale bitmap decodes; `renderedCover`/`coverRenderRequested` skip duplicate decode; unique normalized serial aliases stored once in bounded memory-only `SessionCoverStore`.

## Evidence manifest (`versions/DEV/p17/`)
`module-matrix.json`, `module-matrix.md`, compliance audits, `docs-check.json`, `changelog-check.json`, `gate-coverage.json`, `ui-evidence.json` + screenshots, real conversion report/screenshots, real read-only validation, suite report, DEV gate report, and `evidence-manifest.json` tying source fingerprint/app/DLL SHA-256 and all artifact hashes.
