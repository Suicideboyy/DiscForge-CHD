# UI Automation and Non-Intrusive Test Contract (P1.0)

## CLI entry points

- `--ui-smoke <report>` runs P1.0 assertions and writes images with suffixes:
  `.png` (default), `.maximized.png`, `.maximized-restored.png`, `.1280x720.png`, `.1280x720-log.png`, `.1366x768.png`, `.1920x1080.png`, `.2560x1440.png`, `.4k-simulated.png`, `.dpi125.png`, `.dpi150.png`, `.dpi200.png`, `.narrow.png`, `.minimal.png`, `.minimal-ptbr.png`, `.manual.png`, `.settings.png`, `.about.png`, `.telemetry.png`, `.highcontrast-simulated.png`, plus `<report>.log-export.txt` and the report keys below.
- Existing `--run-test`, `--archive-test`, `--resilience-test`, `--tool-selection-test`, etc. remain compatible.
- `--p10-test <case> <output.json>` deterministic background-safe cases:
  `profiles`, `manual`, `profile_persistence`, `first_run`, `log_pipeline`, `compat`, `tool_streams`, `media_detection`.
- `--queue-test <folder-or-file> <output.json> [profileId]` analyzes queue items and optional compatibility.
- `--queue-files-test <output.json> <file...>` analyzes explicit file selections and returns canonical queue paths.
- `--profile-test <input-folder-or-file> <output-folder> <profileId>` runs a real preset conversion with `app-test.log`.
- `--manual-test <input> <output> <settings.json>` runs a validated manual conversion with `manual-test.log` or exit 3 for invalid options.
- `--run-queue-test <output-folder> <profileId> <file...>` runs explicit canonical files with `run-queue.log`.
- `--startup-check <report.txt>` verifies maximized startup/profile count and closes cleanly (used by shortcut validation).

## Report keys required for UI smoke

Retain existing keys used by prior tests: `WinUI3=OK`, `WebView2=OK`, `Telemetry=OK`, `Navigation=OK`, `Mica=OK|fallback`, `TitleBar=OK`, `Shell=OK`, `Maximized layout=OK`, `CHD v4 warning=OK`, `Progress/Timer=OK`, `Tool settings=OK`, `Startup language=OK`, `Accessibility=OK`, `Reflow after language=OK`.

P1.0 keys: `MaximizedStartup=OK`, `Profiles=OK`, `LogPanel=OK`, `LogFilter=OK`, `LogExport=OK`, `LogBurst=OK`, `QueuePanel=OK`, `GameFacts=OK`, `GameFactsMapping=OK`, `Responsive=OK`, `HeaderReflow=OK`, `Speed=OK`, `HighContrast=on|off`, `HighContrastTokens=OK`, `HighContrastMapping=OK`, `PaletteContrast=OK`, `HighContrastSimulated=OK`, `Persistence=OK`, `FreshInstall=OK|Existing`, `StartupHadPreferences=true|false`, `StartupQueueCount=0`, `RunningAtStartup=false`, `DeletedDefaultOff=true`, `MissingPaths=N`, `PathNoticeOpen=true|false`, `RestoredInput=`, `RestoredOutput=`, `RestoredProfile=`, `RestoredManual=`, `PersistedInput=`, `PersistedOutput=`, `PersistedProfile=`, `PersistedManual=`, `Size1280x720=...`, `Size1366x768=...`, `Size1920x1080=...`, `Size2560x1440=...`, `Size4K=...`, `DPI100/125/150/200=0|1|2`.

## Non-intrusive execution rules

1. All GUI launches from tests use `suite.isolated_desktop.run_on_isolated_desktop` (private `CreateDesktopW` desktop). No GUI test may start on the active desktop.
2. No `SendInput`, `SetCursorPos`, `SetForegroundWindow`, `ShowWindow`, clipboard polling, or global DPI/theme/high-contrast/desktop-switch changes.
3. Non-UI tests run in background child processes with timeouts and isolated `CHDOPT_DATA_ROOT`/`CHDOPT_TEST_CACHE`.
4. Screenshots are captured by the app from its own window (`RenderTargetBitmap`) or WebView2 preview (`.telemetry.png`), inside the isolated desktop.
5. `validate_dev.py` resolves the `.lnk` (target, working directory, icon), launches that target/working directory on an isolated desktop with a copy of DEV data under a disposable root, confirms maximized state/exit 0, and snapshots production/DEV data before and after.
6. Every UI test uses a disposable data root; production `versions/2.7.0` and `versions/DEV/data` are only snapshotted/compared and never modified.
