# Convergence — P1.6.1

## Review rounds

| Round | Scope | Totals | Resolution |
|---|---|---|---|
| 1 | Independent adversarial implementation review (solid/7z decompression bound, tiny-height clamp, platform fallback, test/translation gaps) | P0=0, P1=2, P2=1, P3=2 | All fixed; see `review-round1.md` |
| 2 | Verification of Round-1 fixes + final check | P0=0, P1=0, P2=0, P3=0 | Converged; see `review-round2.md` |
| 3 | Final verification after full-suite path-as-serial fix (R1-07) | P0=0, P1=0, P2=0, P3=0 | Full suite 219/219 PASS, DEV gate PASS 35/35; converged |

**Final converged result: P0=0, P1=0, P2=0, P3=0 — CONVERGED.**

Final DEV checkpoint: Release app/Launcher/HostPatcher 0 errors/0 warnings; full suite **219/219 PASS**; evidence under `versions/DEV/p161/` (49 manifest files: MAME/cover audits, docs/changelog, P161 isolated UI + 7 screenshots, UI smoke 21 screenshots, functional 64 MB real conversion verified/extracted/SHA-256 with 40 samples and 3 non-blank screenshots); **DEV gate PASS 35/35** (`versions/DEV/p161/dev-gate-report.json`): staging 581 files promoted by full hash preserving 31 DEV data files, single `DiscForge CHD DEV` shortcut validated through `.lnk` isolated/maximized/clean exit, production `versions/2.7.0` 571 files byte-identical + `SHA256.txt`, Git HEAD `5e00e669b19b` unchanged, no commit/push/tag/release; version 2.7.0; G8/MAME and cover-source licensing remain open-blocked externally.

## Requirements convergence
- **Profile simplification:** single dropdown (presets/custom/Manual), no separate custom section, one Save profile button beside selector, compact name dialog with validation, explicit Update/Save as new and confirmed Delete, presets immutable, existing custom profiles preserved, all parameters visible/editable.
- **Pre-conversion identification:** quick folder/queue listing without extraction/online requests proportional to queue; selection immediately performs local archive/header/name identification and online metadata/cover lookup (scripted mock in tests) while idle without encode; rapid switching cancels stale probe/lookup; title/platform/region fallback, approximate unconfirmed, internal-name serials, CUE/RAW and offline verified; conversion media-content confirmation retained.
- **Compression layout:** internal scroll + adaptive/resizable height, compact spacing/summary, persisted Show/Hide toggle, collapsed keeps selector/Save profile/summary/delete, state persisted/restored, no overlap/clipping at required sizes/DPI; processing/log preserved.
- **Tests/evidence/gate:** P161 self-tests (archive probe incl. 7z/byte-cap, region fallback, layout preferences) + isolated UI tests (idle identification/cover/rapid switch/offline/profiles/layout/startup collapse) + docs/evidence checks; evidence under `versions/DEV/p161/`; DEV gate updated; full suite/gate and promotion recorded in final Delivery (see gate report).
