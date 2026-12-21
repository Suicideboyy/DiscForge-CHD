# Independent Adversarial Review — Round 2 (P1.0)

**Reviewer**: Fresh independent reviewer session (different from implementer), read-only.
**Date**: 2026-12-19
**Inputs verified**: `specs/003-p10-ui-profiles-modernization/`, `fontes/`, `BuildTools/Tests/`, `versions/DEV/p10/suite-report.json` (158 PASS / 0 FAIL), `versions/DEV/p10/profile-benchmarks.json`, before/after screenshots.
**Verdict at review time**: NOT APPROVED (3 P2 + 3 P3 open).

## Verification of Round 1 findings

- R1-01, R1-02, R1-03, R1-04, R1-05, R1-08, R1-09, R1-10, R1-11: verified corrected.
- R1-06: verified content capacity rule/override tests, but found R2-02 (online catalog hit could bypass content detection/override).
- R1-07: verified progress-mode forwarding, but found R2-01 (non-progress invocations dropped; stderr unbounded).
- R1-12: verified per-size checks and honest 4K clamp, but found R2-04 (4K catch could swallow layout assertion failures).
- R1-13: found R2-03 (artifacts prematurely claimed Round 2 approval / DEV gate / report before execution).
- R1-14: verified legacy manual migration fields; test did not exercise Delete=true (code present).
- R1-15: verified dead code removal except R2-06 residual no-op helper; R2-05 evidence duplication/listing.

## Round 2 findings

| ID | Sev | Area | Evidence / Location | Impact | Correction |
|---|---|---|---|---|---|
| R2-01 | P2 | ToolRunner stdout/stderr | `ToolRunner.cs`: `if (!progress ...) return;` discarded non-progress stdout/stderr; progress stderr had no count bound. `P10Tests` only checked progress=true verify. | `chdman info`/`ValidExisting` failures not forwarded to operational log; unbounded stderr. | Forward bounded (100 lines each) stdout/stderr for both progress=false/true; retain full ProcessResult; test both modes and bound. |
| R2-02 | P2 | Manual override vs catalog | `ConversionSession.Resume.cs` Enrich set `game.Type = hit.Type`; `Encoding.cs` content detection only when `game.Type.Length == 0`, leaving `ambiguousMedia=false`. | Seeded/online catalog CD hit blocks Manual DVD override for ambiguous PS2 ISO; catalog overrides content detection. | Always compute content media for 2048/raw inputs, ignoring provisional catalog Type; mark PS2 2048 ambiguous; test with seeded `ps2-media-cache.json` hit. |
| R2-03 | P2 | Spec Kit / gate evidence | `analysis.md`, `tasks.md`, `context.txt`, `convergence.md` claimed Round 2 approved, DEV/shortcut validated and report present before real execution. | False/premature gate evidence. | Keep Round2/gate/final pending until real execution; write review-round2 actual result; update artifacts only after actual Round3/gate. |
| R2-04 | P3 | 4K assertion swallow | 4K try/catch caught all Shot exceptions and reported simulated success. | Future 4K overflow/overlap failure could be hidden. | Catch only resize, then always snapshot + run overflow/overlap/reachability assertions outside catch. |
| R2-05 | P3 | Evidence cleanliness | `after/` contained spurious extensionless `png` duplicate and 20 PNGs; test suffix list omitted `.maximized-restored.png`. | Inconsistent evidence count. | Delete spurious file, verify 20 PNGs, add `.maximized-restored.png` assertion. |
| R2-06 | P3 | Dead code | `settingsContainersDetached()` empty no-op in Layout. | Maintenance noise. | Remove call and method. |

## Counts at Round 2

- P0: 0, P1: 0, P2: 3, P3: 3 (total 6)

## Corrections applied (pending Round 3 verification and fresh full suite)

R2-01: ToolRunner forwards bounded 100 stdout + 100 stderr lines for both progress modes; ToolStreams tests progress=false and true with bound assertion.
R2-02: ConversionSession always applies content media detection for 2048/raw inputs (catalog title/serial metadata preserved but not Type), PS2 2048 always ambiguous; manual test seeds `ps2-media-cache.json` CD hit and asserts Public DVD override succeeds with `createdvd`.
R2-03: review-round2.md records actual non-approval; artifacts to be finalized only after Round 3 approval and actual gate execution.
R2-04: 4K attempt catches resize only; snapshot/overflow/overlap/reachability assertions always execute.
R2-05: spurious file removed; 20 after PNGs; `.maximized-restored.png` included in test suffix list.
R2-06: no-op helper and call removed.
