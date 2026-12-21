# DiscForge CHD source guide

DiscForge CHD 2.8.0 is a C# 14 / .NET 10 WinUI 3 desktop application for Windows x64. The active project is `fontes/DiscForge-CHD.csproj`; package versions are restored in locked mode from `fontes/packages.lock.json`, and the .NET SDK is pinned in `global.json` (10.0.405).

## Repository layout

| Path | Purpose |
| --- | --- |
| `fontes/Application/` | Entry point, CLI diagnostic/test modes and global usings |
| `fontes/Desktop/` | WinUI 3 shell, pages, settings, progress, log, telemetry, cover viewer and isolated UI test harnesses |
| `fontes/Processing/` | Conversion engine, sessions, verification, pause/cancel cleanup, pipeline, queue analysis and progress tracker |
| `fontes/Archives/` | SharpCompress extraction, validation, memory policy and archive inspection |
| `fontes/Services/` | Online metadata/covers, serial normalization, bounded session cache, request coordination |
| `fontes/Infrastructure/` | Tool staging/selection, process/job management, HTTP transport, logging, crash/report utilities |
| `fontes/Media/` | Disc image classification, CUE parsing and media facts |
| `fontes/Configuration/` | Preferences, profiles, encoder settings and effective configuration logging |
| `fontes/Models/` | Queue, metadata, activity and telemetry models |
| `fontes/Storage/` | Isolated user paths, atomic preferences and the technical analysis index |
| `fontes/Properties/` | Assembly metadata, version resolution and changelog resources |
| `fontes/Assets/` | Logo/icon, embedded Brazilian Portuguese translations and in-app history |
| `fontes/tools/` | Pinned bundled CHD binaries embedded as resources |
| `fontes/licenses/` | License texts, component manifest, CycloneDX SBOM and MAME notice |
| `BuildTools/Launcher/` | Portable root launcher sharing the packaged runtime |
| `BuildTools/HostPatcher/` | Generates the root apphost executable |
| `BuildTools/ChdMan/` | Reproducible MAME chdman build scripts and provenance |
| `BuildTools/ChdV4/` | Legacy CHD v4 wrapper source and reproducible build script |
| `BuildTools/Tests/` | Automated suite, fixtures, validation, packaging and evidence helpers |
| `docs/` | Public compatibility/quality docs and static GitHub Pages site |
| `docs/pt-BR/` | Secondary Brazilian Portuguese documentation included with the app |
| `specs/` | Spec Kit specifications, plans, tasks, analyses and review records |
| `.specify/`, `.opencode/` | Pinned Spec Kit v1.5.1 integration and operational commands |
| `.github/workflows/` | Read-only CI build/test workflows (no automatic publication) |
| `versions/` | Ignored local DEV/packaging artifacts and production distributions |

## Version and build pipeline

- `Directory.Build.props` is the single source for `DiscForgeVersion` (`2.8.0`) and `DiscForgeStage` (`Stable` by default).
- The application, Launcher, HostPatcher and build scripts share the same version properties. AssemblyVersion/FileVersion are `2.8.0.0` and ProductVersion is `2.8.0`.
- `BuildTools/Tests/build_staging.py` builds `versions/DEV.staging/application` with `-p:DiscForgeStage=DEV`; the app displays `2.8.0 DEV`.
- `fontes/build.ps1` builds the stable package with `-p:DiscForgeStage=Stable`; the app displays `2.8.0` without a DEV suffix and writes the portable ZIP, manifest, SHA256.txt and release notes under `versions/2.8.0/`.
- `Publish.ps1 -RC` creates development source checkpoints without compiling or releasing. `Publish.ps1 -Stable` merges, builds and publishes only after explicit authorization and objective compliance verification (`BuildTools/Tests/verify_compliance.py`, concrete license/notice/package/corresponding-source checks); publication fails only for a concrete missing or mismatched mandatory material. No binary archives are committed to Git.

## Tests and validation

- `BuildTools/Tests/run_suite.py` runs the permanent categorized suite (unit, integration, security, integrity, compatibility, conversion, cpu-selection, unicode-staging, packaging, ui-smoke) with isolated work directories, per-test timeouts and structured JSON reports.
- UI tests use `suite/isolated_desktop.py` (`CreateDesktop`/`CreateProcess` on a private desktop) and never interact with the active desktop, mouse, keyboard or display settings.
- `BuildTools/Tests/validate_dev.py` is the historical P1.8 DEV gate; `BuildTools/Tests/validate_p20.py` preserves those checks and adds the P2.0 release/docs/pages checks; `BuildTools/Tests/validate_p21.py` verifies the P2.1 policy/publication/release/Pages/production/DEV checkpoint.
- `BuildTools/Tests/make_corresponding_source.py` assembles the separate MAME/CHD corresponding-source release archive from the maintainer-local source bundle.
- Diagnostics CLI modes include `--tool-selection-test`, `--run-test`, `--queue-test`, `--p13-test`, `--p15-test`, `--p161-test`, `--p162-test`, `--p17-test`, `--p18-test`, `--startup-check`, `--ui-smoke`, `--p20-ui-capture` and the isolated UI evidence modes. Use disposable directories for deletion tests.

See [fontes/README.md](fontes/README.md) for module-level notes, [QUALITY-GATES.md](docs/QUALITY-GATES.md) for release gates, [TESTS.txt](TESTS.txt) for test history and [PUBLISHING.md](PUBLISHING.md) for the release and GitHub Pages workflow. The static site lives under `docs/` and is served from the `master` `/docs` path when GitHub Pages is enabled.
