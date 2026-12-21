# Research: P1.3 Compatibility / P1.4 Usability (2026-12-20)

## Root-cause inspection — three owner issues

### 1. Stop Now freeze / continued disk use / blocked close
- `MainWindow.RequestStopNow()` called `Engine.CancelNow()` synchronously on the UI thread; `CancellationTokenSource.Cancel()` executed `ToolRunner`'s token callback synchronously, which called `process.Kill(entireProcessTree: true)` on the UI thread. Process-tree enumeration/kill can block; UI could not paint the cancellation status/log or process the window-close event.
- `AppWindow.Closing` set `args.Cancel = true` and requested pause-after-current instead of Stop Now when running; if cancellation was stuck, window could not close.
- Prefetch `CancellationTokenSource` was independent from the engine token and was not cancelled until later cleanup; long staged input copy (`File.Copy`) and staged publish copy had no cancellation checks.
- `ArchiveReader` extraction had cancellation checks between chunks but no cancellation-stage reporting; cleanup/reporting lacked explicit cancel phases.
- **Fix**: token callbacks only signal a task; `ToolRunner` terminates process tree asynchronously on worker task with 5 s wait + kill escalation; prefetch CTS linked to engine token; cancellable chunked copy in staging/pending; cancellation reports added for process stop/extraction/prefetch/cleanup; window close routes to Stop Now, keeps UI responsive, waits for cleanup and then closes normally; restart verified.

### 2. Metadata only after decompression finishes
- Archive preview emitted `GUI_GAME` before extraction only with filename serial and empty `System`; panel only queries when platform PS1/PS2 is known. Early filename serial alone never triggered lookup.
- `ArchiveReader` wrote entries without exposing partial disc headers; classification happened after full extraction in `Convert`.
- **Fix**: `ArchiveReader` invokes an optional partial-disc callback once an ISO/BIN/IMG entry reaches min(64 KiB, entry size) and flushes; `SystemClassifier` reads partial file with shared read/write handle; `ConversionSession` schedules asynchronous local identification, emits early `GUI_GAME` (Status EXTRACTING, platform+serial) while extraction continues; existing debounced/cancellable online lookup/cover in `GamePanel` starts immediately; generation guard prevents late early events after Convert starts; no second extraction/read.

### 3. Queue not restored on startup
- `ApplyLoadedPreferences` restored input/output paths and cleared queue, but never invoked queue analysis; explicit file selections were not persisted.
- **Fix**: `AppPreferences.ExplicitFiles` additive persistence; `StartStartupQueueRestore` starts background `AnalyzeQueueAsync` when saved explicit files exist or origin folder is valid; missing paths/explicit files are reported without erasing preferences; stale generations already discard obsolete analysis if input changes; no auto-start; `--p13-startup-test` validates actual startup behavior.

## P1.3 official compatibility references (fetched 2026-12-20)
- MAME 0.289 chdman docs (https://docs.mamedev.org/tools/chdman.html): codecs zlib/zstd/lzma/huff/flac/cdzl/cdzs/cdlz/cdfl; defaults createcd `cdlz,cdzl,cdfl` hunk 19584, createdvd `lzma,zlib,huff,flac` hunk 4096; warns Zstandard may not be readable by older software.
- PCSX2 libchdr source (`3rdparty/libchdr/src/libchdr_chd.c`) includes v5 codecs zlib/lzma/huff/flac/zstd and CD variants; `pcsx2/CDVD/ChdFileReader.h` uses CHD reader for CD/DVD.
- DuckStation libchdr (dep/libchdr) includes zlib, LZMA, FLAC, Zstandard and CD codecs; README documents MAME CHD support.
- RetroArch libchdr source/MAME docs and Libretro disc guide document CHD v1-v5 read, CD/DVD (`createdvd` noted in changelog), feature-gated codecs (`HAVE_7ZIP`, `HAVE_FLAC`, `HAVE_RZSTD`).
- Installed host emulator shortcuts resolved read-only: DuckStation 0.1.13207, PCSX2 2.9.226. No authorized bootable homebrew/BIOS is available; no BIOS/game downloaded. Emulator compatibility is therefore **Documented**, not runtime-tested; local evidence is chdman conversion/verify/info/extract and integrity tests only. `chdman verify` is not emulator validation.

## P1.4 settings usability review
- Previous options scattered between conversion card (auto-identify/online/covers/delete) and settings page (language/chdman/extraction memory/reset). Consolidated: General (Language), Conversion (delete source after verification), Metadata and covers (auto-identify/online/covers), Advanced (custom chdman path, extraction memory, reset defaults). All controls keep accessible names/help; visual theme unchanged; max startup/responsive layout preserved.
- Validation: extraction memory machine-RAM validation retained; preferences atomic; explicit files additive schema 2; missing paths reported without erase; cancellation stages localized; changelog consolidated.

## Residual cleanup audit
DEV data before cleanup 240 files/62,684,412 B; removed obsolete `CHD Optimizer/metadata/libretro-ps1.dat`+`libretro-ps2.dat` (8,154,700 B), `CHD Optimizer/WebView2` cache (202 files/11,422,645 B), four stale tool staging cache directories (13 files/43,048,523 B). Freed **62,641,868 B (~59.74 MiB, 217 files)**; preserved preferences (644 B), logs and reports (23 files/42,544 B). Evidence: `versions/DEV/p13-p14/residual-cleanup.json`.
