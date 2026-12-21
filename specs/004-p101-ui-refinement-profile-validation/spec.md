# Feature Specification: P1.0.1 UI Refinement, Real Conversion Evidence and Representative Profile Validation

**Feature Branch**: `004-p101-ui-refinement-profile-validation` (working on existing `dev`; no new branch created)

**Created**: 2026-12-19

**Status**: Implemented and locally validated in DEV (2026-12-19); awaiting owner approval before any commit/publish

**Input**: Refinar visualmente a interface P1.0 sem reformular a arquitetura; reorganizar processamento horizontalmente, log central visível/adaptável/maximizável, telemetria nativa legível com evidência de conversão real, capa maior e fatos organizados, responsividade real e simulada incluindo ultrawide/4K/DPI, e benchmarks representativos de 64–512 MB com conteúdo misto/áudio/multifaixas/DVD para validar os seis perfis. Manter versão 2.7.0, produção intacta, sem commit/push/release.

**Reuse**: `specs/001-chdman-cpu-selection`, `specs/002-p05-chd-v4-release-readiness` and `specs/003-p10-ui-profiles-modernization` remain authoritative.

## User Scenarios & Testing

### US1 - Professional compact visual refinement (P1)
As a user, the interface is compact, proportional and consistent with clear hierarchy, violet accents, modern rounded controls, readable secondary text and no empty panel voids.
**Independent Test**: isolated-desktop screenshots at all required sizes/states; assertions for overflow, overlap, reachability, rounded controls and compact cards; visual reviewer inspection.

### US2 - Horizontal processing + central log + native telemetry (P1)
Processing controls organize horizontally when space permits, wrap only when needed, show current/total progress, speed, elapsed and ETA when calculable; log is always visible, adaptive, resizable, maximize/restore, independent internal scroll, preserves filters/copy/export/autoscroll, no lost messages with autoscroll off, no duplicate messages, distinct severity colors; telemetry presents real CPU/disk/speed/progress history with readable colors, including evidence captured during a real conversion.
**Independent Test**: UI smoke assertions and real-conversion UI test on isolated desktop; assert non-blank real screenshots, history samples with real CPU/disk/speed values, log maximize/restore/autoscroll/filters/no-duplicates.

### US3 - Game panel and responsive layout (P1)
Game cover grows proportionally preserving aspect, improved placeholder, organized required facts without invented metadata or redundant info; app starts maximized respecting work area/taskbar; validates 1280x720, 1366x768, 1920x1080, 2560x1440, 3840x2160 and ultrawide plus DPI 100/125/150/200 using real window sizes when host permits and clearly labeled simulations otherwise.
**Independent Test**: screenshots and layout assertions; report labels real vs simulated sizes; no horizontal scroll; processing/log remain visible during operations.

### US4 - Representative profile benchmarks (P1)
Synthetic fixtures 64–512 MB combining structured data, high/low entropy, repeated blocks, PCM audio, multi-track CDs and DVD images; at least 3 repetitions per configuration under equivalent conditions; measure conversion time, MB/s, final size, compression rate, CPU, peak memory, verification time and extraction integrity; compare performance vs smallest including PS2 CD vs DVD; keep codecs/parameters unless evidence; avoid promising smaller outputs universally; adjust descriptions/recommendations if results don't support naming.
**Independent Test**: benchmark script/report with fixture composition, resource limits, ≥3 runs, integrity, metrics and comparison; profile description/recommendation documentation.

### US5 - Regression, review and DEV gate (P1)
All prior 159 tests remain passing plus new P1.0.1 tests; independent adversarial review cycles until P0=P1=P2=P3=0; Release build app/Launcher/HostPatcher zero errors/untreated warnings; staging/DEV update preserving DEV data, shortcut `DiscForge CHD DEV` validated isolated/maximized, production `versions/2.7.0` byte-identical; version 2.7.0; no commit/push/tag/release.

## Requirements

