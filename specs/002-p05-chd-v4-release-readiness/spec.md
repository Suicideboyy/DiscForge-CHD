# Feature Specification: P0.5 CHD v4 Compatibility, Redistribution Materials and Permanent Test/CI Infrastructure

**Feature Branch**: `002-p05-chd-v4-release-readiness`

**Created**: 2026-12-19

**Status**: Draft

**Input**: P0.5 — compile generic AMD Zen 3/x64 CHD v4 wrapper candidates from `BuildTools/ChdV4/main.cpp` using the isolated P0.4.1 toolchain, benchmark and integrate the generic variant (AMD Zen 3 only if demonstrably relevant), complete provenance/SBOM/local redistribution materials, consolidate the 107 existing tests into a categorized versioned Python suite, add resilience/security tests and fixes, add GitHub Actions CI workflows, define quality gates and execute the mandatory DEV gate while preserving production 2.7.0 and making no commits/pushes/releases.

**Reuse**: Selection and staging foundations from `specs/001-chdman-cpu-selection/spec.md` remain authoritative where this specification does not override them.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - CHD v4 works across x64 CPUs (Priority: P1)

A user on Intel, older AMD, unknown x64 or Zen 3 CPU can use legacy CHD v4 compatibility mode. A generic x64 `chd-v4` wrapper is integrated and automatically selected without CPU restrictions; an AMD Zen 3 wrapper candidate is added only if benchmarks prove a relevant benefit and, if integrated, reuses the existing centralized CPU capability/selection module instead of duplicating detection.

**Why this priority**: The preserved Zen 3 wrapper blocks legacy compatibility on most x64 machines, contradicting the component's purpose.

**Independent Test**: Build both wrapper candidates against MAME `babdfe4c79c631064c0fa7c25fec135add75ad85` (or document/prove why `a5da980efd1d1143934e322e547b6164edc867e8` is required), benchmark versus the current wrapper (wall/CPU/RAM/executable size/CHD size/integrity/CD/DVD/multi-track/metadata/chdman verify), and validate generic wrapper on real/simulated non-Zen3 selection paths plus Zen 3 legacy conversion.

**Acceptance Scenarios**:

1. **Given** the P0.5 toolchain/build scripts, **When** wrapper candidates are built, **Then** `chd-v4-amd-zen3.exe` (`-march=znver3 -mtune=znver3 -O3` + LTO) and `chd-v4-x64.exe` (`-march=x86-64 -mtune=generic -O3` + LTO) coexist as reproducible candidates with recorded hashes/flags/commit.
2. **Given** a non-Zen3 or unknown x64 CPU, **When** legacy CHD v4 mode is used, **Then** the generic wrapper runs without Zen 3 restrictions and produces verified v4 CD/DVD/multi-track output preserving metadata and hashes.
3. **Given** benchmark results, **When** choosing integration, **Then** the generic wrapper is always integrated; the AMD Zen 3 wrapper is integrated only with measurable relevant benefit, reusing `ChdmanSelector` CPU logic.
4. **Given** the final bundle, **Then** all embedded CHD binaries have pinned SHA-256 integrity checks and no old unsupported wrapper remains as a redundant copy.

---

### User Story 2 - Redistribution and provenance package (Priority: P1)

Maintainers have complete, honest provenance and redistribution materials for every distributed CHD component: corresponding source deliverables/references, exact commits, reproducible scripts, flags, hashes, licenses/notices, `COMPONENTS.json`, and an SBOM. Large upstream source trees are not committed; a local prepared source-bundle directory is created for future distribution. Compliance status stays evidence-based and not prematurely declared complete.

**Why this priority**: Redistribution of GPL/third-party-linked binaries requires traceable source and notices before release.

**Independent Test**: Inspect updated docs/licenses/manifest/SBOM/local source bundle; verify hashes match embedded and staged binaries; verify source/binary pairing and license texts; validate scripts/commands.

**Acceptance Scenarios**:

1. **Given** updated components, **When** provenance artifacts are inspected, **Then** THIRD-PARTY docs, MAME notice, Components manifest, SBOM and wrapper/chdman READMEs record source commits, flags, toolchain, hashes, dependencies, licenses and wrapper/source details.
2. **Given** future distribution needs, **When** local redistribution bundle is produced, **Then** it contains the application wrapper source, patched/unchanged source pointers, build scripts, exact MAME source references/archive hashes, license texts and instructions without versioning the large MAME tree in Git.
3. **Given** incomplete license/source-offer evidence, **Then** documentation keeps the blocker open and does not claim full compliance.

