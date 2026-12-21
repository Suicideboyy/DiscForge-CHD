# Data Model / Contracts — P1.0.1

## Layout modes
`compact <760 (1 col)`, `medium 760..1119 (2 cols)`, `wide 1120..1759 (3 cols)`, `ultra >=1760 (4 cols)`, hysteresis ±24. Conversion page root rows: TopWorkspace ScrollViewer (*), ProcessingCard (Auto), LogRow (Auto or Star when log maximized). Top workspace contains files, conversion, game, telemetry cards with natural height/top alignment. Real host widths up to 2560x1440 (1920x1080 and 2560x1440 use 4 columns); 3840x2160/ultrawide/DPI modes are effective-width simulations labeled simulated.

## TelemetrySnapshot
`Type="sample"`, `Timestamp`, `CpuPercent`, `ReadMiBps`, `WriteMiBps`, `SpeedMiBps`, `StagePercent`, `BatchPercent`, `RemainingSeconds?` (null when not calculable), `Running`. Native TelemetryPanel keeps a 90-second window (up to 1800 raw samples, at most 90 displayed points, x-axis based on sample timestamps) and exposes history/status (`Waiting`/`OK`/`Unavailable`) plus accessible latest-value names; charts render via XAML polylines (segmented on gaps, dot for a single sample).

## Log behavior
`ActivityLog.VisibleCapacity=600`, `RingCapacity=10000`, complete file via background writer; consecutive duplicate text+context+severity within 2s skipped (dedupe counter/record test); context includes current item index/name so distinct queue items are not collapsed; writer failures stop sequence advancement, surface `WriterFailed`/caption and make `Flush()` false; ActivityLogPanel header title+caption+maximize/restore (title refreshed on language change); toolbar WrapPanel filter/autoscroll/copy/export; scroller fixed height (adaptive with window-scaled floor/resizable) or fill when maximized; autoscroll false never skips rendering new entries.

## Preferences
Existing schema v2 preserved. `LogHeight` default/0 = automatic adaptive; user resize stores manual height >0; `LogFilter`, `LogAutoScroll` preserved. No breaking schema changes.

## Representative benchmark report (`versions/DEV/p101/profile-benchmarks-representative.json`)
Environment: fixture sizes/hashes/composition, logical CPUs, threads used, parallelism=1, BELOW_NORMAL_PRIORITY_CLASS, runs=3, pinned tool hashes. Variants: profileId, media, command, codecs, hunk, threads, runs/samples with encode_seconds, wrapper_seconds, verify_seconds, extract_seconds, final_bytes, original_bytes, compression_ratio, size_reduction_percent, encode_mb_per_second, cpu_user/kernel/total_seconds, peak_working_set_mb, version, hunk_reported, integrity. Comparisons: performance vs smallest per media/platform and PS2 CD vs DVD with speed/size deltas and caveats.
