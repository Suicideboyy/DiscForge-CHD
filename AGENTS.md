# DiscForge CHD

All future changes belong on dev. The user authorizes committing and pushing validated development updates. Promotion to master, executable compilation and stable GitHub Releases require a new explicit user command. Before editing, switch to dev. Never merge automatically, force push or overwrite a tag.

For application changes, update AssemblyVersion/AssemblyFileVersion and the visible version together, then run Publish.ps1 -RC. This accumulates source checkpoints vX.Y.Z-rc.N without compiling or creating GitHub Releases. Further RCs for that version keep the same application version. Documentation-only changes use Publish.ps1 without -RC and need no version bump.

Only after explicit authorization, switch to master and run Publish.ps1 -Stable: it merges all origin/dev changes, compiles and releases. If master lacks the current Publish.ps1/Directory.Build.props/compliance tooling (for example before the first release after this workflow change), first merge origin/dev into clean master with a normal non-force merge so the current script/tooling is present, then run Publish.ps1 -Stable (its own merge is then a no-op). -Stable -BuildOnly merges and compiles without publishing. Stable version rows in both READMEs are updated automatically during promotion. Return to dev afterward. Never invoke fontes/build.ps1 to bypass authorization. If origin is absent, ask for its URL.

Read and edit only necessary modules, run appropriate checks, and report additions/deletions/changes by file. Do not include games, temporary files, credentials or unrelated projects. Do not disable antivirus protection or restore quarantined files.

The in-app history (fontes/Assets/changelog.json) includes only features and bug fixes since C# 1.2.0; exclude refactoring and formatting. Keep authorized local distributions under versions/X.Y.Z with the complete portable archive and checksum. Publish binaries through GitHub Releases, never at repository root.

The application uses .NET 10/C# 14, WinUI 3 and WebView2. SharpCompress is the only extractor; do not restore 7z.exe/7z.dll dependencies. Extraction uses disk-backed temporaries because chdman requires seekable images. Do not expose RAM extraction without genuine in-process support or install RAM disk drivers. Preserve app, documentation and licenses in portable archives.

## Spec Kit

Spec Kit usage is mandatory in all development phases. Use the pinned v1.5.1 integration with OpenCode and execute the effective workflow (`/speckit.specify`, `/speckit.clarify` when needed, `/speckit.plan`, `/speckit.tasks`, `/speckit.analyze`, `/speckit.implement`, `/speckit.converge`, `/speckit.checklist`) while keeping the specification, plan, tasks and validation artifacts under `specs/` updated.

Project-specific Spec Kit commands must use the pinned v1.5.1 runner:

`uvx --from git+https://github.com/github/spec-kit.git@v1.5.1 specify <command>`

Do not run bare `specify` for this repository or update the shared global Spec Kit 1.5.0 installation used by other projects. Keep the `opencode` integration and the Python scripts in `.specify/` aligned with v1.5.1.

The feature context file (`context.txt`) is limited to 500 characters maximum. Keep it concise and update it with the active phase summary.

## Non-intrusive testing (permanent rule)

All tests and automations MUST run without interfering with the user's normal computer use:

- Run non-graphical tests in background.
- Run UI tests only on a secondary virtual desktop, isolated Windows desktop (`CreateDesktop`/`CreateProcess` `lpDesktop`) or equivalent graphical environment.
- Never switch the active desktop, move the mouse, use the main session keyboard, steal focus from open applications, open test windows on the main desktop, or minimize/close/modify user applications.
- Never change display resolution, DPI scaling, theme or global Windows settings.
- Use isolated test profiles/data roots; run helper processes with hidden windows and reduced priority with controlled parallelism to avoid unnecessary CPU/memory/disk saturation.
- Benchmarks MUST use equivalent conditions and record applied resource limits.
- Capture screenshots directly from the application window or the isolated graphical environment.
- If a test would require interacting with the main desktop and no non-intrusive alternative exists, record it as BLOCKED and request explicit user authorization; never bypass this rule.

