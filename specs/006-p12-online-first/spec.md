# Feature Specification: P1.2 Online-First Game Identification and On-Demand Metadata/Covers

**Feature Branch**: `dev` (no branch created)

**Created**: 2026-12-20

**Status**: Implemented in DEV, awaiting owner approval; no commit/push/release

**Input**: Modernizar a identificação de jogos e a obtenção online de metadados e capas, mantendo a aplicação pequena, simples, rápida e independente de bancos de dados locais de jogos. Substituir catálogos/datasets locais e cache persistente de capas por identificação técnica local (SYSTEM.CNF/BOOT/BOOT2, ISO9660, CD/DVD) + consultas online sob demanda, cache leve em memória da sessão, capas com fallback, tratamento de ausência de conexão/limites/ambiguidade e testes automatizados não intrusivos.

## User Scenarios & Testing

### US1 — Local identification works offline (P1)
As the owner opens a PS1/PS2 ISO, BIN/CUE, CHD or archive entry and sees platform, serial, media type, format and size derived locally without internet or any local game database. `SYSTEM.CNF` `BOOT` (PS1) and `BOOT2` (PS2) plus ISO 9660/CHD metadata are read with bounded sector access; unsafe CUE references remain rejected; missing/invalid/ambiguous serials are not invented.
**Independent Test**: `--p12-test identification` + existing P10 media/queue/CUE/CHD conversion regressions.

### US2 — On-demand online metadata lookup (P1)
When online lookup is enabled, the selected/current game is queried by normalized serial (or title when no serial exists). Title, region, developer, publisher, year/release date, languages, revision, disc number, media type and provider attribution are shown; results are validated against platform/serial/region. Confidence levels are explicit: serial exact, title+platform exact, approximate (not confirmed), ambiguous (no arbitrary pick, candidates shown). Serial lookup 404 does not guess by title; when no serial exists an exact regional title search is used and ambiguity is reported.
**Independent Test**: `--p12-test lookup_success`, `title_search`, `lookup_session`, plus live probe outside the suite.

### US3 — Covers online, bounded and safe (P1)
Covers are requested asynchronously for the exact normalized serial/platform, preferring the provider cover URL validated for that serial and falling back to xlenore covers by serial only. Download validates HTTPS/allowlisted host, redirects, content type, byte cap (4,000,000), PNG/JPEG signature, dimensions (≤4096), completeness and errors. Covers live only in a bounded in-memory session LRU cache; no permanent files or bundled images. Missing/invalid/offline covers show the placeholder and never block conversion.
**Independent Test**: `--p12-test covers`, existing live `--cover-test` optional probe.

### US4 — Failures, offline operation and request management (P1)
Offline, timeout, HTTP 404, 429 with Retry-After, 5xx, invalid content and rate limiting are distinguished in the panel. Connection failures/temporary unavailability are never cached as “not found”. HTTP transport uses one shared HttpClient/transport, HTTPS-only redirects, per-host spacing/single-flight, limited retries (2 attempts by default), cancellation and Retry-After cooldowns. Only normalized serial/platform/sanitized title leave the process; never paths, game bytes or hashes. Conversion stays fully functional offline.
**Independent Test**: `--p12-test failures`, `offline_boundary`, `p12_offline_conversion_preserved`.

### US5 — Session cache, selection races and large queues (P1)
The session cache is memory-only, bounded by entries and bytes, TTL-expiring, LRU, with deduplication of simultaneous identical requests and clearing on process exit. Selection changes debounce (300 ms), cancel obsolete requests and discard stale generations; queue analysis of 100/642/1,000/5,000 entries triggers zero metadata requests, and only the selected/current game is queried on demand.
**Independent Test**: `--p12-test coalesce_cache`, `lookup_session`, `on_demand_queue`.

### US6 — UI settings, provenance, docs and DEV gate (P1)
Settings expose three clear independent options (automatic identification, online information lookup, online covers) persisted atomically with safe defaults and legacy migration. The game panel keeps the approved P1.0.1 layout and adds region/savings facts, secondary metadata, provider attribution, status states, retry and title correction search. Source and license notes reflect PSX Data Center/xlenore and remove stale Libretro/Plotly references. Release build/Launcher/HostPatcher compile with zero warnings, full suite passes, independent adversarial review converges to P0=P1=P2=P3=0, DEV gate promotes staging preserving DEV data and single shortcut, production 2.7.0 remains hash-identical, no commit/push/release.

## Functional Requirements

