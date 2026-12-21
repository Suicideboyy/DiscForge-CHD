# Phase 0 Research: Integrated CHDman Variants with Safe CPU Selection

## R1. GCC `-march=znver3` instruction capabilities

**Decision**: Treat the effective GCC 16.2.0 `-march=znver3` macro/option set as the required CPU feature baseline for the optimized `chdman-amd-zen3.exe` and the preserved `chd-v4.exe` (both built with `-march=znver3 -mtune=znver3`).

`gcc -march=znver3 -dM -E` compared with `-march=x86-64` enabled:
SSE3, SSSE3, SSE4.1, SSE4.2, SSE4A, POPCNT, PCLMUL, AES, VAES, VPCLMULQDQ, FMA, F16C, AVX, AVX2, BMI1, BMI2, ADX, ABM/LZCNT, MOVBE, CX16, LAHF/SAHF, PRFCHW, FSGSBASE, RDRAND, RDSEED, RDPID, SHA, MWAITX, CLFLUSHOPT, CLWB, CLZERO, WBNOINVD, XSAVE/XSAVEOPT/XSAVEC/XSAVES, and PKU macro.

**PKU exception**: The actual Ryzen 7 5700X CPUID leaf 7 ECX bit 3 (PKU) is 0, yet GCC defines `__PKU__` for `znver3`. Disassembly of both optimized binaries (`chdman-amd-zen3.exe`, `chd-v4.exe`) contains no `wrpkru`/`rdpkru` or other PKU instruction; GCC never emits PKU instructions spontaneously without intrinsics. Requirement therefore excludes PKU from runtime requirements while keeping all instructions the compiler can emit for the build. Disassembly also confirmed BMI2/FMA/lzcnt/tzcnt/movbe/RDRAND/RDSEED etc. are present in optimized code.

**OS state**: AVX/AVX2/FMA/F16C require OS XSAVE/YMM state. Detection requires `IsProcessorFeaturePresent(PF_XSAVE_ENABLED=17)`, `PF_AVX_INSTRUCTIONS_AVAILABLE=39`, `PF_AVX2_INSTRUCTIONS_AVAILABLE=40`, plus CPUID `XSAVE`/`OSXSAVE`/`AVX` bits. If OS state is unavailable, generic x64 is selected.

**Alternatives considered**:
- Only checking brand string or vendor: rejected; unsafe and explicitly prohibited.
- Checking only AVX2: rejected; misses BMI2/FMA/VAES/SHA/CLZERO/XSAVE etc. that `znver3` may emit.
- Requiring PKU: rejected; would reject the documented Ryzen 7 5700X even though no PKU instruction is emitted.

## R2. CPU identity and conservative model policy

**Decision**: Use CPUID via .NET `X86Base.CpuId` (verified available in .NET 10) for vendor string, family/model/stepping, brand string, feature bits, extended leaves and XSAVE leaf. Vendor `AuthenticAMD` and family `0x19` (25) are required; only a conservative verified Zen 3 model whitelist is accepted (`0x01` Milan, `0x21` Vermeer, `0x40`/`0x44`/`0x50` Cezanne/Rembrandt-class family 25h models). Current Ryzen 7 5700X reports family 25 (0x19), model 33 (0x21), stepping 2 and passes. Unknown family/model or Intel/unknown vendor chooses generic.

**Rationale**: Satisfies "only when compatibility is proven" and "when in doubt, generic". Family 19h also contains Zen 4 models; whitelisting avoids treating an unknown model as proven Zen 3. False negatives fall back safely to generic.

**Alternatives considered**: WMI `Win32_Processor` names: commercial names/localized and not proof of instructions; rejected. Vendor-only: rejected; would select AMD Zen 2/FX incorrectly.

## R3. Central testable selection and startup fallback

**Decision**: Add `fontes/Infrastructure/ChdmanSelector.cs` with:
- `CpuFacts` + `CpuFeature` flags and `Detect()`.
- `EvaluateZen3(CpuFacts)` returning compatibility/missing list/reason.
- `SelectChdman(CpuFacts)` pure function returning `ChdmanSelection` (AMD Zen 3 vs generic, reason).
- `ResolveChdman(CpuFacts, Func<ChdmanVariant, ProbeResult>)` that probes the selected candidate pre-conversion and returns generic with `FallbackUsed=true` only if the optimized probe fails before any conversion; generic probe failure throws.
- `EvaluateChdV4(CpuFacts)` separate compatibility result using the wrapper's own required Zen 3 instruction/OS set and clear future-generic-wrapper message.

