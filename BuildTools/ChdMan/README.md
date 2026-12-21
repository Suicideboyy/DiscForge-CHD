# Optimized MAME chdman builds (integrated in P0.4.2)

For DiscForge CHD 2.8.0, the separate release asset
`DiscForge-CHD-2.8.0-corresponding-source.zip` contains the exact MAME
`babdfe4c79c631064c0fa7c25fec135add75ad85` source archive, these build scripts,
wrapper source, license texts, notices, checksums and build instructions. It is
published alongside the binary release and never included inside the end-user
portable ZIP. Compliance is verified through matching binary/source hashes,
included license texts and the corresponding-source asset; see
`fontes/licenses/MAME-NOTICE.txt`.

This directory documents and reproduces the two official-source Windows x64
`chdman` builds integrated into DiscForge CHD as embedded components in P0.4.2:

| Candidate | Size (bytes) | SHA-256 | Reported version | Target flags |
| --- | ---: | --- | --- | --- |
| `chdman-amd-zen3.exe` | 3,136,512 | `a0ad59cbd71828af97172c0779a37a15166f80e0a8d5c0bb1b7d33be93786122` | `0.289 (babdfe4c79c631064c0fa7c25fec135add75ad85)` | `-march=znver3 -mtune=znver3` |
| `chdman-x64.exe` | 2,845,184 | `284a40208b1f46f5b25d963d5119bb051848baa803aa95fc678e9ec5d2b4dc54` | `0.289 (babdfe4c79c631064c0fa7c25fec135add75ad85)` | `-march=x86-64 -mtune=generic` |

In P0.4.2 both binaries were copied into `fontes/tools/` and embedded as
`chdman-amd-zen3.exe` and `chdman-x64.exe`; the old undocumented
`fontes/tools/chdman.exe` (`925009c3...`) was removed so no redundant old copy
remains in the distribution. Local validation copies live under
`versions/DEV/chdman-candidates/` (ignored by Git), including build logs and
P0.4.1 validation/benchmark reports.

In P0.5 the preserved Zen 3 `chd-v4.exe` wrapper (`1aa6a1d4...`, MAME
`a5da980`) was retired and replaced by the generic x64 wrapper
`fontes/tools/chd-v4.exe` (`8e11a69929a8e833f632d1959b1aae1d2cfcc1d9c4c181473bfd7f2ede6458b0`,
built from `BuildTools/ChdV4/main.cpp` against MAME `babdfe4`). The AMD Zen 3
wrapper candidate (`25c7311f...`) was not integrated because 5-run local
benchmarks showed no relevant benefit and generic is smaller. See
`BuildTools/ChdV4/README.md` and `fontes/licenses/COMPONENTS.json`.

## CPU selection, fallback and path staging (P0.4.2)

- Selection is centralized in `fontes/Infrastructure/ChdmanSelector.cs`:
  CPUID identifies architecture, vendor, family, model, stepping, brand and
  real instruction capabilities; OS XSAVE/AVX/AVX2 support is checked with
  Windows APIs. The AMD Zen 3 binary is selected only for verified
  AuthenticAMD family 25h Zen 3 models with all required `-march=znver3`
  capabilities and OS AVX state; Intel, incompatible/unknown AMD, non-x64,
  missing-capability or doubtful CPUs always get `chdman-x64.exe`.
- Required features match GCC 16.2.0 `-march=znver3` (SSE3/SSSE3/SSE4.1/SSE4.2/
  SSE4A/ABM/LZCNT/POPCNT/MOVBE/PCLMUL/AES/VAES/VPCLMULQDQ/FMA/F16C/AVX/AVX2/
  BMI1/BMI2/ADX/CX16/LAHF-SAHF/PRFCHW/FSGSBASE/RDRAND/RDSEED/RDPID/SHA/MWAITX/
  CLFLUSHOPT/CLWB/CLZERO/WBNOINVD/XSAVE/XSAVEOPT/XSAVEC/XSAVES). PKU is
  excluded: GCC defines `__PKU__` for znver3, but disassembly confirms no PKU
  instruction is emitted and the Ryzen 7 5700X CPUID reports PKU unsupported.
- Before any conversion, the selected binary is probed non-destructively with
  `listtemplates` (timeout); optimized startup failure falls back to generic
  and logs the reason. No automatic retry/switch happens during a conversion.
