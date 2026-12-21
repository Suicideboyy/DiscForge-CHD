# Research: P1.6.2

## Root causes found
1. **No persistent analysis state**: startup/restore and Refresh queue called `QueueAnalyzer.AnalyzeFolder/AnalyzeFiles`, which reopened every 7z/ZIP/RAR and re-read every disc header/`chdman info` on every launch. On 642 real files this repeated hundreds of archive opens even when nothing changed.
2. **7z solid read-ahead**: selected-item `ProbeSelected` used `ExtractAllEntries`/`OpenEntryStream` on 7z/solid even for the first entry to read a ≤512 KiB prefix. On real solid 7z archives SharpCompress read/decompressed far beyond the prefix: measured continued ~37 MiB/2 s disk reads during close-out on Dark Cloud 2 (2.3 GiB), taking tens of seconds per 7z and blocking the UI queue.
3. **Duplicate archive open**: `ProbeSelected` called `InspectQuick` (open archive) and then reopened the same archive for header probing.
4. **Status/log gaps**: `AnalyzeQueueAsync` set `activity` but not `status.Text`; the UI could show “Ready to start/Pronto” while analysis was active. No structured logs existed for reuse/new/modified/removed, identification, metadata/cover or final idle.
5. **Automatic lookup path**: probe completion force-refresh was present, but automatic/manual triggers, work-state status/idle logging and per-selection verification were incomplete; real test exposed selection rows beyond the 300-row visual limit and confirmed the unified flow for routed rows.
6. **Gate coverage loss**: P1.6.1 validator dropped 7 historical/consolidated checks and added 5 consolidated checks (37 → 35), while tests rose 213 → 219. P1.6.2 restores the 7 checks and adds P1.6.2 checks (target 44).

## Decisions
- Technical index is dedicated compact JSON under user data, not a game/metadata/cover database; generated only when analysis completes or a selected probe completes; canceled/incomplete runs never commit.
- Unchanged means path + size + last-write UTC ticks including dependencies; no full-collection hashes.
- 7z/solid archives are never decompressed for identification (names/serial hints only); ZIP/RAR non-solid independent entries keep bounded partial header reads.
- All analysis content reads pass through a reentrant single-flight gate; queue scan and selection probe never overlap; superseded probe task is awaited before a new one starts.
- Idle log is emitted only when analysis, probe and online lookup/cover work are all idle; own-process I/O counters verify near-zero idle disk activity.
