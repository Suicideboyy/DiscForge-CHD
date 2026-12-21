# Tasks: P0.5 CHD v4 Compatibility, Redistribution and Permanent Test/CI Infrastructure

**Input**: `specs/002-p05-chd-v4-release-readiness/` (spec, plan, research, data-model, contracts, quickstart) and reuse of `specs/001-chdman-cpu-selection/`.

**Tests**: Explicitly requested: consolidate 107 existing tests, add wrapper/resilience/security/packaging/CI tests; categories and runner required.

## Phase 1: Setup (Shared Infrastructure)

- [x] T001 Maintain P0.5 Spec Kit artifacts under `specs/002-p05-chd-v4-release-readiness/` (spec, plan, research, data-model, quickstart, contracts, context ≤500 chars), referencing P0.4.2 specs; keep AGENTS/constitution rules; no commit/push/release (`Constitution I, IV, VI, VIII`).
- [x] T002 Archive current DEV wrapper (`chd-v4.exe`) as local benchmark reference outside distribution under `versions/DEV/chd-v4-candidates/current-wrapper.exe` and snapshot production/DEV before changes (`FR-001`, `FR-016`).

## Phase 2: Foundational (Blocking Prerequisites)

- [x] T003 Extend `BuildTools/ChdV4/build.ps1` with `-Profile amd-zen3|x64` preserving existing parameters/backward compatibility; profiles set `-march=znver3 -mtune=znver3` or `-march=x86-64 -mtune=generic`, with `-O3`, LTO, static/municode flags; no source patch unless proven (`WrapperCandidate.Profile`, `WrapperCandidate.Flags`, `WrapperCandidate.MameCommit`; `FR-001`, `FR-002`).
- [x] T004 Build both candidates against MAME `babdfe4c79c631064c0fa7c25fec135add75ad85` isolated libraries/toolchain into `versions/DEV/chd-v4-candidates/chd-v4-amd-zen3.exe` and `chd-v4-x64.exe`; record hashes/bytes/flags/source/library commit (`WrapperCandidate.File`, `WrapperCandidate.Sha256`, `WrapperCandidate.Bytes`; `FR-001`, `FR-002`).

**Checkpoint**: Wrapper candidates built from documented source/toolchain.

## Phase 3: User Story 1 - Cross-x64 CHD v4 wrapper and selection (Priority: P1) 🎯 MVP

**Goal**: Benchmark candidates vs current wrapper and integrate the right compatible variant(s) reusing centralized CPU logic.

**Independent Test**: Benchmark/validation script + legacy conversion on Zen 3 and simulated/generic CPU selection; current wrapper reference.

- [x] T010 [P] [US1] Create `BuildTools/ChdV4/benchmark_wrapper.py` with synthetic CD/DVD/multi-track v5 fixtures, >=5 runs medians, wall/CPU/peak memory/exe bytes/CHD bytes, header v4, metadata preservation, extraction SHA-256, `chdman verify`, JSON matching `contracts/wrapper-benchmark.schema.json`; document local-only scope (`WrapperBenchmark.*`; `FR-003`).
- [x] T011 [US1] Run benchmark current vs `chd-v4-amd-zen3.exe` vs `chd-v4-x64.exe`; decide integration: generic always, AMD only on measurable relevant benefit; record evidence (`WrapperCandidate.SelectedForIntegration`; `FR-003`, `FR-004`, `SC-001`, `SC-002`).
- [x] T012 [US1] Integrate selected wrapper(s) into `fontes/tools`, `fontes/DiscForge-CHD.csproj`, `fontes/Infrastructure/BundledTools.cs`, `ChdmanSelector.cs`, About/logs; remove Zen 3 restriction for generic path; if both selected reuse `ChdmanSelector` without duplicate detection; update P0.4.2 tests for wrapper resource set/hash (`FR-004`, `FR-005`).
- [x] T013 [US1] Verify wrapper staging integrity, startup execution validation, fallback/error behavior, and remove redundant unsupported wrapper copy from distribution; preserve `v4-compatible` mode on non-Zen3 path (`FR-004`, `FR-005`).