- `fontes/Infrastructure/ToolStaging.cs` transparently stages native-tool
  paths into an ASCII-only temporary workspace when paths contain non-ASCII
  characters or exceed 200 characters. It rewrites CUE FILE references,
  commits outputs via temp files with SHA-256 verification, preserves original
  inputs, and never uses Windows 8.3 short names or global settings.
- Logs and the About page record selected variant, reason, MAME version
  (`0.289`), commit and fallback state. `--tool-selection-test <json>` exercises
  simulated CPU/OS/fallback cases plus actual hardware/staging.
- P0.5 integrates the generic x64 `chd-v4.exe` wrapper (no Zen 3 restriction);
  `ChdmanSelector.EvaluateChdV4` remains a separate x64/general compatibility
  check and no duplicate CPUID logic exists. See `BuildTools/ChdV4/README.md`.

## Source provenance

- Repository: <https://github.com/mamedev/mame> (official MAME repository).
- Commit: `babdfe4c79c631064c0fa7c25fec135add75ad85` (master at
  2026-12-19T15:29:39Z; official source with no local source changes).
- Official source archive:
  <https://github.com/mamedev/mame/archive/babdfe4c79c631064c0fa7c25fec135add75ad85.tar.gz>
  - Downloaded bytes: 216,396,674
  - SHA-256: `5426aca8d17ebf442e333496874df9cd628410b399ad9210a2b37f31d4bf05a4`
- The archive was extracted twice into independent source trees (`src-amd` and
  `src-x64`); each profile was built in its own tree with no shared objects or
  libraries. Key source hashes are identical in both trees:
  - `src/tools/chdman.cpp`: `509d4beb829e7982b037fd9279058bb3301eb879a55ebe4d4093693ff4f57a74`
  - `scripts/src/tools.lua`: `61ebcf7f19b8031969caf09d1644c4f88cd502597a3dd4f6ae47dea89bb8e1c8`
  - `makefile`: `f3ea202acd37bfd19b732c4a61399da09e0a53ddaa692e3e37b4141747b594de`
- No MAME source file was modified. The archive has no `.git` metadata, so the
  build passes `IGNORE_GIT=1` and `NEW_GIT_VERSION=babdfe4c79c631064c0fa7c25fec135add75ad85`
  on the make command line; MAME's generated `build/generated/version.cpp`
  then embeds the exact source commit. `BARE_BUILD_VERSION` remains MAME
  master's `0.289` (the latest release tag is `mame0289`, but this is a later
  master commit, not the release tag).

## Toolchain and isolated environment

- Isolated MSYS2 base archive:
  <https://github.com/msys2/msys2-installer/releases/download/2026-12-16/msys2-base-x86_64-20261216.tar.xz>
  - Bytes: 43,212,840
  - SHA-256: `4fc0648206189b7a97146dcd52ab305e26f64475910d7933f2e905d3d5c2b702`
  - Its official `.sha256` file matches this digest.
- Extracted to a temporary directory only; no global MSYS2/tool installation
  was changed. Packages installed inside that isolated root with:

```sh
pacman -S --noconfirm --needed \
  make \
  mingw-w64-ucrt-x86_64-gcc \
  mingw-w64-ucrt-x86_64-binutils \
  mingw-w64-ucrt-x86_64-winpthreads \
  mingw-w64-ucrt-x86_64-python
```

Actual package versions used:

- `make 4.4.1-3` (GNU Make 4.4.1, x86_64-pc-cygwin)
- `mingw-w64-ucrt-x86_64-gcc 16.2.0-7`
  (`gcc.exe (Rev7, Built by MSYS2 project) 16.2.0`, target
  `x86_64-w64-mingw32`)
- `mingw-w64-ucrt-x86_64-binutils 2.47-5`
- `mingw-w64-ucrt-x86_64-winpthreads 14.0.0.r777.g38da246f8-2`
- `mingw-w64-ucrt-x86_64-python 3.14.11-1` (build-time tooling only)

## Reproducible build

Prepare two separate extracted copies of the source archive and the isolated
MSYS2 root, then run from DiscForge CHD:

