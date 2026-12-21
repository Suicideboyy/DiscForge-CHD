# Research: P1.0 UI, Profiles, Logging and Non-Intrusive Validation

**Date**: 2026-12-19

## R1 — Encoder capabilities and real arguments

**Decision**: Use only documented/instantiated `chdman` arguments `createcd`/`createdvd`, `-c/--compression`, `-hs/--hunksize`, `-np/--numprocessors`, plus `verify`, `info`, `extractcd`, `extractdvd`. Validate hunks/codecs against the bundled binaries.

**Evidence**: MAME docs `https://docs.mamedev.org/tools/chdman.html` and pinned source `babdfe4c79c631064c0fa7c25fec135add75ad85`. Codecs: CD `cdlz,cdzs,cdzl,cdfl`; DVD `lzma,zstd,zlib,flac,huff`. Hunk must be multiple of 2448 (CD) or 2048 (DVD); profiles use 19584 (8×2448), 4096 (2×2048). The P0.5 v4 wrapper (`BuildTools/ChdV4/main.cpp`, pinned hash tested by suite) always emits CHD v4 with raw DEFLATE, CD hunk 9792 (4×2448) and DVD hunk 2048, preserving CHT2/metadata and verifying raw SHA1.

**Rejected**: A compression-level slider 1–9 from the reference image (not a real chdman CLI option); arbitrary invalid hunk multiples; exposing RAM extraction/7-Zip.

## R2 — Profile model

**Decision**: Central `EncoderProfiles` catalog defines all six profiles once. Each non-manual profile has per-media (`CD`, `DVD`) resolved effective settings. UI derives `EncoderSettings` from resolved effective settings, keeping the existing engine contract. `Manual` exposes only compatible fields and reuses `LegacyCompatibility` for v4 conversion through the real wrapper (fixed codecs/hunks displayed read-only).

**Rationale**: Avoid duplicated UI/engine logic and enable deterministic unit/self-tests of exact arguments and summaries. Preserves direct command-line test construction of `EncoderSettings`.

## R3 — Detection and queue analysis

**Decision**: Analyze selected inputs off the UI thread without extraction. Disc images use existing `SystemClassifier.Detect` (ISO9660 `SYSTEM.CNF`, content-based), `MediaFiles.ReadRawMode`, CUE reference parsing and a grounded media rule: PS1/raw-2352/CUE are always CD; PS2 2048-byte images ≤ physical 80-minute CD capacity (737,280,000 bytes) are CD and larger are DVD. Ambiguous PS2 2048 images are marked `MediaAmbiguous`, and Manual media override can force DVD (or CD) for atypical layouts. CHD uses timeout-safe concurrent `chdman info` parsing. Archives are header-listed (corrupt/encrypted/link/duplicate rejected before processing) but remain media/platform-neutral until extraction; the engine still validates each extracted disc. Explicit file selections canonicalize CUE referenced tracks and track groups like folder scans.

**Alternate**: Assuming extension `.iso=CD`, `PS2=DVD`, or an arbitrary 400 MiB threshold — rejected because user explicitly forbids extension/PS2 assumptions and large PS1/PS2 CDs exist.

## R4 — Explicit file queue without breaking folder scanning

**Decision**: Add optional `QueueFiles` to `EncoderSettings`. When empty, existing recursive folder scan is preserved byte-for-byte. When present, only those validated non-link files are processed, using each entry's own directory as safe CUE/track root; track-group copies scan only that directory; original snapshot/delete semantics remain unchanged. Validation rejects links and invalid paths.

## R5 — Non-intrusive Windows GUI validation

**Decision**: Add `BuildTools/Tests/suite/isolated_desktop.py`: create a private desktop via `CreateDesktopW`, start the app with `STARTUPINFO.lpDesktop` on that desktop via `CreateProcessW` with isolated environment, wait/kill process tree on timeout, then close desktop. Screenshots come from the app's own `RenderTargetBitmap` (with temporary solid canvas to make Mica background visible) and WebView2 preview capture. The same helper resolves the `.lnk` via WScript.Shell and launches its target/working directory on the isolated desktop.

**Rejected**: Launching app on the user's active desktop, `SetCursorPos`/`SendInput`, changing system DPI/theme/high contrast, minimizing/focusing user apps. DPI variants use effective-width window resizing inside the isolated desktop.

## R6 — Log architecture and responsiveness

**Decision**: `ActivityLog` buffers complete lines to a per-session file via a dedicated below-normal background writer thread (non-blocking `Add`, shared-read export, explicit flush/close), parses severity from protocol/prefixes, enriches with timestamp/current file/profile/active variant, and maintains bounded in-memory queue (ring cap). `Report` enqueues engine lines and coalesces consecutive progress `Etapa:` and `GUI_GAME:` messages inside a bounded dispatcher batch (max 250 items) so bursts never flood the UI. `ActivityLogPanel` uses a bounded `RichTextBlock` in a `ScrollViewer`, rebuilt/filter-updated on a 150 ms dispatcher timer only when dirty, with max 600 visible entries; autoscroll uses `ChangeView`. File log stays complete; UI stays responsive.

## R7 — Responsive layout & maximized startup

**Decision**: Root Grid with custom 32 px drag title bar (identity/status moved to an interactive header row below to preserve control input) + header navigation + ScrollViewer page. Conversion page: main panel Grid with 3 columns ≥1280 px effective width, 2 columns ≥860 px, 1 column below, using measured width + hysteresis to avoid oscillation; processing card, full-width resizable log card (top drag handle adjusts row height), then compact telemetry card. Startup calls `OverlappedPresenter.Maximize()` on the standard window; caption buttons remain system drawn. High contrast resolves all tokens to system colors.

**Alternate**: Keeping side NavigationView — rejected because the reference/request calls for header navigation and full-width three columns, and side pane consumes width needed at 1280 px.

## R8 — Persistence and first run

**Decision**: Extend `SavedPreferences` with schema version, output, last profile, manual profile fields, deletion flag, log filter/autoscroll/height, tool path, language. Loader treats missing file as fresh install (no paths), migrates old preferences (input/language/autodetect/legacy/tool) without inventing paths and maps platform/legacy to last profile; defaults deletion false. Persist on user changes and close with `PreferencesStore.SaveAtomic`; report missing persisted paths but never auto-queue/auto-start.

## R9 — Benchmarks

**Decision**: `BuildTools/Tests/bench_profiles.py` creates synthetic deterministic fixtures (CD MODE1/2048 and MODE2/2352 multi-track, DVD-sized ISO patterns), runs each profile's effective `createcd`/`createdvd` with `-c`, `-hs`, `-np`, measures encode wall time, CPU user/kernel via process usage, peak working set, final size/ratio, extraction time, `chdman verify` time, and validates extraction SHA-256. Legacy measures wrapper time and v4 verify/extract. Alternative hunk evaluation for smallest profiles uses matched runs and keeps defaults unless evidence proves benefit.
