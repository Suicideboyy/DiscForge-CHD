# DiscForge CHD Constitution

## Core Principles

### I. DEV and Production Isolation (NON-NEGOTIABLE)
All future changes MUST be made on the `dev` branch. The `master` branch,
production environment, stable version 2.7.0, tags, and GitHub Releases MUST
remain untouched unless the user issues a new explicit authorization. Automatic
merges, force pushes, tag overwrites, executable compilation, and publication
are prohibited without that authorization. Work on `master` MUST return to
`dev` afterward, and later phases MUST NOT run automatically after the current
approved phase.

### II. Compatibility and Feature Preservation
Existing functionality, user interfaces, supported disc and archive formats,
language coverage, output compatibility, and conversion behavior MUST be
preserved unless the approved scope explicitly changes them. Changes MUST reuse
the existing architecture and module boundaries rather than replacing them or
inventing requirements. The application remains a .NET 10 / C# 14 WinUI 3
desktop application using WebView2; architectural or product decisions outside
the approved scope are prohibited.

### III. Safety and Integrity of Processed Files
Original disc images, archives, and user files MUST remain protected. Output
files MUST be verified according to the existing conversion rules, and deletion
MUST occur only after successful verification under those rules. Path traversal,
symlinks, duplicate archive entries, and other unsafe archive contents MUST be
rejected before writing files. Extraction MUST use disk-backed temporary
workspaces because `chdman` requires seekable images. RAM extraction MUST NOT
be exposed without genuine in-process support, and RAM disk drivers MUST NOT be
installed. Games, real disc images, temporary files, credentials, and unrelated
projects MUST NOT be committed.

### IV. Code Quality and Regression Testing
Only necessary modules MUST be read or edited, and every change MUST be reported
by file with additions, deletions, and modifications. Appropriate checks and
regression tests MUST be run for the approved scope, using disposable fixtures
or copies and never modifying the user's game collection. Verification results
and limitations MUST be recorded in the repository's established test history
when applicable. Existing behavior and prior reference hashes MUST be checked
for regressions whenever conversion, archives, media handling, or shared
infrastructure are affected.

### V. Dependency and Toolchain Control
The .NET SDK MUST follow `global.json`, and NuGet packages MUST remain locked by
`fontes/packages.lock.json` with locked restoration. Dependencies, package
versions, and bundled tools MUST NOT be added, removed, or upgraded outside an
approved scope. SharpCompress is the only archive extractor; `7z.exe` and
`7z.dll` dependencies MUST NOT be restored. Extraction temporarily uses disk
storage, and bundled `chdman`/`chd-v4` tools and licenses MUST be preserved.

### VI. Versioning and Authorized Publication
Application changes MUST update `AssemblyVersion`, `AssemblyFileVersion`, and the
visible version together, then use `Publish.ps1 -RC` to accumulate source
checkpoints `vX.Y.Z-rc.N` without compiling or creating GitHub Releases; further
RCs for the same version keep the same application version. Documentation-only
changes use `Publish.ps1` without `-RC` and require no version bump. Promotion to
`master`, compilation, and stable releases require an explicit user command and
`Publish.ps1 -Stable` (or `-Stable -BuildOnly` when only merging and building
are authorized). `fontes/build.ps1` MUST NOT be invoked to bypass authorization.
Never overwrite tags or force push. Authorized local distributions remain under
`versions/X.Y.Z` with the complete portable archive and checksum; binaries are
published through GitHub Releases, never at the repository root.

### VII. Third-Party Licenses and Attribution
Third-party components MUST be used and distributed in compliance with their
licenses, including .NET, Windows App SDK / WinUI 3, WebView2, SharpCompress,
Plotly.js, chdman/MAME, and cover sources. License texts and notices MUST be
preserved in the portable archive's licenses directory, and the application,
documentation, and licenses MUST be preserved in portable archives. Game cover
art MUST NOT be bundled. `THIRD-PARTY.md` and its localized counterpart MUST be
kept accurate when authorized changes affect third-party components.

### VIII. Scope Discipline (NON-NEGOTIABLE)
Work MUST remain limited to the explicitly approved phase and scope. Features,
interfaces, dependencies, versions, production configurations, and unrelated
installations (including Pokebinder Next) MUST NOT be modified outside that
scope. Existing local modifications MUST NOT be discarded. Antivirus protection
MUST NOT be disabled, quarantined files MUST NOT be restored, and secrets or
personal filesystem paths MUST NOT be introduced. Every change MUST be
reviewable before moving to a later phase.

## Additional Constraints

The in-app history (`fontes/Assets/changelog.json`) includes only features and
bug fixes since C# 1.2.0; refactoring and formatting entries are excluded, and
internal maintenance belongs in repository commits. The repository keeps
source, documentation, and licenses versioned while ignored build outputs,
caches, and local distributions under `versions/` stay outside version control.
The packaged application must continue to preserve English and Brazilian
Portuguese documentation, the portable launcher, embedded assets, and required
runtime files as defined by the existing build process.

## Development Workflow

Work starts from `dev` with a clean review of the working tree, and the user
approves any branch synchronization or promotion strategy before it is applied.
Implementation follows the repository's existing scripts and conventions,
runs the appropriate checks for the touched modules, and reports the resulting
file changes. Spec Kit artifacts provide planning and traceability support only;
they MUST NOT authorize edits or actions beyond the approved scope. The
`AGENTS.md` file remains the operative runtime instruction for agents, and this
constitution MUST be amended if it diverges from `AGENTS.md` or from an
explicit user decision.

## Governance

This constitution complements `AGENTS.md` and repository documentation; when a
conflict exists, `AGENTS.md` and the user's explicit instruction prevail until
this constitution is amended. Amendments require explicit user approval, a
version increment using semantic versioning (MAJOR for incompatible governance
changes, MINOR for new or materially expanded principles, PATCH for
clarifications), and an update to the amendment date. Every approved phase MUST
be reviewed for compliance with these principles before promotion or release.
Ratification records the initial adoption date; no later phase may silently
weaken these rules.

**Version**: 1.0.0 | **Ratified**: 2026-12-18 | **Last Amended**: 2026-12-18
