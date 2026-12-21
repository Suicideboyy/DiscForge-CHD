# Development and stable publication

Remote: <https://github.com/Suicideboyy/DiscForge-CHD>. `master` is the stable branch (current stable: 2.8.0); `dev` receives all future changes and carries development checkpoints.

1. Switch to `dev`, implement changes and run the appropriate checks. Development checkpoints use Spec Kit v1.5.1 artifacts under `specs/`.
2. `Directory.Build.props` is the single source for `DiscForgeVersion` (2.8.0) and `DiscForgeStage`. Development staging builds pass `-p:DiscForgeStage=DEV` and display `2.8.0 DEV`; the stable release build uses `Stable` and displays `2.8.0` without the DEV identifier. Keep the same application version for successive RCs.
3. Run `./Publish.ps1 -RC` to commit, push `dev` and tag the next `vX.Y.Z-rc.N`. These are source checkpoints: no executable build and no GitHub Release.
4. For documentation or maintenance without a new RC, run `./Publish.ps1 -Message 'Describe the change'` on `dev`.

Only after the user explicitly requests promotion/compilation, switch to a clean `master` and run `./Publish.ps1 -Stable`. The script merges all `origin/dev` changes, builds and publishes the new stable version. `-Stable -BuildOnly` performs the authorized merge/build without publishing. Return to `dev` afterward. Calling the build script directly does not bypass the authorization requirement.

Bootstrap exception: when `master` still lacks the current release tooling (`Publish.ps1`, `Directory.Build.props`, compliance files), first merge `origin/dev` into clean `master` with the normal non-force merge (no rewrite/force push), then run `./Publish.ps1 -Stable`; the script's later `origin/dev` merge is then already satisfied. This applies to the first 2.8.0 promotion because the previous master was the 2.7.0 tree. Never copy untracked scripts into a dirty master or bypass the compliance/release checks.

## Stable release preparation and contents

- Builds require the .NET SDK pinned in `global.json`, locked NuGet restore and authenticated GitHub CLI for publication. Portable tools may set `DOTNET_ROOT` and `GH_PATH`.
- `fontes/build.ps1` writes the clean portable package under `versions/X.Y.Z/`: `DiscForge-CHD-X.Y.Z-win-x64.zip`, `DiscForge-CHD-X.Y.Z-manifest.txt`, `SHA256.txt` and `RELEASE.md`. A full `Publish.ps1 -Stable` publication also creates the Git source archive `DiscForge-CHD-X.Y.Z-source.zip` and the separate corresponding-source archive `DiscForge-CHD-X.Y.Z-corresponding-source.zip` from the maintainer-local MAME source bundle (`versions/DEV/redistribution/source-bundle` or the path in `CHDOPT_SOURCE_BUNDLE` / `--bundle`), and refreshes the download page checksum from the final package. `-Stable -BuildOnly` merges, builds and creates only the local portable package/manifest/notes under `versions/X.Y.Z/` without publishing; the P2.0 preparation script also creates the local source snapshot, corresponding-source archive and refreshed download page for candidate validation. The source bundle stays outside Git and must be present and hash-verified on the publishing host.
- The portable end-user ZIP contains only the compiled application, required runtime files, end-user documentation (English/Brazilian Portuguese) and licenses/third-party notices. It must not contain DiscForge source code, developer tools, tests/fixtures, DEV preferences, custom profiles, operation history, logs, the analysis index, stored covers, personal source/destination paths or game data.
- The corresponding-source archive is never placed inside the executable ZIP. It is published as a separate release asset with its checksums and build instructions so recipients have the exact MAME/CHD sources and reproducible build scripts.
- Release checks must verify a fresh extraction and isolated first run (maximized window, empty origin/destination, default settings, six predefined profiles, automatic CHDman selection, no inherited DEV data and no dependency on the development tree), stable version metadata, manifest/SHA-256 consistency, documentation links/pages and absence of private data. Evidence belongs under ignored `versions/DEV/p20/`.

## Publication gate and compliance

`Publish.ps1` applies the objective compliance policy: stable publication requires `complianceStatus` `cleared` and passes concrete checks of required license texts, notices, package contents and the separate corresponding-source archive (`BuildTools/Tests/verify_compliance.py`). DEV builds do not depend on publication gates; previously verified components need no new audit while version, license and distribution stay unchanged, and component updates require only incremental review. Publication is blocked only for a concrete missing or mismatched mandatory requirement. See [THIRD-PARTY.md](THIRD-PARTY.md) and `fontes/licenses/MAME-NOTICE.txt`.

Previous stable releases remain available under their existing tags and GitHub Releases; never overwrite tags or force push. After publication, return to `dev`, fast-forward it to `master` (`git merge --ff-only master`) and push `dev` without force so development continues from the release commit while `master` and the tag stay unchanged. If pushing fails, resume the existing commit/tag rather than creating another RC. If release creation fails after pushing, resume only the asset upload. Keep games, caches, credentials and personal data outside Git. The in-app history lists only features and fixes since 1.2.0; internal maintenance belongs in repository commits.

## GitHub Pages

The public site is a dependency-free static site under `docs/` (`index.html`, `features.html`, `download.html`, `documentation.html`, `changelog.html`, `about.html`, shared CSS and real 2.8.0 screenshots in `docs/assets/`). It is served from the `master` branch `/docs` directory with no build step or deployment workflow. Local link, asset, checksum and headless-render checks are part of the validation evidence.

## DEV checkpoint rule

Every development phase must also follow the DEV checkpoint rule in `AGENTS.md`: compile and test the DEV build, validate it before replacing `versions/DEV/application`, preserve `versions/DEV/data`, keep only the single `DiscForge CHD DEV` desktop shortcut and leave current production `versions/2.8.0` and previous `versions/2.7.0` byte-identical. Production artifacts must remain untouched during DEV validation.
