# Tasks: P1.7 Integrated Module Audit

- [x] T001 Inventory modules M01–M15 and cross-module dependencies; launch independent read-only audits.
- [x] T002 Audit and fix analysis index/extraction issues (sentinel volumes/tracks, analyzer version, scoped removal, bounds/trim, monotonic access, save rollback, probe budget, CUE REM, track order, errors, empty temp, ReadChdInfo cancellation, quadratic dedupe).
- [x] T003 Audit and fix conversion/profile/engine/tool issues (media validation, concurrent run guard, double EndEntryProbe, idempotent pause/stop-file and in-process signal, atomic tool state, hash/probe caching and case-insensitive verification, ProbeStartup timeout drain, session log close, preflight staging destination checks, path restoration, IssueReport cleanup, EmailDraft cleanup, HttpData allowlist/contract).
- [x] T004 Audit and fix UI/logging/metadata/cover issues (async startup prep, event-driven incremental log panel, batched single-open crash log, async copy/export/report, reset-defaults refresh, staged-CHDman focus skip, batch counter reset, cover decode race/duplication, CRC table, unique cover aliases, detail logging, provider 404 cache/size estimate, future-schema backup, preference correction persistence, debounced space probe, logical CPU telemetry, case-insensitive mutex).
- [x] T005 Add regression self-tests (`P17Tests.cs`) and suite tests (`test_p17.py`) for all fixes.
- [x] T006 Run independent adversarial review rounds per module; reopen/fix until P0=P1=P2=P3=0; update convergence and module matrix.
- [x] T007 Generate P1.7 evidence/script under `versions/DEV/p17/` and update DEV gate validator preserving 44 checks + adding 5 checks.
- [x] T008 Build Release app/Launcher/HostPatcher with zero errors/warnings; run full suite (≥233) in background/isolated desktop. (233/233 PASS)
- [x] T009 Run DEV gate: promote staging preserving DEV data, validate single `DiscForge CHD DEV` shortcut, confirm production hashes/checksum, record final gate report. (PASS 49/49)
- [x] T010 Confirm changelog single 2.7.0 DEV 10-topic EN/PT, context ≤500, no version/master/production/Git publish changes; await owner approval. (pending owner approval only)
