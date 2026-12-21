# Tasks: Integrated CHDman Variants with Safe CPU Selection

**Input**: Design documents from `/specs/001-chdman-cpu-selection/`

**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/tool-selection.schema.json, quickstart.md

**Tests**: Explicitly requested in the P0.4.2 phase (58 prior cases, functional binaries, selection unit/simulation tests, fallback, integrity, Unicode, v4/v5, cancel/resume, isolation).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: US1 automatic selection/fallback; US2 binary integration/integrity; US3 Unicode/long-path staging; US4 CHD v4 wrapper guard; US5 diagnostics/docs/Spec Kit.

## Phase 1: Setup (Shared Infrastructure)

- [x] T001 Record P0.4.2 Spec Kit artifacts and baseline snapshots in `specs/001-chdman-cpu-selection/` (spec.md, plan.md, research.md, data-model.md, quickstart.md, contracts/tool-selection.schema.json, context.txt ≤500 chars) and update `AGENTS.md` with mandatory Spec Kit in all phases and 500-character context limit while preserving existing rules (`Constitution I, IV, VIII`).
- [x] T002 Copy approved candidates from `versions/DEV/chdman-candidates/` to `fontes/tools/chdman-amd-zen3.exe` and `fontes/tools/chdman-x64.exe` without recompiling; preserve `fontes/tools/chd-v4.exe` byte-for-byte; remove redundant old `fontes/tools/chdman.exe` (`FR-001`).

## Phase 2: Foundational (Blocking Prerequisites)

- [x] T003 Update `fontes/DiscForge-CHD.csproj` to embed `tools/chdman-amd-zen3.exe`, `tools/chdman-x64.exe`, and preserved `tools/chd-v4.exe` as official resources; remove old `chdman.exe` resource (`ToolResource.Name`, `ToolResource.Sha256`; `FR-001`).
- [x] T004 Implement pinned resource staging in `fontes/Infrastructure/BundledTools.cs`: extract both variants + v4, verify `ToolResource.Sha256` against resource bytes and cached files, replace stale cache files, reject links, preserve optional `ChdmanPath` custom override without new manual variant setting (`FR-001`, `FR-002`).
- [x] T005 Create `fontes/Infrastructure/ChdmanSelector.cs` with `CpuFacts` CPUID/OS detection, `CpuFeature` flags, `EvaluateZen3`, `SelectChdman`, `ResolveChdman`, and independent `EvaluateChdV4` per `data-model.md` (`CpuFacts.Architecture`, `CpuFacts.Vendor`, `CpuFacts.Family`, `CpuFacts.Model`, `CpuFacts.Stepping`, `CpuFacts.Brand`, `CpuFacts.Features`, `CpuFacts.OsAvxState`, `ChdmanSelection.Variant`, `ChdmanSelection.FileName`, `ChdmanSelection.Reason`, `ChdmanSelection.FallbackUsed`, `ChdmanSelection.FallbackDetail`, `ChdmanSelection.Version`, `ChdmanSelection.Commit`, `CompatibilityReport.Compatible`, `CompatibilityReport.MissingFeatures`, `CompatibilityReport.Reason`; `FR-003`-`FR-006`, `FR-010`).

**Checkpoint**: Selector and resource staging foundation ready.

## Phase 3: User Story 1 - Automatic CPU-safe selection and fallback (Priority: P1) 🎯 MVP

**Goal**: Centralized CPU/OS capability selection with safe generic default and pre-conversion fallback.

**Independent Test**: Run `--tool-selection-test` for all simulated CPU/OS/fallback cases and actual Ryzen 7 5700X selection.

