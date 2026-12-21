# Adversarial Review — Round 1 (P1.2)

Independent read-only review of the uncommitted P1.2 implementation (new Services/HttpData, GamePanel/MainWindow wiring, local classification, prefs, tests, docs).

**Totals found: P0=0, P1=2, P2=6, P3=6.** All findings accepted and addressed:

| ID | Sev | Finding | Fix |
|---|---|---|---|
| R1-P1-1 | P1 | Host allowlist checked only after redirect target contacted (`FinalUri`); unexpected HTTPS host could receive a request | Added `Func<Uri,bool> allowedHost` to `IHttpTransport`/shared transport; `HttpData.ValidateTarget` checks scheme/userinfo/host on initial URL, every redirect target **before** next request, and final URI; metadata/cover services pass host predicates; P12 tests validate allowlist/lookalike/credentials/non-HTTPS and redirected final host rejection |
| R1-P1-2 | P1 | Re-enabling online after “Online lookup disabled” on unchanged selection left state stuck with no auto query/Retry | `GamePanel.UpdateAsync` tracks disabled state before policy update; clearing status on re-enable resumes AutoIdentify lookup or manual Look up; diagnostics UI smoke tests offline→online transition |
| R1-P2-1 | P2 | Approximate result was dead-end (no Retry/title correction) | Approximate treated as correction state; Retry + title search row shown; diagnostics UI test asserts controls and unconfirmed label |
| R1-P2-2 | P2 | Manual title search wrote online serial into `OriginalSerial`, risking identity shift/redundant lookup | `OriginalSerial` is never overwritten by online metadata; only confirmed online `Serial` display is updated; title-search key remains stable |
| R1-P2-3 | P2 | Title search box retained previous game title after selection change | Cleared on reset/key change and refilled only when search row becomes visible with empty box |
| R1-P2-4 | P2 | PNG/JPEG validator accepted spoofed tokens/truncated/trailing data | PNG now walks chunks with lengths, IHDR fields, CRC32, IDAT requirement and terminal zero-length IEND exact end; JPEG walks markers/scans (progressive-safe, byte stuffing/restart) and requires SOF + EOI at exact end; P12 spoof/CRC/trailing tests added; test PNG generator writes real CRC chunks |
| R1-P2-5 | P2 | 503 Retry-After cooldown later reported as RateLimited | Added `HttpFailureKind.Unavailable` and block reason in `HostRateLimiter`; 503 blocks as Unavailable, 429 as RateLimited; tests assert Unavailable+RetryAfter preserved during cooldown |
| R1-P2-6 | P2 | Test gaps (redirect host, credentials/non-HTTPS, mismatched cover URL, spoof images, 503 semantics, limiter cancellation/spacing, UI transitions) | Added P12 tests + diagnostics UI state checks + cover serial-bound URL tests |
| R1-P3-1 | P3 | Provider cover URL not bound to requested serial/platform | `ValidateProviderUrl` now requires platform path prefix and exact serial filename stem; mismatched URL ignored and serial fallback used; test added |
| R1-P3-2 | P3 | Parser fallback serial check not token-bounded | Uses `SerialNormalizer.NormalizeAll` exact membership |
| R1-P3-3 | P3 | Audio-first track group reported generic system error | `AnalyzeTrackGroup` orders tracks and checks ordered first track raw mode explicitly, reporting first-track CUE reason; P12 test added |
| R1-P3-4 | P3 | Manual lookup detail strings English-only | All new detail labels via localization keys/args (EN/PT added) |
| R1-P3-5 | P3 | Root `CHANGELOG.txt` stale Libretro line | Marked historical/replaced by xlenore/PSX Data Center in P1.2 |
| R1-P3-6 | P3 | Expired cache entries counted until touched | `SessionLruCache` sweeps expired entries on Count/TotalBytes/Set |

G8/MAME remains an external open-blocked compliance item unchanged.
