# Specification Analysis: P1.1

## Coverage matrix

| Requirement | Artifact / test | Status |
|---|---|---|
| FR-001 startup-limited policy all entry points | `ExtractionMemoryPolicy.ApplyAtStartup` in `Program.Main`, preference load/change, `Engine.Run`; P11Tests policy/log | Met |
| FR-002 RAM-proportional auto + validated manual | P11Tests policy (tiers 0/2/4/8/16/64 GiB, gates 512≥16 GiB, persistence) | Met |
| FR-003 single extractor aggregate budget | 1 extractor + depth-1 prefetch (one extra window ≤ cap); logged strategy; no concurrent CHDman | Met |
| FR-004 bilingual limit message | P11Tests limits (asserts both languages, limit/need numbers, not-corrupt note) | Met |
| FR-005 synthetic matrix + real files | GetP11 fixtures (32/64/128 MiB), official solid/encrypted/multi tests, unicode/truncated/traversal, 2 real files | Met |
| FR-006 streaming/validation/space/cleanup | `ArchiveReader` token plumbing, guarded free-space, P11Tests limits edges, real-file temp check | Met |
| FR-007 BEFORE/AFTER + strategies benchmark | `bench-before.json` (pre-sampler), `bench-after.json`, `bench-strategies.json` | Met (BEFORE metrics limited by pre-fix harness revision; documented) |
| FR-008 large queues/retry/resume | P11Tests queues (100/642/1000/5000 + folder), test_p11 interleaved/pause/resume; verified outputs revalidated before skip | Met |
| FR-009 pause/resume/stop/cancel | `--stop-test`/`--cancel-test`/`p11_archive_pause`/`p11_pause_resume`; reporting-thread failure tracking; cancellation WARN | Met |
| FR-010 integrity/staging/promotion | existing atomic pending→verify→move unchanged; P1.0.1/P1.1 conversion tests + real files | Met |
| FR-011 log quality | P11Tests log (EN/PT counters/profile/engine/pipeline/cancellation), migration INFO | Met |
| FR-012 profiles/CHDman preservation | all prior P1.0 tests pass, no encoder changes | Met |
| FR-013 non-intrusive | all suites/UI tests background/isolated desktop/BELOW_NORMAL; no real 642 run | Met |
| FR-014 Spec Kit + AGENTS + review to 0 | artifacts under `specs/005-*`, AGENTS section added, rounds 1–9 + fixes | Met: P0=P1=P2=0 (Round 8); P3 code fixed and verified (Round 9); docs/context updated; Round 10 docs confirmation |
| FR-015 DEV build/gate/shortcut/prod identity | build_staging + validate_dev gate + evidence regeneration | Met: DEV gate PASS 30/30, suite 172/172, production 2.7.0 intact, `versions/DEV/data` preserved, single shortcut validated isolated/maximized, no orphans |

## Known limitations
- BEFORE benchmark lacks CPU/RAM/temp/cancel fields (harness revision predating the sampler); AFTER and strategy comparison carry full metrics and integrity checks.
- Solid LZMA2 fixture with >64 MiB history is not generatable in-repo (no 7-Zip; py7zr writes non-solid); solid path is covered by official `7Zip.solid.1block.7z` regression and identical decoder code path.
- G8/MAME remains an external open blocker (unchanged).
