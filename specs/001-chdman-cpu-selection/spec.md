# Feature Specification: Integrated CHDman Variants with Safe CPU Selection

**Feature Branch**: `001-chdman-cpu-selection`

**Created**: 2026-12-19

**Status**: Draft

**Input**: P0.4.2 — integrate the two P0.4.1 official-source `chdman` variants, select automatically from CPU/OS capabilities, validate safe fallback, preserve CHD v4 behavior, handle Windows Unicode/long paths through safe staging, and update provenance/licensing documentation without changing the application version or production.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Automatic CPU-safe CHDman selection (Priority: P1)

A user on any Windows x64 CPU runs a conversion without choosing a variant. DiscForge inspects the real CPU identity and instruction/OS capabilities, selects the AMD Zen 3 binary only when compatibility is proven, otherwise selects the generic x64 binary, probes startup safely before conversion, and falls back to generic if the optimized binary cannot start.

**Why this priority**: Selecting an incompatible optimized binary would crash conversions or produce illegal-instruction failures. Safe automatic selection is the core feature.

**Independent Test**: Run the selector self-test (`--tool-selection-test`) with simulated compatible AMD Zen 3, incompatible AMD, Intel, unknown, missing-feature, missing-OS-state, and startup-failure probes; confirm selected variant, reason, fallback state, and error handling. On the Ryzen 7 5700X, confirm the real active variant is AMD Zen 3 with no fallback.

**Acceptance Scenarios**:

1. **Given** a simulated AMD Zen 3-compatible CPU with all required instructions and OS AVX state, **When** selection runs, **Then** the AMD Zen 3 binary is chosen with a reason containing vendor, family, and model.
2. **Given** Intel, unknown vendor, non-Zen-3 AMD family/model, missing instruction, or disabled OS state, **When** selection runs, **Then** the generic x64 binary is chosen and a specific reason is recorded.
3. **Given** the optimized binary is selected but its startup probe fails, **When** resolution runs before a conversion, **Then** the generic binary is selected, fallback is recorded, and no conversion starts until the fallback probe succeeds.
4. **Given** a conversion is already running and the selected process fails, **When** the failure occurs, **Then** DiscForge reports the error and preserves files; it does not retry or switch binaries mid-conversion.

---

### User Story 2 - Official bundled variants and integrity (Priority: P1)

The two P0.4.1 candidate binaries replace the old undocumented bundled `chdman.exe` as embedded official components. Both are extracted to the isolated tool cache with pinned SHA-256 verification, both are present in the staged distribution, and no redundant old `chdman.exe` remains in the distribution.

**Why this priority**: Provenance and integrity of native executables are release-safety requirements.

**Independent Test**: Build staging and inspect embedded/published resources; check staged cache contains both variant binaries with pinned SHA-256s and no `chdman.exe`; verify corrupted/incorrect resources are rejected.

**Acceptance Scenarios**:

1. **Given** the embedded resources, **When** tools are staged, **Then** `chdman-amd-zen3.exe`, `chdman-x64.exe`, and `chd-v4.exe` are extracted and each matches its pinned SHA-256.
2. **Given** a previously cached file with wrong bytes, **When** staging runs, **Then** it is replaced/rehashed and an integrity mismatch aborts staging.
3. **Given** the staged application, **Then** it contains both new variants and no old `chdman.exe` resource or file.

---

### User Story 3 - Safe Unicode and long-path handling (Priority: P1)

A user with accented, Asian, emoji, spaced, or long input/output paths can convert PS1/PS2 images and CHD v4/v5 files. DiscForge stages native-tool inputs/outputs to an ASCII-safe temporary workspace when required, verifies/copies outputs back atomically, preserves originals, and works without relying on Windows 8.3 aliases or changing global settings.

**Why this priority**: P0.4.1 proved the native binary rejects direct Unicode paths; the integrated app must remain functional for real folders.

**Independent Test**: Run PS1/PS2 CD/DVD conversion, verify, CHD v4/v5, and cancel/resume tests through input/output folders containing accents, CJK, emoji, spaces, and long path lengths; compare extracted hashes and originals. Confirm no 8.3 alias API is used in staging.

**Acceptance Scenarios**:

1. **Given** Unicode or long paths, **When** conversion runs, **Then** chdman receives only ASCII-safe staged paths, output is verified, copied back with matching SHA-256, and original files are unchanged.
2. **Given** a failure during a staged operation, **When** cleanup runs, **Then** temporary files are removed and no partial final output is published over an original.
3. **Given** Unicode filenames inside a CUE, **When** staged, **Then** FILE references are rewritten to ASCII staged names while track layout metadata is preserved.

---

### User Story 4 - Separate CHD v4 wrapper compatibility (Priority: P2)

