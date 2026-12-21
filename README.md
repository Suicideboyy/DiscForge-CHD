<p align="center">
  <img src="docs/assets/discforge-logo.png" width="120" height="120" alt="DiscForge CHD logo">
</p>

<h1 align="center">DiscForge CHD</h1>

<p align="center">
  Convert PlayStation 1 and PlayStation 2 disc images to verified CHD files on Windows.
</p>

<p align="center">
  <a href="https://github.com/Suicideboyy/DiscForge-CHD/releases/latest"><strong>Download</strong></a> ·
  <a href="https://suicideboyy.github.io/DiscForge-CHD/">Website</a> ·
  <a href="https://github.com/Suicideboyy/DiscForge-CHD/releases">Releases</a> ·
  <a href="USER-GUIDE.txt">User guide</a> ·
  <a href="docs/pt-BR/README.md">Português (Brasil)</a>
</p>

![DiscForge CHD 2.8.0 conversion workspace](docs/assets/screenshots/conversion.png)

DiscForge CHD is a portable Windows x64 application for converting PlayStation ISO, BIN/CUE and supported archive images to CHD (Compressed Hunks of Data) with the bundled MAME `chdman` tools. It combines a responsive native WinUI 3 interface, preset and custom conversion profiles, queue management, local disc identification, optional online metadata and covers, real-time progress and system telemetry.

## Download

Current version: **2.8.0**.

