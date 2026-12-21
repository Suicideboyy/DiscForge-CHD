# CHD v4 converter - DiscForge CHD 2.8.0 legacy converter source

For DiscForge CHD 2.8.0, the separate release asset
`DiscForge-CHD-2.8.0-corresponding-source.zip` contains `main.cpp`,
`build.ps1`, the exact MAME `babdfe4` source archive, license texts, notices,
checksums and build instructions. It is published alongside the binary release
and never inside the portable application ZIP. Compliance is verified by
matching hashes, included license/notices and the corresponding-source asset;
see `THIRD-PARTY.md` and `fontes/licenses/MAME-NOTICE.txt`.

`chd-v4.exe input.chd output.chd` converts a verified CHD to a genuine
version 4 container. It refuses existing outputs and removes incomplete output
on conversion errors. All output hunks are decoded and checked before success.

The converter uses legacy raw-DEFLATE compression, CRC32 hunk maps, the 108-byte
v4 header, and original metadata. Logical data SHA1 and metadata SHA1 must match
the input. CD hunks contain four 2448-byte frames (9792 bytes), matching modern
track padding and the historical reader's hunk alignment. DVD hunks are 2048
bytes. Modern codec selections do not apply to the v4 output.

CHD v4 does not guarantee that a particular device supports the disc format,
metadata, or firmware requirements. Older readers may lack DVD support.

## P0.5 integrated generic x64 wrapper

- File: `fontes/tools/chd-v4.exe` (unsigned), embedded resource `chd-v4.exe`.
- Bytes: 4,702,834
- SHA-256: `8e11a69929a8e833f632d1959b1aae1d2cfcc1d9c4c181473bfd7f2ede6458b0`
- Source: `BuildTools/ChdV4/main.cpp` (SPDX BSD-3-Clause), unchanged,
  SHA-256 `47de891fb3f413388f2a0f958071cb8f4cb5ad5e494e24e0375ac3376ddbf65a`.
