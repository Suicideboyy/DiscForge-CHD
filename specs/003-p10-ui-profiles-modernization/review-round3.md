# Independent Adversarial Review — Round 3 (P1.0)

**Reviewer**: Fresh independent reviewer session, read-only.
**Date**: 2026-12-19
**Inputs verified**: `specs/003-p10-ui-profiles-modernization/`, `ToolRunner.cs`, `ConversionSession*.cs`, `QueueAnalyzer.cs`, `EncoderProfiles.cs`, `GameDatabase.cs`, `P10Tests.cs`, `test_p10.py`, `MainWindow.Diagnostics.cs`, `ActivityLog*.cs`, suite report (158 PASS), benchmark (3 runs/10 variants), 9 before + 20 after PNGs.
**Verdict at review time**: NOT APPROVED (1 P2 + 3 P3).

## Verified corrections

- R2-01 ToolRunner forwarding/bounds verified; residual test fragility noted as R3-03.
- R2-02 corrected for non-CHD inputs; residual CHD path found as R3-01.
- R2-03 mostly corrected; residual checklist/analysis wording in R3-02.
- R2-04, R2-05, R2-06 verified corrected.

## Round 3 findings

| ID | Sev | Area | Evidence | Impact | Correction |
|---|---|---|---|---|---|
| R3-01 | P2 | CHD metadata vs catalog | `ConversionSession.Encoding.cs:30-35,51` sets CHD Type from metadata, then `ConversionSession.Resume.cs:70` (`Enrich`) overwrote `game.Type = hit.Type`. | Catalog hit could flip CHD DVD/CD, use wrong encoder or bypass fixed-media mismatch check when ForceMedia equals catalog type. | Only assign `hit.Type` when `game.Type` is empty; add CHD + seeded conflict cache regression (successful createdvd/title + conflicting Manual CD rejected). |
| R3-02 | P3 | Artifacts | `checklists/requirements-quality.md:16-17` marked gate/Round2 completed; `analysis.md` still said final suite pending. | Misleading gate evidence. | Mark checklist items pending until actual Round4/gate; align analysis with actual suite status. |
| R3-03 | P3 | ToolRunner bound test | `P10Tests.ToolStreams` never produced >100 lines; listtemplates reports not asserted. | Cap existed in code but test was vacuous; forwarded listtemplates not checked. | Emit 130 stdout+stderr lines via temporary helper copy, assert exactly 100+100 reports and full ProcessResult; assert listtemplates forwarding. |
| R3-04 | P3 | Documentation consistency | `data-model.md`/`plan.md` said 800 visible entries vs code 600; automation contract had stale screenshot/CLI names. | Doc drift. | Normalize to 600 and update contract to actual CLI/suffixes/report keys. |

## Counts at Round 3

- P0: 0, P1: 0, P2: 1, P3: 3 (total 4)

## Corrections applied (pending Round 4 + 159-test suite)

- R3-01: `Enrich` only copies catalog Type when game.Type is empty; new test `p10_chd_catalog_hit_preserves_media` seeds conflicting CD cache for DVD CHD, asserts `createdvd`, verify, title preserved, and conflicting Manual CD rejected with original unchanged.
- R3-02: checklist gate/review items set pending; analysis updated to real status; final state will be updated after Round4 and gate.
- R3-03: ToolStreams asserts listtemplates forwarding, generates 130+130 lines via temporary copied cmd helper (deleted in finally), asserts exactly 100+100 forwarded reports and complete `out130`/`err130` in ProcessResult.
- R3-04: 800→600 in data-model/plan; automation contract refreshed with current screenshot suffixes, CLI modes, report keys and non-intrusive rules.
