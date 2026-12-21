# Benchmark Analysis — P1.0.1 Representative Profiles

Artifact: `versions/DEV/p101/profile-benchmarks-representative.json` (local DEV evidence, ignored, not committed).
Host: Windows x64, 16 logical CPUs visible to the app, sequential execution, `BELOW_NORMAL_PRIORITY_CLASS`, 1 process at a time, 3 repetitions per variant (10 variants, 6 profiles), 64 MB synthetic representative fixtures. Fingerprints/app hashes: `evidence-manifest.json`.

## Fixtures (deterministic, per-sector mixed content)

- **CD multi-track raw MODE2/2352 BIN/CUE**, 69,929,664 bytes BIN (~66.7 MiB): 28,532 data sectors mixing structured records 20%, high-entropy pseudo-random 20%, repeated blocks 20%, low-entropy/zero 10%, per-sector varying PCM-like audio 30%, plus 2 raw PCM audio tracks of 600 sectors each. Data track extraction SHA-256 equals the source data track.
- **PS2/DVD-shaped 2048-byte sector images**, 67,108,864 bytes (64 MiB) each, with minimal valid ISO9660 PVD/root/SYSTEM.CNF and the same mixed-content distribution. `extractdvd`/`extractcd` SHA-256 equals the source ISO.
- Fixture hashes and composition are recorded in the report; generator is `BuildTools/Tests/p101_fixtures.py` (seed 20261219), re-executed by the P1.0.1 test on a 1-run quick benchmark to verify deterministic hashes.

## Results (median of 3 runs, encode + wrapper time for throughput)

| Profile | Media | Codecs / hunk | Encode s | Wrapper s | Throughput MiB/s | Final bytes | Size reduction | CPU total s | Peak WS MiB |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|
| ps1-performance | CD | cdzs / 19584 | 1.300 | 0 | 51.32 | 29,723,993 | 57.49% | 18.16 | 32.1 |
| ps1-smallest | CD | cdlz,cdzs,cdzl,cdfl / 19584 | 1.873 | 0 | 35.61 | 27,921,740 | 60.07% | 26.56 | 56.7 |
| ps2-performance | CD | cdzs / 19584 | 1.241 | 0 | 53.74 | 29,723,993 | 57.49% | 18.19 | 32.1 |
| ps2-performance | DVD | zstd / 4096 | 0.433 | 0 | 147.99 | 33,174,822 | 50.57% | 3.17 | 14.2 |
| ps2-smallest | CD | cdlz,cdzs,cdzl,cdfl / 19584 | 1.839 | 0 | 36.27 | 27,921,740 | 60.07% | 26.17 | 56.5 |
| ps2-smallest | DVD | lzma,zstd,zlib,flac / 4096 | 0.999 | 0 | 64.09 | 19,921,695 | 70.31% | 13.11 | 29.4 |
| legacy-v4 | CD | cdzl -> DEFLATE wrapper / 9792 | 0.516 | 2.214 | 24.43 | 32,422,903 | 53.63% | 4.78 | 18.6 |
| legacy-v4 | DVD | zlib -> DEFLATE wrapper / 2048 | 0.359 | 2.294 | 23.91 | 34,379,340 | 48.77% | 4.42 | 13.3 |
| manual | CD | cdzs / 19584 | 1.534 | 0 | 43.47 | 29,723,993 | 57.49% | 19.05 | 32.2 |
| manual | DVD | zstd / 4096 | 0.476 | 0 | 134.57 | 33,174,822 | 50.57% | 3.70 | 14.2 |

Verification and extraction passed for all 30 runs; every output's reported CHD version and hunk match the catalog plan (`createcd`/`createdvd`, v5 or legacy v4, 19584/4096/9792/2048).

## Evidence-driven decisions

1. **Keep all catalog codecs/hunks/parameters unchanged.** The representative mixed-content fixtures support the configured presets; no benchmark evidence justified changing codecs or hunk sizes. Manual CD/DVD now comes from the catalog's own effective preview instead of hardcoded values.
2. **Performance vs Smallest size.** Smallest-size profiles were smaller on both media, more so with varied per-sector PCM/DVD content (CD -6.06%, DVD -39.95%) while taking about 1.44–1.48x (CD) and 2.31x (DVD) longer per byte. Extra verification/extraction time is also higher for multi-codec outputs. The UI tooltips now describe Smallest size as "usually smaller, slower (content-dependent)" and Performance as "fastest" rather than promising smaller output universally.
3. **Legacy v4 remains a compatibility profile.** The integrated DEFLATE wrapper adds ~2.2–2.3 s per 64 MB fixture in the final run and produced larger outputs than v5 performance profiles (CD 32.4 MB vs 29.7 MB; DVD 34.4 MB vs 33.2 MB, vs 19.9 MB smallest). This supports keeping the legacy warning and defaulting modern devices to CHD v5. Timing values vary between runs on the same host; the JSON artifact is authoritative.
4. **PS2 CD vs DVD.** DVD throughput is higher than CD on these fixtures (148.0 vs 53.7 MiB/s performance; 64.1 vs 36.3 MiB/s smallest), but fixture formats differ (2352-byte raw CD with audio tracks vs 2048-byte ISO with mixed PCM) and sizes differ; comparisons are reported within the same media family and should not be generalized across content.
5. **Content dependency caveat.** Exact savings depend on data already compressed/poorly compressible and on audio content; Smallest size tries multiple codecs per block and is not guaranteed smaller than Performance on every input. Codec help text now states this explicitly.

## Recommendation summary

- Use **Performance** as the default for speed (single-codec CDZS/Zstandard).
- Use **Smallest size** when output size matters more than time, accepting slower conversion and content-dependent gains.
- Use **Legacy: CHD v4** only for older devices; it is slower and larger on modern content.
- Use **Manual** for mixed PS1+PS2 batches or custom media/codec/hunk constraints.
