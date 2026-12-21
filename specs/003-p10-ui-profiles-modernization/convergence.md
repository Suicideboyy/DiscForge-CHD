# Convergence — P1.0

**Feature**: 003-p10-ui-profiles-modernization
**Date**: 2026-12-19

## Round 1 (independent adversarial review)

- Verdict: NOT APPROVED at review time (old suite report 154/155 due R1-01).
- Findings: P0=0, P1=2 (R1-01 missing-path notice lost on rebuild; R1-02 explicit CUE/track queue duplication), P2=11, P3=2.
- Full findings table preserved in `review-round1.md`.

## Corrections applied for every R1 finding

| Finding | Correction | Regression evidence |
|---|---|---|
| R1-01 | Rebuild preserves missing-path notice; smoke asserts notice after EN/PT rebuild; startup state reported | UI restore smoke (`PathNoticeOpen=true`, post-language assertion) |
| R1-02 | Canonical explicit queue: CUE referenced tracks skipped and track groups deduped in analyzer, UI and ConversionSession | `p10_explicit_cue_queue_canonical` (one canonical item, one verified CHD, `Entrada 1 / 1`) |
| R1-03 | Manual codec selections captured before rebuild and restored in recreated checkboxes | UI responsive smoke asserts `cdlz,cdfl` / `lzma,flac` preserved across PT and EN rebuilds |
| R1-04 | Background ActivityLog writer thread; bounded/coalesced Dispatcher drain (progress/game facts coalesced, batch cap 250); shared reader | `p10_log_pipeline_complete_bounded`, non-blocking burst, UI `LogBurst=OK` (500 progress lines coalesced, no log flood) |
| R1-05 | `GUI_GAME` maps by `currentEntryIndex` to queue item; selected-only game panel updates; selected item rebuild shows CHD size | UI smoke `GameFactsMapping=OK` (processed item updated, selected rows isolated, CHD size appears on selection) |
| R1-06 | PS1/RAW/CUE always CD; PS2 2048 uses grounded 80-minute CD capacity; `MediaAmbiguous`; Manual media override forces ambiguous PS2 ISO; compatibility only blocks fixed media mismatches | `p10_media_detection_capacity_edges`, `p10_manual_real_conversion_and_restrictions` (manual DVD override produces verified `createdvd -hs 4096 -c zstd`), compat unit cases |
| R1-07 | ToolRunner forwards non-progress stdout (bounded 100) and stderr lines to report/ActivityLog while keeping complete ProcessResult text | `p10_tool_stdout_stderr_capture` (real chdman failure forwarded as Tool stderr/stdout) |
| R1-08 | Mixed PS1+PS2 recommends Manual for both PS1 and PS2 profiles | `p10_profile_compatibility_matrix`, `p10_queue_compat_profile_manual` |
| R1-09 | `ReadChdInfo` concurrently reads stdout/stderr before WaitForExit timeout; kills tree; corrupt CHD fixture flagged invalid | `p10_queue_detection_cd_dvd` broken.chd invalid; timeout-safe code |
| R1-10 | Explicit `ComputeHeaderCompact(previous,width)` hysteresis + boundary assertions | UI smoke `HeaderReflow=OK` |
| R1-11 | Independent expected token→UIColorType map vs live UISettings, WCAG contrast ratio check, simulated HC render with native button style, accessibility and screenshot | UI smoke `HighContrastMapping=OK`, `PaletteContrast=OK`, `HighContrastSimulated=OK`, `.highcontrast-simulated.png` |
| R1-12 | Horizontal overflow walk (skip collapsed subtrees) + key-control reachability after every size/DPI AND EN/PT rebuild; explicit 4K resize attempt recorded | UI smoke asserts at 1280/1366/1920/2560/4K/DPI/900/620/PT; `Size4K=2580x1460|mode=2` (clamped host) + simulated layout |
| R1-13 | All Spec Kit artifacts updated (tasks/analysis/checklists/reviews/convergence/context); suite metadata P1.0; count reconciled 140 prior + 18 new | `suite-report.json`, artifacts |
| R1-14 | Legacy optional manual fields (Platform/Cd/Dvd/CdHunk/DvdHunk/Threads/ThreadsAuto/Online/Delete) migrated with safe defaults | `p10_profile_persistence_atomic_migration` extended assertions |
| R1-15 | Removed dead Events branch and unreachable QueueAnalyzer block; suite title updated | build zero warnings, source diff |

