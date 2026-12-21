# Spec Kit specifications

This index consolidates the completed development specifications while keeping the operational `.specify/` integration, constitution, templates, scripts and full traceability artifacts in place. Each completed feature directory remains available for historical details and audit references required by tests and release gates.

| Spec | Phase | Summary | Status |
| --- | --- | --- | --- |
| [001](001-chdman-cpu-selection/spec.md) | P0.4.2 | CPUID/OS selection and safe fallback for official chdman AMD Zen 3 / generic x64 variants | Completed |
| [002](002-p05-chd-v4-release-readiness/spec.md) | P0.5 | Generic x64 CHD v4 wrapper provenance, packaging and release readiness | Completed |
| [003](003-p10-ui-profiles-modernization/spec.md) | P1.0 | WinUI 3 UI modernization, profiles, telemetry and queue analysis | Completed |
| [004](004-p101-ui-refinement-profile-validation/spec.md) | P1.0.1 | UI refinement, profile validation and representative benchmarks | Completed |
| [005](005-p11-lzma2-pipeline/spec.md) | P1.1 | SharpCompress LZMA/LZMA2 memory policy and controlled pre-extraction pipeline | Completed |
| [006](006-p12-online-first/spec.md) | P1.2 | Online-first metadata/covers, serial normalization and bounded session cache | Completed |
| [007](007-p13-p14-compatibility-usability/spec.md) | P1.3/P1.4 | Cancellation/job cleanup, early metadata, startup restore, compatibility matrix, grouped settings | Completed |
| [008](008-p15-p16-final-audit-documentation/spec.md) | P1.5/P1.6 | Cover sidecar/viewer, custom profiles, Performance selection and final audit docs | Completed |
| [009](009-p161-profiles-layout-identification/spec.md) | P1.6.1 | Integrated profile menu, pre-conversion identification/covers and layout fixes | Completed |
| [010](010-p162-idle-index-auto-lookup/spec.md) | P1.6.2 | Persistent analysis index, idle disk behavior and automatic lookup, gate restoration | Completed |
| [011](011-p17-integrated-module-audit/spec.md) | P1.7 | Integrated module audit M01–M15 and structural fixes | Completed |
| [012](012-p18-details-icons-progress-log-version/spec.md) | P1.8 | Details window 200%, icon audit, progress, log and version 2.8.0/changelog | Completed |
| [013](013-p20-release-docs-pages/spec.md) | P2.0 | Clean 2.8.0 release, repository cleanup, English docs and GitHub Pages | Completed |
| [014](014-p21-publication/spec.md) | P2.1 | Official 2.8.0 publication, objective compliance, Pages live, production update | Completed |

## Consolidation notes

- Completed specs keep their `spec.md`, `plan.md`, `research.md`, `data-model.md`, `tasks.md`, `analysis.md`, `convergence.md`, review rounds, checklists and `context.txt` where applicable, because historical gate checks and tests reference these paths.
- Temporary build outputs, local evidence copies and game/test staging are excluded from Git under `.gitignore`; only source, specifications, scripts, tests, licenses and docs belong in version control.
- New phases create a new numbered directory using the pinned Spec Kit v1.5.1 workflow and keep `context.txt` within 500 characters.
