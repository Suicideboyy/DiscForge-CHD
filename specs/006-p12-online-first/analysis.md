# Specification Analysis: P1.2

## Coverage matrix

| Requirement | Implementation / evidence | Status |
|---|---|---|
| FR-001 no local game DB/catalog/covers | Deleted `GameDatabase.cs`, `BackupGameCatalog.cs`, `GameRecord.cs`, disk cover writes; `OnlineMetadataService`/`CoverService` no file I/O; test `offline_boundary`, `covers` no-disk assertions; docs/AGENTS updated | Met |
| FR-002 local identification bounded | `SystemClassifier.DetectIdentity`, `DiscIdentity` PVD/root/SYSTEM.CNF/BOOT/BOOT2/serial/volume/media; `QueueAnalyzer`/`ConversionSession`; `identification` test; prior conversion/CUE/CHD tests | Met |
| FR-003 serial normalization | `SerialNormalizer` open 4-letter prefixes, variants, `NormalizeAll`, canonical; `serials` test | Met |
| FR-004 provider selection/attribution | `research.md` comparison; `PsxDataCenterProvider`; xlenore fallback; provider shown in GamePanel; live probes PS2/PS1 | Met (limitations documented) |
| FR-005 query hierarchy/ambiguity | `OnlineMetadataService` serial lookup, title index fallback only when serial absent, exact/approx/ambiguous; `lookup_success`, `title_search` tests | Met |
| FR-006 session cache | `SessionLruCache`, metadata/cover TTL/LRU byte limits, dedupe; `coalesce_cache`, `covers` tests | Met |
| FR-007 HTTP layer | `HttpData` shared transport/manual HTTPS redirects/limits/status/Retry-After; `HostRateLimiter`; `failures` test | Met |
| FR-008 covers | `CoverImageValidator`, `CoverService` async/cancel/fallback/session; provider→xlenore; `covers` test; prior live cover test | Met |
| FR-009 privacy/security | No paths/hashes/bytes sent; host allowlists; no credentials; HTTPS redirect validation; test request URL assertions/no-disk | Met |
| FR-010 conversion independence | `ConversionSession` no online service/database; preview local; `offline_boundary`, `p12_offline_conversion_preserved`, prior conversion suite 172 regression | Met |
| FR-011 UI states/panel | `GamePanel` 8 facts, secondary metadata, attribution, state text, retry/title correction, debounce/cancel/generation, async cover; existing UI smoke passed | Met |
| FR-012 preferences | `AutoIdentify`/`Online`/`LoadCovers` default true, atomic schema 2 additive, legacy migration; `preferences_options` + UI smoke persistence | Met |
| FR-013 test expansion | 12 new tests (total 184), mocks/manual clock, queues 100/642/1000/5000, offline; non-intrusive rules | Met (final gate pending) |
| FR-014 residual P1.1 corrections | `residual-corrections.md`, AGENTS, gate phase P1.2, raw figures | Met |
| FR-015 remove obsolete | Plotly assets/license/COMPONENTS/SBOM removed after no-reference check; no new packages/binaries | Met |
| FR-016 DEV gate/integrity | Release app/Launcher/HostPatcher 0 warnings; full suite 184/184 PASS; regenerated evidence tied to source/app hash; gate P1.2 PASS 30/30; staging promoted preserving 234 DEV data files; single shortcut validated isolated/maximized through `.lnk`; production 2.7.0 571 files byte-identical; Git HEAD unchanged; no commit/push/tag/release | Met |

## Known limitations / external blockers
- PSX Data Center is legacy HTML without documented JSON API/SLA/rate limit or explicit redistribution license; parser fails closed, requests are on demand/spaced/attributed and never persisted/bulk downloaded. Live availability may change; suite uses deterministic mocks; live probes recorded separately.
- Cover art rights belong to publishers/contributors; no covers bundled or stored permanently.
- Title search without serial reads regional list pages (bounded, parsed into session-only compact index); approximate matches are explicitly unconfirmed.
- G8/MAME license/provenance redistribution blocker remains externally open-blocked (unchanged from prior phases).
