# Source structure: C# 14 / .NET 10

See also the public [source guide](../SOURCE.md). `Application/Program.cs` starts diagnostics or the WinUI application. `App.xaml` registers resources; the window is built in C#.

| Directory | Responsibility |
|---|---|
| Desktop | WinUI layout, settings, contextual help, conversion events, native game facts panel, cover viewer, progress/log panels and native telemetry |
| Processing | Batch control, pipeline, encoding, verification, resume, pause/cancel cleanup, incremental queue analysis and local disc identification (no online dependency) |
| Archives | SharpCompress extraction, bounded archive probing, dictionary memory policy and volume discovery |
| Infrastructure | Processes/job objects, JSON, bounded HTTPS transport, system counters, tool staging/selection and bundled tools |
| Services | Online-first metadata/covers, bounded session LRU cache, request coalescing/rate limiting, serial normalization (no local game database) |
| Media / Storage | Disc images, CUE, serials, output names, file integrity, isolated profile paths, atomic preferences and analysis index |
| Configuration / Models | Validated settings, custom profiles, queue/media/game facts and preferences |
| Properties | Version/stage resolution, build date and in-app changelog |
| Assets | Icons, logo and embedded JSON translations/history (Plotly assets removed) |

The active project is `DiscForge-CHD.csproj`. `Desktop` separates layout, controls, settings, events, processing, telemetry, About, diagnostics and P-era evidence harnesses. `VisualTheme` centralizes appearance and `OptionHelp` centralizes explanations. `BuildTools` at repository root contains the portable launcher, host generator and CHD tool build/provenance scripts. There is no WinForms or System.Web dependency in the compiled application.

Diagnostic commands: `--run-test input output PS2`, `--auto-test input output PS2`, `--stop-test`, `--delete-test`, `--archive-test archive destination`, `--cover-test serial file` (live cover probe, optional), `--p12-test case report.json` (mock-only), `--p12-live serial platform report.json` (manual live probe), `--p13-test case report.json`, `--p15-test case report.json` (P1.5/P1.6 self-tests, no network/UI), `--p15-ui-test report.json fixtures` (isolated desktop), `--p18-test case report.json` (details/icons/progress/log/version self-tests), `--p18-ui-test report.json screenshots` (isolated desktop evidence), `--p20-ui-capture report.json screenshots` (clean 2.8.0 release screenshots), `--report-test input zip`, `--tool-selection-test report.json`, `--resilience-test case report.json`, `--staging-holder-test report.json seconds`, `--job-holder-test report.json seconds`, `--startup-check report.txt`, `--ui-smoke report`. Use disposable directories for deletion tests. `AppPaths` resolves user data under `%LOCALAPPDATA%` or an isolated root when `CHDOPT_DATA_ROOT` is set, and automatically uses `versions/DEV/data` only for a DEV installation under `versions/DEV`. `CHDOPT_TEST_CACHE` isolates tool staging for tests. ZIP extraction validates entry CRC32 values while streaming; mismatches abort and remove the partial entry.

Build scripts: `fontes/build.ps1` creates the stable versioned package under `versions/X.Y.Z/` (portable ZIP, file manifest, SHA256.txt and release notes). `BuildTools/Tests/build_staging.py` builds the development staging app into `versions/DEV.staging/application` with the DEV stage label. `Directory.Build.props` centralizes `DiscForgeVersion` (`2.8.0`) and `DiscForgeStage`; `AssemblyInfo.cs` keeps only the Windows platform attribute, `AppInfo.cs` derives the visible version (`2.8.0` stable or `2.8.0 DEV` for DEV builds) and `BuildInfo.cs` is generated during compilation.

Version 2.3 added disc-boot PS1/PS2 classification and archive extraction before the existing-output check. `Localization` owns visible strings, `CrashReporter` bounds session logs and `IssueReport` creates a small ZIP for user-reviewed email drafts. A generated CUE never authorizes deletion of the source archive.

Version 2.5.1 moved archive extraction to owned disk-backed temporary folders. RAM-drive integration was removed; chdman consumes seekable image files, so no direct memory extraction mode is advertised.

Version 2.6.1 moved common imports into `Application/GlobalUsings.cs` and embedded localized text/history as JSON resources.

Version 2.8.0 adds the online-first metadata/covers architecture, bounded analysis index, SharpCompress memory policy, profile/custom-profile system, CHDman CPU selection, cover viewer/export, responsive progress/log/telemetry, and centralized stage-aware versioning. See [SOURCE.md](../SOURCE.md) and [TESTS.txt](../TESTS.txt).
