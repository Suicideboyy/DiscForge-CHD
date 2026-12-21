# Convergence: P1.3 + P1.4 — Compatibility, Usability and Critical Fixes

## Review rounds

| Round | Scope | Totals found | Resolution |
|---|---|---|---|
| 1 | Independent adversarial read-only review (cancellation, early metadata, startup restore) | P0=0, P1=3, P2=8, P3=4 | All fixed; see `review-round1.md` |
| 2 | Verification of Round-1 fixes + residual/new issues | P0=0, P1=0, P2=4, P3=7 | All fixed; see `review-round2.md` |
| 3 | Verification of Round-2 fixes + residual/new issues | P0=0, P1=1, P2=3, P3=11 | All fixed; see `review-round3.md` |
| 4 | Verification of Round-3 fixes + residual/new issues | P0=0, P1=1, P2=6, P3=3 | All fixed; see `review-round4.md` |
| 5 | Verification of Round-4 fixes | P0=0, P1=0, P2=1, P3=1 | Both fixed; see `review-round5.md` |
| 6 | Final confirmation of Round-5 fixes | P0=0, P1=1 (compile-only shadowing), P2=0, P3=0 | Inner catch variable renamed, Release build 0 errors/0 warnings; see `review-round6.md` |

**Final converged result: P0=0, P1=0, P2=0, P3=0 — CONVERGED.**

## Requirements convergence
- **Stop Now / window close:** cooperative/non-blocking UI callbacks, `Engine.PrepareRun` early cancellation, `runActive`/`pausePending` lifecycle, per-invocation Windows job objects plus bounded tree-kill escalation for owned helper processes, cancellable staging/pending/track-group copies, transactional multi-output publish with rollback, bounded prefetch cancellation/cleanup with no deferred work, prompt/cancellable queue analysis, normal close waits for cleanup then exits; originals and verified CHDs preserved, no orphan/temp/partial output, restart verified.
- **Early metadata during extraction:** `ArchiveReader` exposes partial `.iso/.bin/.img` headers at bounded checkpoints plus validated completion callback; RAW2352 partial probing shares the still-open file safely; `ConversionSession` probes asynchronously with per-source cancellation/generation checks, no pipeline wait, no second extraction/read; prefetched archives probe on the background prefetch thread and publish stored early metadata at their turn; live isolated UI screenshot/timestamps show metadata+cover while extraction is active.
- **Startup queue restore:** additive `ExplicitFiles` persistence, background explicit filtering with generation/dirty stale discard and explicit precedence (all-missing never falls back to folder scan), background analysis with canonicalization and analysis cancellation/serialization, no auto-start, missing paths reported without erasing preferences.
- **P1.3 compatibility:** EN/PT matrix + JSON distinguish locally tested chdman evidence, documented official source/docs support and unknown/partial cases; emulator runtime explicitly not executed (no authorized bootable media); profile caveat descriptions retain codecs/hunks/binaries unchanged.
- **P1.4 usability/settings/history:** settings grouped General/Conversion/Metadata and covers/Advanced with accessibility/help/PT-EN preserved; single `2.7.0 DEV` changelog entry with exactly 10 user-facing topics EN/PT and stable history preserved; obsolete DEV catalogs/WebView2/stale tool caches removed (217 files, 62,641,868 bytes freed) preserving preferences/logs/reports and leaving `versions/DEV/p101` untouched.
- **Tests/evidence/gate:** P13 self-tests + suite tests (203 total) cover cancellation stages, UI cancel/restart/close, raw `.bin` + prefetched early metadata, startup empty/missing/explicit/642/5000/stale, queue-analysis cancellation, settings/changelog/profile notes, compatibility docs and evidence; evidence under `versions/DEV/p13-p14/` tied to final source/app hashes. Final Release build (app/Launcher/HostPatcher) 0 errors/0 warnings; full suite PASS; DEV gate PASS promoting staging preserving `versions/DEV/data`; single `DiscForge CHD DEV` shortcut validated isolated/maximized through `.lnk`; production `versions/2.7.0` 571 files intact/checksum verified; Git HEAD unchanged; no commit/push/merge/tag/release; version 2.7.0. G8/MAME remains externally open-blocked; P1.5 not started.
