# Data Model: P1.2

## Local / online game facts (`GameInfo`, `QueueItem`)
- Local: `Title`, `Serial`, `OriginalSerial`, `System` (PS1/PS2), `Type` (CD/DVD), `SourceFormat`, `SourceSize`, `CurrentFormat`, `CurrentSize`, `VolumeLabel`, `Detection`, `Status`, `Detail`.
- Online additive: `Region`, `ReleaseDate`, `Year`, `Developer`, `Publisher`, `Languages`, `Revision`, `DiscNumber`, `Genre`, `MetadataProvider`, `MetadataUrl`, `MetadataConfidence`, `MetadataStatus`, `CoverProvider`, `CoverUrl`, `CoverStatus`.
- `QueueItem` adds `OriginalSerial`, `VolumeLabel` alongside existing local fields.

## Query/result
- `GameQuery(Serial, Platform, Title)`: sanitized query only; platform must be PS1/PS2; serial normalized; title cleaned.
- `GameMetadata`: title, serial, platform, region, media type, release date/year, languages, revision, disc number, developer, publisher, genre, cover URL, provider/source URL, confidence (`serial`/`title`/`approximate`), volume label.
- `LookupResult`: status enum (`Identified`, `IdentifiedTitle`, `Approximate`, `Ambiguous`, `NotFound`, `Offline`, `Timeout`, `RateLimited`, `Unavailable`, `InvalidResponse`, `Disabled`, `Cancelled`), metadata, candidates (title/serial/region/URL), detail, RetryAfter, FromCache.
- `LookupCandidate`: ambiguous/search candidates only (not persisted).

## Cache
- `SessionLruCache<TKey,TValue>`: dictionary + linked list order, per-entry expiry from `TimeProvider`, entry and byte caps, evicts oldest from tail, `Clear` on dispose. Never uses filesystem.
- Metadata positive cache 256/512 KiB/30 min; negative 256/128 KiB/2 min (only `NotFound`); title index 6/1 MiB/15 min (estimated 160 B/entry); covers 64/8 MiB/30 min; cover negative 128/64 KiB/5 min (404/invalid only).
- Audit fields for tests/observation: `CachedResults`, `CacheBytes`, `FromCache`.

## HTTP/rate limit
- `HttpFetchResult(StatusCode, Body, ContentType, RetryAfter, FinalUri)`; `HttpFetchException(Kind, Message, Inner, RetryAfter)` with `HttpFailureKind`.
- `HostRateLimiter`: per-host state `{SemaphoreSlim Gate, NextStart, BlockedUntil}`, `minInterval` default 300 ms, `RunAsync`, `Block`.

## Preferences (schema 2, additive)
- Existing `Online` = consultar informações online; new `AutoIdentify` (default true) and `LoadCovers` (default true). Legacy migration preserves `Online`; new fields default true when missing. Saved atomically via `PreferencesStore.SaveAtomic`; no catalog/sync UI/config.

## Cover validation
- `CoverImageValidator`: max 4,000,000 bytes, PNG signature+IHDR+IDAT+IEND, JPEG SOI/SOF/EIO, dimensions 1..4096, reject HTML/invalid/truncated. `CoverResult` status + bytes + provider + URL + dimensions + FromCache.
- Cover UI uses `BitmapImage` via `AsRandomAccessStream`; invalid decode falls back to placeholder; stretch Uniform preserves proportion.

## Persistence boundary
- Only preferences file (`preferences.json`) and logs/diagnostic report (existing) are persistent; no game catalog, no cover files, no session cache dump. CLI probe writes only an explicitly requested output JSON in test/user-provided path.