```powershell
powershell -ExecutionPolicy Bypass -File BuildTools/ChdMan/build.ps1 `
  -AmdSourceRoot C:/build/mame-src-amd `
  -X64SourceRoot C:/build/mame-src-x64 `
  -MsysRoot C:/build/msys64 `
  -OutputDir C:/build/chdman-candidates `
  -Jobs 16
```

`build.ps1` calls `build-chdman.sh` inside the isolated UCRT64 environment.
The exact MAME commands for each independent tree are:

```sh
COMMON=(TOOLS=1 EMULATOR=0 OPTIMIZE=3 LTO=1 IGNORE_GIT=1 STRIP_SYMBOLS=1 \
  NEW_GIT_VERSION=babdfe4c79c631064c0fa7c25fec135add75ad85)

# AMD Zen 3 tree:
ARCHOPTS="-march=znver3 -mtune=znver3"
# Generic x64 tree:
# ARCHOPTS="-march=x86-64 -mtune=generic"

make "${COMMON[@]}" ARCHOPTS="$ARCHOPTS" generate
make "${COMMON[@]}" ARCHOPTS="$ARCHOPTS" \
  build/projects/windows/mame/gmake-mingw64-gcc/Makefile
make -R -j16 -C build/projects/windows/mame/gmake-mingw64-gcc \
  config=release64 WINDRES="$MINGW_PREFIX/bin/windres" verbose=1 chdman
