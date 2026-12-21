# Data Model: P1.0

## EncoderProfileDefinition

| Field | Type | Rules |
|---|---|---|
| Kind | enum | `Ps1Performance, Ps1Smallest, Ps2Performance, Ps2Smallest, LegacyV4, Manual` |
| NameKey / DescriptionKey | string | Localized via `pt-BR.json` |
| Cd / Dvd | ProfileVariant? | CD variant for PS1/PS2/Legacy; DVD variant only for PS2/Legacy |
| Warning | string? | Legacy compatibility warning |
| AllowManual | bool | true only for Manual |

### ProfileVariant

| Field | Type | Rules |
|---|---|---|
| Command | `createcd`/`createdvd` | CD→createcd, DVD→createdvd |
| ChdVersion | 4/5 | Legacy=4; others=5 unless manual v4 |
| Codecs | comma list | subset of CD `{cdlz,cdzs,cdzl,cdfl}` or DVD `{lzma,zstd,zlib,flac,huff}`, max 4, no duplicates |
| Hunk | int | multiple of 2448 (CD) / 2048 (DVD), bounds 2448..1048576 / 2048..1048576 |
| ThreadsAuto | bool | true in all six presets; manual selectable |
| Verify | bool | always true |
| UsesWrapper | bool | true for Legacy/manual v4 |

### Canonical presets

| Profile | Media | Command | CHD | Codecs | Hunk | Threads | Verify |
|---|---|---|---|---|---|---|---:|---|
| PS1 Performance | CD | createcd | v5 | cdzs | 19584 | auto | yes |
| PS1 Smallest | CD | createcd | v5 | cdlz,cdzs,cdzl,cdfl | 19584 | auto | yes |
| PS2 Performance | CD | createcd | v5 | cdzs | 19584 | auto | yes |
| PS2 Performance | DVD | createdvd | v5 | zstd | 4096 | auto | yes |
| PS2 Smallest | CD | createcd | v5 | cdlz,cdzs,cdzl,cdfl | 19584 | auto | yes |
| PS2 Smallest | DVD | createdvd | v5 | lzma,zstd,zlib,flac | 4096 | auto | yes |
| Legacy | CD | createcd+v4 wrapper | v4 | DEFLATE (wrapper) | 9792 (output) | auto | yes |
| Legacy | DVD | createdvd+v4 wrapper | v4 | DEFLATE (wrapper) | 2048 (output) | auto | yes |
| Manual | selected | selected | v4/v5 | compatible subset / fixed v4 | valid multiple | auto or 1..logical | yes |

## QueueItem

| Field | Type | Notes |
|---|---|---|
| SourcePath | string | Absolute; no links; never shown in logs beyond necessary filename |
| Name | string | Output-friendly filename |
| Kind | enum | DiscImage, Archive, Unsupported |
| SizeBytes | long | Original size |
| System | string | `PS1`, `PS2` or empty/unknown |
| Media | string | `CD`, `DVD` or empty/unknown |
| Valid | bool | Analysis validity |
| Detail | string | Localized reason/status |
| OutputSizeBytes | long? | Existing/final CHD size when available |
| MediaAmbiguous | bool | PS2 2048-byte ISO classified by grounded 80-minute CD capacity; Manual media override may force CD/DVD |
| QueuedRoot | string | Per-file root for CUE/track safety |

## ActivityEntry

| Field | Type | Notes |
|---|---|---|
| Timestamp | DateTimeOffset | Local timestamp displayed HH:mm:ss |
| Severity | enum | Info, Step, Success, Warning, Error |
| Message | string | Enriched with file/profile/step context as applicable |
| File | string? | Current filename |
| Profile | string? | Active profile name |
| Variant | string? | Selected chdman variant |

Severity parsing recognizes `ERROR`/`ERRO`/`Warning`/`Aviso`/`CANCELLED`/`Existing`/`Already exists`/completion, progress `Etapa`, and stage prefixes. UI keeps at most 600 filtered entries; file keeps full session record.

## SavedPreferences v2

| Field | Default | Notes |
|---|---|---|
| SchemaVersion | 2 | Migration from v0/v1 |
| Input | "" | Empty on fresh install; not verified until present |
| Output | "" | Empty on fresh install; default `<input>\otimizados` only after user input choice |
| Language | "en" | Persisted |
| Profile | "" | Empty/fresh => suggest on media detection; existing => restored |
| ManualInput/Output? | n/a | Paths are shared, not per-profile |
| ManualPlatform | "PS2" | Auto/PS1/PS2 stored in manual fields |
| ManualAutoPlatform, ManualMedia, ManualChdVersion, ManualCdCodecs, ManualDvdCodecs, ManualCdHunk, ManualDvdHunk, ManualThreadsAuto, ManualThreads | canonical defaults | Preserved separately |
| DeleteOriginal | false | Must default false on fresh install |
| Online, AutoDetect | legacy-compatible | Preserved |
| LogFilter, LogAutoScroll, LogHeight | All, true, 200 | Visual/operational prefs |
| ChdmanPath | "" | Bundled default |

## EffectiveSettings summary

Derived from profile + detected media/system (or default preview when unknown): `Command`, `ChdVersion`, `Codecs`, `Hunk`, `Threads` (`Auto (N)`), `Verify`, `UsesWrapper`, localized summary line, `CompatibilityIssue` for mixed batches.

## State transitions

`Fresh -> PathsChosen -> ProfileSuggested/Restored -> Analyzed -> Ready -> Running -> (Completed | Cancelled | Error) -> Ready`; conversion start disabled while running or when profile/batch incompatibility exists. Original deletion only allowed after `Verified` success within the same run.
