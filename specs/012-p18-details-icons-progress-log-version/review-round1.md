# Adversarial Review — Round 1 (P1.8)

## Scope
Independent review of the P1.8 implementation against the approved request: details window, icon audit, complete-cycle/global progress, log modernization, version 2.8.0 centralization, changelog 2.8.0 DEV, tests and gate preservation.

## Findings
1. **P1 — Progress stage weighting after abort**: cleanup transition originally summed weights of all earlier stages, so cancelling during extraction jumped the current-file bar near 99%. Fixed by tracking incremental `stageBase`, advancing it only on forward stage transitions and never crediting skipped stages when entering cleanup; cancelled entries retain the measured partial fraction.
2. **P2 — Cancelled queue progress reset**: cancelled entry-end caused queue progress to drop to zero for a single-entry run. Fixed by storing `cancelledFraction` and including it in queue progress without counting the entry as completed; cancellation never reads 100%.
3. **P2 — Icon DPI box rounding**: DPI rounding produced fractional physical pixels at 125%. Fixed by returning the physical-pixel-rounded logical box (`ceil(logical*scale)/scale`) and testing 100/125/150/175/200%.
4. **P3 — Changelog UI topic count**: counting bullets over the full changelog returned historical entries too; test now counts the 2.8.0 DEV section only. Not a product defect.
5. **P3 — ProductVersion suffix**: SDK appended source revision to InformationalVersion; fixed by disabling source-revision inclusion so ProductVersion is exactly `2.8.0`.

## Result
All P1–P3 findings fixed with regression coverage (`p18_progress_model_self`, `p18_progress_engine_self`, `p18_details_icons_self`, `p18_ui_details_icons_progress_log`). Re-review in Round 2.
