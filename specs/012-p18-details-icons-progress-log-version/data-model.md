# Data Model: P1.8

## ProgressEvent (GUI_PROGRESS base64 JSON)
- `Event`: `start` | `stage` | `entry-end`
- `Index`, `Total`: zero-based entry index and total entries
- `Stage`: `preparing` | `extracting` | `converting` | `verifying` | `promoting` | `cleanup`
- `HasFraction`, `Fraction` (0..1), `Indeterminate`: stage measurability
- `Extraction`: entry has an extraction stage (archive or CHD input)
- `Outcome`: `success` | `existing` | `failed` | `cancelled`
- `Success`, `Existing`, `Failed`: cumulative run result counts
- `File`: entry file name for display

## ProgressTracker
- Entry cycle weights: with extraction `0.04/0.22/0.56/0.14/0.03/0.01`; without extraction `0.04/0/0.78/0.14/0.03/0.01`.
- `stageBase`/`floorFraction` ensure monotonic complete-cycle progress; `lastEntryFraction` retained on completion/cancel.
- Queue fraction = `(success + existing + failed + cancelledPartial + activeEntryFraction) / total` clamped 0..1.
- `PauseRequested`/`CancelRequested`/cleanup/indeterminate prevent speed and ETA calculation.

## Cover viewer metadata
- Existing loaded `GameInfo` only (title, serial, platform, region, volume label, release date, year, developer, publisher, languages, media type, revision, disc, genre, metadata source/confidence, cover source, status, formats, sizes); paths and URLs excluded.
- Default zoom 2.0; metadata grid columns 3 (≥480), 2 (≥300), 1 below.

## Activity log
- `ActivityEntry.Stage` canonical keys `analysis`, `extraction`, `conversion`, `verification`, `cover`, `cleanup`; rendered/localized tags `[ANALYSIS]`, `[EXTRACTION]`, `[CONVERSION]`, `[VERIFICATION]`, `[COVER]`, `[CLEANUP]` and PT-BR equivalents.
- Severity tokens INFO/STEP/OK/WARN/ERROR; preferences persist `LogFilter`, `LogAutoScroll` (default true), `LogHeight`.

## Versioning centralization
- Root `Directory.Build.props`: `DiscForgeVersion=2.8.0` drives Version/AssemblyVersion/FileVersion 2.8.0.0 and ProductVersion 2.8.0 (no source revision suffix).
- `AppInfo` derives numeric version from compiled assembly and exposes `2.8.0 DEV` visible label.
