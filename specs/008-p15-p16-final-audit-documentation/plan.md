# Implementation Plan: P1.5 + P1.6 — Final Technical Audit, Documentation and Conformance

**Branch**: `dev` | **Spec**: [spec.md](./spec.md) | **Research**: [research.md](./research.md)

## Summary
1. **Cover sidecar (P1.5)**: Add `SaveCover` (default off) in Metadata and covers; store already-loaded covers in a bounded memory-only `SessionCoverStore`; pass a read-only provider through `EncoderSettings`; `ConversionSidecarWriter` validates format, writes atomic no-overwrite same-base `.jpg`/`.png` after verified promotion, logs success/failure, never throws into conversion; no engine network access/persistent cache.
2. **Cover viewer**: Owned foreground `CoverViewerWindow` over `MainWindow`; 100% original image (no enlargement), scroll and fit-only downscale, ESC/Close, metadata rows from loaded `GameInfo` only, no new queries, modeless/non-blocking.
3. **Profiles/UI**: Replace profile buttons with scrollable ComboBox including six presets + custom profiles + Manual; always-visible structured effective settings with PS2 CD/DVD distinction; preset edit switches to Manual without overwriting; custom create/update/delete with name/parameter validation, persistence in `AppPreferences.CustomProfiles` (schema 2 additive), delete not stored in custom profiles.
4. **Delete originals**: Move checkbox to conversion card; explicit non-modal confirmation; default off; preserve existing post-verify promotion-only behavior; custom profiles cannot change it; remove from Settings.
5. **Performance/CHDman**: Single origin in Settings > Performance for threads auto/manual, extraction memory, CHDman preference and custom path; `ChdmanPreference` persisted (`auto`/`amd-zen3`/`x64`); `ChdmanSelector` resolves auto/manual/fallback while preserving CPUID/OS AVX validation; UI offers AMD only when compatible, displays MAME version/active binary/reason; startup revalidates and safely corrects invalid saved choice.
6. **Effective config log**: `ConfigurationLog` emits one global configuration line at start and one per distinct CD/DVD entry effective configuration; includes profile/media/CHDman/MAME/CHD version/codecs/hunk/threads/extraction memory/verification/pipeline/cover saving/delete originals; localized EN/PT; no sensitive paths/URLs/credentials.
7. **P1.5 audit fixes**: Cross-thread UI access in async CHDman re-staging fixed by capturing values before `Task.Run`; archive path hardening rejects reserved Windows device names/trailing dots-spaces/invalid chars while allowing directory trailing separators; PreferencesStore retries UnauthorizedAccess; custom profile cap; no new benchmarks.
8. **P1.6 docs/conformance**: Consolidate EN/PT install/use, Performance, profiles, compatibility, CHDman selection, metadata/cover saving, licenses; audit MAME/CHD binary/source hashes/scripts/flags/legacy wrapper; prepare local source-offer draft; review THIRD-PARTY/COMPONENTS/SBOM; audit cover source terms; keep G8/MAME and cover licensing explicitly open-blocked with evidence.
9. **Changelog/tests/evidence/gate**: Update only the 10 topics of the single `2.7.0 DEV` entry EN/PT; add P15 self-tests/suite/UI tests; historical benchmark artifacts validated without rerun; evidence under `versions/DEV/p15-p16`; update gate to validate new evidence/tests and historical compatibility; DEV promotion preserves data/single shortcut/production hashes; no commit/push/release/version change/P2.0.

## Key files
- `fontes/Configuration/{CustomConversionProfile,AppPreferences,EncoderProfiles,EncoderSettings}.cs`
- `fontes/Infrastructure/{ChdmanSelector,BundledTools,P15Tests}.cs`
- `fontes/Services/{CoverService,SessionCoverStore}.cs`
- `fontes/Processing/{ConfigurationLog,CoverSidecarWriter,Engine,ConversionSession,ConversionSession.Encoding}.cs`
- `fontes/Storage/{FileSystemPaths,PreferencesStore}.cs`
- `fontes/Desktop/{CoverViewerInfo,CoverViewerWindow,GamePanel,MainWindow.*,OptionHelp}.cs`
- `fontes/Assets/{pt-BR.json,changelog.json}`
- `BuildTools/Tests/{suite/test_p15.py,generate_p15_evidence.py,validate_dev.py,suite/test_p101.py,run_suite.py}`
- Docs EN/PT (`README`, `USER-GUIDE`, `THIRD-PARTY`, `COMPATIBILITY`), `fontes/licenses/{COMPONENTS.json,SBOM.json,MAME-NOTICE.txt}`, local source bundle.

## Verification strategy
- Non-graphical P15 self-tests (cover sidecar, custom profiles, CHDman selection, config log, path audit, viewer info/fit, preferences).
- Isolated-desktop UI test (`--p15-ui-test`) plus startup restore (`--p13-startup-test`) and existing UI smoke regression.
- Full permanent suite (background/isolated desktop, mocks/fixtures), no new benchmarks.
- Evidence generate/validate, independent adversarial review to P0=P1=P2=P3=0, Release build zero warnings, DEV gate/promotion/shortcut/production hashes.
