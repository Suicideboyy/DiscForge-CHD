# Data Model — P1.6.1

- `AppPreferences.CompressionOptionsExpanded: bool = true` (schema 2 additive; preserved across startup, reset defaults to expanded).
- `AppPreferences.CustomProfiles` unchanged list of `CustomConversionProfile` (id, name, platform/media/version/codecs/hunks); existing profiles preserved; presets remain static.
- `QueueItem` additive session fields: `Region`, `TitleHint`, `Detection`, `Probed` plus existing System/Media/Serial/OriginalSerial/VolumeLabel/Detection.
- `ArchiveProbeResult`: Valid/Error, Entries, SerialHint/OriginalSerialHint, Serial/OriginalSerial/System/Media/VolumeLabel, TitleHint/RegionHint/Detection, PartialHeaderRead, TotalSize.
- `GameQuery(Serial, Platform, Title, Region = "")`: optional region hint for title lookup/cache key.
- `OnlineServices.Metadata/Covers` test-replaceable only via internal seam for isolated UI fixtures; production defaults unchanged.
- `CompressionOptionsExpanded` UI state controls `manualPanel`/`compressionOptionsScroll`/resize handle visibility and detailed vs compact effective summary; layout max height adaptive (110–260 px, user-resizable 110–420 clamped to workspace).
