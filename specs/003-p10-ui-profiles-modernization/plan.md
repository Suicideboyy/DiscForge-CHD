# Implementation Plan: P1.0 UI Modernization, Smart Encoder Profiles and Operational Log

**Branch**: `003-p10-ui-profiles-modernization` | **Date**: 2026-12-19 | **Spec**: [spec.md](./spec.md)

## Summary

Modernize the WinUI 3 shell into a dark premium violet, responsive three/two/one-column workspace with a full-width resizable operational log and compact secondary telemetry. Add a centralized six-profile encoder catalog (PS1/PS2 performance/size, legacy CHD v4 wrapper, manual), content-based media/system analysis for queue/validity/compatibility, real-time timestamped severity-classified file-backed logging, atomic preferences migration and first-run safety, maximized startup, and a non-intrusive isolated-desktop test/screenshot harness. Preserve all conversion/security/archive behavior and production 2.7.0.

## Technical Context

**Language/Version**: C# 14 / .NET 10 (SDK 10.0.405 per `global.json`), WinUI 3 / Windows App SDK 2.7.2, WebView2, Python 3.12 test/automation.

**Primary Dependencies**: Existing locked packages only (`Microsoft.WindowsAppSDK 2.7.2`, `Microsoft.Web.WebView2 1.0.4402.50`, `SharpCompress 0.50.12`); embedded `chdman-amd-zen3.exe`, `chdman-x64.exe`, `chd-v4.exe` unchanged.

**Storage**: XML-less JSON preferences under isolated `AppPaths.UserData` (`preferences.json`) written via `PreferencesStore.SaveAtomic`; complete activity logs under `AppPaths.UserData/logs`; disk-backed temporary work directories unchanged.

**Testing**: `BuildTools/Tests/run_suite.py` (140 prior tests + P1.0 tests); UI smoke invoked by `suite/isolated_desktop.py` (Windows `CreateDesktopW` + `CreateProcessW` with private desktop); benchmarks under `BuildTools/Tests/bench_profiles.py` using synthetic fixtures.

**Target Platform**: Windows 10 19041+/11 x64 desktop.

**Project Type**: Single desktop application (`fontes/`) with build/test tooling (`BuildTools/`) and Spec Kit artifacts (`specs/`).

**Performance Goals**: Log UI updates throttled/batched (≤~10 Hz refresh); virtualized/bounded visible log (≤600 entries) and complete file log; conversion benchmarks record wall time; UI remains responsive during intensive engine output.

**Constraints**: No new dependencies; no global system/DPI/theme changes; all UI automation on isolated desktop; no commit/push/merge/tag/release; app version unchanged 2.7.0; production untouched; zero warnings/errors; original data never deleted on failure.

**Scale/Scope**: Desktop single-user; six profiles; queue of typical folder libraries; four breakpoints plus DPI simulation; EN/PT-BR; high contrast.

## Constitution Check

*GATE: Passed before Phase 0 and re-checked after Phase 1 design.*

- I DEV/Production isolation: work on `dev`; no commit/push/merge/tag/release; production `versions/2.7.0` preserved; DEV data isolated under `versions/DEV/data`.
- II Compatibility/feature preservation: WinUI 3/.NET 10 retained; existing conversion/archive/lookup/cover/telemetry/settings/about functionality preserved.
- III Safety/integrity: CRC32, CHD verify, atomic publish, original preservation, traversal/junction protection, disk-backed staging unchanged and regression-tested.
- IV Quality/testing: only necessary modules; full prior suite plus new tests; screenshots/evidence recorded; no games/temp/credentials committed.
- V Dependencies/toolchain: locked restore; no dependency additions/upgrades; toolchain and pinned CHD binaries unchanged.
- VI Version/publication: app version kept 2.7.0 per explicit user instruction; no Publish.ps1 -RC/-Stable, no compilation bypass.
- VII Licenses: existing license/notice/COMPONENTS/SBOM preserved; compliance blocker remains open-blocked.
- VIII Scope discipline: changes limited to P1.0; existing local modifications preserved; no antivirus/global settings changes.

## Project Structure

### Documentation (this feature)

```text
specs/003-p10-ui-profiles-modernization/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── tasks.md
├── analysis.md
├── convergence.md
├── context.txt
├── checklists/
│   ├── requirements.md
│   └── requirements-quality.md
└── contracts/
    ├── profiles.schema.json
    └── ui-automation-contract.md
```

### Source Code (repository root)

```text
fontes/
├── Application/Program.cs              # CLI self-test/automation entry points
├── Configuration/
│   ├── EncoderSettings.cs              # queue/force-media/profile fields + validation
│   └── EncoderProfiles.cs              # NEW centralized six-profile catalog + resolver
├── Processing/
│   ├── ConversionSession*.cs           # explicit queue roots, profile/step reporting
│   ├── Engine.cs                       # profile-aware run
│   └── QueueAnalyzer.cs                # NEW content-based queue/media/system/validity analysis
├── Models/
│   ├── QueueItem.cs                    # NEW
│   ├── ActivityEntry.cs                # NEW
│   └── ...
├── Desktop/
│   ├── ActivityLogPanel.cs             # NEW real-time filtered/copy/export/autoscroll log
│   ├── MainWindow.Layout.cs            # NEW adaptive 3/2/1-column shell + maximized startup
│   ├── MainWindow.Controls.cs          # controls/fields
│   ├── MainWindow.Settings.cs          # profile/manual controls + applicability
│   ├── MainWindow.Preferences.cs       # atomic persisted state/migration
│   ├── MainWindow.Diagnostics.cs       # enhanced UI smoke/assertions/screenshots
│   ├── VisualTheme.cs                  # new dark violet semantic tokens
│   ├── GameHtml.cs / TelemetryPanel.cs / telemetry assets # palette alignment
├── Infrastructure/
│   ├── ToolRunner.cs                   # stdout/stderr capture preserved/enriched
│   └── ...
├── Storage/PreferencesStore.cs         # existing atomic store reused
└── Assets/Plotly/telemetry.{html,css,js} # compact violet charts

BuildTools/Tests/
├── run_suite.py                        # register new test module
├── suite/isolated_desktop.py           # NEW non-intrusive desktop launcher/shortcut resolver
├── suite/test_p10.py                   # NEW P1.0 automated tests + UI smoke harness
├── bench_profiles.py                   # NEW real-tool profile benchmarks
└── suite/common.py                     # isolated UI runner support
```

**Structure Decision**: Keep the existing single WinUI project and partial `MainWindow` split; add focused model/service/panel files rather than new projects or packages. Test automation stays in the versioned Python suite and always isolates GUI launches on a private desktop.

## Complexity Tracking

No constitution violations. Manual "Pausar" maps to supported graceful stop-after-current; no fake pause or compression-level controls are introduced.
