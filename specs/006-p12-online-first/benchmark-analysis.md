# Benchmark / Resource Analysis — P1.2 (BEFORE × AFTER)

All measurements are local, non-intrusive, using isolated staging/DEV data and synthetic fixtures; no real game collection was modified. Detailed local readings are in ignored `versions/DEV/p12/` (`size-before.json`, `size-after.json`, `measure-before.json`, `measure-after.json`, `live-final.json`).

## Distribution size and file count

| Metric | BEFORE (P1.1 DEV `versions/DEV/application`) | AFTER (P1.2 staging/promoted, same source) | Delta |
|---|---:|---:|---:|
| Total files | 584 | 579 | **-5 (-0.86%)** |
| Total bytes | 261,230,304 | 260,163,695 | **-1,066,609 B (-1.02 MiB, -0.41%)** |
| app files / bytes | 532 / 259,201,428 | 528 / 258,135,732 | -4 / -1,065,696 B |
| licenses files / bytes | 40 / 1,759,385 | 39 / 1,757,579 | -1 / -1,806 B |
| root exe SHA-256 | c407dd5352be2bd028f1a19990664978fd1491d96df05a65ab7dbc03f5747d68 | c407dd5352be2bd028f1a19990664978fd1491d96df05a65ab7dbc03f5747d68 | unchanged apphost |

- Removed obsolete unused Plotly browser assets (4 files, ~1.2 MB source/staged copies) and Plotly license/manifest/SBOM references after reference audit. No NuGet packages or CHD binaries were added, upgraded or replaced in P1.2; `SharpCompress 0.50.12`, WindowsAppSDK 2.7.2 and existing tools are unchanged. No covers, metadata catalogs or game database files exist in the package.
- Only fixed bounded overhead added: source modules/compiled IL (<200 KB inside `DiscForge-CHD.dll`, normalized build), no new third-party DLLs. Net distribution slightly smaller.

## Startup / idle memory (isolated desktop, 3 reps, `--startup-check`, clean exit)

| Metric | BEFORE | AFTER | Delta |
|---|---:|---:|---:|
| Startup median (ms) | 2,428 | 2,453 | +25 ms (+1.0%; runs 2406/2428/2463 → 2433/2453/3118) |
| Peak working set median (bytes) | 24,047,616 (~22.9 MiB) | 23,568,384 (~22.5 MiB) | -479,232 B (-1.99%) |
| StartupCheck/Maximized/Profile=6 | OK | OK | unchanged |

Variation is within host scheduling noise; no persistent cache/database initialization occurs. Session caches are allocated lazily in memory only when a lookup/cache entry is added.

## Identification, online latency, requests and cache

- Local identification reads bounded sectors only (PVD + root directory + `SYSTEM.CNF`; CHD metadata via `chdman info`; no full DVD/image read, no hashing for metadata: no new scan cost in conversion. P12 identification self-test completes in ~0.23 s including process startup.
- Real live probes outside the suite (staging app, separate requests, on-demand, attributed): `SLUS-20001`/PS2 → Tekken Tag Tournament in 916 ms; `SLUS-00594`/PS1 → Metal Gear Solid in 756 ms (wall includes process startup and cold cache; results in `versions/DEV/p12/live-final.json`, exit 0). Prior live cover probe `SLUS-21296` returned 128,526 bytes (suite `prior58_function_cover_test_ps2` PASS). Automated suite does not depend on live services.
- Mocked suite: lookup self-test ~0.24 s including process startup; cache hit makes 0 HTTP requests (P12 asserts request counts); duplicate simultaneous lookups coalesce to 1 request; 100/642/1,000/5,000 entry queue analysis triggers **0** metadata requests and one selected game triggers **1** request.
- Session cache limits: metadata 256 entries/512 KiB/30 min + negative 256/128 KiB/2 min; title index 6 entries/1 MiB/15 min; covers 64 entries/8 MiB/30 min + negative 128/64 KiB/5 min; all memory-only, LRU, cleared on dispose (worst-case bounded metadata/cover cache < ~10 MiB, no disk files).
- Conversion throughput: unchanged pipeline and content-dependent profile guidance; P1.1 overlap/benchmark figures remain valid (54.67 s → 33.64 s = 38.47% time reduction, ≈62.51% throughput gain; Batman extraction mean 28.896 s over 28.685–29.015 s; dictionary limit is not absolute process memory). P1.2 regenerated representative 64 MB × 10 variants × 3 runs with `allIntegrity=true` and full conversion suite PASS; no encoder/profile parameter changed.