- **FR-001**: Application MUST NOT contain or create a local game database/catalog/SQLite metadata store/sync mechanism or bundle covers. Local libretro dataset/database download and persistent disk cover/catalog caches are forbidden and removed.
- **FR-002**: Local identification MUST read bounded ISO 9660/PVD/SYSTEM.CNF/BOOT/BOOT2/CHD metadata and support PS1, PS2 CD, PS2 DVD, ISO, BIN/CUE, CHD, archives, preserving CUE containment and pipeline behavior. It MUST expose serial (when available), platform, media type, format, size and local volume label/title without network.
- **FR-003**: Serial normalization MUST centralize canonical `XXXX-12345` form (underscores/spaces/dots/compact variants), accept any four-letter prefix, preserve region/revision/disc distinctions, preserve original serial, and return empty on multiple/ambiguous serials.
- **FR-004**: Online metadata provider selection MUST be documented from real capabilities: PSX Data Center primary per-serial/title index parsing; xlenore covers serial fallback only; no invented endpoints/credentials. Provider attribution MUST be displayed.
- **FR-005**: Query flow MUST validate platform/serial/region, classify exact serial > exact title+platform > approximate/ambiguous/not-found, never arbitrarily choose among ambiguous results, and avoid title guessing after serial 404.
- **FR-006**: Session-only cache MUST be memory-only, bounded by entries and bytes, LRU, TTL positive and negative, deduplicate in-flight identical requests, clear on exit, and never cache connection/temporary failures as not found.
- **FR-007**: HTTP layer MUST reuse one transport/HttpClient, enforce HTTPS and redirect/host validation, per-host spacing and single-flight, timeout/cancellation, bounded retries, Retry-After cooldown/rate limiting, response size/content validation.
- **FR-008**: Cover loading MUST be async, support cancellation/timeout, validate host/redirect/content type/size/magic/dimensions/completeness, keep aspect ratio in UI, use session cache only, fall back to xlenore by serial, and never affect conversion.
- **FR-009**: Privacy: only normalized serial/platform/sanitized title needed for the query may leave the process; no local paths, game bytes, personal data or hashes; no telemetry or credential logging; credentials not embedded.
- **FR-010**: Conversion pipeline/engine MUST NOT depend on online services; no extra extraction for metadata/covers; CHDman never blocked by online lookup; P1.1 extraction memory policy, controlled pre-extraction, pause/resume/cancel, verification/promotion/original preservation untouched.
- **FR-011**: UI MUST show local facts + online facts separately with source attribution, states (identifying, querying, identified, offline, unavailable, rate limit, not found, ambiguous, cover unavailable, online disabled), discreet retry, title search correction, debounce/cancel/stale protection, and respect approved P1.0.1 layout/accessibility.
- **FR-012**: Preferences MUST persist automatic identification, online lookup and online covers with clear independent responsibilities, defaults and legacy migration.
- **FR-013**: Tests MUST expand beyond baseline 172 with mocks/fixtures covering all section 18 scenarios and queue sizes 100/642/1,000/5,000 without depending on live services; non-intrusive/isolated-desktop rules remain mandatory.
- **FR-014**: Fix residual P1.1 documentation: gate phase label P1.2; correct raw benchmark interpretation (Batman extraction mean 28.896 s over 3 runs 28.685/28.987/29.015; dictionary limit is not absolute process memory cap; overlap 54.67→33.64 s = 38.47% reduction / ≈62.51% throughput gain) without repeating benchmarks.
- **FR-015**: Remove obsolete unused Plotly assets/license/entries after verifying no references; keep WebView2 package only as existing WindowsAppSDK WinUI transitive/direct dependency (not used by UI) unless verification shows safe removal. No new heavy dependencies.
- **FR-016**: DEV build/gate/shortcut/production integrity: Release app/Launcher/HostPatcher 0 warnings, full suite PASS, gate PASS 30/30 preserving `versions/DEV/data`, single `DiscForge CHD DEV` shortcut validated through `.lnk` on isolated desktop, production 2.7.0 hash-identical, Git HEAD unchanged, no commit/push/merge/tag/release; G8/MAME remains open-blocked.

## Success Criteria

- **SC-001**: Serial/identification self-tests pass for all canonical variants, open prefixes, PS1/PS2 CD/DVD, invalid/missing/ambiguous cases and unsafe CUE.
- **SC-002**: Online mocked tests pass for success, title search, ambiguity, approximate, 404/offline/timeout/429/503/5xx/invalid, Retry-After, retries, cache/eviction/dedupe, cancellation/stale, covers validation/fallback.
- **SC-003**: Queue sizes 100/642/1,000/5,000 cause 0 automatic metadata requests; selected lookup causes 1; offline conversion completes locally with source unchanged.
- **SC-004**: Distribution size files/bytes BEFORE×AFTER measured and justified; no new NuGet packages/CHD binaries; Plotly removal reduces distribution; memory/startup/resource notes recorded honestly.
- **SC-005**: Full permanent suite (>172 tests) PASS, zero build warnings, independent review rounds end P0=P1=P2=P3=0, DEV gate PASS 30/30, production hash baseline unchanged, single shortcut validated.
- **SC-006**: Docs/AGENTS/changelog/THIRD-PARTY/spec artifacts updated; `context.txt` ≤500 chars.
