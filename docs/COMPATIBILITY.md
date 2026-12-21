# CHD Compatibility Matrix (DiscForge CHD 2.8.0)

This matrix separates **evidence actually tested locally** from **documented support** and **unknown/partial compatibility**. `chdman verify` proves CHD container/data integrity only; it is **not** emulator runtime validation.

## Evidence categories
- **Tested locally (CHD tooling)**: generated and checked on this host with bundled `chdman` MAME 0.289 (AMD Zen 3 / generic x64) and `chd-v4` wrapper: real conversion, `verify`, `info` metadata, `extractcd`/`extractdvd` round-trip hashes, integrity, cancellation/resume tests (P10/P11/P12/P13 suite).
- **Documented (official source/docs)**: behavior described by MAME/chdman, PCSX2/libchdr, DuckStation/libchdr or RetroArch/libchdr documentation/source. Not executed in this phase.
- **Unknown/partial**: depends on emulator build options, older software versions, firmware or untested manual combinations.

## Matrix

| Profile | Platform / media / command | CHD version, codecs, hunk | Local evidence (chdman 0.289) | DuckStation 0.1.13207 | PCSX2 2.9.226 | RetroArch / libchdr | Legacy/older readers |
|---|---|---|---|---|---|---|---|
| PS1: Performance | PS1 CD `createcd` | v5 `cdzs`, 19584 B | **Tested locally**: single-track CD profile conversion, verify, metadata/extract; `cdzs` codec; no emulator run | **Documented**: reads MAME CHD via libchdr; source includes CD Zstandard (`cdzs`) | n/a (PS2-only emulator) | **Documented**: PS1 cores read CHD via libchdr; build must include Zstandard (`HAVE_RZSTD`) | **Unknown/partial**: older readers/chdman without Zstd fail |
| PS1: Smallest size | PS1 CD `createcd` | v5 `cdlz,cdzs,cdzl,cdfl`, 19584 B | **Tested locally**: 4-codec CD profile conversion/verify/extract; multi-track/audio preservation tests; encode slower, content-dependent | **Documented**: libchdr source includes `cdlz`, `cdzs`, `cdzl`, `cdfl` | n/a | **Documented**: libchdr codec support depends on compiled zstd/lzma/flac features | **Unknown/partial**: old/firmware readers may not know v5 codecs |
| PS2: Performance | PS2 CD `createcd`; PS2 DVD `createdvd` | v5 CD `cdzs` 19584 B; DVD `zstd` 4096 B | **Tested locally**: CD and DVD profile conversion/verify/extract and media detection; DVD fixture integrity | n/a (PS1-only emulator) | **Documented**: PCSX2 bundled libchdr includes `zstd`, `cdzs` and DVD CHD reader (`createdvd` supported per CHD/libchdr docs) | **Documented**: RetroArch/libchdr supports CHD v5 and `createdvd` (changelog); Zstd requires `HAVE_RZSTD` | **Unknown/partial**: zstd unsupported by older software; MAME docs warn older software may not open Zstd CHD |
| PS2: Smallest size | PS2 CD `createcd`; PS2 DVD `createdvd` | v5 CD `cdlz,cdzs,cdzl,cdfl` 19584 B; DVD `lzma,zstd,zlib,flac` 4096 B | **Tested locally**: CD/DVD 4-codec profile conversion/verify/extract; content-dependent size/speed benchmark with integrity | n/a | **Documented**: PCSX2 libchdr source lists all v5 codecs (`lzma`, `zstd`, `zlib`, `huff`, `flac` and CD variants) | **Documented**: libchdr supports v5 codecs when built with LZMA/FLAC/Zstd; huff is built in | **Unknown/partial**: legacy tools may reject newer codecs |
| Legacy: CHD v4 | CD/DVD via `createcd`/`createdvd` + integrated `chd-v4` wrapper | v4 DEFLATE/zlib; CD hunk 9792 B, DVD 2048 B | **Tested locally**: real wrapper CD/DVD conversion, `chdman verify`, metadata/extract; v4 container version checked | **Documented**: DuckStation libchdr reads CHD v1–v5 (CD images) | **Documented**: PCSX2 uses libchdr CHD reader compatible with v4 containers | **Documented**: RetroArch/libchdr reads CHD v1–v5 | **Documented/depends on device**: intended for older software; actual old firmware compatibility remains **unknown/partial** without that hardware |
| Manual | User-selected platform/media/v5 or v4/codecs/hunk | v5 codecs (CD: `cdlz/cdzs/cdzl/cdfl`; DVD: `lzma/zstd/zlib/flac/huff`), custom valid hunks; v4 fixed wrapper | **Tested locally**: manual v5/v4 real conversions, validation/rejection rules, custom codec/hunk tests | **Documented**: CD v5 codecs supported by libchdr build | **Documented**: codec/hunk matrix as above; DVD/CD reader as above | **Documented**: codec-dependent; build options matter | **Unknown/partial**: arbitrary hunk/codec combinations are user's compatibility choice |

## Key notes and limitations
- Local checks use synthetic fixtures/homebrew-style test images only; no commercial game or BIOS was downloaded. Installed emulator binaries (DuckStation 0.1.13207 and PCSX2 2.9.226) were identified read-only, but **emulator runtime was not executed** because no authorized bootable homebrew/BIOS was available. Emulator rows are therefore **Documented**, not runtime-tested.
- MAME chdman 0.289 documentation states Zstandard gives good speed/ratio but **older software may not support CHD files using Zstandard**. Profiles using `cdzs`/`zstd` target modern libchdr-based emulators; Legacy CHD v4 targets older readers. Default hunk sizes match chdman defaults (8 CD sectors = 19,584 B; 2 DVD sectors = 4,096 B).
- CD audio/multi-track images preserve tracks via CHD `CHT2` metadata; FLAC-based CD codecs are audio-oriented, LZMA favors size at higher CPU cost, Zstandard balances speed/size.
- No codec, hunk or CHDman binary was changed for this compatibility validation.
- Custom profiles reuse the same validated codecs/hunks/versions as Manual; compatibility of a custom combination remains the user's choice. Performance settings (threads/extraction memory) and optional cover saving do not change CHD format, codecs or hunks; saved cover sidecars are independent image files and are not part of CHD compatibility or an emulator validation claim.

## Official references consulted
- MAME 0.289 chdman documentation: https://docs.mamedev.org/tools/chdman.html (commands, codecs, hunk defaults, Zstandard warning).
- PCSX2 libchdr source: https://github.com/PCSX2/pcsx2/blob/master/3rdparty/libchdr/src/libchdr_chd.c and `pcsx2/CDVD/ChdFileReader.h`.
- DuckStation libchdr: https://github.com/stenzek/duckstation/tree/master/dep/libchdr (source includes zlib, LZMA, FLAC, Zstandard and CD codecs).
- RetroArch libchdr: https://github.com/libretro/RetroArch/blob/master/libretro-common/formats/libchdr/libchdr_chd.c and Libretro disc image guide: https://docs.libretro.com/guides/disc-images/.
- libchdr standalone reference: https://github.com/rtissera/libchdr (CHD v1–v5 read, Zstandard, CD/DVD; AVHuff unsupported—not used by PS1/PS2).