---

### User Story 3 - Permanent categorized test suite (Priority: P1)

Developers run one reproducible Python test runner covering the previous 107 tests plus new P0.5 tests, organized by categories, with category selection, per-test timeouts, synthetic fixtures, structured reports, consistent exit codes, safe cleanup and production isolation.

**Why this priority**: Future releases require repeatable verification instead of ad-hoc temporary scripts.

**Independent Test**: Run `python BuildTools/Tests/run_suite.py` with category filters and report output; verify counts, PASS/FAIL/BLOCKED/NOT RUN statuses, timeouts, cleanup and independent operation from production.

**Acceptance Scenarios**:

1. **Given** the staged DEV app and test fixtures, **When** the full non-UI suite runs, **Then** all prior 58 tests and all 49 P0.4.2 tests are represented and pass, plus new wrapper/security/resilience/packaging tests, with category counts in a structured report.
2. **Given** category filters and JSON report path, **When** the runner executes, **Then** selected categories run with individual timeouts, exit codes are consistent (0 pass, 1 test failure, 2 configuration/setup error) and outputs are cleaned safely.
3. **Given** no GUI desktop in CI, **When** UI smoke is excluded from CI executable job, **Then** the runner marks it NOT RUN in CI report while local DEV gate runs it separately.

---

### User Story 4 - Resilience and security hardening (Priority: P1)

The application and test runner protect originals and sensitive workspaces against abrupt process termination, abandoned children, write failures, disk-full simulation, temp/staging abuse, symlink/junction attacks, concurrent processes, unsafe HTTP redirects and non-private staging roots.

**Why this priority**: CHD tools process large user files through temporary workspaces; reliability/security gaps risk data loss or cross-user exposure.

**Independent Test**: Run resilience/security tests for abrupt termination, abandoned external processes, write failure handling, controlled insufficient-space simulation, temporary recovery, atomic preferences, private staging ACLs/roots, concurrency, symlinks/junctions, redirect blocking and original preservation.

**Acceptance Scenarios**:

1. **Given** abrupt termination or an abandoned native process, **When** recovery/cleanup runs, **Then** no lingering app-owned processes remain and original inputs are untouched; orphaned temp/staging workspaces are safely recoverable/cleaned without deleting unrelated files.
2. **Given** Unicode/long paths requiring staging, **When** the workspace is created under `%TEMP%`, ProgramData or Public candidates, **Then** the workspace is private/exclusive to the current user, not dependent on 8.3 aliases, and rejects links/junctions; unsafe roots are not used without restrictive permissions.
3. **Given** a preference save failure or concurrent access, **When** preferences are written, **Then** writes are atomic and a valid old/new file remains (no truncated JSON); write failure preserves prior preferences and reports an error.
4. **Given** unsafe HTTP redirects (non-HTTPS), **Then** downloads are blocked and limits are enforced; symlink/junction archives and paths are rejected before writes; original files remain unchanged on all failures.

---

### User Story 5 - GitHub Actions CI and quality gates (Priority: P2)

Versioned CI workflows perform syntax checks (Python/PowerShell), locked NuGet restore/audit, Windows x64 Release build including Launcher/HostPatcher, non-interactive automated tests, CHD component/hash/license/packaging validation and structured reports with minimal permissions and verifiable action versions; publishing is never automatic.

**Why this priority**: CI prevents regressions and makes release gates objective; remote execution stays pending until authorization.

**Independent Test**: Validate workflow YAML/syntax locally, run a local CI-equivalent command sequence, verify no push/publication occurs, and record remote run as pending.

**Acceptance Scenarios**:

1. **Given** workflow files, **When** validated locally, **Then** YAML/Python/PowerShell syntax checks pass, permissions are minimal, action references are pinned/verifiable, and no publish/upload-release/push step exists.
2. **Given** CI script/commands, **When** executed locally against staging, **Then** locked restore, build, component validation, packaging verification and report generation succeed; interactive UI smoke is separated as non-CI/local-only.
3. **Given** P0.5 quality gate documentation, **Then** it lists mandatory release criteria: zero build errors, zero untreated relevant warnings, critical tests pass, no open P0/P1, file integrity, external component compatibility, documented provenance, applicable licenses included, complete verifiable distribution.