```

Only the `chdman` project target is built; `EMULATOR=0` avoids the emulator.
MAME's build system builds its host `genie` tool and Python-driven generated
files before the target. `precompile` is not part of this target build.

## Effective compiler and linker flags

Generated `release64` flags were recorded from `chdman.make` and build logs.
After substituting the `ARCHOPTS` pair above, the C, C++ and linker flag sets
are identical between the two profiles; no other compiler/linker difference
was introduced.

- Architecture options:
  - AMD: `-march=znver3 -mtune=znver3`
  - Generic: `-march=x86-64 -mtune=generic`
- Common optimization/LTO flags:
  `-O3 -g -fno-strict-aliasing -flto=1 -fuse-linker-plugin -fno-fat-lto-objects -flto-odr-type-merging -Wodr -flto-compression-level=0 -pipe -m64`
- Defines: `-DNDEBUG -DCRLF=3 -DLSB_FIRST -DFLAC__NO_DLL -DPUGIXML_HEADER_ONLY -DASMJIT_STATIC -DWIN32`
- Includes: `-I src/osd -I src/lib/util -I 3rdparty -I 3rdparty/flac/include`
- C++ language flags: `-std=c++20 -Woverloaded-virtual -Wvla -Wimplicit-fallthrough -Wno-xor-used-as-pow -Wno-sfinae-incomplete`
- C language flags: `-std=gnu99 -Wpointer-arith -Wstrict-prototypes -Wbad-function-cast`
- Upstream warning/security flags retained: `-Werror -Wall -Wcast-align -Wformat-security -Wundef -Wwrite-strings -Wno-conversion -Wno-sign-compare -Wno-error=deprecated-declarations -Wno-error=unused-result -Wno-error=array-bounds -Wno-error=attributes -Wno-error=stringop-truncation -Wno-stringop-overflow -Wno-stringop-overread -Wno-nonnull -Wno-error=maybe-uninitialized -Wno-error=uninitialized`
  (these are MAME's existing upstream flags; no additional warning or
  security suppressions were added).
- Link flags: `-m64 -flto=1 -fuse-linker-plugin -fno-fat-lto-objects -flto-odr-type-merging -Wodr -flto-compression-level=0 <ARCHOPTS> -static -Wl,-v -Wl,-allow-multiple-definition -Wl,--start-group ... -Wl,--end-group`
- Linked MAME/internal archives: `libutils.a`, `libexpat.a`, `lib7z.a`,
  `libocore_windows.a`, `libzlib.a`, `libzstd.a`, `libflac.a`,
  `libutf8proc.a`.
- System import libraries: `-luser32 -lwinmm -ladvapi32 -lshlwapi -lwsock32 -lws2_32 -lpsapi -liphlpapi -lshell32 -luserenv`.
- Post-build: `STRIP_SYMBOLS=1` invokes MSYS2 `strip -s` on `chdman.exe`.

The resulting PE files are x86-64, statically linked against the UCRT and
MINGW runtime, and import only Windows system/UCRT API-set DLLs (`KERNEL32.dll`,
`api-ms-win-crt-*`, `SHELL32.dll`, `SHLWAPI.dll`, `USER32.dll`, `WSOCK32.dll`).
No `libstdc++`/`libgcc` DLL or `7z.exe`/`7z.dll` is required. Build logs include
pre-existing upstream warnings from third-party Expat/FLAC sources and the
GCC LTO note about serial LTRANS compilation; there were no build errors, and
no warning was artificially suppressed.

## Dependencies and licensing

The build uses official MAME source and links MAME's utilities/OSD plus bundled
third-party components: Expat (MIT), zlib (Zlib), Zstandard (BSD-3-Clause),
FLAC (BSD-3-Clause), utf8proc (MIT) and the LZMA SDK (public domain). MAME as a
whole is distributed under **GPL-2.0**; individual source files carry the
licenses in their headers. MAME's `COPYING` from this commit has SHA-256
`8a103e3ed5855346a1c52dbc6efd1d30bc801a2dfe4f7ab1e1f2d417c43ee440`
and is staged as `fontes/licenses/MAME-COPYING-babdfe4.txt`; other legal texts
are staged in `fontes/licenses/MAME-*.txt`.

Both variants are bundled in `fontes/tools/` and embedded in the
application; the old undocumented binary was removed. Redistribution compliance
is verified for release: license texts and notices are included in the
portable package and the complete corresponding source (official MAME
`babdfe4` archive, build scripts, licenses and instructions) is published as the
separate release asset `DiscForge-CHD-2.8.0-corresponding-source.zip`. The
wrapper's separate provenance is documented in `BuildTools/ChdV4/README.md`.
See `fontes/licenses/MAME-NOTICE.txt`, `fontes/licenses/COMPONENTS.json`,
`fontes/licenses/SBOM.json` and the maintainer source bundle under
`versions/DEV/redistribution/source-bundle/` used to generate the archive.

## Validation and benchmark tools

Deterministic synthetic fixtures are generated by the scripts; no game image
is used.

```powershell
python BuildTools/ChdMan/validate.py --json versions/DEV/chdman-candidates/validation-report.json
python BuildTools/ChdMan/benchmark.py --runs 5 --json versions/DEV/chdman-candidates/benchmark-report.json
```

`validate.py` covers both candidates for startup/version, `createcd`,
`createdvd`, `verify`, `extractcd`, `extractdvd`, PS1-style single-track CD,
PS2-style DVD, two-track BIN/CUE CD, CHD v5, CHD v4 reading/verification and
extraction (via the existing `chd-v4.exe` converter), metadata preservation
(`info`, track `CHT2` metadata, custom add/dump/copy), spaces, long ASCII
paths, error handling, and cross-reading each candidate's outputs with the
other candidate. Results on 2026-12-19: **82 PASS, 2 known inherited
limitations, 0 FAIL**. The two limitations are direct non-ASCII path arguments
(Latin accents/CJK/emoji) returning "No such file or directory" in both
candidates and in the existing bundled `chdman.exe`; the underlying Unicode
directory works through a Windows 8.3 short-path alias (also tested PASS). This
is an inherited MAME Windows ANSI file-API limitation, not a new-build
regression.

`benchmark.py` compares the current bundled binary (A), `chdman-amd-zen3.exe`
(B) and `chdman-x64.exe` (C) with five runs, medians, uniform codecs/hunks and
`-np 16`, measuring create/verify/extract wall time, process CPU time, peak
working set and CHD size/integrity. On the local test machine (AMD Ryzen 7
5700X, 8C/16T, 32 GB RAM; Windows environment recorded in the JSON) the median
results were:

| Media / operation | A bundled (current) | B AMD Zen 3 | C generic x64 |
| --- | ---: | ---: | ---: |
| CD create (`cdlz,cdzs,cdzl,cdfl`, hunk 2448) | 0.516 s / 62.0 MB/s | 0.351 s / 91.2 MB/s | 0.368 s / 86.9 MB/s |
| CD verify | 0.224 s / 143.0 MB/s | 0.225 s / 142.2 MB/s | 0.221 s / 144.9 MB/s |
| CD extract | 0.135 s / 237.2 MB/s | 0.131 s / 244.4 MB/s | 0.141 s / 226.6 MB/s |
| DVD create (`lzma,zstd,zlib,flac`, hunk 2048) | 1.401 s / 47.9 MB/s | 1.027 s / 65.3 MB/s | 1.208 s / 55.5 MB/s |
| DVD verify | 0.412 s / 163.1 MB/s | 0.415 s / 161.8 MB/s | 0.407 s / 165.0 MB/s |
| DVD extract | 0.227 s / 296.1 MB/s | 0.234 s / 286.8 MB/s | 0.234 s / 286.4 MB/s |

All runs passed `verify` and extracted-data SHA-256 comparison; CHD sizes were
identical across the three binaries (6,445,218 bytes CD; 17,770,273 bytes DVD).
Peak working sets were approximately 34 MiB (CD create), 28 MiB (DVD create)
and 40 MiB (verify/extract) for all three. These results are specific to this
machine/fixtures and must not be generalized to other CPUs; the AMD variant
uses Zen 3 instructions and the generic variant is the portable choice for
non-Zen 3 hosts. Full per-run data is in the local `benchmark-report.json`.

## P0.4.2 integration validation snapshot

- Prior application regression suite: **58/58 PASS** (adapted staged-tool
  integrity check now verifies both pinned variants and absence of old
  `chdman.exe`).
- New `chdman_integration_regression.py` suite: **49/49 PASS** covering
  simulated CPU/OS/fallback/wrapper cases, actual Ryzen 7 5700X selection
  (`AMD Zen 3`, no fallback, v4 compatible), embedded resource set, pinned
  cache hashes, stale-cache repair, custom override, accents/CJK/emoji/spaces/
  long paths, Unicode multi-track CUE, PS1/PS2 v5, CHD v4 legacy, Unicode CHD
  input, resume, staging cleanup and production isolation.
- Direct DEV app and launcher `--report-test` exited 0; single
  `DiscForge CHD DEV` shortcut launched and closed cleanly; production
  `versions/2.7.0` remained byte-identical (571 files / 353,348,510 bytes).
- Distribution size: 582 files / 261,286,058 bytes versus P0.4.1
  581 files / 258,391,619 bytes (+2,894,439 bytes, +1 license manifest file);
  two embedded variants replace the old single embedded executable.

## P0.5 final compatibility snapshot (2026-12-19)

- Generic x64 CHD v4 wrapper integrated (`fontes/tools/chd-v4.exe`, SHA-256
  `8e11a69929a8e833f632d1959b1aae1d2cfcc1d9c4c181473bfd7f2ede6458b0`,
  4,702,834 bytes) built from unchanged `BuildTools/ChdV4/main.cpp` against
  MAME `babdfe4`; Zen 3 restriction removed. AMD wrapper candidate
  (`25c7311f...`, 5,034,551 bytes) not integrated: 5-run local medians showed
  no relevant wall-time gain and generic is smaller. Historical wrapper
  (`1aa6a1d4...`, MAME `a5da980`) retired from distribution.
- Permanent versioned Python suite (`BuildTools/Tests/run_suite.py`) consolidates
  the previous 107 tests plus P0.5 additions: **140 tests / 10 categories**,
  140 PASS locally; UI smoke category separated from CI executable categories
  (`ui-smoke` NOT RUN in CI).
- Wrapper benchmark report: `versions/DEV/chd-v4-candidates/wrapper-benchmark.json`
  (5 runs, CD/DVD/multi-track, all integrity checks passed locally).
- CI workflows `.github/workflows/ci.yml` and `ui-smoke.yml` validated locally
  (syntax, locked restore, audit, build, component/package validation,
  tests/reports); minimal `contents: read`, commit-pinned actions, no
  publishing/push steps; remote execution pending authorization.
- Provenance: `fontes/licenses/COMPONENTS.json`, `SBOM.json` (CycloneDX 1.5),
  MAME notice, THIRD-PARTY EN/PT and the local ignored source bundle
  `versions/DEV/redistribution/source-bundle/`. Compliance is verified for the
  2.8.0 release: pinned binary/source hashes, license texts/notices, build
  scripts and the complete corresponding source are included in the separate
  `DiscForge-CHD-2.8.0-corresponding-source.zip` published alongside the
  binary release (never inside the portable ZIP). See `fontes/licenses/MAME-NOTICE.txt`
  and `THIRD-PARTY.md`; component updates require only incremental review.