## Round 2 (independent re-review)

- Verdict: NOT APPROVED (P0=0, P1=0, P2=3, P3=3): R2-01 ToolRunner non-progress forwarding/bounds; R2-02 catalog hit vs content detection/override; R2-03 premature Spec Kit/gate claims; R2-04 4K catch swallowing assertions; R2-05 evidence duplicate/list; R2-06 residual empty helper.
- Full report: `review-round2.md`.

## Round 2 corrections applied

- R2-01: ToolRunner forwards bounded 100 stdout + 100 stderr lines for both progress modes; ToolStreams tests both progress=false/true and bound.
- R2-02: ConversionSession always computes content media for 2048/raw inputs (catalog metadata no longer overrides Type); PS2 2048 marked ambiguous; manual test seeds `ps2-media-cache.json` CD hit and still succeeds with Manual DVD override + `createdvd`.
- R2-03: round 2 recorded accurately; tasks/analysis/context/final claims deferred until real Round 3 approval and DEV gate; removed workspace-relative premature claims.
- R2-04: 4K attempt catches only resize; snapshot/overflow/overlap/reachability assertions always run.
- R2-05: spurious extensionless file removed; 20 clean after PNGs; `.maximized-restored.png` asserted in test.
- R2-06: no-op helper/method removed.

## Round 3 (independent re-review)

- Verdict: NOT APPROVED (P0=0, P1=0, P2=1, P3=3): R3-01 catalog hit overwrote CHD metadata type in `Enrich`; R3-02 checklist/analysis premature; R3-03 ToolRunner cap test vacuous/listtemplates reports unchecked; R3-04 docs 800 vs 600 and stale contract.
- Report: `review-round3.md`.

## Round 3 corrections applied

- R3-01: `Enrich` only uses catalog Type when `game.Type` is empty; new `p10_chd_catalog_hit_preserves_media` regression with conflicting CD cache + DVD CHD verifies createdvd/title/verify and rejects conflicting Manual CD.
- R3-02: checklist/analysis updated to accurate pending state until real Round 4/gate.
- R3-03: ToolStreams now checks listtemplates forwarding and exercises 130 stdout + 130 stderr lines via temp helper copy, asserting 100+100 forwarded and complete ProcessResult; helper removed in finally.
- R3-04: 800→600 in data-model/plan; automation contract updated to current screenshots/CLI/report keys.

## Round 4 (independent re-review)

- Verdict: APPROVED; no findings; P0=P1=P2=P3=0 (`review-round4.md`). Verified R3-01..R3-04 corrected, 159 PASS/0 FAIL suite, benchmark/evidence consistency, honest pending gate state.

## Final DEV gate

- Execution: `python BuildTools/Tests/validate_dev.py --repo .`.
- Result: `DEV_GATE=PASS checks=20 errors=0`; report `versions/DEV/p10/dev-gate-report.json`.
- Evidence: release locked build 584 files/zero warnings; CI component/package/syntax PASS; full suite 159/159 PASS; staging promoted to `versions/DEV/application` with `application.previous` backup; `versions/DEV/data` 228 files unchanged; single `DiscForge CHD DEV` shortcut metadata correct and isolated-desktop startup `StartupCheck=OK | Maximized=True | rc=0`; production `versions/2.7.0` 571 files byte-identical; branch `dev`, HEAD `5e00e669b19b` unchanged; no commit/push/tag/release; version 2.7.0.
- Note: gate script regex/app-path bugs were caught by two dry runs and fixed; the final PASS run executed the corrected script end-to-end after Round 4 approval of product code/tests.
- Final counts: P0=0, P1=0, P2=0, P3=0. Phase converged; awaiting user visual/functional approval.
