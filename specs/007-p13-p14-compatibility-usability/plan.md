# Implementation Plan: P1.3 + P1.4

**Branch**: `dev` | **Spec**: [spec.md](./spec.md) | **Research**: [research.md](./research.md)

## Summary
1. **Cancellation (P1)**: lightweight token callbacks; asynchronous process-tree termination with bounded wait/escalation; linked prefetch cancellation; cancellable copy; explicit cancel/cleanup log phases; responsive UI feedback; normal window close via Stop Now + cleanup then close; restart allowed.
2. **Early metadata during extraction**: optional partial-disc callback in `ArchiveReader` (after 64 KiB flushed for ISO/BIN/IMG), background `SystemClassifier` probe in `ConversionSession`, early `GUI_GAME` emitted while extraction continues; existing `GamePanel` on-demand async lookup/cover handles title/serial/platform; generation/close guards; no extra extraction/read; CHD fallback waits for chdman extraction stage.
3. **Queue restore**: additive `AppPreferences.ExplicitFiles`; startup background analysis when saved explicit files or valid origin folder; path notices without erasing preferences; stale analysis generation guard; no auto-start; explicit selections take precedence; progress via queue summary/activity log.
4. **P1.3**: compatibility matrix EN/PT + JSON evidence; profile description caveats without changing codecs/hunks/binaries; official docs/source cited; emulator runtime explicitly not executed (no authorized bootable homebrew/BIOS).
5. **P1.4**: settings grouped General/Conversion/Metadata and covers/Advanced; delete moved to Conversion settings; help/accessibility/localization retained; translation additions; About source attribution updated; in-app changelog single 2.7.0 DEV entry exactly 10 topics EN/PT.
6. **Residual audit**: removed obsolete DEV catalog/cache residues (62,641,868 B freed), preserved preferences/logs/reports; evidence under versions/DEV/p13-p14.
7. **Tests/Evidence/Gate**: P13Tests + test_p13.py (cancellation stages, early metadata timestamps, prefs/changelog/settings/profile notes, UI cancel/restart/close, startup restore 0/642/5000/missing/explicit/change); evidence in new dir p13-p14; existing p101 evidence not overwritten; gate updated to use new evidence and preserve DEV data/production.

## Key files
- `fontes/Infrastructure/ToolRunner.cs`, `ToolStaging.cs`, `ArchiveReader.cs`, `SystemClassifier.cs`
- `fontes/Processing/ConversionSession.cs`, `ConversionSession.Encoding.cs`, `Engine.cs`
- `fontes/Desktop/MainWindow.{Events,Preferences,Settings,Processing,Diagnostics,Layout,Controls,About}.cs`, `MainWindow.P13Tests.cs`, `GamePanel.cs`
- `fontes/Configuration/{AppPreferences,EncoderProfiles}.cs`, `fontes/Assets/{changelog.json,pt-BR.json}`, `fontes/Infrastructure/P13Tests.cs`, `fontes/Application/Program.cs`
- `BuildTools/Tests/suite/test_p13.py`, `run_suite.py`, `test_p10.py`, `build_staging.py`, `validate_dev.py`, `BuildTools/Tests/...` evidence generator updates
- `docs/COMPATIBILITY.md`, `docs/pt-BR/COMPATIBILITY.md`, `fontes/build.ps1`, documentation/AGENTS/TESTS/quality gates
- `specs/007-p13-p14-compatibility-usability/*`

## Verification strategy
- Automated suite mock/isolated-desktop (no live service dependency); cancellation latency tracked; UI ping ensures responsiveness; process orphan check after app exits; source hashes/leftovers/output assertions.
- Evidence directory `versions/DEV/p13-p14/` holds compatibility-matrix.json, residual-cleanup.json, cancel-metrics.json, early-metadata-evidence.json, changelog-check.json, live metadata-during-extraction screenshot/timestamps, fresh UI smoke screenshots inside new evidence dir; previous `versions/DEV/p101` untouched.
- Gate validates full suite/new required tests/evidence, promotes DEV, updates single shortcut, verifies production hash baseline.
