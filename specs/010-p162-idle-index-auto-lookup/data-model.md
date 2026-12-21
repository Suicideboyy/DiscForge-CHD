# Data Model: P1.6.2

## AnalysisIndex document (`analysis-index.json`)
- `v`: schema version (`1`).
- `a`: analyzer version (`p162-1`); mismatch resets the index.
- `e`: bounded list (≤20000 entries, ≤8 MiB) of entries sorted by path on save.

### AnalysisIndexEntry
- `p` normalized full path
- `s` size, `m` last-write UTC ticks
- `k` kind (`Disc`/`Archive`), `f` format
- `sy` system (`PS1`/`PS2`), `me` media (`CD`/`DVD`)
- `se` normalized serial, `os` original serial, `vl` volume label
- `r` region hint, `th` title hint, `d` detection, `dk` detail key
- `ok` valid, `ma` media ambiguous, `pr` probed/names-only complete
- `dep` associated dependencies (`p`,`s`,`m`; negative size = recorded missing)
- `la` last-access ticks for LRU pruning

## QueueAnalysisOutcome
- `Items`, `Canonical`, `CompletedEntries`, `RemovedPaths`, counts/lists for `Total`, `Reused`, `NewCount`, `ModifiedCount`, `RemovedCount`.
- Committed only after a completed non-stale scan: upserts + removals, atomic save; pure-reuse scans do not write the index.

## LogEvent kinds
- `plan`: totals, reused/new/modified/removed lists.
- `file-start`: path + new/modified category.
- `file-done`: `QueueItem` technical identification.

## Diagnostics counters
- `ArchiveOpens`, `DiscHeaderReads`, `ChdInfoRuns`, `ContentReads`, `IndexReused`, `IndexAnalyzed`, `MaxConcurrentIo`; plus own-process idle read/write bytes in validation reports.