- MAME source/libraries commit:
  `babdfe4c79c631064c0fa7c25fec135add75ad85`
  (<https://github.com/mamedev/mame/tree/babdfe4c79c631064c0fa7c25fec135add75ad85>),
  official archive SHA-256
  `5426aca8d17ebf442e333496874df9cd628410b399ad9210a2b37f31d4bf05a4`.
  `main.cpp` compiled unchanged against this commit; no `a5da980` fallback or
  source patch was required.
- Toolchain: isolated MSYS2 UCRT64 20261216, GCC 16.2.0-7, binutils 2.47-5.
- Flags: `-std=c++20 -O3 -m64 -march=x86-64 -mtune=generic -flto=auto -static
  -municode -DNDEBUG -DFLAC__NO_DLL -DWIN32 -DLSB_FIRST`; linked static MAME
  utilities/Windows OSD, zlib, Zstandard, FLAC, Expat, utf8proc and LZMA SDK
  libraries from the matching `src-x64` build, plus system libraries
  (`user32 winmm advapi32 shlwapi wsock32 ws2_32 psapi iphlpapi shell32 userenv`).
- CPU compatibility: generic x86-64 baseline; no Zen 3 restriction. DiscForge
  integrates this wrapper for all Windows x64 CPUs, removing the P0.4.2 legacy
  v4 block. CPUID detection remains centralized in `ChdmanSelector`; the
  generic wrapper requires only x64 lifecycle checks.

## P0.5 benchmark candidates

Built from the same source/commit/toolchain with `/Profile` and separate source
trees/static libraries:

| Candidate | Flags | Bytes | SHA-256 | Integration |
| --- | --- | ---: | --- | --- |
| `chd-v4-amd-zen3.exe` | `-march=znver3 -mtune=znver3 -flto=auto` | 5,034,551 | `25c7311fc70f6e38b319b078daaac7840227687a97e7c174d0a21c55e5e597a0` | Not integrated: no relevant benefit |
| `chd-v4-x64.exe` | `-march=x86-64 -mtune=generic -flto=auto` | 4,702,834 | `8e11a69929a8e833f632d1959b1aae1d2cfcc1d9c4c181473bfd7f2ede6458b0` | **Integrated** as `fontes/tools/chd-v4.exe` |

Historical P0.4.2 wrapper (MAME commit
`a5da980efd1d1143934e322e547b6164edc867e8`, Zen 3 flags,
SHA-256 `1aa6a1d48d4232a2e44911562d91096e672ee2c591093c0fe4cd45ed5175a0d7`,
bytes 5,029,237) was retired from the distribution in P0.5. Local ignored
benchmark copies live under `versions/DEV/chd-v4-candidates/`.

### Benchmark decision (local Ryzen 7 5700X, 5 runs, medians)

`BuildTools/ChdV4/benchmark_wrapper.py` measured wall/CPU/peak RAM,
executable/CHD sizes, header v4, metadata (CHT2), data/logical SHA1,
`chdman verify`, CD, DVD and multi-track BIN/CUE. All runs passed integrity.
Median wall times (current / amd-zen3 / x64):
- CD: 0.148 / 0.148 / 0.147 s
- DVD: 0.264 / 0.263 / 0.263 s
- multi-track: 0.073 / 0.074 / 0.073 s

No relevant AMD Zen 3 benefit was demonstrated (differences ≤1 ms, within
noise) while generic is 331,717 bytes smaller. Therefore only the generic x64
wrapper was integrated. Local report:
`versions/DEV/chd-v4-candidates/wrapper-benchmark.json`.

## Rebuild

Prepare independent MAME `babdfe4` source trees and static libraries with the
isolated MSYS2 UCRT64 GCC 16.2.0-7 toolchain (P0.4.1 procedure). Build each
profile from its matching source/library tree:

```powershell
powershell -ExecutionPolicy Bypass -File BuildTools/ChdV4/build.ps1 `
  -Profile amd-zen3 -MameRoot C:/build/mame-src-amd `
  -Compiler C:/build/msys64/ucrt64/bin/g++.exe `
  -LibraryRoot C:/build/mame-src-amd/build/mingw-gcc/bin/x64/Release `
  -Output versions/DEV/chd-v4-candidates/chd-v4-amd-zen3.exe
powershell -ExecutionPolicy Bypass -File BuildTools/ChdV4/build.ps1 `
  -Profile x64 -MameRoot C:/build/mame-src-x64 `
  -Compiler C:/build/msys64/ucrt64/bin/g++.exe `
  -LibraryRoot C:/build/mame-src-x64/build/mingw-gcc/bin/x64/Release `
  -Output versions/DEV/chd-v4-candidates/chd-v4-x64.exe
```

## Licenses and redistribution status (verified for release)

`main.cpp` declares `BSD-3-Clause`, but links MAME/third-party libraries; MAME
as a whole is GPL-2.0. Legal texts are included in `fontes/licenses/`
(`MAME-COPYING-babdfe4.txt`, `MAME-COPYING-a5da980.txt` historical,
`MAME-GPL-2.0.txt`, other `MAME-*.txt`). `fontes/licenses/COMPONENTS.json` and
CycloneDX `fontes/licenses/SBOM.json` document components. The maintainer
source bundle under `versions/DEV/redistribution/source-bundle/` is used by the
packaging flow to publish the complete corresponding source (including this
source/build script, official MAME `babdfe4` archive, license texts and
checksums) as `DiscForge-CHD-2.8.0-corresponding-source.zip` alongside the
binary release. Compliance is verified by matching hashes, included notices
and corresponding-source availability; previously verified components need no
new audit while version, license and distribution remain unchanged.

## Verification

Run bundled chdman `verify`, extract CD/DVD/multi-track and compare SHA-256
with original extracted image; verify metadata preservation (CHT2), header
bytes 12-15 `00 00 00 04`, Unicode/long paths through app staging, and inspect
`BuildTools/ChdV4/benchmark_wrapper.py` output. The permanent suite under
`BuildTools/Tests/run_suite.py` covers wrapper candidates/selection,
benchmark/integrity and packaging gates.