- [x] T006 [P] [US1] Add `fontes/Infrastructure/ChdmanSelectorTests.cs` simulating compatible AMD Zen 3 (`CpuFacts.Vendor`, `CpuFacts.Family`, `CpuFacts.Model`, `CpuFacts.Features`, `CpuFacts.OsAvxState`), AMD incompatible, Intel, unknown vendor, missing feature, OS state off, non-x64, optimized startup failure fallback, generic startup failure, and separate v4 wrapper checks; emit JSON matching `contracts/tool-selection.schema.json` (`ChdmanSelection.FallbackUsed`, `ChdmanSelection.FallbackDetail`, `CompatibilityReport.Compatible`; `FR-004`-`FR-006`, `FR-010`).
- [x] T007 [US1] Wire non-destructive startup probing (`listtemplates`, timeout) into `BundledTools.Stage`/`ChdmanSelector.ResolveChdman` so optimized failure falls back to generic before conversion and generic failure throws; no retry/switch mid-conversion (`FR-006`).
- [x] T008 [US1] Expose `--tool-selection-test <json>` in `fontes/Application/Program.cs` and ensure all CHD call sites resolve the selected executable consistently through `BundledTools`/`ToolRunner` (`FR-005`).

**Checkpoint**: CPU selection, fallback, and actual hardware selection independently testable.

## Phase 4: User Story 2 - Official bundled variants and integrity (Priority: P1)

**Goal**: Both candidates embedded/staged with pinned hashes and no old redundant executable.

**Independent Test**: Inspect staged cache and published app resources; corrupt cache test; no old `chdman.exe`.

- [x] T009 [US2] Update `fontes/Infrastructure/BundledTools.cs` startup/probe APIs and `fontes/Application/Program.cs` `--tools-test` compatibility to use selected variant path; verify both candidate hashes and v4 hash, no `chdman.exe` in cache (`ToolResource.Name`, `ToolResource.StagedPath`; `FR-001`, `FR-002`).
- [x] T010 [P] [US2] Extend `BuildTools/Tests/chdman_integration_regression.py` to verify embedded/published resources contain both variants + v4, no old executable, pinned SHA-256s, stale/corrupt cache replacement/rejection, and actual staged variant execution (`FR-001`, `FR-002`, `SC-002`).

## Phase 5: User Story 3 - Safe Unicode and long-path staging (Priority: P1)

**Goal**: Native tools receive ASCII-safe staged paths for Unicode/long paths while originals and outputs remain intact.

**Independent Test**: PS1/PS2 v5/v4 conversions, verify, and cancel/resume with accents, CJK, emoji, spaces, long paths, and Unicode CUE names; content hashes match and originals unchanged.

- [x] T011 [US3] Create `fontes/Infrastructure/ToolStaging.cs` with `AsciiToolWorkspace` root discovery (ASCII-only candidate roots, no `GetShortPathNameW`/8.3 dependency, no global settings), workspace cleanup, CUE FILE rewrite, limited-safe input copies, output temp-copy+hash verification (`AsciiToolWorkspace.Root`, `AsciiToolWorkspace.InputMap`, `AsciiToolWorkspace.OutputMap`, `AsciiToolWorkspace.CueRewrites`; `FR-008`, `FR-009`).
- [x] T012 [US3] Integrate transparent staging into `fontes/Infrastructure/ToolRunner.cs` for `-i`, `-o`, `-ob`, positional `chd-v4.exe` input/output, ASCII cwd, and no-staging fast path for ASCII/short paths; ensure failure never publishes partial output and original inputs unchanged (`FR-008`, `FR-009`).
- [x] T013 [P] [US3] Add integration tests in `BuildTools/Tests/chdman_integration_regression.py` for accents, Asian characters, emoji, spaces, long paths, Unicode CUE references, originals/hash preservation, and assert source contains no 8.3 short-path dependency (`SC-004`; `FR-008`, `FR-009`).

## Phase 6: User Story 4 - Separate CHD v4 wrapper compatibility (Priority: P2)

**Goal**: Preserve wrapper and independently block incompatible CPU legacy execution with clear message.

**Independent Test**: Simulated v4 compatibility report; current Zen 3 legacy v4 conversion works; generic modern v5 works.

