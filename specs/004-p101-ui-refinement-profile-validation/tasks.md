# Tasks: P1.0.1

- [x] T001 Read AGENTS/constitution/P1.0 artifacts; verify dev state, pinned Spec Kit 1.5.1; copy P1.0 screenshots to `versions/DEV/p101/before`; create `specs/004-p101-ui-refinement-profile-validation`.
- [x] T002 Visual system refinement: palette contrast, rounded consistent roles, typography/spacing/icons; custom WrapPanel; top-aligned compact cards.
- [x] T003 Restructure conversion page Grid: top scroll workspace + fixed processing/log; responsive 1/2/3/4-column modes incl ultrawide/simulated 4K; processing/log always visible; cards natural height; medium layout uses only active columns with geometry assertions.
- [x] T004 Processing panel redesign: responsive horizontal actions, modern progress bars, current/total %, speed, elapsed, real ETA; remove vertical void/duplicates.
- [x] T005 Log central refinement: adaptive window-scaled height, resize, maximize/restore, independent scroll, responsive toolbar, dedupe preserving distinct contexts, no-loss autoscroll off, severity colors, background writer failure surfacing, tests.
- [x] T006 Native telemetry charts (CPU/disk/speed/progress history with gaps/single-point handling/accessibility/status); remove WebView2 runtime usage; update telemetry snapshot/report/tests.
- [x] T007 GamePanel refinement: larger proportional cover, improved placeholder, organized facts, no invented/redundant metadata.
- [x] T008 Real-conversion UI test mode on isolated desktop capturing during actual encoding/completed states with real CPU/disk/speed/progress, verify all outputs, extract/SHA-256, internal timeout and Python test.
- [x] T009 Representative 64MB fixture benchmark script (mixed entropy/structured/repeated/per-sector PCM/multitrack CD/minimal ISO9660 DVD), 3 runs, metrics/integrity/comparisons; run and analyze; profile descriptions/recommendation/caveats updated per evidence (`benchmark-analysis.md`).
- [x] T010 Tests for P1.0.1 (layout modes/columns/ultrawide/DPI/log adaptive/maximize/autoscroll/dedupe/native telemetry/real conversion extraction+verify/benchmark current-script quick run) while keeping prior 159 tests passing (163 total); updated prior telemetry assertion honestly.
- [x] T011 Full release build/locked restore zero warnings/errors; full suite 163/163 PASS; independent adversarial review rounds 1–3 until P0=P1=P2=P3=0; all findings fixed.
- [x] T012 DEV gate PASS 30/30 (staging/DEV update preserving DEV data/backup, actual shortcut .lnk isolated maximized/clean exit, production 2.7.0 baseline byte-identical, git HEAD unchanged, no commit/push); Spec Kit artifacts/docs/changelog/TESTS/context ≤500 updated; final report pending owner approval.
