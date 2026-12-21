# Specification Analysis: P1.3 + P1.4

## Coverage matrix

| Requirement | Implementation / evidence | Status |
|---|---|---|
| FR-001 Stop Now non-blocking/clean/restart | Lightweight token callbacks; async process-tree termination/escalation in `ToolRunner`; linked prefetch cancel; cancellable staging/pending copy; cancel/cleanup phases; UI hooks; tests `cancel_extraction/prefetch/encoding/verify/post_verify`, `p13_ui_cancel_responsive_restart` | Met (call 0–1 ms; completion ~12–480 ms) |
| FR-001 window close | `HandleClosingRequest`/`CompleteCloseWhenIdleAsync`; isolated `p13_ui_close_normal_while_running` closes cleanly (~334 ms), no leftovers/partial/output | Met |
| FR-002 early metadata during extraction | 64 KiB partial-disc callback; background `SystemClassifier` probe; early `GUI_GAME` EXTRACTING; generation guard; timestamp test early 337 ms between extraction start and conversion; live screenshot metadata+cover while extraction active; no second extraction | Met |
| FR-003 startup queue restore | `AppPreferences.ExplicitFiles` additive schema 2; `StartStartupQueueRestore` background analysis; missing paths reported without erasing prefs; stale generation discard; explicit precedence; tests empty/missing/explicit/642/5000/changed input; `p10_ui_fresh_restore_missing_paths` PASS | Met |
| FR-004 compatibility matrix/profile caveats | `docs/COMPATIBILITY.md` EN/PT + `compatibility-matrix.json`; official MAME/chdman + libchdr sources; read-only DuckStation 0.1.13207/PCSX2 2.9.226 detection; tested/document/unknown categories; codecs/hunks/binaries unchanged; emulator runtime explicitly not executed | Met (runtime emulator validation documented/blocked by missing authorized bootable test disc) |
| FR-005 Settings/usability/accessibility | Sections General/Conversion/Metadata and covers/Advanced; delete option under Conversion; help/accessible names; translation tests; UI smoke accessibility/responsive/persistence PASS; visual screenshots | Met |
| FR-006 online-first preserved | No local DB/catalog/bundled/persistent covers; metadata/covers on demand only; PSX Data Center primary/xlenore fallback attribution/limitations retained; residual catalogs removed | Met |
| FR-007 DEV data residual audit | Obsolete catalogs/WebView2/stale tool caches removed (217 files, 62,641,868 B); prefs/logs/reports preserved; `residual-cleanup.json` + suite test | Met |
| FR-008 changelog | Single `2.7.0 DEV` entry exactly 10 topics EN/PT; history preserved; `changelog.json` test + `changelog-check.json` | Met |
| FR-009 regression/review/gate | 19 new tests = 203 total; mock/isolated; no live dependency; adversarial rounds 1–6 converged P0=P1=P2=P3=0; Release zero warnings; gate 36/36 PASS with promotion preserving DEV data, shortcut validated isolated/maximized, production 2.7.0 intact, HEAD unchanged, no commit/push | Met |

## Known limitations / external blockers
- No authorized bootable PS1/PS2 homebrew or BIOS is available in the environment and BIOS/commercial games must not be downloaded; emulator runtime validation was not executed. `chdman verify` proves container integrity, not emulator compatibility.
- P1.3 compatibility conclusions for emulators rely on official source/docs (libchdr codecs and readers); older readers/firmware remain Unknown/partial. Zstandard and LZMA caveats are documented in profile descriptions.
- G8/MAME license/provenance redistribution remains externally open-blocked (unchanged).
- Online provider (PSX Data Center/xlenore) terms/rate limits/availability limitations from P1.2 remain documented; suite is deterministic/mocked.