| Download | Contents |
| --- | --- |
| **[DiscForge CHD 2.8.0 — Windows x64](https://github.com/Suicideboyy/DiscForge-CHD/releases/download/v2.8.0/DiscForge-CHD-2.8.0-win-x64.zip)** | Portable application, bundled CHD tools, documentation and licenses |
| [SHA-256 checksums](https://github.com/Suicideboyy/DiscForge-CHD/releases/download/v2.8.0/SHA256.txt) | Checksums for the release assets |
| [File manifest](https://github.com/Suicideboyy/DiscForge-CHD/releases/download/v2.8.0/DiscForge-CHD-2.8.0-manifest.txt) | Per-file size and SHA-256 list of the portable package |
| [Application source code — 2.8.0](https://github.com/Suicideboyy/DiscForge-CHD/releases/download/v2.8.0/DiscForge-CHD-2.8.0-source.zip) | Source archive for this release |
| [Corresponding source for CHD tools — 2.8.0](https://github.com/Suicideboyy/DiscForge-CHD/releases/download/v2.8.0/DiscForge-CHD-2.8.0-corresponding-source.zip) | Separate MAME/CHD source archive and build instructions (not in the portable ZIP) |
| [Release notes](RELEASE.md) | Highlights, requirements and verification notes |

Extract the complete ZIP to an empty folder and run `DiscForge-CHD.exe` from its root. Keep the `app`, `documentation` and `licenses` folders together. No separate .NET, Windows App SDK or WebView2 Runtime installation is required.

The portable package contains no source code, developer tools, tests, user preferences, operation history, logs, analysis index, cover files, personal paths or game data.

## Versions and branches

| Branch | Version | Purpose |
| --- | --- | --- |
| `master` | **2.8.0** | Stable release |
| `dev` | Development branch | Future changes before a stable release |

Previous releases remain available under [tags and releases](https://github.com/Suicideboyy/DiscForge-CHD/releases).

## Features

- **Redesigned and responsive user interface**: native WinUI 3 controls, a dark violet theme, adaptive Bento layout, contextual help, accessible names and English / Brazilian Portuguese support.
- **Preset and custom conversion profiles**: six predefined profiles (five presets plus Manual) and validated user-defined profiles in one scrollable menu. A single **Save profile** button opens a compact name dialog; existing custom profiles can be updated after confirmation or saved as new. Presets are never overwritten. The **Show/hide compression options** control persists its state and the panel has internal scrolling and a resize handle while keeping the selector, Save profile button, effective summary and original-file deletion visible.
- **Optimized CHDman and CPU selection**: bundled MAME 0.289 `chdman` builds for AMD Zen 3 and generic x64, with Automatic, AMD Zen 3 optimized and Generic x64 choices. Automatic uses Zen 3 only after verifying CPU model, required instructions and OS AVX state, and falls back safely before conversion. A validated custom `chdman.exe` path is also supported.
- **Pipeline and queue management**: controlled pre-extraction, one extractor and one CHDman process at a time, pause after the current entry, cooperative Stop Now, atomic promotion and cleanup with originals preserved on failures or cancellation.
- **Archive extraction and memory management**: SharpCompress is the only extractor (no 7-Zip application or DLL). ZIP/7z/RAR, TAR and TAR.GZ inputs are validated for traversal, links, duplicates, encryption and free space; disk-backed temporaries keep CHDman images seekable. The LZMA/LZMA2 dictionary limit is configurable or automatic with a RAM-proportional floor.
- **Incremental file analysis**: a compact, versioned, atomic technical analysis index stores normalized paths, sizes, modification times, technical identification and dependency signatures. Unchanged files are reused without reopening their content, missing files are pruned and the application remains idle with no disk polling after tasks finish. Queue folders and explicit selections are restored on startup without auto-starting conversion.
- **Local identification and online metadata**: reads ISO 9660 `SYSTEM.CNF` (`BOOT` for PS1, `BOOT2` for PS2) locally without a bundled game database. Optional on-demand metadata comes from PSX Data Center with attribution; architecture covers come from xlenore serial fallbacks. Ambiguous matches are never chosen arbitrarily and approximate matches are marked unconfirmed. Metadata, covers and conversion work offline when online options are disabled or unavailable.
- **Enlarged cover viewer and cover export**: clicking a loaded cover opens an owned foreground details window with the cover enlarged at a 200% default zoom, original aspect ratio preserved and scrolling, a prominent title and a multi-column metadata grid. ESC closes it without new downloads. The optional **Save game cover next to the CHD file** setting writes the already loaded cover atomically beside the verified CHD using its real `.jpg` or `.png` extension and never overwrites existing files.
- **Real-time progress, activity log and system telemetry**: complete-cycle progress for the current entry and integrated queue progress with stage, file/total, elapsed time, ETA when calculable and effective speed; unmeasurable stages use indeterminate progress. The event-driven activity log has persisted Auto-scroll, severity tokens INFO/STEP/OK/WARN/ERROR, textual stage tags `[ANALYSIS]`, `[EXTRACTION]`, `[CONVERSION]`, `[VERIFICATION]`, `[COVER]` and `[CLEANUP]`, filters, copy and export. Per-entry and process CPU, disk and speed telemetry use native XAML charts.
- **Stability, compatibility and usability**: mandatory `chdman verify` before publication, transactional output promotion, safe multi-track BIN/CUE reconstruction, version-aware output names, Unicode/long-path staging, structured diagnostic reports and a vector icon system using Segoe Fluent Icons with Segoe MDL2 Assets fallback.

## Screenshots

| Conversion workspace | Settings | About and changelog |
| --- | --- | --- |
| ![Conversion workspace](docs/assets/screenshots/conversion.png) | ![Settings](docs/assets/screenshots/settings.png) | ![About and changelog](docs/assets/screenshots/about.png) |

## Quick start

1. Download the **DiscForge CHD 2.8.0 — Windows x64** portable ZIP and extract it completely to an empty folder.
2. Run `DiscForge-CHD.exe`. On first launch, the input and output folders are empty, standard settings and the six predefined profiles are active and the bundled CHDman is selected automatically.
3. Choose an origin folder or select files/archives, then choose a destination folder (the default is the `otimizados` subfolder of the input folder).
4. Pick a conversion profile. Effective compression settings are always visible; editing a predefined profile switches the selector to Manual without overwriting the preset.
5. Optionally adjust **Settings > Performance** (threads, extraction memory, CHDman selection) and **Settings > Metadata and covers** (automatic identification, online metadata, online covers, cover sidecar saving).
6. Select **Start conversion**. Keep the window open while the queue runs; use **Pause after current**, **Stop Now** or **Open output** as needed.

See the [user guide](USER-GUIDE.txt) for every setting and log detail.

## Conversion profiles

| Profile | Media and command | CHD version | Codecs | Hunk |
| --- | --- | --- | --- | --- |
| PS1: Performance | PS1 CD · `createcd` | v5 | `cdzs` | 19,584 B |
| PS1: Smallest size | PS1 CD · `createcd` | v5 | `cdlz,cdzs,cdzl,cdfl` | 19,584 B |
| PS2: Performance | PS2 CD · `createcd`; PS2 DVD · `createdvd` | v5 | CD `cdzs`; DVD `zstd` | CD 19,584 B; DVD 4,096 B |
| PS2: Smallest size | PS2 CD · `createcd`; PS2 DVD · `createdvd` | v5 | CD `cdlz,cdzs,cdzl,cdfl`; DVD `lzma,zstd,zlib,flac` | CD 19,584 B; DVD 4,096 B |
| Legacy: CHD v4 | CD/DVD integration through the generic `chd-v4` wrapper | v4 | DEFLATE / zlib | CD 9,792 B; DVD 2,048 B |
| Manual | User-selected platform, media, version, codecs and hunk | v4 or v5 | Configurable valid codecs | Configurable valid hunk |

Performance-oriented profiles favor speed; Smallest size uses up to four codecs and is usually smaller, slower and content-dependent. Legacy CHD v4 targets older devices or readers and can produce larger, slower files; support depends on firmware. Custom profiles reuse the same validated combinations as Manual and never enable original-file deletion or change Performance settings.

## Compatibility

The [CHD compatibility matrix](docs/COMPATIBILITY.md) separates evidence tested locally with the bundled CHD tools from support documented by emulator/libchdr sources and unknown or partial cases.

- Local validation uses synthetic/homebrew-style fixtures and `chdman verify` / extraction round trips. `chdman verify` proves container and data integrity only; it is not emulator runtime validation.
- CHD v5 profiles use modern codecs (`cdzs`/`zstd` and compressed CD/DVD combinations) intended for current libchdr-based emulators with the required codec support. Older readers or firmware may reject them.
- Legacy CHD v4 writes DEFLATE/zlib with fixed CD/DVD hunks for older readers; actual old-device firmware compatibility remains device-dependent and is not guaranteed.
- Multi-track CD audio is preserved through CHD metadata. Emulator runtime compatibility claims are not made without bootable authorized media.

## System requirements

- Windows 10 version 2004 (build 19041) or newer; Windows 11 recommended.
- Windows x64 processor. The AMD Zen 3 CHDman build is selected only on verified compatible CPUs; generic x64 is the portable fallback.
- No separate .NET 10, Windows App SDK, WebView2 Runtime or 7-Zip installation; the required runtime and components are included in the portable package. The interface uses native WinUI controls and does not use a WebView2 control or require the Evergreen Runtime.
- Free disk space for the input images, temporary extracted image and output CHD; conversion uses disk-backed temporary workspaces because CHDman requires seekable images.
- Internet access is optional and used only when online identification, metadata or covers are requested. Conversion works offline.

## Build from source

Requirements: Windows x64, [.NET SDK 10.0.405](https://dotnet.microsoft.com/download) (pinned in `global.json`), PowerShell 7.1+ and Python 3 for the validation scripts. NuGet versions are locked in `fontes/packages.lock.json` and restored in locked mode.

```powershell
# Restore and build the release application with the central version properties
dotnet restore fontes/DiscForge-CHD.csproj -p:RestoreLockedMode=true
python BuildTools/Tests/build_staging.py

# Run the automated non-interactive suite against the built staging app
python -B BuildTools/Tests/run_suite.py --categories unit,integration,security,integrity,compatibility,conversion,cpu-selection,unicode-staging,packaging

# Authorized release packaging (run only with explicit authorization; see PUBLISHING.md)
./Publish.ps1 -Stable -BuildOnly
```

`Directory.Build.props` is the single source for the active version and stage. `BuildTools/Tests/build_staging.py` builds a development staging copy for validation; the release build script produces the portable `2.8.0` package under `versions/2.8.0/`. See [source structure](SOURCE.md), [module reference](fontes/README.md), [publishing](PUBLISHING.md), [quality gates](docs/QUALITY-GATES.md) and [test history](TESTS.txt).

The bundled CHD tools are reproducible from documented upstream sources and build scripts in [BuildTools/ChdMan/README.md](BuildTools/ChdMan/README.md) and [BuildTools/ChdV4/README.md](BuildTools/ChdV4/README.md). The matching MAME source snapshot and build instructions are distributed separately in the corresponding-source archive for each release.

## Licenses and contributing

Third-party components, attribution, license texts and the verified compliance status for 2.8.0 are documented in [THIRD-PARTY.md](THIRD-PARTY.md) and included in the portable package under `licenses/`. License texts and notices must remain with the application, and the complete corresponding source for the bundled CHD tools is published as a separate release asset. The application's own licensing terms are not changed by third-party notices.

Bug reports and feedback are welcome through the [GitHub issue tracker](https://github.com/Suicideboyy/DiscForge-CHD/issues) or [andrethiesen@live.com](mailto:andrethiesen@live.com). Before proposing code changes, read [CONTRIBUTING.md](CONTRIBUTING.md); changes must keep the quality gates and the repository's privacy, safety and licensing rules intact.
