# Implementation Plan: Integrated CHDman Variants with Safe CPU Selection

**Branch**: `001-chdman-cpu-selection` | **Date**: 2026-12-19 | **Spec**: [spec.md](./spec.md)

## Summary

Integrate both approved MAME `chdman` binaries as embedded resources, replace the old undocumented bundled binary, centralize CPU/OS capability detection and safe variant selection in one testable module, add pre-conversion startup validation with generic fallback, stage native-tool paths through an ASCII-safe workspace for Unicode/long paths, guard the preserved Zen 3 `chd-v4.exe` separately, expose selection diagnostics in logs and About, and update provenance/licensing documentation while preserving the compliance blocker.

## Technical Context

**Language/Version**: C# 14 / .NET 10 (WinUI 3 desktop app, self-contained win-x64)

**Primary Dependencies**: Existing locked Microsoft.WindowsAppSDK 2.7.2, Microsoft.Web.WebView2 1.0.4402.50, SharpCompress 0.50.12; no new NuGet packages. Native bundled tools: `chdman-amd-zen3.exe` (SHA-256 `a0ad59cbd71828af97172c0779a37a15166f80e0a8d5c0bb1b7d33be93786122`), `chdman-x64.exe` (`284a40208b1f46f5b25d963d5119bb051848baa803aa95fc678e9ec5d2b4dc54`), preserved `chd-v4.exe` (`1aa6a1d48d4232a2e44911562d91096e672ee2c591093c0fe4cd45ed5175a0d7`).

**Storage**: Local isolated tool cache under `AppPaths.CacheRoot` (or `CHDOPT_TEST_CACHE` in tests); ASCII-safe temporary staging workspaces under a writable ASCII-only temp root; no global Windows configuration changes.

**Testing**: Existing 58-case application regression suite adapted for two staged CHDman variants; new in-app `--tool-selection-test` pure self-test for simulated CPUs/fallback/wrapper; external Python integration/regression script for real CPU selection, conversions, Unicode/long paths, CHD v4/v5, cancel/resume, integrity, isolation, staging/shortcut.

**Target Platform**: Windows 10/11 x64 (Windows 11 build 26340 test host), AMD Ryzen 7 5700X 8C/16T.

**Project Type**: Single desktop application repository; C# sources under `fontes/`, Python diagnostics under `BuildTools/`, Spec Kit artifacts under `specs/`.

**Performance Goals**: Preserve existing conversion behavior; no staging copy for normal ASCII paths; only Unicode/long paths incur staging copy overhead; startup probe is one short `listtemplates` call per app/run and fallback only before conversion.

**Constraints**: No new manual variant configuration; no commit/push/merge/tag/release; app version stays 2.7.0; no candidate recompilation; no changes to production `versions/2.7.0` or `versions/DEV/data`; preserve P0.4 deliverables; do not declare licensing compliance resolved; no 8.3 alias dependency or global Windows changes.

**Scale/Scope**: Focused changes in `fontes/tools`, `fontes/DiscForge-CHD.csproj`, `fontes/Infrastructure` (BundledTools/ToolRunner/new selector and staging modules), `fontes/Processing`, `fontes/Desktop/MainWindow.About.cs`, `fontes/Application/Program.cs`, docs/licenses, and tests/spec artifacts.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

- **I. DEV/production isolation**: PASS — work only on `dev`; no commit/push/merge/tag/release; production `versions/2.7.0` untouched; DEV data preserved.
- **II. Compatibility/feature preservation**: PASS — existing conversion, archive, UI, v4 wrapper and custom-path behavior preserved; only approved P0.4.2 scope changes.
- **III. Safety/integrity**: PASS — original files untouched, staged copies only, output hash/verification preserved, links rejected, disk-backed staging only.
- **IV. Quality/regression**: PASS — 58 prior cases plus selection/Unicode/fallback/v4/v5/isolation tests; report by file.
- **V. Dependency/toolchain**: PASS — no new NuGet packages; embedded binaries pinned by hash; chd-v4 untouched; SharpCompress remains only extractor.
- **VI. Versioning/publication**: PASS — version unchanged, no Publish.ps1 invocation, DEV build only.
- **VII. Licenses/attribution**: PASS — docs updated, compliance blocker explicitly preserved/open.
- **VIII. Scope discipline**: PASS — no unrelated changes, no game/temp files in Git, no antivirus changes.

## Project Structure

### Documentation (this feature)

```text
specs/001-chdman-cpu-selection/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── context.txt
├── contracts/tool-selection.schema.json
├── checklists/requirements.md
├── checklists/requirements-quality.md
└── tasks.md
```

### Source Code (repository root)

```text
fontes/
├── DiscForge-CHD.csproj
├── Application/Program.cs
├── Configuration/EncoderSettings.cs
├── Desktop/MainWindow.About.cs
├── Desktop/MainWindow.Controls.cs
├── Desktop/MainWindow.Diagnostics.cs
├── Desktop/MainWindow.Layout.cs
├── Assets/pt-BR.json
├── Infrastructure/BundledTools.cs
├── Infrastructure/ChdmanSelector.cs          # new: CPU detection, selection, wrapper check
├── Infrastructure/ToolRunner.cs              # modify: selected tool resolution + staging
├── Infrastructure/ToolStaging.cs             # new: ASCII-safe workspace/path mapping
├── Infrastructure/ChdmanSelectorTests.cs     # new: self-test cases for --tool-selection-test
├── Processing/ConversionSession*.cs
├── Storage/FileSystemPaths.cs               # possibly shared helpers only if needed
└── tools/
    ├── chdman-amd-zen3.exe                  # new embedded resource
    ├── chdman-x64.exe                       # new embedded resource
    ├── chd-v4.exe                           # preserved unchanged
    └── chdman.exe                           # removed (old undocumented binary)

BuildTools/
├── ChdMan/README.md, validate.py, benchmark.py, build scripts (update provenance)
└── Tests/chdman_integration_regression.py    # new Python regression/harness

docs/pt-BR/THIRD-PARTY.md, THIRD-PARTY.md, fontes/licenses/MAME-NOTICE.txt
AGENTS.md (Spec Kit mandatory + 500-char context limit)
```

**Structure Decision**: Single existing desktop application; keep existing module boundaries, add focused Infrastructure modules for selection and staging; reuse existing `Program.cs` diagnostic-mode pattern for unit self-test.
