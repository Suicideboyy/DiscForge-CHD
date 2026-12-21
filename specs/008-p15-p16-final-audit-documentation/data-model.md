# Data Model — P1.5 + P1.6

## AppPreferences (schema 2, additive)
- `SaveCover: bool = false` — sidecar cover saving opt-in.
- `CustomProfiles: List<CustomConversionProfile>` — sanitized on load, max 50 UI-created.
- `ChdmanPreference: string = "auto"` — `auto` | `amd-zen3` | `x64`.
- Existing `ManualThreadsAuto`, `ManualThreads`, `ExtractionLimitMiB`, `ChdmanPath`, `DeleteOriginal`, `ExplicitFiles` preserved.

## CustomConversionProfile
- `Id` (`custom:<32 hex>`), `Name` (1–60 chars, unique, no invalid path/control chars),
  `Platform` (`Auto|PS1|PS2`), `Media` (`Auto|CD|DVD`), `Version` (`v4|v5`),
  `CdCodecs`, `DvdCodecs`, `CdHunk`, `DvdHunk`.
- No delete/threads/online/verification fields; parameters follow Manual validation.

## LoadedCover / SessionCoverStore
- Memory-only bounded store (≤32 entries, ≤16 MiB, FIFO/LRU-like update order), key `PS1|PS2 + canonical serial`.
- `LoadedCover`: bytes, format (`jpg|png`), provider, url, width, height.
- Populated by `GamePanel` only after validated online cover success; cleared when online/covers disabled, on main window close; readable by conversion provider delegate.

## EffectiveProfile / configuration log
- Existing effective profile extended for `Custom` kind/name/id; threads from settings global.
- `ConfigurationLog.BuildGlobal` / `BuildEntry` produce canonical fields: Profile, Media, CHDman/MAME, Command, CHD version, Codecs, Hunk bytes, Threads, Extraction memory, Verification, Pipeline, Save covers, Delete originals.

## Evidence (`versions/DEV/p15-p16`, ignored)
- `mame-license-audit.json`, `cover-source-terms.json`, `docs-check.json`, `changelog-check.json`,
  `ui-evidence.json`, `ui/` smoke screenshots, `real-conversion/`, `evidence-manifest.json`,
  `dev-gate-report.json`, `suite-report.json`, `build-staging.log`.
- Compliance status remains `open-blocked`; no legal clearance asserted.
