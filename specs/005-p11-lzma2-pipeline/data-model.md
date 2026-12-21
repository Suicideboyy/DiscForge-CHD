# Data Model: P1.1

## ExtractionMemoryPolicy (new, `fontes/Archives/ExtractionMemoryPolicy.cs`)
- `AutoLimitBytes(totalRamBytes)`: <4 GiB → 128 MiB; 4 GiB ≤ RAM < 8 GiB → 128 MiB; ≥8 GiB → 256 MiB. RAM ≤0 (detection failure) → 128 MiB.
- `ManualChoicesMiB = {0(Auto), 64, 128, 256, 512}`; 512 requires RAM ≥16 GiB; `ValidateManual(mib, ram) -> string` ("" = valid, bilingual message otherwise).
- `ResolveBytes(mib, ram) -> bytes`: 0 → Auto tier; else mib MiB.
- `ApplyAtStartup(manualMiB, ram?)`: resolves tiers, applies defense-in-depth gates (unknown manual → auto; >256 MiB requires ≥16 GiB), sets `DictionarySizeLimits.Lzma2` and `.Lzma`, records `CurrentLimitBytes`; idempotent per resolved value; called at process startup, on preference load/change, and once per Engine run before the session.
- Invariants: 64 MiB ≤ applied ≤ 512 MiB; never 0/infinite; Lzma2 == Lzma == applied.

## Settings additions
- `EncoderSettings.ExtractionLimitMiB` (int, default 0=Auto). Validated in `Validate()` via policy (throws with PT-clear EN message on invalid combination). CLI test builders default 0.
- `AppPreferences.ExtractionLimitMiB` (int, default 0). Persisted with schema 2 (additive, backward compatible); missing property → 0. Snapshot/apply/load in `MainWindow.Preferences`; ComboBox in tool settings (Auto/64/128/256/512 MiB) with explanatory help text — selecting 512 MiB on a <16 GiB machine reverts to Auto with a localized warning instead of persisting an unusable value.

## Queue / retry state (UI)
- `failedQueuePaths: HashSet<string>` (paths, not subset indices) in `MainWindow` — recorded on the reporting thread when an `ERROR:` report arrives, resolved through `activeRunPaths[reportedRunIndex]`; also recorded as a backstop during UI drain via `runEntryIndex`. Cleared on Start (after validation) and on queue rebuild. Display mapping (`ResolveDisplayIndex`) translates run positions to full-queue items by path during retry runs.
- `retryFailed` button: `Visibility=Collapsed` when count==0 or while running; otherwise `Retry failed (N)`. Click snapshots the current explicit queue, rebuilds settings with `QueueFiles` = failed items’ paths (queue order), and restores the snapshot when the retry run ends.
- Pause state: `lastBatchDone/lastBatchTotal` captured from the `Lote … (x/y)` report; pause-complete result text includes remaining count.

## Log message contract (engine → UI)
- Counters line (engine canonical EN protocol): `Lote {platform}: {pct}% ({done}/{total}) | Successes: {s} | Existing: {e} | Errors: {f}`; `TranslateReport` token-maps to PT (“Sucessos/Existentes/Erros”) when the UI is Portuguese.
- Profile line (canonical EN): `… | verification: enabled | threads: …` (token-mapped to “verificação: ativada” in PT).
- Extraction: no standalone “Extracting with SharpCompress…” line; per-entry `Descompactando: {file}` (session) + `Etapa: {pct}%` progress only.
- Start line (UI, localized): `Starting conversion` (no profile/binary suffix; context line retains them). `grep`-able keys added to `pt-BR.json`.
- Severities: migration success → Info; pause-after-current completion → Info; stop-now cancel → Warning; errors unchanged.

## Benchmark record (DEV evidence, ignored by Git)
- `versions/DEV/p11/bench-before.json`, `bench-after.json`, `bench-strategies.json`: per-run {seconds, rc, bytes/chdBytes, integrityOk, cpuSeconds, peakWorkingSetBytes, peakTempBytes} sampled at 4 Hz, cancel-during-extraction elapsed, sequential-vs-overlap strategy wall times, host facts (logical processors, total RAM, applied-limit note, BELOW_NORMAL_PRIORITY_CLASS, repetitions=3). The BEFORE file was produced by the pre-sampler harness revision (seconds/rc/bytes only); AFTER and strategies use the full field set.