- **FR-001**: Refine P1.0 visual system (dark premium violet) with consistent rounded controls, spacing, typography, icons, selected/hover/focus states, improved secondary text contrast and elimination of empty voids/redundant controls.
- **FR-002**: Processing panel horizontal responsive action row (Start highlighted, Pause/Destructive distinguished, Open destination subtle), wrap only when necessary, modern progress bars, visible current and total progress, speed, elapsed and real ETA when calculable; no fabricated values.
- **FR-003**: Log default-visible central panel using recovered space, adaptive/resizable height, maximize/restore control, independent internal scroll, preserved filters/copy/export/autoscroll, distinct INFO/STEP/OK/WARN/ERROR, live real messages, no duplicate consecutive messages, no message loss when autoscroll is off, responsive under bursts.
- **FR-004**: Game panel cover area proportionally enlarged (aspect preserved), improved placeholder, organized title/serial/platform/media/format/sizes, no invented metadata or redundant info.
- **FR-005**: Maximized startup respecting work area/taskbar; adaptive panel distribution for 1280x720, 1366x768, 1920x1080, 2560x1440, 3840x2160, ultrawide, DPI 100/125/150/200; no horizontal scrolling; vertical scroll only when needed; processing/log available without excessive navigation; report distinguishes real vs simulated tests.
- **FR-006**: Native telemetry panel with real CPU, disk read/write, conversion speed, time history and operation progress with readable consistent charts; real-conversion visual evidence (no blank/simulated captures).
- **FR-007**: Representative benchmark fixtures 64–512 MB containing structured/high-low entropy/repeated blocks/PCM audio/multi-track CD and DVD image; ≥3 runs per configuration with equivalent conditions and recorded limits; metrics conversion time, MB/s, final size, compression rate, CPU, peak memory, verification time, extraction integrity; compare performance vs smallest including PS2 CD/DVD; keep codecs/parameters absent evidence; document content-dependent size caveat and adjust descriptions/recommendations if unsupported.
- **FR-008**: Non-intrusive rule preserved; all GUI tests on isolated desktop, background/reduced priority/controlled parallelism; no mouse/keyboard/focus/desktop/resolution/DPI/global/taskbar changes; blocked interactions registered not forced.
- **FR-009**: Spec Kit 1.5.1 artifacts reused/updated under `specs/004-...`; independent adversarial review rounds fixing P0–P3 to zero; existing MAME compliance blocker remains separately open-blocked.
- **FR-010**: Final DEV build/tests/staging/DEV data preservation/single shortcut isolated maximized startup/clean exit/production byte-identity; version 2.7.0 unchanged; no commit/push/merge/tag/release; report with before/after and real-conversion screenshots, benchmarks, tests, review rounds, git/production status, limitations, context ≤500 chars.

## Success Criteria

- **SC-001**: Refined UI screenshots show compact proportional panels, no empty voids, rounded consistent controls, readable secondary text and no overflow/overlap at all validated real/simulated sizes/DPI/languages; real vs simulated explicitly labeled.
- **SC-002**: Processing actions horizontal when space allows and wrap only at narrow widths; current/total progress/speed/elapsed/ETA shown; log visible/adaptive/resizable/maximizable with independent scroll and all toolbar functions; autoscroll-off preserves messages; duplicates prevented.
- **SC-003**: Telemetry shows real CPU/disk/speed/progress history in native readable charts; real-conversion isolated UI test captures non-blank screenshots with real nonzero activity and verified output.
- **SC-004**: Representative benchmarks (64MB fixtures) run ≥3 repetitions, include all requested content types/metrics/integrity, compare all profiles including PS2 CD/DVD, and document findings/parameter decision/description caveat.
- **SC-005**: Prior 159 tests still PASS plus new P1.0.1 tests; independent review rounds end P0=P1=P2=P3=0; DEV gate PASS preserving DEV data/shortcut/production; git HEAD unchanged, no commit/push/release.

## Assumptions
- Host display 2560x1440 cannot realize real 3840x2160/ultrawide physical windows; these are validated via effective-width simulation clearly distinguished from real resize screenshots.
- Actual OS high-contrast toggle is not changed; native tokens/system mapping, contrast checks and simulated in-app HC remain; real OS HC visual scan stays environment-limited.
- Native telemetry charts intentionally replace WebView2/Plotly rendering to make real screenshot evidence reliable and reduce resource use; existing WebView2 package dependency remains untouched unless separately justified.
- Representative benchmark size chosen within 64–512 MB (64 MB minimum target) to balance evidence value and suite/benchmark duration on the available host; exact composition/hashes/timings documented and local-hardware scoped.
