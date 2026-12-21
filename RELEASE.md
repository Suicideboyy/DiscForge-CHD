# DiscForge CHD 2.8.0

Release date: 20 December 2026

DiscForge CHD 2.8.0 is a Windows x64 portable release for converting PlayStation 1 and PlayStation 2 disc images to verified CHD files.

## Highlights

- Redesigned and responsive user interface with a modern dark violet theme, adaptive layout, accessible controls and native WinUI 3 telemetry charts.
- Preset and custom conversion profiles in one scrollable menu, with effective settings always visible, a single Save profile dialog and validated profile parameters.
- Optimized CHDman builds for AMD Zen 3 and generic x64 with intelligent CPU selection, startup validation and safe fallback.
- Improved conversion pipeline and queue management with controlled pre-extraction, pause after current, cooperative Stop Now, atomic promotion and cleanup.
- Enhanced archive extraction and memory management with SharpCompress-only extraction, dictionary limits, free-space checks and disk-backed temporary workspaces.
- Incremental file analysis and reduced disk activity through a compact, atomic technical analysis index that reuses unchanged files and stays idle after tasks finish.
- Online game identification and metadata with automatic on-demand lookup, attribution, bounded session cache and offline operation.
- Enhanced game cover viewer and cover export with a 200% enlarged scrollable view, multi-column details and optional atomic cover saving beside the CHD.
- Real-time progress, activity log and system telemetry with complete-cycle and queue progress, ETA and speed, event-driven log filters and localized stage tags.
- Improved stability, compatibility and usability across archive formats, Unicode/long paths, multi-track images, preferences migration and English/Brazilian Portuguese localization.

## Download and installation

Download `DiscForge-CHD-2.8.0-win-x64.zip`, `SHA256.txt` and the optional file manifest from the release assets. Extract the complete portable ZIP to an empty folder and run `DiscForge-CHD.exe`. Keep the `app`, `documentation` and `licenses` folders together.

Requirements: Windows 10 version 2004 (build 19041) or newer, Windows x64; Windows 11 recommended. No separate .NET, Windows App SDK, WebView2 Runtime or 7-Zip installation is required. Conversion works offline; online metadata and covers are optional.

## Release assets

- `DiscForge-CHD-2.8.0-win-x64.zip` — portable end-user application.
- `DiscForge-CHD-2.8.0-source.zip` — application source snapshot for this release.
- `DiscForge-CHD-2.8.0-corresponding-source.zip` — separate MAME/CHD corresponding source and build instructions; not included in the portable ZIP.
- `DiscForge-CHD-2.8.0-manifest.txt` — per-file size and SHA-256 manifest of the portable package.
- `SHA256.txt` — SHA-256 checksums for the release assets.

Verify downloads in PowerShell with:

```powershell
Get-FileHash .\DiscForge-CHD-2.8.0-win-x64.zip -Algorithm SHA256
```

## Notes

- CHD v5 profiles target current libchdr-based emulators with the required codec support. Legacy CHD v4 profiles target older readers; actual device support depends on firmware. `chdman verify` confirms container/data integrity, not emulator runtime compatibility. See `docs/COMPATIBILITY.md` for evidence categories and limitations.
- The application is available in English and Brazilian Portuguese.
- Third-party components, license texts and the verified compliance status for 2.8.0 are documented in `THIRD-PARTY.md` and included under `licenses/`. No covers or game data are bundled; optional online metadata and covers are requested on demand and remain subject to each provider's terms.
- Compliance is verified objectively against concrete requirements: pinned binary/source hashes and reproducible build scripts match, required license texts and notices are included automatically, and the complete corresponding source for the bundled CHD tools is published as the separate release asset `DiscForge-CHD-2.8.0-corresponding-source.zip`. Previously verified components need no new audit while version, license and distribution remain unchanged; component updates require only incremental review.
