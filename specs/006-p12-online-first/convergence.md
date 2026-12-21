# Convergence: P1.2 Online-First Identification and Metadata/Covers

## Review rounds

| Round | Reviewer | Totals | Result |
|---|---|---|---|
| 1 | Independent adversarial subagent (read-only) | P0=0, P1=2, P2=6, P3=6 | Fixed: per-hop host allowlist; online re-enable transition; approximate/retry/title correction; title identity/title box; strict PNG/JPEG validation; 503 Retry-After reason; test gaps; serial-bound cover URL; parser token boundary; track-group reason; localized details; root changelog; expired cache stats |
| 2 | Independent adversarial subagent (read-only) | P0=0, P1=0, P2=4, P3=3 | Fixed: cover-disable cancellation/clear race; title override retry persistence; cover fallback for all primary failures; per-source cover host predicates/full final URI checks; validator SOF/SOS/PLTE/color-depth edges; title region validation; shared 300-sector RAW probe |
| 3/4 | Independent adversarial subagent (read-only; one attempt aborted before tools, final pass completed) | P0=0, P1=0, P2=0, P3=2 | Fixed: cover request ownership/identity guard (same generation off→on race); research.md fallback wording aligned with implementation |
| 4 final confirmation | Same independent reviewer after last two fixes | **P0=0, P1=0, P2=0, P3=0** | **CONVERGED** |

G8/MAME compliance/provenance redistribution remains externally open-blocked and unchanged; no public release/commit/push/tag was performed.

## Requirements convergence
- No local game database/catalog/persistent cover files: removed legacy classes/caches/assets; tests and docs aligned.
- Local bounded identification + central serial normalization; offline conversion independent from online services preserved.
- Online-first PSX Data Center metadata + xlenore serial cover fallback; session-only bounded LRU/TTL cache, dedupe, per-host spacing/single-flight, Retry-After reason/cooldown, strict per-hop allowlists, privacy and full image validation.
- UI three independent options, attribution, clear states, retry/title correction, debounce/cancel/stale generation guards; approved P1.0.1 layout preserved.
- 12 new permanent tests = 184 total, mock-only; queues 100/642/1000/5000 on-demand verified; live probes separate.
- Residual P1.1 corrections documented from raw data; gate phase P1.2.
- Final DEV checkpoint: Release build app/Launcher/HostPatcher 0 warnings; full suite **184/184 PASS**; DEV gate **PASS 30/30** (`versions/DEV/p101/dev-gate-report.json`, phase P1.2) promoting staging to `versions/DEV/application` with 579 files / 260,163,695 bytes, preserving 234 `versions/DEV/data` files, validating the single `DiscForge CHD DEV` shortcut isolated/maximized, production 2.7.0 571 files byte-identical/checksum verified, Git HEAD `5e00e669b19b` unchanged, no commit/push/tag/release. Context = 343 characters.
- Final measured AFTER size: 579 files / 260,163,695 bytes vs BEFORE 584 / 261,230,304 (-5 files, -1,066,609 bytes, -0.41%); startup median 2,453 ms (runs 2433/2453/3118) vs 2,428 ms; peak WS median 23,568,384 B vs 24,047,616 B; live probes separate PS2 916 ms / PS1 756 ms; mock suite offline and online deterministic.
