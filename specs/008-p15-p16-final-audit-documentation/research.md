# Research — P1.5 + P1.6

## Decision: cover saving without conversion-engine networking
- Requirement reuses a cover already obtained during identification and prohibits duplicate downloads/cache.
- Chosen design: `GamePanel` stores successful `CoverResult` bytes in memory-only bounded `SessionCoverStore`; `EncoderSettings.CoverProvider` reads from that store; engine never constructs or calls online services. Clearing covers/online options clears the store; no disk cache beyond the explicit user-requested sidecar.
- Format comes from image magic (`PNG`/`JPEG`) and is revalidated by `CoverImageValidator`; writer uses temp file + flush + no-overwrite `File.Move`, refuses existing target, logs and swallows all failures.

## Decision: cover viewer as owned modeless Window
- WinUI 3 supports multiple `Window` instances; ownership is established through `SetWindowLongPtr(GWLP_HWNDPARENT)` using the main HWND, activated before `SetForegroundWindow`.
- Image displayed with `Stretch=None` at pixel dimensions for 100%; Fit computes `min(1, available/natural)` so it never enlarges. Metadata comes from already loaded `GameInfo`, no providers/paths/URLs. ESC handled by keyboard accelerator and key handler.

## Decision: custom profiles in existing preferences
- Keep `AppPreferences.SchemaVersion = 2` additive fields `SaveCover`, `CustomProfiles`, `ChdmanPreference`; old files load defaults. `CustomConversionProfile` stores only compression parameters (platform/media/version/codecs/hunks), never delete/threads/online/verification; names/params validated on create/update and sanitized on load. Built-in six definitions stay immutable.
- Editing a predefined profile switches to Manual; presets never overwritten. Custom profile edits stay in the selected custom until explicit Update, or auto-save validated edits when starting conversion; switching away discards unsaved edits with log.

## Decision: Performance single source and CHDman preference
- Remove threads controls from compression panel and profile application; `ManualThreadsAuto`/`ManualThreads` fields retained for compatibility but owned by Settings > Performance.
- `ChdmanPreference` normalized (`auto`, `amd-zen3`, `x64`); `ChdmanSelector.ResolveChdman(cpu, preference, probe)` preserves `EvaluateZen3` verified models/instructions/OS AVX check, allows forced generic, disables AMD option on incompatible CPUs, and falls back safely with reason on incompatible saved preference or startup probe failure.

## Decision: effective configuration log
- Canonical English lines built by `ConfigurationLog`; UI `TranslateReport` localizes configuration segments EN/PT. Global line emitted once by Engine after staging; per-entry line emitted only when effective parameters change (e.g., CD vs DVD). No paths/URLs/credentials/proxy info.

## Decision: P1.5/P1.6 audit/conformance
- No new benchmark; update historical benchmark assertions to validate recorded artifact/constraints without current fingerprint/rerun.
- MAME audit evidences exact binary/source archive/key source hashes from local source bundle, scripts/flags, legacy `chd-v4` wrapper and absent obsolete `chdman.exe`; compliance status stays `open-blocked` because source-offer distribution channel/legal review and cover-source redistribution rights lack external evidence.
- Cover-source audit records observed README/page behavior (personal emulator use/attribution; no explicit LICENSE found) and keeps legal clearance open; local sidecar saving is personal user-requested output, not redistribution/cache.
