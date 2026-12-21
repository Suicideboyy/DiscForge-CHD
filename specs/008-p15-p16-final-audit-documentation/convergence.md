# Convergence: P1.5 + P1.6 — Final Technical Audit, Documentation and Conformance

## Review rounds

| Round | Scope | Totals found | Resolution |
|---|---|---|---|
| 1 | Implementation adversarial review (UI thread safety, archive path hardening, evidence isolation, viewer ESC/decode, benchmark no-rerun, docs markers, custom names, cover lookup, settings lock) | P0=0, P1=2, P2=4, P3=4 | All fixed; see `review-round1.md` |
| 2 | Verification of Round 1 fixes + residual/new issues (viewer decode/ESC, cover lookup, run lock, corrected preference persistence, custom cap/reserved, evidence manifest, compliance wording) | P0=0, P1=0, P2=5, P3=5 | All fixed; see `review-round2.md` |
| 3 | Independent focused read-only review after Round 2 | P0=0, P1=1, P2=4, P3=1 | All fixed; see `review-round3.md` |
| 4 | Re-verification of Round 3 fixes + full suite/UI/gate rerun | P0=0, P1=0, P2=0, P3=0 | No open findings; converged |

**Final converged result: P0=0, P1=0, P2=0, P3=0 — CONVERGED.**

## Requirements convergence
- **Cover saving:** off by default/persisted; memory-only session provider populated by GamePanel; no duplicate downloads/engine online access; atomic no-overwrite same-base `.jpg`/`.png` after verified promotion; success/failure logged; unavailable/invalid never interrupts conversion.
- **Cover viewer:** owned modeless foreground window; 100% original decoded image (no enlargement), scroll and fit-only downscale, ESC/Close, loaded metadata only/no private paths or new queries; conversion unaffected.
- **Profiles/UI:** scrollable menu retaining six presets; always-visible effective settings with PS2 CD/DVD distinction; preset edit switches to Manual without overwriting; validated custom profiles create/update/delete/persist/reselect in existing preferences; no database.
- **Delete originals:** main-panel control with explicit confirmation, removed Settings duplicate, default off, promotion/verification-only deletion protections preserved, custom profiles independent.
- **Performance/CHDman:** single-origin threads/memory/CHDman selection/custom path; auto/AMD/generic preference, compatible auto AMD, forced generic, incompatible only generic + reason, startup revalidation/persisted safe fallback, CPUID/OS AVX preserved; MAME/active/reason shown.
- **Effective log:** global + distinct per-entry CD/DVD configuration with all required fields; EN/PT localized; no duplicate/sensitive data.
- **P1.5 audit/P1.6 docs/conformance:** cross-thread UI access, archive path hardening, preference retry, bounded operations and test gaps fixed; EN/PT docs consolidated; MAME binary/source/key-hash/scripts/flags/legacy audit + source offer draft; THIRD-PARTY/COMPONENTS/SBOM/cover terms updated; G8/MAME and cover licensing remain explicit external open-blocked items; no new benchmarks.
- **Changelog/tests/gate:** single 2.7.0 DEV entry exactly 10 updated topics EN/PT, stable history preserved; P15 tests + existing regressions = **213/213 PASS** (background/isolated desktop; historical benchmark artifact validated without rerun); evidence under `versions/DEV/p15-p16/` (42 manifest files; MAME audit verified; cover-source audit open-blocked; docs consolidated; changelog 2×10 topics; 21 smoke screenshots; functional 64 MB real conversion verified/extracted with 41 samples and 3 non-blank screenshots); **DEV gate PASS 37/37** (`versions/DEV/p15-p16/dev-gate-report.json`): Release app/Launcher/HostPatcher 0 errors/0 warnings; staging 581 files promoted by full hash preserving 27 DEV data files; single `DiscForge CHD DEV` shortcut validated through `.lnk` isolated/maximized/clean exit; production `versions/2.7.0` 571 files byte-identical and `SHA256.txt` verified; Git HEAD `5e00e669b19b` unchanged; no commit/push/tag/release; version 2.7.0; G8/MAME and cover-source licensing remain explicit external open-blocked items.
