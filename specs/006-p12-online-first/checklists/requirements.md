# Specification Quality Checklist: P1.2 Online-First Identification and On-Demand Metadata/Covers

**Created**: 2026-12-20 | **Feature**: [spec.md](../spec.md)

- [x] No local game database/catalog, bundled covers or persistent cover files; architecture is online-first on demand.
- [x] Local technical identification works offline (SYSTEM.CNF BOOT/BOOT2, serial, media, format, size, volume label).
- [x] Provider selection based on verified current capabilities; no invented endpoints or embedded credentials; attribution and limitations documented.
- [x] Serial normalization centralized and open to prefixes, preserving region/revision/disc distinctions and raw/original serial.
- [x] Match hierarchy explicit: exact serial, exact title+platform, approximate flagged; ambiguity never auto-selected; serial 404 no title guessing.
- [x] Session-only memory cache bounded (entries/bytes/TTL/LRU/dedupe/clear), failure non-caching, Retry-After/rate-limit/retry/timeout/cancel rules.
- [x] Privacy/security: minimal query data, no paths/game bytes/hashes/credentials, HTTPS/host/redirect/content/size/image validation, no execution of provider content.
- [x] Conversion pipeline independent from online, no extra extraction, no blocking CHDman, P1.1 behavior preserved.
- [x] UI keeps approved layout, adds clear states/retry/title correction/attribution/settings without catalog or sync screens.
- [x] Tests cover all required scenarios with mocks and queue sizes 100/642/1,000/5,000; live API tests separate and optional.
- [x] Residual P1.1 corrections documented from raw data only; G8/MAME remains external open-blocked.
- [x] No commit/push/merge/tag/release; production 2.7.0 untouched; version kept 2.7.0.
