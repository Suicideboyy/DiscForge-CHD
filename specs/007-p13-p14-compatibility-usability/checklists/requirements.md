# Specification Quality Checklist: P1.3 + P1.4 — Compatibility, Usability and Critical Fixes

**Created**: 2026-12-20 | **Feature**: [spec.md](../spec.md)

- [x] Stop Now is cooperative/non-blocking on the UI thread; only owned processes are terminated asynchronously with bounded wait/escalation; immediate localized logs/stages; clean cleanup preserving originals and verified CHDs; no orphans/partials; restart works.
- [x] Normal window close while converting cancels, cleans up and closes normally with a watchdog; isolated UI close evidence passes.
- [x] Early metadata/covers start during extraction as soon as a bounded partial disc header exposes platform/serial; no second extraction/read; no pipeline blocking; stale events discarded; formats without early serial wait for the proper stage.
- [x] Startup restores a valid saved origin or persisted explicit selection in background without auto-starting conversion; missing paths are reported without erasing preferences; fresh install stays empty; stale analysis is discarded.
- [x] CHD compatibility matrix EN/PT and JSON distinguish tested locally (chdman), documented (official source/docs) and unknown/partial; emulator runtime was not executed; codecs/hunks/binaries unchanged.
- [x] Settings reorganized into General / Conversion / Metadata and covers / Advanced without duplicate/ineffective options; accessibility/help/PT-EN/preferences/maximized layout preserved; no local catalog/covers persisted.
- [x] DEV data residual audit quantifies removed obsolete files/bytes and preserves preferences/logs/reports; prior evidence directory untouched.
- [x] In-app changelog has a single "2.7.0 DEV" entry with exactly 10 user-facing topics in EN and PT-BR and stable 2.7.0 history.
- [x] Tests mock/isolated, non-intrusive, cover cancellation stages, UI cancel/close, early timestamps, startup 0/missing/explicit/642/5000/stale, compatibility docs, settings translation, changelog, residual cleanup.
- [x] No commit/push/merge/tag/release; no changes to master/versions/2.7.0/version 2.7.0; G8/MAME remains external open-blocked.
