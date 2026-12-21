# Benchmark / Resource Analysis — P1.3 + P1.4

All measurements are local, non-intrusive, using isolated staging/DEV data, synthetic fixtures and the isolated Windows desktop; no real game collection was modified. Evidence is stored under `versions/DEV/p13-p14/` and prior `versions/DEV/p101/` evidence was left untouched.

## Cancellation latency (P1.3 Stop Now)

Measured around `Engine.CancelNow()` on the reporting thread and completion until cleanup finishes, using synthetic archives/CHDs in isolated data:

| Stage canceled | Cancel callback | Completion after cancel | Result |
|---|---:|---:|---|
| extraction | 0 ms | 14 ms | source preserved, no leftovers/output |
| prefetch | 0 ms | 21 ms | both archives preserved, no native-* left |
| encoding | 1 ms | 19 ms | helper process terminated, no partial/pending output |
| verification | 0 ms | 13 ms | no publication, pending removed |
| post-verify | 0 ms | — | verified CHD preserved, temporaries cleaned |
| isolated UI cancel/restart | 0–1 ms | ~476 ms (incl. UI cleanup + ping) | UI responsive (ping 0–1 ms), restart produced verified CHD |
| isolated UI normal close | — | ~333 ms | clean exit, source preserved, no leftovers/pending/output |

Exact generated figures are in `versions/DEV/p13-p14/cancel-metrics.json` and `versions/DEV/p13-p14/suite-report.json` (`p13_ui_*`).

## Early metadata during extraction

`p13_early_metadata_during_extraction` and the live isolated UI evidence show the early identification event during extraction (extract start 292 ms, early 332 ms, conversion start 2338 ms; single extraction pass and unchanged source). The live metadata-during-extraction capture (`metadata-during-extraction.json/.png`) shows the online metadata/cover already identified while extraction is still active (metadata at 2011 ms); no second extraction or file read is performed.

## Startup queue restore

Background startup analysis, no auto-start: empty/missing/explicit tests complete in ~1–2 s; 642 synthetic entries ≈2.2 s; 5000 entries ≈8.4 s; changing input during analysis discards the stale generation and keeps only the new folder. Preferences remain preserved byte-for-value for valid/missing/explicit entries.

## Distribution size / residual cleanup

- P1.3/P1.4 staging build: 581 files (final package size and hashes recorded in `versions/DEV/p13-p14/dev-gate-report.json`). No CHD binaries, codecs, hunks or third-party packages were changed.
- DEV data residual cleanup removed 217 obsolete files (62,641,868 bytes ≈ 59.74 MiB): libretro catalogs, WebView2 cache, stale tool staging caches; preferences/logs/reports preserved (23 files / 42,544 bytes). Evidence: `residual-cleanup.json`.

## Conversion performance / representative benchmarks

The conversion pipeline, encoder profiles, codecs and hunks were not changed by P1.3/P1.4; profile guidance preserves the content-dependent caveat ("usually smaller, slower (content-dependent)"). Representative 64 MiB × 10 variants × 3 runs benchmarks are generated for the current build under `versions/DEV/p13-p14/profile-benchmarks-representative.json` with equivalent resource-limited conditions (parallelism 1, below-normal priority) to confirm integrity and no regression. P1.1 extraction pipeline measurements and P1.0.1 baseline remain valid prior evidence and were not overwritten.
