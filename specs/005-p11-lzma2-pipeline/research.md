# Research: SharpCompress LZMA2 Limit (P1.1)

## Versions and defaults (pinned application)

- App: SharpCompress **0.50.12** (`fontes/DiscForge-CHD.csproj`, `fontes/packages.lock.json`).
- Upstream 0.50.9 release notes: process-wide `DictionarySizeLimits` introduced; new 64 MiB LZMA2
  limit can make valid 7z/XZ archives that extracted in 0.50.8 throw `InvalidFormatException`;
  trusted-input override at startup, e.g. `DictionarySizeLimits.Lzma2 = 256L << 20`.
- Upstream USAGE (malformed-input section): limits default 64 MiB for LZMA2 (incl. XZ/7z);
  LZMA2 applies its limit to **retained decoder history** (storage grows with decoded history);
  limits are process-wide, not per-reader; a limit error does not imply corruption; dictionary
  limits are not a total-memory budget — bound output/concurrency separately.
- App code: no `DictionarySizeLimits` occurrence anywhere in `fontes/` → upstream 64 MiB default
  always applied. Extraction entry: `ArchiveReader.ExtractAsync` (7z via `ExtractAllEntries`).

## Empirical reproduction (isolated probe against pinned 0.50.12 DLL, read-only sources)

Probe: standalone net10.0 exe referencing the NuGet-cache 0.50.12 DLL; sets
`DictionarySizeLimits.Lzma2` per run; extracts via `ExtractAllEntries` like the app.
Owner files (present on host, used read-only, output only under `versions/DEV/p11/`):

| File | Archive | Entry | Unpacked |
|---|---|---|---|
| Batman - Vengeance (USA) (En,Fr).7z (487,634,264 B) | SevenZip, **non-solid** | `SLUS-20226 (1.00).iso` | 725,123,072 B |
| Champions - Return to Arms (USA) (v2.00).7z (2,549,275,091 B) | SevenZip, **non-solid** | `SLUS-20973 (2.00).iso` | 4,293,984,256 B |

Batman boundary sweep (output file length at failure + message):

| Lzma2 limit | Result | Bytes written before throw |
|---|---|---|
| 67,108,864 (64 MiB, shipped default) | `needs at least 67108865` — **exact owner error** | 67,108,864 |
| 67,108,865 (64 MiB+1) | `needs at least 67108866` | 67,108,864 |
| 100,663,296 (96 MiB) | `needs at least 100663297` | 100,663,296 |
| 134,217,727 (128 MiB−1) | `needs at least 134217728` | 134,217,727 |
| 134,217,728 (128 MiB) | **success**, full 725,123,072 B in 28,300 ms | — |

Champions at 67,108,864 fails with the identical owner message (3.2 s to failure).

Interpretation (measured, not assumed):

1. The archives are valid; the declared/needed LZMA2 dictionary is **128 MiB** class.
2. The reported “needs at least {limit+1}” is an incremental growth-step message: the decoder
   window grows with retained history and throws when the next growth would exceed the cap.
   The true requirement is proven by the success boundary (exactly 128 MiB) and failure at
   128 MiB−1. Raising the limit “by one byte” (67,108,865) demonstrably does **not** fix it.
3. LZMA2 checking in 0.50.12 is growth/history-based (failure occurs after decoding {limit}
   bytes), not an immediate declared-size rejection. Plain LZMA (1) instead validates the
   declared dictionary at open (`LZMA dictionary size … exceeds the maximum`).
4. Solid vs non-solid is irrelevant here (both owner files non-solid); the same dictionary
   mechanics apply to solid streams.

## Synthetic equivalents (deterministic patterned payloads)

py7zr 1.1.4 (isolated Temp venv, test-tooling only — **not** an app dependency) generated:

- LZMA2 dict 128 MiB, payload 72 MiB → fails at 64 MiB limit with the owner message; fails at
  32 MiB with `needs at least 33554433`; succeeds at 128 MiB-class limits (to be asserted in
  the permanent suite with the shipped policy).
