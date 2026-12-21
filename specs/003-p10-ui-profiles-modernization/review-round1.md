# Independent Adversarial Review — Round 1 (P1.0)

**Reviewer**: Separate AI reviewer session (fresh context), read-only.
**Date**: 2026-12-19
**Scope**: `specs/003-p10-ui-profiles-modernization/`, `fontes/`, `BuildTools/Tests/`, `versions/DEV/p10/` reports/screenshots.
**Verdict at review time**: NOT APPROVED (suite report showed 154 PASS / 1 FAIL).

| ID | Sev | Area | Evidence / Location | Impact | Required correction |
|---|---|---|---|---|---|
| R1-01 | P1 | Missing-path notice / suite | `suite-report.json` `p10_ui_fresh_restore_missing_paths` failed (`MissingPaths=2/PathNoticeOpen=false`). `BuildFilesCard` reset `pathNotice.IsOpen=false` during `RebuildNavigation` after language switch; final report read live state. | Failing gate and lost missing-path warning after EN/PT switch. | Preserve notice across rebuild, assert after language rebuild, rerun suite. |
| R1-02 | P1 | Explicit queue / CUE tracks | `SetExplicitFilesAsync` enqueued every disc/archive without `SelectDiscInputs`; `AnalyzeFiles` did not exclude CUE-referenced tracks; `ConversionSession` explicit queue processed all `QueueFiles`. | Selecting CUE+BIN duplicates/invalidates entry and can convert track separately. | Canonicalize explicit queue (skip referenced tracks, dedupe track groups) in analyzer/engine/UI; add real conversion test. |
| R1-03 | P2 | Manual state / EN-PT | `BuildCodecChoices` recreated manual checkboxes with defaults on `RebuildNavigation`. | Language switch silently reset/persisted wrong manual codecs. | Preserve codec selections across rebuild and assert EN/PT round trip. |
| R1-04 | P2 | Log efficiency | Synchronous `File.AppendAllText` per entry under lock; per-line dispatcher enqueue; progress lines could flood UI. | Bursts could block UI; burst test only called `ActivityLog` directly. | Background writer thread + coalesced/ bounded dispatcher batching; UI burst test. |
| R1-05 | P2 | Game facts mapping | `GUI_GAME` updated `selectedQueueItem` regardless of active queue index. | CHD size could attach to wrong item; processed non-selected items never updated. | Map GUI_GAME to current queue index; update panel only for selected item; test mapping and selection. |
| R1-06 | P2 | CD/DVD media detection | 400 MiB heuristic misclassified large PS1/CD or small PS2 images. | Wrong createcd/createdvd or invalid PS1 item. | PS1/RAW always CD; PS2 2048 image uses grounded 80-min CD capacity boundary; manual media override; boundary unit tests. |
| R1-07 | P2 | stdout/stderr log capture | `ToolRunner` dropped non-progress stdout/stderr from operational log. | Incomplete diagnostics/export for failures. | Forward bounded stdout and stderr lines to report/log; test real chdman failure. |
| R1-08 | P2 | Mixed batch recommendation | PS2 profile with mixed PS1+PS2 recommended PS1 profile which is also blocked; PS1 profile similarly. | Recommendation led to another incompatibility. | Recommend Manual for mixed PS1+PS2; tests updated. |
| R1-09 | P2 | Queue CHD analysis | `ReadChdInfo` read streams to end before WaitForExit timeout. | Corrupt/hung process could hang analysis. | Concurrent stream reads + WaitForExit timeout + kill tree; corrupt CHD fixture test. |
| R1-10 | P2 | Header reflow | Unclear `bool?` hysteresis branch. | Potential wrong header state near breakpoint. | Explicit `ComputeHeaderCompact(previous,width)` hysteresis and boundary assertions. |
| R1-11 | P2 | High contrast evidence | Self-check compared implementation with itself; no visual/contrast evidence. | Tautological assurance. | Independent expected token map vs live `UISettings`; WCAG palette contrast ratios; non-intrusive simulated high-contrast render, accessibility assertions and screenshot. |
| R1-12 | P2 | Responsive evidence | Not systematically checking overflow/clipping; 4K screenshot simulated without resize attempt. | Visual regressions could pass. | Horizontal overflow + reachability checks at every size/DPI/PT; explicit 4K resize attempt with recorded actual/simulated result. |
| R1-13 | P2 | Spec Kit artifacts | `tasks.md` unchecked; analysis pre-implementation; review/convergence not integrated; count/time mismatch with old staging. | Phase traceability incomplete. | Update all Spec Kit artifacts, reviews, convergence, checklists, context; final 140+new suite report. |
| R1-14 | P3 | Legacy prefs migration | Legacy manual fields not mapped if present. | Possible loss of manual codec/hunk/threads when migrating. | Map optional legacy fields with safe defaults; extend migration test. |
| R1-15 | P3 | Maintenance | Dead code (`Events` false branch, unreachable QueueAnalyzer block) and stale suite title `P0.5`. | Audit noise. | Remove dead code; update suite metadata. |

## Counts at Round 1

- P0: 0
- P1: 2
- P2: 11
- P3: 2

## Corrections applied (pending Round 2 verification)

All 15 findings were addressed in source/tests: path notice preservation and post-rebuild assertion; canonical explicit queue in analyzer/engine/UI plus CUE+BIN conversion test; manual codec preservation across language rebuild; ActivityLog background writer + dispatcher batching + UI burst test; queue-index GUI_GAME mapping + selection test; grounded media capacity rule + boundary self-test; ToolRunner stdout/stderr forwarding + real failure test; mixed-batch Manual recommendation; timeout-safe CHD info + corrupt CHD fixture; explicit header hysteresis helper/checks; independent HC map + WCAG contrast + simulated HC render/screenshot; per-size horizontal overflow/reachability checks + explicit 4K resize attempt; legacy manual prefs mapping; dead-code/suite metadata cleanup; Spec Kit artifacts/checklists/convergence update. A second fresh independent review round is required after the full suite is green.
