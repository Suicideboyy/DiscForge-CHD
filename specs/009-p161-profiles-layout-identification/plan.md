# Implementation Plan: P1.6.1

**Branch**: `dev` | **Spec**: [spec.md](./spec.md) | **Research**: [research.md](./research.md)

## Summary
1. **Profiles**: Keep custom profiles in the scrollable selector; remove in-panel Custom profiles section; add single `Save profile` button beside selector; compact `ContentDialog` asks name, validates, supports Update with explicit confirmation and Save as new, optional Delete inside dialog with confirmation; presets read-only, existing custom profiles preserved, all compression parameters remain visible/editable. Custom edits are used for current run/selection but persisted only via Save profile confirmation.
2. **Pre-conversion identification**: Extend `ArchiveReader`/new `ArchiveInspector` for listing entry names/serials + bounded partial header reads (≤512 KiB on first disc entry; CUE reference resolution; no full extraction). `QueueAnalyzer` quick analysis records serial/title/region hints from internal names without network. On selection, MainWindow runs generation-cancelled background probe, enriches QueueItem, then GamePanel triggers serial/title lookup + cover using existing session caches with test-injectable online services. Rapid changes cancel probe+lookup; offline local ID still works; conversion still confirms from media content.
3. **Layout**: Conversion card body gets compact header/selector+Save button/summary/toggle/delete; compression parameters live in internal `ScrollViewer` with adaptive MaxHeight and resize handle; toggle "Show/Hide compression options" persists `CompressionOptionsExpanded`; collapsed summary remains compact; processing/log rows untouched/resizable; no overlap/clipping.
4. **Tests/evidence/gate**: P161 self-tests + isolated UI (`--p161-ui-test`) with mock HTTP fixtures, screenshots, layout/DPI/no-overlap, rapid switch/offline/no-encode/idle queue; historical benchmark artifact remains no-rerun; gate/evidence under versions/DEV/p161; docs/changelog updates; adversarial review; release build/DEV promotion/shortcut/production hashes; no commit/push/release.

## Key files
- `fontes/Configuration/{AppPreferences,EncoderProfiles}.cs`
- `fontes/Archives/{ArchiveReader,ArchiveInspector}.cs`, `fontes/Media/SystemClassifier.cs`, `fontes/Processing/QueueAnalyzer.cs`
- `fontes/Services/{GameMetadata,OnlineMetadataService,OnlineServices?}.cs`, `fontes/Desktop/GamePanel.cs`
- `fontes/Desktop/MainWindow.{Settings,Preferences,Events,Controls,Layout,Panels,Diagnostics,P15,P161}.cs`, `MainWindow.Panels.cs`, `OptionHelp.cs`
- `fontes/Assets/{pt-BR.json,changelog.json}`
- `BuildTools/Tests/{suite/test_p161.py,generate_p161_evidence.py,validate_dev.py,run_suite.py}`
- Docs EN/PT, changelog, specs/009.