The existing `chd-v4.exe` wrapper is preserved unchanged. Its Zen 3 CPU requirements are checked independently from the generic chdman selection. On incompatible CPUs, a clear message blocks v4 execution before conversion and explains that a future generic wrapper build is required; v5 conversion remains available.

**Why this priority**: The generic chdman must not imply the Zen 3-compiled wrapper works on all x64 CPUs.

**Independent Test**: Simulate compatible Zen 3, incompatible AMD, and realistic Intel CPUs in the selection self-test; confirm wrapper check and chdman selection are separate and messages are clear.

**Acceptance Scenarios**:

1. **Given** a CPU that lacks Zen 3 wrapper requirements, **When** v4 compatibility is checked, **Then** result is incompatible with missing features/reason, and `EncoderSettings`/engine rejects legacy mode with a clear error.
2. **Given** a current Zen 3 CPU, **When** legacy v4 conversion runs, **Then** the preserved wrapper works and v4 output is verified.
3. **Given** a generic chdman selection on a CPU that independently satisfies wrapper features (if simulated), **Then** wrapper check is evaluated separately, not inferred from chdman selection.

---

### User Story 5 - Diagnostics, About screen and provenance (Priority: P2)

Conversion logs record selected variant and reason (including fallback). The About screen shows MAME version, source commit, and active variant. Third-party/licensing documentation records both variants, hashes, source, flags, toolchain, scripts, dependencies and licenses, while preserving the open compliance blocker and separately documenting the wrapper's future generic build need.

**Why this priority**: Users and maintainers need traceability and accurate notices.

**Independent Test**: Inspect conversion log for selection line; inspect About page in UI smoke for MAME version/commit/variant; validate documentation files and notice text.

**Acceptance Scenarios**:

1. **Given** a conversion, **When** logs are inspected, **Then** they contain selected variant, reason, and fallback status if used.
2. **Given** the About page, **Then** it displays MAME 0.289, commit `babdfe4c79c631064c0fa7c25fec135add75ad85`, and active variant.
3. **Given** published docs, **Then** THIRD-PARTY.md, docs/pt-BR/THIRD-PARTY.md, MAME-NOTICE.txt, BuildTools/ChdMan/README.md, and the external components manifest document both variants and licenses without declaring full compliance.

### Edge Cases

- AMD Zen 3 model in family 25h not in the verified Zen 3 model list → generic x64.
- AMD Zen 2/Zen 4/unknown model, Intel, or unknown vendor → generic x64.
- Missing AVX2/BMI2/FMA/VAES/SSE4A/CLZERO/etc., missing OS XSAVE/AVX state, or non-x64 process → generic x64.
- Optimized binary fails to start (missing file, Win32 error, illegal instruction, timeout, nonzero probe) → generic fallback before conversion; no mid-conversion retry.
- Generic binary fails startup → clear error; no partial conversion.
- Both profiles present; `chd-v4.exe` incompatible on CPU but modern v5 conversion still works; legacy mode blocked clearly.
- Unicode/accent/CJK/emoji/spaces/long paths; CUE references with Unicode names; output filenames with Unicode; temp staging root with no 8.3 aliases; cleanup after failure; original and output hashes preserved.
- Custom `ChdmanPath` override remains supported without adding a new manual variant selector; bundled default is automatic.
- Existing P0.4 functionality, 58-test behavior, cancellation/resume, DEV isolation and production 2.7.0 remain intact.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The application MUST embed and stage both approved binaries (`chdman-amd-zen3.exe`, SHA-256 `a0ad59...`; `chdman-x64.exe`, SHA-256 `284a40...`) plus the preserved `chd-v4.exe`, and MUST NOT embed a redundant old `chdman.exe`.
- **FR-002**: Staging MUST verify pinned SHA-256 integrity for extracted bundled executables and reject mismatches.
- **FR-003**: CPU detection MUST identify vendor, architecture, family, model, stepping and brand using CPUID/OS APIs; selection MUST use a single testable module.
- **FR-004**: AMD Zen 3 selection MUST require vendor AuthenticAMD, verified Zen 3 family/model, all GCC `-march=znver3` instruction capabilities required by the binaries (including AVX/AVX2, BMI1/2, FMA, F16C, AES/PCLMUL/VAES/VPCLMULQDQ, SHA, SSE4A/ABM/LZCNT/POPCNT/MOVBE/CX16, FSGSBASE, ADX, RDSEED, RDRAND, CLFLUSHOPT/CLWB/CLZERO, MWAITX, PRFCHW, LAHF/SAHF, RDPID, WBNOINVD, XSAVE/XSAVEOPT/XSAVEC/XSAVES) and OS AVX/XSAVE state; PKU excluded only because verified absent from generated code.
- **FR-005**: All other CPUs MUST use the generic x64 binary; doubt defaults to generic; all CHD operations MUST use the selected binary consistently.
- **FR-006**: Selection MUST run a non-destructive startup probe before conversion and fall back to generic on optimized startup failure, logging fallback reason; no automatic retry/switch during an active conversion.
- **FR-007**: Logs MUST record selected variant and reason; About MUST display MAME version, commit and active variant.
- **FR-008**: Native tool inputs/outputs with non-ASCII or long paths MUST be staged through a safe ASCII temporary workspace without depending exclusively on 8.3 aliases or modifying global Windows settings; inputs remain untouched and outputs are verified/copied back safely.
- **FR-009**: CUE staging MUST rewrite FILE references safely and preserve track layout; output CUE references MUST remain valid after copy-back.
- **FR-010**: `chd-v4.exe` compatibility MUST be evaluated separately using its Zen 3 requirements; incompatible CPU legacy mode MUST be blocked with a clear message, while modern modes remain usable; future generic wrapper compilation MUST be documented.
- **FR-011**: Documentation MUST be updated in `THIRD-PARTY.md`, `docs/pt-BR/THIRD-PARTY.md`, `fontes/licenses/MAME-NOTICE.txt`, `BuildTools/ChdMan/README.md`, and the external component manifest, preserving the licensing blocker and source/wrapper obligations.
- **FR-012**: Spec Kit workflow MUST be executed with artifacts under `specs/001-chdman-cpu-selection/`, and `AGENTS.md` MUST record mandatory Spec Kit usage in all phases and a 500-character context limit while preserving existing rules.
- **FR-013**: Application version MUST remain 2.7.0; no commit/push/merge/tag/release; production 2.7.0 untouched; DEV data preserved; single DEV shortcut updated/tested; 58 prior regression tests plus new tests pass.

