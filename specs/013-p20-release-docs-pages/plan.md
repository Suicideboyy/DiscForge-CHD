# Implementation Plan: P2.0

## Technical approach

1. **Stage-aware versioning**: keep `DiscForgeVersion=2.8.0` and default `DiscForgeStage=Stable` in `Directory.Build.props`; define `DISCFORGE_STAGE_DEV` only when `DiscForgeStage=DEV`. `AppInfo` conditionally sets `Stage="DEV"` and omits trailing space for stable; `AppChangelog` replaces the neutral `DiscForge CHD 2.8.0 —` title with the staged display name only for DEV. DEV staging build passes `DiscForgeStage=DEV`; stable build passes `Stable`.
2. **Clean packaging**: `fontes/build.ps1` clears the portable tree, publishes stable, embeds pinned tools, copies end-user docs and licenses only, then creates ZIP, per-file manifest, `SHA256.txt` and `RELEASE.md`. `make_corresponding_source.py` assembles the separate MAME/wrapper source archive outside the ZIP; `Publish.ps1` includes it as a release asset and refuses publication unless `COMPONENTS.json` status is `cleared`.
3. **Repository cleanup**: remove huge ignored test/game staging (`versions/DEV/p11`), obsolete previous/staging copies after success; sanitize private path fallbacks in scripts/tests/specs; update `.gitignore`; add `specs/README.md` consolidated index.
4. **Documentation**: rewrite README/USER-GUIDE/CHANGELOG/RELEASE/SOURCE/CONTRIBUTING/THIRD-PARTY/PUBLISHING/COMPATIBILITY/QUALITY-GATES/TESTS in English; sync secondary PT-BR docs; keep all existing feature/test markers updated; document real evidence without overclaiming.
5. **Static GitHub Pages**: `docs/*.html`, `docs/assets/site.css`, `docs/assets/discforge-logo.png`, `docs/assets/screenshots/{conversion,settings,about}.png`, `.nojekyll`. System typography, no external assets, semantic landmarks, skip link, responsive CSS, focus-visible, alt text, reduced-motion handling. Real 2.8.0 screenshots captured from isolated stable app via `--p20-ui-capture`.
6. **Tests and gate**: add `suite/test_p20.py` (stage/version, docs/pages links, spec/review/evidence) while preserving all prior test IDs; update P1.8 tests for stable changelog title and P2.0 docs markers. `validate_p20.py` preserves all 55 P1.8 check names using historical p18 evidence and adds P2.0 checks for package, fresh install, screenshots, pages, docs, compliance/source archive, cleanup, privacy, gate coverage, spec/review. `generate_p20_evidence.py` creates p20 evidence/report artifacts before gate. `run_pages_screens` uses Edge headless on local file URLs for evidence.

## Validation sequence

- Compile/publish DEV staging (`DiscForgeStage=DEV`) zero warnings; run targeted tests then full suite (all 241 prior + P2.0 tests).
- Build stable package, verify version metadata and fresh-install extraction on isolated desktop with isolated data/cache roots; verify package/manifest/SHA/clean contents.
- Capture 3 clean stable UI screenshots; place copies in `docs/assets/screenshots`; update download page checksum/size from final package.
- Validate docs/pages links, local assets, headless renders, real screenshots and no placeholders.
- Independent adversarial review (two rounds) and fixes; update spec convergence.
- Run p20 evidence + gate promotion (preserve DEV data, update single `DiscForge CHD DEV` shortcut, validate `.lnk` on isolated desktop, verify production 2.7.0 baseline and checksum), cleanup disposable residues, refresh docs/evidence, final validation.
- Keep Git HEAD/dev and publish state unchanged; prepare commit list/message and release publication plan only.
