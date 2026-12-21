# Tasks: P1.8

- [x] T001 Create Spec Kit v1.5.1 feature artifacts under `specs/012-p18-details-icons-progress-log-version/`.
- [x] T002 Reorganize details window: enlarged left cover at 200% default with aspect/scroll, prominent title, multi-column metadata right, remove Fit to window code/button, preserve ESC/no downloads.
- [x] T003 Audit and centralize icons (`AppIcons`): Segoe Fluent/MDL2 fallback, DPI-crisp boxes, text alignment, contrast, replace all usage and state indicators preserving logo.
- [x] T004 Implement `GUI_PROGRESS` events, `ProgressTracker`, indeterminate bar, MainWindow/telemetry/status/queue integration and pause/cancel/cleanup stale speed/ETA clearing.
- [x] T005 Modernize log: EN/PT stage tags, severity colours/tokens, spacing, discrete times, wrapping, persisted auto-scroll preserving offset and jumping to latest, event-driven updates.
- [x] T006 Centralize version 2.8.0 in `Directory.Build.props`; update Assembly/File/Product versions, BuildInfo manifest, Launcher/HostPatcher, build scripts, UI/About/logs and active EN/PT documentation preserving historical 2.7.0.
- [x] T007 Replace provisional changelog with `DiscForge CHD 2.8.0 DEV` and exactly 10 EN/PT topics preserving stable history.
- [x] T008 Add `P18Tests`, `MainWindow.P18` isolated UI test, `suite/test_p18.py` and update legacy tests/self-checks.
- [x] T009 Add `generate_p18_evidence.py` and update `validate_dev.py` preserving 49 P1.7 checks and adding 6 P1.8 checks (target ≥55).
- [x] T010 Run independent adversarial review rounds; fix findings until P0=P1=P2=P3=0 and record convergence.
- [x] T011 Build Release app/Launcher/HostPatcher zero warnings; generate P1.8 evidence and run full suite ≥241 and DEV gate ≥55 preserving DEV data/shortcut/production 2.7.0; await owner approval. (241/241 PASS; gate PASS 55/55; evidence `versions/DEV/p18/`; awaiting owner approval)