## End-of-phase DEV checkpoint (permanent rule)

At the end of every development phase:

- Build the DEV version and resolve all errors and warnings without artificial suppression.
- Run the pertinent tests for the changed areas, with timeouts on tests that can hang.
- Validate the new build before updating the local DEV installation, preferably under `versions/DEV/`, preserving the last working DEV installation if the new build fails.
- Keep DEV settings, data and files isolated from production under `versions/DEV/data`; current production `versions/2.8.0` (and its release artifacts), previous stable `versions/2.7.0` and user production data must remain untouched during development validation; only an explicitly authorized publication updates production.
- Create or update a single Desktop shortcut named `DiscForge CHD DEV` pointing to the DEV executable/launcher, with the official application icon and correct working directory, and test starting the application through that shortcut.
- Do not commit, push, merge, tag or publish any release without explicit user authorization. Keep DEV artifacts outside Git.

## Extraction memory and pipeline (P1.1 permanent rules)

- SharpCompress dictionary limits are process-wide: configure them once at startup via `ExtractionMemoryPolicy` before any archive is opened (GUI and CLI test entry points share the process). Never set an infinite limit, never toggle limits per extraction request, and never fall back silently to another extractor.
- The automatic LZMA/LZMA2 dictionary limit is RAM-proportional with a 128 MiB floor (256 MiB at ≥8 GiB RAM). A manual advanced choice (64/128/256/512 MiB) must be validated and persisted; 512 MiB requires at least 16 GiB of RAM. When an archive exceeds the limit, show a clear PT/EN message with the configured limit and reported need; a limit error does not by itself mean the archive is corrupt, and raising the limit by one byte does not fix genuinely larger dictionaries.
- Keep one extractor at a time (aggregate worst-case dictionary memory equals the single configured cap) and never run concurrent CHDman processes; CHDman uses its configured thread count. Adopt pipeline parallelism only with measured BEFORE × AFTER benchmark benefit recorded under equivalent, resource-limited conditions.
- Extraction must check destination free space against the declared unpacked total before writing, keep streaming to disk-backed temporaries, and preserve the existing path/link/duplicate/encryption validation. Real-time log composite lines must be consistent in the UI language (no mixed PT/EN counters or flags); successful preference migration and pause-after-current completion are INFO, stop-now cancellation is WARN.
- Pausing after the current entry finishes and verifies that entry, admits no new entries, and reports how many remain; resuming revalidates existing outputs before skipping them. Synthetic archive fixtures under `BuildTools/Tests/fixtures/p11/` contain deterministic pattern data only; real game archives must never be committed and are exercised only read-only in isolated DEV staging when the owner authorizes it.
- The LZMA/LZMA2 limit is a dictionary-history limit, not an absolute process-memory cap; measured peak working set must be reported separately. P1.1 corrected raw figures: extraction overlap 54.67 s → 33.64 s (38.47% time reduction, ≈62.51% throughput gain); Batman extraction mean 28.896 s over 3 runs (28.685–29.015 s), not a conflicting interval/mean.

## Online-first metadata and covers (P1.2 permanent rules)

- Never add a local game database, catalog, bundled covers, whole-dataset downloads, synchronization services, SQLite metadata store, or persistent cover files. Identification is local technical inspection; metadata and covers are fetched online on demand only.
- Primary metadata source is PSX Data Center per-serial pages (title-list fallback only when serial is absent), parsed with bounded validation and attribution; xlenore cover repositories are the serial fallback only. No credentials may be embedded. Respect provider terms, rate limits and Retry-After; use a single shared HttpClient/transport, per-host spacing, request deduplication, limited retries and cancellation.
- Session cache is memory-only, bounded by entries and bytes, LRU, with TTL; connection failures and temporary unavailability are never cached as “not found”. Normalize serials centrally (`XXXX-12345`, open four-letter prefixes, preserving region/revision/disc distinctions).
- Metadata/covers never block conversion: the engine and archive pipeline must not own online services; queries are user-selected/current-entry on demand with debounce, cancellation and generation checks that discard stale results. Queue size must not create proportional requests. A cover failure must never affect conversion.
- Privacy/security: transmit only normalized serial/platform/region/sanitized title as needed; never paths, game bytes, hashes or credentials. Reject non-HTTPS redirects, credentials in URLs and unexpected hosts; validate image magic, dimensions and byte limits; never execute provider content.
- Permanent tests must mock external services and cover serial normalization, PS1/PS2 CD/DVD local identification, success/404/offline/timeout/429/5xx/invalid responses, rate limits/retries, cache TTL/LRU/dedupe, cancellation/stale selections, covers validation/fallback, offline conversion and queues of 100/642/1,000/5,000 entries.