---

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Build two CHD v4 wrapper candidates from `BuildTools/ChdV4/main.cpp` using isolated P0.4.1 MSYS2 UCRT64/GCC 16.2.0 toolchain and MAME `babdfe4c79c631064c0fa7c25fec135add75ad85` libraries/source; if compatibility fails, document and use `a5da980efd1d1143934e322e547b6164edc867e8` justification. Record exact flags, hashes, dependencies, reproducible scripts.
- **FR-002**: Wrapper flags must include `-O3`, LTO, static linking and respectively `-march=znver3 -mtune=znver3` vs `-march=x86-64 -mtune=generic`; no source patch unless proven necessary and documented.
- **FR-003**: Benchmark current wrapper vs both candidates with at least 5 runs/medians measuring conversion time, CPU, peak memory, executable size, CHD size, CD/DVD, multi-track BIN/CUE, metadata, SHA-256 integrity and `chdman verify`; local machine scope only.
- **FR-004**: Integrate the generic x64 wrapper as the compatibility baseline; integrate AMD Zen 3 wrapper only if benchmarks show relevant benefit. If both integrated, reuse centralized `ChdmanSelector` detection/selection, no duplicate CPUID logic. Remove Zen 3 block for generic path; update About/logs/tests/docs.
- **FR-005**: Pin SHA-256 integrity for every embedded wrapper/chdman resource and extracted cache file; reject mismatches; no redundant old wrapper copy in distribution.
- **FR-006**: Complete provenance/redistribution docs: `THIRD-PARTY.md`, `docs/pt-BR/THIRD-PARTY.md`, `MAME-NOTICE.txt`, `BuildTools/ChdMan/README.md`, `BuildTools/ChdV4/README.md`, `COMPONENTS.json`, new SBOM (CycloneDX-compatible JSON), exact commits/patches/toolchain/flags/hashes/licenses/notices/source references; keep compliance blocker open unless evidence fully satisfies obligations.
- **FR-007**: Prepare a local future-distribution source bundle under `versions/DEV/` (ignored) containing wrapper source, build scripts, exact MAME source archive references/hashes or fetch script, license texts and instructions; do not commit large third-party source trees.
- **FR-008**: Create versioned permanent Python test suite under `BuildTools/Tests/` consolidating prior 107 tests and P0.5 additions, categorized as unit, integration, security, integrity, compatibility, conversion, cpu-selection, unicode-staging, packaging, ui-smoke; centralized runner supports category selection, per-test timeout, synthetic fixtures, JSON structured reports, statuses PASS/FAIL/BLOCKED/NOT RUN, consistent exit codes, safe cleanup, production independence.
- **FR-009**: Add resilience tests and fix proven issues only: abrupt termination, abandoned external processes, write failures, controlled disk-full simulation, temp recovery, atomic preference writes, ASCII staging integrity, interprocess concurrency, workspace permissions/isolation, symlink/junction rejection, unsafe HTTP redirect blocking, original preservation in any failure.
- **FR-010**: Review/secure staging roots `%TEMP%`, ProgramData and Public: prefer private user temp; any fallback workspace must be private/exclusive to current user (restrictive ACL), random/exclusive, no third-party file exposure, no 8.3/global setting dependency; verify with tests.
- **FR-011**: Fix atomic preference persistence (`MainWindow.Preferences.cs`) to write temp+replace and handle failures without truncating existing preferences; test concurrency/failure.
- **FR-012**: Ensure external process lifecycle protects against abandoned child processes; cancellation/abrupt app termination cleans app-owned processes/workspaces or provides safe recovery; original files preserved.
- **FR-013**: GitHub Actions workflows under `.github/workflows/` validate Python/PowerShell syntax, locked NuGet restore, dependency audit, Windows x64 Release build including Launcher/HostPatcher, non-UI automated tests, CHD component validation, packaging/hash/license checks, report artifacts; minimal `permissions`, pinned verifiable action versions, no auto publish/push/upload release; separate interactive UI smoke.
- **FR-014**: Validate CI infrastructure locally (syntax, build, tests, scripts); record remote CI run as pending until authorization; no push.
- **FR-015**: Define/document mandatory quality gates for future release approval covering zero errors, zero untreated relevant warnings, critical tests pass, no open P0/P1, file integrity, component compatibility, provenance, licenses, complete verifiable distribution.
- **FR-016**: Execute mandatory DEV gate: full Release build staging 0 warnings/errors, run regression suites, validate staging contents/resources, promote to `versions/DEV/application` preserving previous backup during validation, preserve `versions/DEV/data`, update/test single `DiscForge CHD DEV` shortcut, confirm no residual processes, preserve production 2.7.0 byte-for-byte, no Publish.ps1 -RC/-Stable.
- **FR-017**: Execute full Spec Kit 1.5.1 flow with maintained artifacts under `specs/002-p05-chd-v4-release-readiness/` referencing P0.4.2 specs without unnecessary duplication; context.txt ≤500 chars; keep AGENTS rules.
- **FR-018**: No commit, push, merge, tag, release, app version change, out-of-scope dependency updates or global tool installs; Python prioritized for automation; preserve previous deliverables.

