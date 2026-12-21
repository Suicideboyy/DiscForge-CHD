# Implementation Plan: P0.5 CHD v4 Compatibility, Redistribution and Permanent Test/CI Infrastructure

**Branch**: `002-p05-chd-v4-release-readiness` | **Date**: 2026-12-19 | **Spec**: [spec.md](./spec.md)

## Summary

Compile generic x64 and AMD Zen 3 `chd-v4` candidates from `BuildTools/ChdV4/main.cpp` against the pinned MAME `babdfe4` source/libraries using the isolated P0.4.1 GCC 16.2.0 toolchain, benchmark against the current Zen 3 wrapper, integrate the generic wrapper (and AMD only if benchmark benefit is relevant) reusing `ChdmanSelector`, complete provenance/SBOM/local source bundle, consolidate 107 existing tests plus new P0.5 tests into a versioned categorized Python runner, harden proven security/resilience gaps (private staging workspaces, atomic preferences, process cleanup), add GitHub Actions CI workflows with local validation, document quality gates and execute the DEV install gate without touching production or Git history.

## Technical Context

**Language/Version**: C# 14 / .NET 10 WinUI 3 app; C++20 wrapper (`main.cpp`); Python 3 standard library automation; PowerShell build/test scripts; Bash/MSYS2 for C++ wrapper builds.

**Primary Dependencies**: Existing locked .NET/Windows App SDK/WebView2/SharpCompress/Plotly; MAME `babdfe4c79c631064c0fa7c25fec135add75ad85` static libraries (`libutils.a`, `libexpat.a`, `lib7z.a`, `libocore_windows.a`, `libzlib.a`, `libzstd.a`, `libflac.a`, `libutf8proc.a`); isolated MSYS2 UCRT64 20261216 / GCC 16.2.0-7 / binutils 2.47-5 / make 4.4.1-3 / Python 3.14.11-1. No new package dependencies.

**Storage**: ASCII-safe private staging workspaces (user temp preferred; fallback ProgramData/Public only with restrictive current-user ACL); isolated tool cache under `AppPaths.CacheRoot`; test work dirs under temp/ignored `versions/DEV`; local redistribution source bundle under ignored `versions/DEV/redistribution/`.

**Testing**: Versioned Python suite under `BuildTools/Tests/` with central runner `run_suite.py`, categories unit/integration/security/integrity/compatibility/conversion/cpu-selection/unicode-staging/packaging/ui-smoke, per-test timeout, JSON report, statuses, safe cleanup, production isolation. Existing 107 tests = prior 58 app tests + 49 P0.4.2 integration tests; new P0.5 wrapper/resilience/security/packaging/CI tests added.

**Target Platform**: Windows 10/11 x64; current host AMD Ryzen 7 5700X 8C/16T.

**Project Type**: Single desktop application repo plus build/redistribution/test/CI tooling.

**Performance Goals**: Generic wrapper functional throughput comparable to current wrapper; benchmark medians of ≥5 runs; no unnecessary app build/package bloat beyond selected wrappers.

**Constraints**: No commit/push/merge/tag/release; version remains 2.7.0; production `versions/2.7.0` untouched; preserve `versions/DEV/data`; preserve `chd-v4` wrapper behavior/source; Python prioritization; no global tool installs; CI must not publish/push; remote CI run pending.

**Scale/Scope**: Wrapper build/bench/integration, docs/licenses/SBOM/local source bundle, rebuilding test infrastructure to consolidate 107+ tests, targeted hardening, CI workflows, quality gates, DEV staging/install/shortcut gate.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

- **I. DEV/production isolation**: PASS — dev only; production untouched; no commit/push/tag/release/Publish.ps1.
- **II. Compatibility/feature preservation**: PASS — existing app conversion/UI/archive/wrapper behavior retained; generic wrapper expands compatibility; P0.4.2 selection/staging reused.
- **III. Safety/integrity**: PASS — originals preserved, hashes verified, private staging, no RAM extraction/symlink traversal.
- **IV. Quality/regression**: PASS — all 107 prior tests versioned plus new tests/reports by category/file.
- **V. Dependency/toolchain control**: PASS — no new NuGet packages/global installs; pinned MAME commits/toolchain; SharpCompress remains only extractor.
- **VI. Versioning/publication**: PASS — no version bump/Publish.ps1; local source/redistribution artifacts prepared only.
- **VII. Licenses/attribution**: PASS — docs/manifest/SBOM/license bundle updated; compliance blocker preserved until evidence complete.
- **VIII. Scope discipline**: PASS — only approved P0.5 scope; no games/temp/credentials in Git; no antivirus/global setting changes.

## Project Structure

### Documentation (this feature)

```text
specs/002-p05-chd-v4-release-readiness/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── context.txt
├── contracts/test-report.schema.json
├── contracts/wrapper-benchmark.schema.json
├── checklists/requirements.md
├── checklists/requirements-quality.md
├── analysis.md
├── convergence.md
└── tasks.md
```

### Source Code (repository root)

```text
BuildTools/
├── ChdV4/
│   ├── main.cpp                       # preserved/unchanged or documented patch
│   ├── build.ps1                      # profile-aware reproducible wrapper build
│   ├── README.md                      # updated provenance/CPU/integration
│   └── benchmark_wrapper.py           # wrapper candidate benchmark/validation
├── ChdMan/README.md                   # updated selected wrapper note
├── Tests/
│   ├── run_suite.py                   # new central categorized Python runner
│   ├── suite/                         # new versioned test modules/common fixtures
│   ├── archive_regression.py          # existing fixture generator (reused)
│   └── chdman_integration_regression.py # preserved/refactored into suite
└── CI helper scripts as needed

fontes/
├── DiscForge-CHD.csproj               # embed selected wrapper(s) hashes
├── Infrastructure/BundledTools.cs     # wrapper staging/selection/integrity
├── Infrastructure/ChdmanSelector.cs   # centralized CPU logic reused for AMD wrapper if integrated
├── Infrastructure/ToolStaging.cs      # private workspace ACL/root hardening
├── Desktop/MainWindow.Preferences.cs  # atomic preferences write
├── Desktop/MainWindow.About.cs        # active wrapper/variant/commit info if needed
├── tools/                             # selected wrapper executable(s) + new chdman variants + licenses
└── licenses/                          # COMPONENTS.json, SBOM, MAME notices/texts

.github/workflows/                     # syntax, build/test/component/package validation CI
docs/                                  # quality gates, provenance updates pt-BR/en
versions/DEV/                          # ignored DEV install/data/redistribution artifacts
```

**Structure Decision**: Reuse existing architecture and P0.4.2 modules; add Python test package/runner and CI workflows; keep large external source trees outside Git under local redistribution bundle.