The self-test runs inside the app via `--tool-selection-test <json>` in `ChdmanSelectorTests.cs`; it includes simulated CPU cases and actual hardware detection/staging. Startup probe runs staged executable with `listtemplates` (non-destructive, exit 0, no files) with bounded timeout; probe failure on optimized triggers fallback before `Engine.Run` starts; `ToolRunner` never retries mid-conversion.

**Alternatives considered**: Selecting per operation: rejected; inconsistent and could switch mid-conversion after destructive temp work. Adding user variant dropdown: rejected by requirement.

## R4. Embedded resource integration and integrity

**Decision**: Copy the two approved P0.4.1 candidates into `fontes/tools/` under their exact names, remove `fontes/tools/chdman.exe`, embed both plus existing `chd-v4.exe` in `fontes/DiscForge-CHD.csproj`. `BundledTools.Stage` pins SHA-256 constants, validates resource bytes against pinned hashes before/while writing cache, verifies written file hash, replaces stale/corrupt cache entries, rejects links, and exposes `ResolveChdman`/`ResolveChdV4` for all callers. Custom `ChdmanPath` remains as legacy optional override (`chdman-custom.exe`), without adding manual variant UI.

**Rationale**: Removes redundant old binary, ensures staged distribution contains both, gives integrity proof and no duplicate old exe.

## R5. Unicode/long path staging

**Decision**: Add `fontes/Infrastructure/ToolStaging.cs`. Native commands run directly when all path values and cwd are ASCII and short (<200 chars). Otherwise:
- Resolve a writable ASCII-only root by probing `%TEMP%`, `%ProgramData%\DiscForge CHD\staging`, `%PUBLIC%\DiscForge CHD staging` (never calling `GetShortPathNameW`; no 8.3 dependency, no registry/global setting changes).
- Create a unique ASCII workspace, stage inputs:
  - Copy non-CUE inputs to `in\input.<ext>`.
  - For CUE input, parse `FILE` lines, copy each referenced track to `in\trackNNN.<ext>`, rewrite only `FILE` lines to staged ASCII names, preserve remaining CUE lines/track layout.
- Map outputs to `out\` ASCII paths, run tool with ASCII cwd/paths, verify exit; copy outputs back to original destinations via temp files, compare SHA-256 of staged vs final bytes; rewrite extracted CUE `FILE` reference if staged bin name differs from original; remove workspace in `finally`.
- On any failure, do not publish partial outputs; preserve original inputs and clean temp workspace.
- Staging is invoked inside `ToolRunner.RunAsync`/`RequireSuccessAsync` transparently for both `chdman` variants and `chd-v4.exe` positional args (`-i`, `-o`, `-ob`, positional v4 input/output).
- Tool selection is resolved before building process start info, so every CHD flow (`info`, `ValidExisting`, `extractcd`/`extractdvd`, `createcd`/`createdvd`, `verify`, `chd-v4`) uses the same selected executable.

**Alternatives considered**: 8.3 aliases only: rejected by requirement and disabled systems; copying entire input tree always: rejected performance; RAM staging: rejected by constitution/seekable image constraint.
**Residual limitation**: Neither implementation nor tests will call 8.3 APIs; direct test of "without 8.3" uses Unicode/long paths and asserts no `GetShortPathNameW` P/Invoke exists and staging works via ASCII roots. On a system where all candidate roots contain Unicode and are unwritable, clear error preserves originals.

## R6. CHD v4 wrapper compatibility and future build

**Decision**: Keep `fontes/tools/chd-v4.exe` unchanged byte-for-byte. `ChdmanSelector.EvaluateChdV4` separately checks its required Zen 3 instructions/OS state (same feature baseline, no vendor/model selection assumption). `EncoderSettings.Validate`/`Engine.Run` reject legacy mode when incompatible with a clear message naming missing features/CPU and stating a future generic x64 wrapper build is required; modern v5 still works because bundled chdman may be generic. On current Ryzen 7 5700X compatibility passes and existing v4 conversion tests pass.

## R7. Diagnostics, About, provenance and Spec Kit

**Decision**: Log selection line (variant, executable, MAME version/commit, reason, fallback) via `ConversionSession.Say` and `CrashReporter.Write`; show MAME 0.289, commit, active variant and reason in About. Update THIRD-PARTY.md, docs/pt-BR/THIRD-PARTY.md, MAME-NOTICE.txt, BuildTools/ChdMan/README.md, and an external components manifest (`fontes/licenses/COMPONENTS.json` or existing manifest if present—inspect before deciding) with both variants, source commit, hashes, flags, toolchain, scripts, dependencies, licenses, and open blocker; update BuildTools/ChdV4 README future generic build note. Update AGENTS.md with mandatory Spec Kit all phases and 500-char context limit. Maintain `specs/001-chdman-cpu-selection/` artifacts through specify/clarify/plan/tasks/analyze/implement/converge/checklist.
