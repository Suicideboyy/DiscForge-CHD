# Data Model / Contracts: P1.3 + P1.4

## Cancellation/log protocol
- `Engine.CancelNow()` signals lightweight callbacks only; token no longer kills processes synchronously.
- `ToolRunner`: cancel TCS + `WaitForExitAsync`; canceled path reports `Cancelando: encerrando processos...`, asynchronously kills owned tree (`Kill(entireProcessTree:true)`), waits ≤5 s, escalates single kill + 2 s; bounded output-reader drain; cancellation callback latency measured.
- New log phases: `Cancelando: extração interrompida.`, `Cancelando: interrompendo pré-extração...`, `Cancelando: pré-extração encerrada e limpa.`, `Cancelando: limpando temporários da entrada...`, `Cancelando: limpeza da entrada concluída.`, `Early identification: {serial} ({system})`.
- UI keys EN/PT: stopping current conversion, stopping helper processes, cleaning temporary files, closing/canceling, cleanup timeout notice.

## Archive early probe
- `ArchiveReader(report, onPartialDisc=null)`: calls `onPartialDisc(target)` once per `.iso/.bin/.img` entry after written ≥ min(64 KiB, entry.Size), flush under shared read output stream. `TestChunkDelayMs` test seam (env `CHDOPT_TEST_EXTRACT_DELAY_MS` for isolated evidence/tests).
- `ConversionSession` fields: early lock, published source set, active archive source/packed, entry generation; background `ProbePartialDisc` emits `GameInfo` with Source/Titles/System/Serial/OriginalSerial/VolumeLabel/Status=EXTRACTING/Detection=early; no media guess until full classification. `EndEntryProbe` invalidates late probe on Convert/cleanup.

## Preferences
- `AppPreferences.ExplicitFiles: List<string>` additive in schema 2 (default empty; legacy missing -> empty). Input/Output preserved even when paths missing. Snapshot preserves original explicit list (including missing entries) until user changes input/selection (`explicitSelectionDirty`).
- Startup: `StartStartupQueueRestore` restores explicit files first (existing subset analyzed; missing reported, original list kept), else valid folder analyzed in background; no auto-start. `--p13-startup-test report [alternateFolder]` report fields: passed, startupFresh, startupAutoRestoreStarted, queueCount, validCount, queueNames, input, output, running, pathNoticeOpen, explicitCount, preferences*, elapsedMs.

## UI test contracts
- `--p13-ui-cancel-test report mode input output extra` modes: `cancel` (Start conversion slow extraction, RequestStopNow, measure callLog/ping/idle/cleanup/source/leftovers/pending, restart without delay), `close` (`HandleClosingRequest` same logic as AppWindow.Closing; Closed writes report closeMs/running/closed/sourceUnchanged/leftovers/output/pending), `metadata` (live evidence screenshot during extraction).
- `Window.HandleClosingRequest`: if running, sets closeInProgress, logs, RequestStopNow, watchdog, returns true (cancel close); StartAsync finally schedules Close when idle; second Closing passes when closeCompleted/running false. User close always allowed to complete after cleanup (≤30 s watchdog).

## P1.3/P1.4 test cases
- `P13Tests` cases: early_metadata, cancel_extraction, cancel_prefetch, cancel_encoding, cancel_verify, cancel_post_verify, preferences_restore, changelog, settings_translations, profile_notes.
- Changelog contract: `2.7.0 DEV — 20/12/2026`, exactly 10 `•` topics per language, no `P1.x`/test counts/internal phase text; stable `2.7.0 — 05/10/2026` onwards preserved.

## DEV data audit evidence (`versions/DEV/p13-p14/residual-cleanup.json`)
- Removed 6 entries/217 files/62,641,868 bytes: metadata libretro DATs (8,154,700), WebView2 cache (11,422,645), 4 stale tool staging dirs (43,048,523). Preserved `DiscForge CHD/preferences.json` (SHA-256 recorded), logs, reports.