- [x] T014 [US4] Add separate wrapper check in `fontes/Configuration/EncoderSettings.cs`/`fontes/Processing/Engine.cs` using `ChdmanSelector.EvaluateChdV4` so incompatible CPUs reject legacy mode with clear message and future generic wrapper note, without blocking modern v5 (`CompatibilityReport.MissingFeatures`, `CompatibilityReport.Reason`; `FR-010`).
- [x] T015 [P] [US4] Add tests to `BuildTools/Tests/chdman_integration_regression.py` and `ChdmanSelectorTests.cs` for wrapper compatibility simulations and real Zen 3 CHD v4/v5 conversion/verify; preserve `fontes/tools/chd-v4.exe` hash (`SC-005`; `FR-010`).

## Phase 7: User Story 5 - Diagnostics, About screen and provenance (Priority: P2)

**Goal**: Selection logged and shown in About; provenance/licensing docs updated with blocker preserved.

**Independent Test**: Log and About UI smoke assertions contain variant/reason/version/commit; docs checks pass.

- [x] T016 [US5] Log selection variant, reason, fallback, MAME version/commit in `ConversionSession`/`BundledTools` and expose fields for `MainWindow.About.cs`/`MainWindow.Controls.cs`; update `fontes/Desktop/MainWindow.Diagnostics.cs` smoke assertion and `fontes/Assets/pt-BR.json` labels (`ChdmanSelection.Variant`, `ChdmanSelection.Reason`, `ChdmanSelection.Version`, `ChdmanSelection.Commit`; `FR-007`, `SC-006`).
- [x] T017 [P] [US5] Update `THIRD-PARTY.md`, `docs/pt-BR/THIRD-PARTY.md`, `fontes/licenses/MAME-NOTICE.txt`, `BuildTools/ChdMan/README.md`, `BuildTools/ChdV4/README.md`, and `fontes/licenses/COMPONENTS.json` (external component manifest) with both variants, source commit, flags, toolchain, build scripts, SHA-256s, dependencies, licenses, separate wrapper pending generic build note, and open compliance blocker (`FR-011`).

## Phase 8: Polish & Cross-Cutting Concerns

- [x] T018 [P] Generate requirements-quality checklist `specs/001-chdman-cpu-selection/checklists/requirements-quality.md` via `/speckit.checklist` and record Spec Kit validation artifacts/analyze/converge outcomes (`FR-012`).
- [x] T019 Build DEV Release staging with `fontes/build` equivalent into `versions/DEV.staging/application` (0 errors/warnings; version stays 2.7.0; production untouched).
- [x] T020 Run updated 58-case regression suite + `--tool-selection-test` + `chdman_integration_regression.py`; validate staging includes both variants, actual AMD selected on Ryzen 7 5700X, Unicode/v4/v5/fallback/cancel/resume/integrity/isolation pass (`FR-012`, `FR-013`; `SC-001`-`SC-007`).
- [x] T021 Promote validated staging to `versions/DEV/application` with backup, verify `versions/DEV/data` preservation, run post-install direct/launcher/shortcut launch/close tests, ensure single `DiscForge CHD DEV` shortcut and production 2.7.0 hashes unchanged; remove backup after success.
- [x] T022 Run `/speckit.analyze` and `/speckit.converge` over final code/spec/tasks; append/complete any convergence tasks; finalize Git/status and report additions/changes/removals by file with final context ≤500 chars.

## Dependencies & Execution Order

- Setup (T001-T002) → Foundational (T003-T005) blocks all stories.
- US1 (T006-T008) independent MVP after foundation; US2 (T009-T010) after foundation; US3 (T011-T013) after T008/T004; US4 (T014-T015) after T005/T008; US5 (T016-T017) after selection APIs T005/T007.
- Polish (T018-T022) after all stories; final build/install gate T019-T021 after code/docs/tests complete.

## Parallel Opportunities

- Tests marked [P] (T006, T010, T013, T015, T018) touch distinct files or test sections after interfaces are defined.
- Docs T017 can proceed in parallel with UI/test hook work once selection API fields are fixed.

## Implementation Strategy

MVP: US1 + US2 foundation (safe selection + official binaries/integrity) first, then US3 staging, US4 wrapper guard, US5 diagnostics/docs, then Spec Kit checklist/analyze/converge and DEV gate. Every story leaves prior functionality intact and is independently testable.
