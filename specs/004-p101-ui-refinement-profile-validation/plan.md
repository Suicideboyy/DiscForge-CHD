# Implementation Plan: P1.0.1 UI Refinement, Real Conversion Evidence and Representative Profile Validation

**Branch**: `dev` | **Date**: 2026-12-19 | **Spec**: [spec.md](./spec.md)

## Summary
Refine the existing P1.0 WinUI 3 dark violet workspace without reformulating architecture: compact rounded visual system, natural-height top panels in a responsive 1/2/3/4-column grid (compact/medium/wide/ultrawide) inside a scrollable top workspace, fixed-visible compact processing panel with wrapped responsive actions/metrics/ETA, central adaptive/resizable/maximizable log with independent scrolling and dedupe, larger cover game panel, and native XAML telemetry sparklines with real values/history. Add a real-conversion isolated UI test and replace blank WebView2 captures with native rendered evidence. Add representative 64 MB synthetic fixture benchmark suite (structured/high/low entropy/repeated/PCM audio/multi-track CD/DVD), 3 runs/config, resource-controlled, with analysis-driven profile description/documentation. Keep all P1.0 functionality/tests, version 2.7.0, production untouched, no commit/push.

## Technical Context
- **Language**: C# 14/.NET 10 WinUI 3; Python 3.12 tests/benchmarks; existing packages only (no new dependencies; WebView2/Plotly runtime usage replaced by native XAML in telemetry; package references unchanged to avoid lockfile/scope churn).
- **Storage**: existing atomic `AppPreferences`/`PreferencesStore`; add log auto-height/maximize state behavior (no persisted schema break).
- **Testing**: permanent suite `BuildTools/Tests/run_suite.py` (159 prior + P1.0.1 tests), private desktop via `suite/isolated_desktop.py`; new representative benchmark script and real-conversion UI test; gate `validate_dev.py` updated for P1.0.1 evidence.
- **Layout**: Conversion page root Grid: top workspace ScrollViewer (responsive 1/2/3/4 cols with hysteresis), processing card Auto, log row Auto/Star (maximized); cards top-aligned natural height; responsive WrapPanel for action/toolbar rows.
- **Telemetry**: native XAML Canvas/Polylines; history 90 samples; CPU, disk read/write, conversion MiB/s, stage/batch progress; accessible text names/latest values; no WebView2 blank capture.
- **Benchmarks**: deterministic large fixtures 64 MB (CD raw MODE2/2352 multi-track with PCM audio WAV + DVD ISO mixed entropy/structured/repeated), catalog from app, direct pinned chdman/wrapper, 3 runs, BELOW_NORMAL_PRIORITY_CLASS, sequential, per-run CPU/memory via Win32 APIs, encode/wrapper/verify/extract/SHA256 integrity, comparisons + recommendations.

## Constitution Check (G1–G8: dev/no production/preserve features/safety/tests/no unrelated deps/version 2.7.0/no publish; safety/integrity preserved; licenses/notices unchanged; existing G8 external blocker remains open-blocked).

## Project Structure
- `fontes/Desktop/VisualTheme.cs`, `WrapPanel.cs`, `MainWindow.{Layout,Controls,Panels,Processing,Settings,Events,Preferences,Diagnostics,Telemetry,GamePanel?}`; `Desktop/GamePanel.cs`, `Desktop/ActivityLogPanel.cs`, `Services/ActivityLog.cs`, `Desktop/TelemetryPanel.cs`, `Models/TelemetrySnapshot.cs`, `Application/Program.cs`.
- `BuildTools/Tests/{run_suite.py,validate_dev.py,bench_profiles_representative.py,p101_common.py,p101_fixtures.py,generate_p101_evidence.py,run_real_conversion_ui.py}` and `suite/{test_p10.py,test_p101.py,test_prior_app.py}`; evidence under `versions/DEV/p101/` (ignored).
- `specs/004-p101-ui-refinement-profile-validation/` (spec, plan, research, data-model, quickstart, tasks, analysis, convergence, review-roundN, checklists, context).

## Phases
1. Baseline screenshots/artifacts copied to `versions/DEV/p101/before`; Spec Kit P1.0.1 artifacts.
2. Visual system + responsive layout restructure (top scroll, fixed processing/log, ultra 4-col, cards top aligned, rounded controls/icons/hierarchy).
3. Processing panel redesign, log adaptive/resizable/maximize/dedupe/no-loss, native telemetry + real conversion UI test.
4. Game panel cover/placeholder/facts refinement.
5. Representative benchmark script/fixtures/3-run analysis and profile description/recommendation updates.
6. Tests update/add; full suite; independent review loop to P0–P3=0; DEV gate; docs/changelog/report/context.
