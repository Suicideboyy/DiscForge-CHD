# Data Model: P0.5

## WrapperCandidate

| Field | Type | Constraints |
| --- | --- | --- |
| `WrapperCandidate.Profile` | enum `amd-zen3`, `x64` | Exactly two candidates built |
| `WrapperCandidate.File` | string | `chd-v4-amd-zen3.exe` or `chd-v4-x64.exe` |
| `WrapperCandidate.Sha256` | hex64 | Lowercase SHA-256, pinned after build |
| `WrapperCandidate.Bytes` | uint64 | >0; recorded in provenance |
| `WrapperCandidate.Flags` | string | `-O3`, LTO, static + profile arch/tune flags |
| `WrapperCandidate.MameCommit` | string | `babdfe4c79c631064c0fa7c25fec135add75ad85` unless documented fallback a5da980 |
| `WrapperCandidate.SelectedForIntegration` | bool | Generic always true; AMD only on relevant benchmark benefit |

## WrapperBenchmark

| Field | Type | Constraints |
| --- | --- | --- |
| `WrapperBenchmark.BinaryLabel` | string | current, amd-zen3, x64 |
| `WrapperBenchmark.Runs` | int | >=5 measured runs |
| `WrapperBenchmark.WallMedianSeconds` | double | >0; per media/operation |
| `WrapperBenchmark.CpuMedianSeconds` | double | >=0 |
| `WrapperBenchmark.PeakMemoryBytes` | uint64 | peak working set |
| `WrapperBenchmark.ExecutableBytes` | uint64 | >0 |
| `WrapperBenchmark.ChdBytes` | uint64 | output CHD size |
| `WrapperBenchmark.Integrity` | bool | SHA-256/metadata/chdman verify pass |
| `WrapperBenchmark.Media` | list | CD, DVD, multi-track BIN/CUE |

## ComponentRecord / SBOMEntry

| Field | Type | Constraints |
| --- | --- | --- |
| `ComponentRecord.Name` | string | Component/file identifier |
| `ComponentRecord.Version` | string | Exact upstream version/commit |
| `ComponentRecord.Sha256` | hex64 | Binary/source hash where applicable |
| `ComponentRecord.License` | string | Applicable license expression/text references |
| `ComponentRecord.SourceUrl` | string | Official source/reference URL |
| `ComponentRecord.BuildScript` | string | Reproducible script path |
| `ComponentRecord.ComplianceStatus` | string | `open-blocked` until evidence resolves obligations |
| `SBOMEntry.Dependencies` | list | Direct libraries/dependencies |
| `SBOMEntry.EmbeddedResource` | string | Resource name if bundled |

## TestResult / TestSuiteReport

| Field | Type | Constraints |
| --- | --- | --- |
| `TestResult.Id` | string | Stable unique test id |
| `TestResult.Category` | enum | unit/integration/security/integrity/compatibility/conversion/cpu-selection/unicode-staging/packaging/ui-smoke |
| `TestResult.Status` | enum | PASS/FAIL/BLOCKED/NOT RUN/SKIP |
| `TestResult.DurationSeconds` | double | >=0; per-test timeout enforced |
| `TestResult.Detail` | string | Bounded diagnostic detail |
| `TestSuiteReport.ExitCode` | int | 0 pass, 1 test fail, 2 setup/config error |
| `TestSuiteReport.Counts` | map | counts per status and category |

## StagingWorkspaceRecord

| Field | Type | Constraints |
| --- | --- | --- |
| `StagingWorkspaceRecord.RootKind` | string | temp/programdata/public candidate actually used |
| `StagingWorkspaceRecord.Path` | string | ASCII-only, unique, under owned staging root |
| `StagingWorkspaceRecord.PrivateAcl` | bool | True: restrictive current-user/system DACL; verified by test |
| `StagingWorkspaceRecord.LockHeld` | bool | Exclusive lock file prevents cross-process removal |
| `StagingWorkspaceRecord.OrphanRecovered` | bool | Stale unlocked workspaces safely removed on recovery |

## QualityGate / CIValidation

| Field | Type | Constraints |
| --- | --- | --- |
| `QualityGate.Criterion` | string | Mandatory release criterion |
| `QualityGate.Evidence` | string | Command/report/hash reference |
| `QualityGate.Status` | enum | PASS/FAIL/PENDING |
| `CIWorkflow.File` | string | `.github/workflows/*.yml` |
| `CIWorkflow.Permissions` | string | Minimal (e.g. contents: read) |
| `CIWorkflow.ActionPins` | list | Verifiable pinned action refs/SHAs |
| `CIWorkflow.PublishingSteps` | int | MUST equal 0 |
| `CIWorkflow.RemoteStatus` | string | pending (no push allowed) |
