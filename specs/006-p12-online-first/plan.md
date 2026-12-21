# Implementation Plan: P1.2 Online-First Identification and Metadata/Covers

**Branch**: `dev` | **Date**: 2026-12-20 | **Spec**: [spec.md](./spec.md) | **Research**: [research.md](./research.md)

## Summary

Replace the old persisted libretro metadata/catalog cache (`BackupGameCatalog` full DAT downloads), persistent `ps2-media-cache.json` database and disk cover cache with:
1. **Local technical identification** via bounded ISO 9660 PVD/root/`SYSTEM.CNF` reading (`BOOT`/`BOOT2`, serial, volume label, media) plus CHD metadata/CUE logic; pipeline no longer owns any online service.
2. **Online-first provider** (`PsxDataCenterProvider` + `OnlineMetadataService`): per-serial page lookup with platform/serial/region validation and bounded table parsing; title search fallback only when no serial is available (regional index pages parsed into a small session-only memory index), with exact title+platform confirmation, explicit approximate flagging and ambiguity candidates; serial 404 never guesses by title.
3. **Covers** (`CoverService`): provider cover URL parsed from validated page, xlenore serial fallback only, never written to disk, bytes validated (HTTPS/allowlist/size/content type/magic/dimensions/completeness).
4. **HTTP transport** (`HttpData`): one shared HttpClient, manual HTTPS redirect validation, host allowlists at service layer, request timeout, cancellation, bounded body read, status classification, Retry-After parsing.
5. **Session cache** (`SessionLruCache`): memory-only bounded entries+bytes, TTL, LRU; positive and negative (not-found only) caches; connection/temporary failures never cached. In-flight request coalescing with caller-cancellation semantics.
6. **UI**: `GamePanel` adds region/savings facts, secondary metadata, attribution, state text, retry button and title search correction; `LookupSession` debounces (300 ms), cancels obsolete requests and rejects stale generations; only selected/current on-demand lookups; MainWindow configures `AutoIdentify`, `Online`, `LoadCovers` checkboxes persisted in schema 2 (additive).
7. **Cleanup**: deleted `GameDatabase.cs`, `BackupGameCatalog.cs`, `GameRecord.cs`, old disk cover service; removed unused Plotly assets/license/COMPONENTS/SBOM entries; no new NuGet packages or CHD binaries.
8. **Tests**: C# `P12Tests` with mock transport/manual clock + Python `suite/test_p12.py` (12 new tests, total 184) covering every section-18 scenario including queues 100/642/1,000/5,000 and offline conversion; modified obsolete seeded-catalog p10 tests to the no-catalog architecture while keeping their manual/conversion assertions.

## Architecture / Files

| File | Responsibility |
|---|---|
| `Services/SerialNormalizer.cs` | Canonical `XXXX-12345` serialization, open 4-letter prefixes, `NormalizeAll`, validation; `MediaFiles.NormalizeSerial` delegates. |
| `Media/SystemClassifier.cs` | `DiscIdentity` + bounded PVD/root/SYSTEM.CNF parsing; preserves `Detect` API and unsafe CUE containment. |
| `Services/GameMetadata.cs` | Query/metadata/result/candidate models, status enum, `TitleNormalizer` (clean filename tags, key, bounded Levenshtein similarity). |
| `Services/PsxDataCenterProvider.cs` | URL builders, HTML charset decode, bounded fields/title/serials/region/media/date/languages/revision/disc/cover parser, regional title index parser. |
| `Infrastructure/HttpData.cs` | `HttpFetchResult`, `HttpFetchException`, `IHttpTransport`, shared manual-redirect HTTPS transport, compatibility `DownloadAsync`. |
| `Services/OnlineRequestExecutor.cs` | Per-host `HostRateLimiter` (spacing, single-flight, Retry-After cooldowns; cancellation while waiting). |
| `Services/SessionCache.cs` | Thread-safe bounded LRU+TTL cache with entry/byte limits and clear. |
| `Services/OnlineMetadataService.cs` | Serial/title lookup flow, cache, in-flight dedupe/coalescing, retries/backoff, status mapping, disposal. |
| `Services/LookupSession.cs` | Debounced generation/cancellation helper for selection-driven UI lookups. |
| `Services/CoverService.cs` | Cover download/cache, host/content/image validation, provider→xlenore serial fallback, `OnlineServices` shared defaults. |
| `Desktop/GamePanel.cs` | Native panel facts/secondary metadata/status/retry/title search/cover async/merge with local facts. |
| `Desktop/MainWindow.*` | 3 option checkboxes, policy construction, UI event wiring/merge; OnlineServices shutdown on close. |
| `Models/GameInfo.cs`, `QueueItem.cs` | Additive local/online metadata fields (JSON compatible). |
| `Processing/ConversionSession*.cs`, `QueueAnalyzer.cs` | Removed `GameDatabase`; local-only identification/preview; preserve pipeline/staging/verification/preemption behavior. |
| `Infrastructure/P12Tests.cs`, `BuildTools/Tests/suite/test_p12.py` | Deterministic self-tests + suite registration. |

## Request/cache rules

- Metadata timeout 4 s; 2 attempts default (initial + one retry) for 5xx/network/timeout; no retry 404/invalid; 429/503 with Retry-After sets host cooldown and returns RateLimited/Unavailable immediately; per-host spacing 300 ms shared default; metadata cache 256 entries/512 KiB/30 min; negative 256 entries/128 KiB/2 min; index cache 6 entries/1 MiB/15 min (parsed compact entries); cover cache 64 entries/8 MiB/30 min; cover negative 128 entries/64 KiB/5 min; cover timeout 8 s, 2 attempts; max cover bytes 4,000,000; max dimension 4096.
- Cache keys are request identity only (serial/platform or title/platform; URL for covers/serial+platform request key) — never paths.
- `OnlineServices` shared transport/limiter/instances are disposed on MainWindow close; CLI probes dispose in `finally`.

## Pipeline guarantees

- `ConversionSession` has no `OnlineMetadataService`/`CoverService`/database field; `PreviewArchiveAsync` only lists archive paths, `Identify`/`ClassifyAndEnrich` use local media/`DiscIdentity`; no extra extraction, no blocking CHDman on network, no change to encoder params/profiles/verification/promotion/original deletion policy/prefetch/cancellation semantics.

## Risks & mitigations

- Provider HTML changes → parser returns null/InvalidResponse; UI shows service unavailable/invalid and retry; no fabricated data; live probe separate.
- Title index pages large (~500 KB) → fetched only when serial absent; parsed entries compact and cached in session with 1 MiB cap; queue analysis never triggers requests.
- UI responsiveness → lookup async, debounce/cancel, generation check, callbacks coalesced by existing dispatcher; panel operations never awaited by conversion.
- G8/MAME license blocker remains external open-blocked; no new binaries.