## Cancellation, early metadata, queue restore and compatibility (P1.3/P1.4 permanent rules)

- Stop Now and window close must remain cooperative and non-blocking on the UI thread: token callbacks only signal tasks, helper termination runs asynchronously on owned process trees/job objects with bounded escalation, only owned processes are terminated, originals and already verified CHDs are preserved, no orphan/temporary/partial output remains, and a new conversion can be started afterwards. Window close cancels active work, waits for cleanup and closes normally.
- Early metadata/covers during extraction are driven only by a bounded partial disc header (`SYSTEM.CNF`/PVD) exposed while decompressing `.iso`/`.bin`/`.img` entries; the probe runs asynchronously off the conversion pipeline, never performs a second extraction/read, is generation/source-guarded against stale events, and prefetched archives probe on the background prefetch thread.
- Startup restores a valid saved origin or persisted `ExplicitFiles` queue in the background without auto-starting conversion; explicit selection takes precedence (all-missing explicit files must not fall back to folder scan), unavailable paths are reported without erasing preferences, and superseded analysis is cancelled/awaited and discarded.
- CHD compatibility claims must separate locally tested CHD tooling evidence, documented official source/docs support and unknown/partial cases; `chdman verify` is not emulator validation. Zstandard/legacy caveats stay in profile descriptions; compatibility work must not change codecs, hunks or pinned CHD binaries. Emulator runtime validation requires authorized bootable media and must not download BIOS/commercial games.
- Settings stay grouped (General, Conversion, Metadata and covers, Advanced) with accessible names/help, EN/PT localization and online-first architecture preserved (no local game catalog/persistent covers). The in-app `2.8.0` history keeps a single entry with exactly 10 user-facing topics in EN/PT-BR and preserves stable history; DEV builds display `2.8.0 DEV` while stable release packages omit the DEV suffix. DEV data cleanup removes only proven obsolete residues with evidence, preserving preferences/logs/reports.

## Compliance and publication policy (P2.1 permanent rules)

- DEV builds and local validation do not depend on publication gates; compliance verification governs public distribution, not development or test execution.
- Components previously verified do not require a new audit while their version, license and distribution model remain unchanged.
- Updates to a component require only an incremental review of the changed version, files, license notices and redistribution impact.
- The packaging process must automatically include all required license texts, notices and mandatory materials (including the separate corresponding-source archive for GPL-covered binaries) and fail when a required material is missing or mismatched.
- Publication is blocked only for a concrete non-compliance or unmet mandatory requirement (for example a missing or mismatched license text, notice, corresponding source or package material), never for generic approval wording or repeated audits without a specific change.
- Apply this policy to MAME/chdman, the legacy CHD v4 converter, .NET, Windows App SDK/WinUI, WebView2 SDK, SharpCompress and every other third-party component. Never disable legitimate license, notice, hash or provenance checks.
- For online metadata and cover sources, verify permissions for the features actually used. DiscForge CHD requests metadata/cover URLs on demand with attribution into a bounded memory-only session cache and bundles no catalog or covers; public packages and pages must contain no third-party cover assets without permission. Optional local sidecar saving is a personal user-requested file and grants no redistribution right. Resolve a provider-specific restriction without creating an artificial project-wide blocker.
