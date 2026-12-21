# Research: P1.8

- Segoe Fluent Icons and Segoe MDL2 Assets share the required PUA glyph range; runtime resolves the installed font file (`SegoeIcons.ttf` then `segmdl2.ttf`) so glyphs render crisply as vectors on Windows 10/11 without adding an icon package.
- Existing `ToolRunner`/`ArchiveReader` emit legacy `Etapa:` percent lines consumed by prior tests and scripts. Adding structured `GUI_PROGRESS` base64 JSON events keeps backward compatibility while giving stage-aware, monotonic progress and deterministic entry outcomes.
- Tool output percent is relative to the current stage; destination copy + verification is represented as one verification stage (copy fraction 0–0.25, verify 0.25–1) followed by promotion, matching the real pipeline order.
- Weighted complete-cycle progress prevents bars returning to zero between stages; per-entry base/floor avoids crediting skipped stages on abort while cleanup remains indeterminate until entry-end.
- Total queue progress integrates finished entries (`success + existing + failed`) plus current entry fraction; cancelled entries retain their partial fraction and are not marked finalized.
- Auto-scroll persistence already exists in `AppPreferences.LogAutoScroll`; the panel now preserves vertical offset on refresh when disabled and scrolls to the latest entry on re-enable without polling.
- SDK auto-generated assembly attributes from a single `Directory.Build.props` version remove duplication across app, Launcher, HostPatcher and scripts; disabling source-revision suffix keeps ProductVersion exactly `2.8.0`.
- Existing verification and deletion safeguards remain untouched; no new model/catalog/cache or benchmark is introduced.