### Key Entities

- **WrapperCandidate**: profile, file, SHA-256, bytes, flags, MAME commit, source hash, benchmark metrics, selected-for-integration bool.
- **ChdV4Selection**: active wrapper variant/path, generic fallback/selection reason, wrapper compatibility report.
- **ComponentManifest/SBOM**: component id, hashes, version/commit, license, dependency/source locations, embedded resource names.
- **TestDefinition/TestResult**: id, category, description, timeout, status PASS/FAIL/BLOCKED/NOT RUN/SKIP, detail, duration.
- **StagingWorkspace**: root kind, path, ACL privacy state, unique id, cleanup/recovery policy.
- **QualityGate/CIReport**: gate criterion, evidence, status; workflow/toolchain/action versions; local vs remote CI status.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Both wrapper candidates build or documented fallback commit justification; each has recorded SHA-256/bytes/flags; generic wrapper is integrated and legacy v4 works without Zen 3 requirement; AMD integration decision is justified by benchmark evidence.
- **SC-002**: Benchmark table from ≥5 runs reports conversion/CPU/RAM/exe size/CHD size/integrity/CD/DVD/multi-track/metadata/verify; all integrity checks pass; local hardware only.
- **SC-003**: Versioned test suite reports ≥107 prior tests as PASS plus P0.5 tests; category counts and PASS/FAIL/BLOCKED/NOT RUN totals are generated; runner supports category filters/timeouts/JSON/exit codes and cleans up.
- **SC-004**: Resilience/security cases pass: abrupt termination/abandoned process leaves no app-owned leftovers and originals intact; write failures/disk-full simulation preserve originals/preferences; atomic prefs valid under failure/concurrency; staging workspaces private/exclusive and reject symlinks/junctions; unsafe HTTP redirects blocked.
- **SC-005**: CI workflows exist and pass local syntax/static checks; locked restore/build/test/component/packaging validation commands succeed locally; no publish/push steps; remote run explicitly recorded as pending.
- **SC-006**: Provenance docs, COMPONENTS.json, SBOM and local distribution source bundle are present/consistent with embedded hashes and license texts; compliance blocker status remains accurate (open unless fully proven).
- **SC-007**: DEV staging build 0 errors/0 relevant warnings; DEV application updated, data preserved, single shortcut launches/closes with no residual process; production 2.7.0 files/hashes unchanged; no git commit/push/tag/release; version 2.7.0.
- **SC-008**: Quality-gate document is actionable and verified against P0.5 evidence.

## Assumptions

- The P0.4.1 isolated MSYS2 UCRT64 toolchain and MAME `babdfe4` source trees/libraries remain available under the temp workspace for reproducible builds; no global installs occur.
- If `BuildTools/ChdV4/main.cpp` compiles unchanged against `babdfe4`, no patch is introduced; if not, the previous `a5da980` MAME reference may be retained with documented incompatibility justification.
- Generic x64 wrapper is required; AMD Zen 3 wrapper integration depends on measured relevant benefit and will reuse existing `ChdmanSelector` CPU logic if integrated.
- Test runner may download pinned official SharpCompress fixtures for the 12 legacy official archive tests when not cached, verifying expected SHA-256; no game or personal files are included. Network-unavailable optional fixtures may report BLOCKED rather than false PASS.
- CI remote execution cannot occur because pushing/running workflows is prohibited in this phase; local validation is the gate and remote run remains pending.
- No application version change, no Publish.ps1, and no commit/push/release.
