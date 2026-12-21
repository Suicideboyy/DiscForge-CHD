# Data Model: Integrated CHDman Variants with Safe CPU Selection

## CpuFacts

| Field | Type | Constraints | Source |
| --- | --- | --- | --- |
| `CpuFacts.Architecture` | string | Non-empty; `x64` required for optimized path; process/OS architecture recorded | `RuntimeInformation` + CPUID availability |
| `CpuFacts.Vendor` | string | 12-char CPUID vendor string; `AuthenticAMD` required for optimized chdman; unknown defaults generic | CPUID leaf 0 |
| `CpuFacts.Family` | uint | Decoded base+extended family; `0x19` required for Zen 3 selection | CPUID leaf 1 |
| `CpuFacts.Model` | uint | Decoded base+extended model; must be in verified Zen 3 whitelist `{0x01,0x21,0x40,0x44,0x50}` | CPUID leaf 1 |
| `CpuFacts.Stepping` | uint | 0..15 | CPUID leaf 1 |
| `CpuFacts.Brand` | string | 48-byte CPUID brand trimmed; empty allowed on unknown CPU | CPUID 0x80000002..4 |
| `CpuFacts.Features` | `CpuFeature` flags | Must include all required Zen 3 feature flags; PKU not required | CPUID leaves 1, 7, 0x80000001, 0x80000008, 0xD:1 |
| `CpuFacts.OsAvxState` | bool | Must be true: OS XSAVE + AVX + AVX2 feature APIs available | `IsProcessorFeaturePresent` 17/39/40 |

Validation: `EvaluateZen3` returns `Compatible=false` plus `MissingFeatures` and reason if any constraint fails. `ResolveChdman` must not select `AmdZen3` unless all constraints pass and probe succeeds.

## ChdmanSelection

| Field | Type | Constraints | Meaning |
| --- | --- | --- | --- |
| `ChdmanSelection.Variant` | enum `AmdZen3`, `GenericX64`, `Custom` | One of three; default on doubt `GenericX64` | Active variant |
| `ChdmanSelection.FileName` | string | Staged filename only; `chdman-amd-zen3.exe` or `chdman-x64.exe` (custom `chdman-custom.exe`) | Executable selected |
| `ChdmanSelection.Reason` | string | Non-empty; includes vendor/family/model or missing feature/OS reason | Log/About reason |
| `ChdmanSelection.FallbackUsed` | bool | true only when optimized selected then startup probe failed before conversion | Fallback state |
| `ChdmanSelection.FallbackDetail` | string | Empty when no fallback; otherwise failure summary | Diagnostics |
| `ChdmanSelection.Version` | string | `0.289` for bundled variants; custom labeled custom | About/log |
| `ChdmanSelection.Commit` | string | `babdfe4c79c631064c0fa7c25fec135add75ad85` for bundled variants | About/log |

State transitions: `DetectCpu` → `SelectChdman` → startup probe (selected variant) → either `ActiveSelection` or optimized probe fails → `Resolve` to `GenericX64` with `FallbackUsed=true` and probe generic; generic probe failure throws, never mutates originals.

## ToolResource

| Field | Type | Constraints |
| --- | --- | --- |
| `ToolResource.Name` | string | `chdman-amd-zen3.exe`, `chdman-x64.exe`, or `chd-v4.exe` |
| `ToolResource.Sha256` | hex string | Pinned 64-char lowercase SHA-256; must equal resource and staged file hash |
| `ToolResource.StagedPath` | string | Inside isolated `BundledTools.Tools`, no reparse points |

## AsciiToolWorkspace

| Field | Type | Constraints |
| --- | --- | --- |
| `AsciiToolWorkspace.Root` | string | Full path must be ASCII-only (`char <= 127`), writable, unique GUID child of ASCII root, no links |
| `AsciiToolWorkspace.InputMap` | map | Original path → staged ASCII path; staged copies preserve bytes, originals never edited |
| `AsciiToolWorkspace.OutputMap` | map | Original path → staged ASCII path; final outputs copied back atomically only after success and hash equality |
| `AsciiToolWorkspace.CueRewrites` | list | Original/staged CUE FILE references; output CUE refers to original output bin filename |

## CompatibilityReport (CHD v4)

| Field | Type | Constraints |
| --- | --- | --- |
| `CompatibilityReport.Compatible` | bool | Evaluated independently via required Zen 3 instruction/OS set |
| `CompatibilityReport.MissingFeatures` | list | Empty iff compatible |
| `CompatibilityReport.Reason` | string | Non-empty; includes future generic wrapper build advice when incompatible |