**Checkpoint**: Generic v4 works without Zen 3 restriction; AMD decision evidence-based.

## Phase 4: User Story 2 - Provenance, redistribution and SBOM (Priority: P1)

**Goal**: Complete honest provenance/redistribution materials and local source bundle.

- [x] T014 [P] [US2] Update `THIRD-PARTY.md`, `docs/pt-BR/THIRD-PARTY.md`, `fontes/licenses/MAME-NOTICE.txt`, `BuildTools/ChdMan/README.md`, `BuildTools/ChdV4/README.md`, `fontes/licenses/COMPONENTS.json`, and create CycloneDX-compatible SBOM `fontes/licenses/SBOM.json` with commits/source hashes/flags/toolchain/scripts/binary hashes/licenses/dependencies/open blocker (`ComponentRecord.*`, `SBOMEntry.*`; `FR-006`).
- [x] T015 [US2] Create local future-distribution source bundle under ignored `versions/DEV/redistribution/` with wrapper source/scripts, MAME source fetch instructions/references/hashes, license texts, checksums/README; do not commit large MAME trees; keep compliance status `open-blocked` unless fully evidenced (`FR-006`, `FR-007`, `SC-006`).

## Phase 5: User Story 3 - Permanent categorized test suite (Priority: P1)

**Goal**: Consolidate all 107 prior tests + P0.5 tests into versioned Python runner.

**Independent Test**: `python BuildTools/Tests/run_suite.py` reports categories/status/counts and JSON.

- [x] T016 [US3] Create `BuildTools/Tests/suite/common.py` and `BuildTools/Tests/run_suite.py` central runner with categories (`unit`, `integration`, `security`, `integrity`, `compatibility`, `conversion`, `cpu-selection`, `unicode-staging`, `packaging`, `ui-smoke`), `--categories`, `--exclude`, `--timeout`, `--report`, consistent exit codes 0/1/2, per-test timeout isolation, synthetic fixtures, structured JSON matching `contracts/test-report.schema.json`, safe cleanup and production isolation (`TestResult.*`, `TestSuiteReport.*`; `FR-008`).
- [x] T017 [US3] Port prior 58 application/archive/UI tests into versioned suite modules (synthetic fixtures from `BuildTools/Tests/archive_regression.py`, pinned official SharpCompress fixture downloader/hash cache) and port 49 P0.4.2 tests into versioned categorized tests, preserving all 107 test cases (`TestResult.Id`, `TestResult.Category`, `TestResult.Status`; `FR-008`, `SC-003`).
- [x] T018 [US3] Add P0.5 unit/integration/packaging/component tests to runner (wrapper variants/candidates, provenance/SBOM/licenses/hashes, embedded resources, staging private ACL, quality gate docs, CI workflow static checks) and generate category counts report (`FR-008`, `FR-013`, `FR-015`).

## Phase 6: User Story 4 - Resilience and security hardening (Priority: P1)

**Goal**: Fix proven staging/security/reliability issues and test all failure modes.

- [x] T019 [US4] Harden `fontes/Infrastructure/ToolStaging.cs`: private/exclusive current-user workspace ACL on all roots (especially ProgramData/Public fallbacks), random exclusive names/lock, no link/reparse traversal, stale orphan recovery only for owned workspaces, no 8.3 dependency; add tests for workspace ACL/isolation/cleanup (`StagingWorkspaceRecord.RootKind`, `StagingWorkspaceRecord.Path`, `StagingWorkspaceRecord.PrivateAcl`, `StagingWorkspaceRecord.LockHeld`, `StagingWorkspaceRecord.OrphanRecovered`; `FR-009`, `FR-010`).
- [x] T020 [US4] Make `MainWindow.Preferences.cs` writes atomic through a testable `PreferencesStore` (temp+replace, failure preserves old; concurrency safe) (`FR-011`; `SC-004`).
- [x] T021 [US4] Add Windows Job Object child-process lifecycle in `ToolRunner`/`BundledTools` startup probe to prevent abandoned external processes on abrupt app termination; add stale crawler cleanup for app-owned temp dirs under the existing input lock (`AppProcessRegistry`/`FileSystemPaths`/`Engine`; `FR-012`).
- [x] T022 [US4] Fix `HttpData` redirect handling with manual HTTPS-only redirect validation (no intermediate HTTP leak, max redirects, limit enforcement) and add tested helper (`FR-009`; `SC-004`).
- [x] T023 [P] [US4] Add resilience/security tests for abrupt termination/abandoned process, write failures, controlled disk-full simulation seam, temp recovery, atomic preferences failure/concurrency, staging integrity/private ACL, symlink/junction rejection, interprocess concurrency, unsafe HTTP redirects, original preservation; fix only proven issues (`FR-009`, `FR-010`, `FR-011`, `FR-012`; `SC-004`).