- LZMA2 dict 64 MiB declared, payload 8 MiB → extracts even at a 32 MiB limit (history never
  grows past 32 MiB): declared size alone does not trip LZMA2 in 0.50.12.
- LZMA2 dict 32 MiB, payload 8 MiB → extracts at 64 MiB limit.
- SharpCompress’ own 7z writer with `LzmaProperties(dictionary=128 MiB)` emits an LZMA(1)-style
  stream (reader validates declared size and rejects at 64 MiB) — the app writer path is not
  usable to mint LZMA2-dict fixtures; hence the tiny generated fixtures are committed as
  synthetic test assets (pattern bytes only, regenerable) plus runtime-generated archives in
  the suite via the app’s `--archive-test` official fixtures (solid/encrypted/LZMA/multi-volume
  already covered by prior tests).

Compressed fixture sizes are tiny (repetitive payload): dict128 fixture ≈ 11.5 KiB.

## Memory-policy evidence

- OutWindow storage **starts small and grows with decoded history** up to the dictionary size
  (upstream USAGE): a 256 MiB cap costs ~0 for small archives; peak allocation is reached only
  by archives that actually drive history that far. One sequential extractor ⇒ aggregate peak =
  the cap itself (≤256 MiB auto; ≤512 MiB manual on ≥16 GiB machines ≤3 % of RAM).
- Proven need floor = 128 MiB. RAM-proportional auto tiers (≥8 GiB→256 MiB, else 128 MiB floor,
  4 GiB→128 MiB) cover 128/192/256 MiB-class dictionaries on typical hosts while keeping the
  worst-case window ≤3.1 % of physical RAM (128 MiB/4 GiB) and ≤1.6 % at 8 GiB/128 MiB…256 MiB.
  Manual ceiling 512 MiB gated to ≥16 GiB (≤3.1 %).
- No other `DictionarySizeLimits` entries are changed (RAR4/RAR5/PPMd/Zstd keep upstream
  defaults): no evidence of need, minimal blast radius. Plain `Lzma` receives the same policy
  value because 7z LZMA(1) dictionaries >64 MiB exist and are validated against `Lzma`
  (measured above); sharing one policy keeps behavior predictable.

## Pipeline audit notes (code-read, to be benchmark-confirmed)

- Extraction: preview-list opens archive, validates paths/links/encryption/duplicates, then
  extract re-opens (header parse cost only). Streaming copy with one reused 128 KiB buffer,
  sync decoder reads + async writes, per-entry size/CRC(ZIP) checks, partial-file deletion on
  error, cancellation checks, immediate `using` disposal. Gaps found: no destination free-space
  precheck; one redundant progress line (“Extracting with SharpCompress…”).
- Conversion: staging candidate → same-volume pending copy → `chdman verify` → `File.Move`
  (no overwrite) → delete-original only after verified promotion with source snapshots
  unchanged (policy correct, untouched).
- Pause: `StopFile` checked per entry (finish-current semantics implemented); stop-now via
  `CancellationToken` + child-process job discipline. UX gaps: result severity/text after
  pause, resume guidance, retry-failed affordance.
- Logging: engine emits mixed PT/EN prefixes; `TranslateReport` translates only leading tokens,
  so composite lines leak the other language; start line duplicates profile+binary already in
  log context; migrated-preferences success currently logged as WARN; pause completion as WARN.
- Queues: natural-sort ordering, dedupe via canonicalization, cue/track grouping; counters from
  the per-entry `Lote …` line; UI drain bounded (250/batch, coalesced progress). 5,000-entry
  behavior to be asserted with synthetic fixtures (analysis is header-only for disc images).

## Open questions carried into plan

- Parallelism B/C: measure overlap gain (extractor ≈1 core vs CHDman `-np` saturation) before
  adopting; default remains A unless data says otherwise.
- Solid LZMA2 fixture with >64 MiB history: no generator available in-repo (7-Zip absent;
  py7zr writes non-solid); solid path is covered by official `7Zip.solid.1block.7z` extraction
  regression + code-path identity (same decoder). Recorded as a fixture limitation, not a
  product gap.