### Key Entities

- **CpuFacts**: architecture, vendor, family, model, stepping, brand, feature flags, OS AVX/XSAVE state, and missing-feature list.
- **ChdmanSelection**: variant (`AmdZen3`, `GenericX64`, `Custom`), staged executable filename/path, version/commit, reason, fallback flag/detail.
- **AsciiToolWorkspace**: temporary staging root and per-invocation directory mapping input/output paths and cleanup state.
- **ToolResource**: embedded name, pinned SHA-256, staged file path.
- **CompatibilityReport**: compatible flag, missing features, reason, and future generic wrapper recommendation.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: `--tool-selection-test` passes all simulated CPU/fallback cases and reports AMD Zen 3 selected on the Ryzen 7 5700X; zero simulated cases select AMD on Intel/unknown/incompatible/missing-capability CPUs.
- **SC-002**: Staged distribution contains both new variants, no old `chdman.exe`, and every staged binary hash matches pinned SHA-256; integrity mismatch test fails safely.
- **SC-003**: All 58 previous application regression cases pass (updated staged-tool integrity check for the two variants) plus new selection, Unicode, fallback, CHD v4/v5, cancel/resume, and isolation tests pass.
- **SC-004**: Conversions with accents, CJK, emoji, spaces, and long paths round-trip with matching extracted SHA-256 and unchanged originals; staging succeeds without 8.3 alias calls.
- **SC-005**: Incompatible v4 wrapper simulation is blocked with a clear message; Zen 3 wrapper test produces verified CHD v4; modern v5 still works on generic selection simulation.
- **SC-006**: About page and conversion logs contain MAME version/commit/active variant/reason; documentation contains provenance for both variants and preserved compliance blocker.
- **SC-007**: DEV staging build has 0 errors/warnings; DEV install updated with preserved data; shortcut launches/closes; production 2.7.0 hash/count/bytes unchanged; Git has no new commit/push.

## Assumptions

- Existing custom `ChdmanPath` override remains available for backward compatibility, but no new manual variant selector is introduced; empty path uses automatic bundled selection.
- The two P0.4.1 binaries are approved as-is and must not be recompiled; only resource integration/selection/staging code changes.
- The verified Zen 3 model whitelist is restricted to confidently known family 25h Zen 3 models; unknown models fall back to generic by design.
- `chd-v4.exe` is preserved byte-for-byte; its CPU compatibility is evaluated with the same required znver3 instruction/OS checks separately from chdman selection; a future generic wrapper build is explicitly out of implementation scope and documented as pending.
- Staging uses ASCII-safe writable roots (Windows temp/ProgramData/Public candidates) without modifying global Windows settings or relying on 8.3 short names; failure to find one raises a clear error while preserving sources.
- Simulated CPU/fallback tests are distinct from real Ryzen 7 5700X and real wrapper execution tests in the report.
- Spec Kit 1.5.1 integration/scripts are used without updating global Spec Kit or committing changes.