## Phase 7: User Story 5 - GitHub Actions CI and quality gates (Priority: P2)

**Goal**: Versioned CI workflows validated locally; no publishing; quality gates documented.

- [x] T024 [US5] Create `.github/workflows/ci.yml` (and optional split workflows) for Python/PowerShell syntax checks, locked NuGet restore + `dotnet list package --vulnerable` audit, Windows x64 Release build including Launcher/HostPatcher, non-UI suite categories/tests, CHD component/hash/license/SBOM/packaging validation, report artifacts; minimal `permissions`, pinned verifiable action versions, zero publish/push/upload release; separate interactive UI smoke (`CIWorkflow.File`, `CIWorkflow.Permissions`, `CIWorkflow.ActionPins`, `CIWorkflow.PublishingSteps`, `CIWorkflow.RemoteStatus`; `FR-013`, `FR-014`).
- [x] T025 [P] [US5] Add `docs/QUALITY-GATES.md` and `docs/pt-BR/QUALITY-GATES.md` defining mandatory release approval criteria (zero errors, zero untreated relevant warnings, critical tests pass, no open P0/P1, integrity, component compatibility, provenance, licenses, complete verifiable distribution) (`QualityGate.Criterion`, `QualityGate.Evidence`, `QualityGate.Status`; `FR-015`).
- [x] T026 [US5] Validate CI infrastructure locally (workflow YAML/PowerShell/Python syntax, local build/restore/audit/test/component/packaging commands) and record remote CI run pending until push authorization (`FR-014`).

## Phase 8: Polish & Cross-Cutting Concerns

- [x] T027 [P] Generate P0.5 requirements-quality checklist via `/speckit.checklist`, run `/speckit.analyze` and `/speckit.converge`, document clean findings/gaps in `analysis.md`/`convergence.md`; update `context.txt` ≤500 chars (`FR-017`).
- [x] T028 Execute mandatory DEV gate: build Release staging 0 errors/0 relevant warnings, run full suite (incl UI smoke locally), validate staging resources/components/packaging, promote to `versions/DEV/application` with backup preserving `versions/DEV/data`, update/test single `DiscForge CHD DEV` shortcut, confirm no residual processes, production `versions/2.7.0` unchanged, no commit/push/tag/release/version bump (`FR-016`; `SC-007`, `SC-008`).

## Dependencies & Execution Order

- T001-T002 setup; T003-T004 wrapper build/prereq.
- US1 T010-T013; US2 T014-T015 parallel after T004/T012 decision; US3 T016-T018 foundational for all test tasks; US4 T019-T023 can proceed before/alongside tests; US5 T024-T026; polish T027-T028 after all.
- Prior 107 tests must be present in versioned suite before T028.

## Parallel Opportunities

- T010 benchmark script, T014 docs/SBOM, T015 local source bundle, T016 runner scaffolding and T025 quality gates touch distinct files and can proceed in parallel after decisions.
- Security fixes T019-T022 touch distinct modules and can be tested together in T023.

## Implementation Strategy

Build and benchmark wrapper candidates first to decide integration; integrate generic wrapper and optional AMD via central selector; update docs/SBOM/source bundle; build permanent suite and port 107 tests; harden proven security/resilience issues; add CI/quality gates; execute DEV gate and report.
