# Analysis: P1.6.2 Root Causes, Gate Coverage and Validation

## Disk utilization root causes
1. **Repeated content analysis**: `QueueAnalyzer.AnalyzeFolder/AnalyzeFiles` reopened every archive and re-read every disc header/CHD info on every startup/refetch because no persistent technical state existed. Real folder = 642 supported files; each launch repeated ~642 content reads.
2. **7z/solid decompression on selection**: `ArchiveInspector.ProbeSelected` used SharpCompress sequential extraction (`ExtractAllEntries`) for 7z/solid first entries. On real solid 7z archives this read far beyond the ≤512 KiB prefix (measured ~37 MiB in 2 s during a stuck 2.3 GiB Dark Cloud 2 probe), blocking selection and generating sustained disk activity.
3. **Duplicate archive open**: selected probe opened the archive once for `InspectQuick` and again for header probing.
4. **Status/log transparency**: queue analysis set only `activity`, leaving `status.Text` at “Ready to start/Pronto”; no structured reuse/new/modified/removed/identification/online/idle logs.

## Corrections
- Persistent technical `AnalysisIndex` (schema v1, analyzer p162-1, compact short-key JSON, atomic writes, 20k entries/8 MiB bounds, corruption/version recovery, BIN/CUE and multipart volume dependency signatures, no online metadata/covers/catalog).
- Incremental analyzer reuses unchanged entries using metadata only (path+size+mtime UTC + dependencies), analyzes only new/modified files, removes missing references, never writes on pure reuse, never commits canceled/incomplete scans.
- Single-flight `AnalysisIoGate`; scan/probe task awaiting and cancellation; selected-path priority; close cancels and leaves no index/temp file.
- 7z/solid never decompressed for identification (internal names/serials only; marked probed after listing); ZIP/RAR non-solid keep bounded partial header reads; probe opens archive once.
- Unified automatic metadata+cover lookup on any selection with stale cancellation, `forceRefresh` after probe, Retry/Consultar manual only, activity logs and task status (`Analyzing queue…`, `Identifying selected item…`, `Querying online…`, only then `Ready to start`), idle log only when analysis/probe/query/cover are all quiet.
- Real validation: 642 files first analysis contentReads=642 (638 archive opens + 4 `chdman info`), index 642 entries/320,941 bytes; reopen contentReads=0 (0 archive opens, 0 disc headers, 0 `chdman info`), indexReused=642, index signature unchanged (no rewrite), idle read/write = 0 bytes, 5 consecutive live selections identified metadata+cover (no encode, idle I/O 0 bytes), folder metadata snapshot (972 entries) unchanged; synthetic fixtures simulate new/modified/removed (2 changed files read) plus BIN/CUE and multipart volume invalidation.

## DEV gate reduction 37 -> 35 investigation
- Historical P1.5+P1.6 gate: 37 checks. P1.6.1 gate: 35 checks. Tests increased 213 -> 219, so this was validator coverage consolidation, not lost tests.
- Removed in P1.6.1 (7): `p13_cancel_latency_evidence_historical`, `p13_compatibility_matrix_evidence_historical`, `p13_residual_cleanup_evidence_historical`, `p15_adversarial_review_converged`, `p15_ui_smoke_evidence`, `p16_changelog_evidence`, `p16_documentation_consolidated`.
- Added in P1.6.1 (5): `p15_p16_historical_gate_preserved`, `p161_adversarial_review_converged`, `p161_changelog_evidence`, `p161_documentation_consolidated`, `p161_ui_evidence`.
- Net -2. P1.6.2 restores all seven historical checks and adds P1.6.2 real-validation, UI, gate-coverage and review checks, reaching 44 gate checks while preserving historical evidence under `versions/DEV/p15-p16`, `p13-p14`, `p161` and new `p162`.

## Compliance
G8/MAME and cover-source licensing remain external open-blocked; no legal clearance claimed. Production `versions/2.7.0`, DEV data, version 2.7.0 and Git HEAD remain untouched; no commit/push/merge/tag/release.
