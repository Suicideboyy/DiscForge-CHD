# Adversarial Review — Round 1

Scope: P1.6.1 implementation and integration.

| ID | Severity | Finding | Resolution |
|---|---|---|---|
| R1-01 | P1 | Solid/7z partial probe could sequentially decompress preceding entries through `ExtractAllEntries`, violating bounded/no-full-extraction. | `ReadEntryPrefix` now permits sequential probe only when the target is the first non-directory entry; otherwise returns no header and uses name/title hints. P161 self-test creates 7z archives (first and non-first ISO) and verifies both paths; byte-read cap is measured (`LastProbeBytesRead <= 512 KiB`). |
| R1-02 | P1 | `Math.Clamp(userHeight, 110, workspaceHeight*0.45)` threw for very small workspace heights (<244 px) in `SizeChanged`. | Upper bound is now `Math.Max(110, workspaceHeight*0.45)`, eliminating invalid min/max range. |
| R1-03 | P2 | Platform-Auto/Legacy archives with unreadable header and no serial could get empty platform, silently suppressing title fallback/retry/search. | `SelectionPlatformHint` now uses selected profile/manual platform, then single platform present in queue, then deterministic `PS2` fallback matching app default; not-found/error still exposes retry/search. |
| R1-04 | P3 | Self-test gaps: volume label assertion was tautological; byte cap only checked constant; 7z/solid path untested; initial request bound only compared queue. | Test ISO now carries `TESTDISC` and asserts probe volume label; 2 MiB archive asserts actual read bytes >0 and <= cap; 7z first/non-first probes added; UI test asserts initial requests bounded (2 for selected item, not proportional to 19 queue entries) and zero-encode/no-extraction. |
| R1-05 | P3 | Missing PT-BR translations for validation strings (`Invalid platform.`, `Invalid media selection.`, `Invalid thread count.`). | Added complete PT-BR entries. |
| R1-06 | P2 | Headerless archives whose post-probe key matched the placeholder could intermittently miss starting the title/platform/region lookup (observed once in full-suite environment; fallback/approx timeouts). | Added `forceRefresh` identity pass to `GamePanel.UpdateAsync`; selection probe completion always cancels stale lookup/cover state and starts a fresh lookup for serial or title/region fallback. Verified P161 isolated UI repeated and full suite/gate. |
| R1-07 | P1 | `GamePanel.UpdateAsync` extracted a serial hint from `info.Image + info.Source` full paths; the full-suite work directory `...\discforge-suite-work-<pid>\...` matched the serial pattern `WORK-#####`, hijacking title/region fallback for headerless archives (requests went to serial lookup instead of index lookup). | Serial path hint now uses only file names (`FilenameSerialText`), never directory paths; P161 self-test verifies `C:\Temp\work-12345\...` yields no serial while filename `SLUS-00594.zip` still yields `SLUS-00594`. Full suite/gate rerun passed 219/219 and 35/35. |

Totals Round 1: P0=0, P1=3, P2=2, P3=2. All fixed.
