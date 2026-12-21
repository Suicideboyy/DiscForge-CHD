#!/usr/bin/env bash
# Build an official MAME chdman from one independent source tree.
# Usage: build-chdman.sh <amd-zen3|x64> <MAME source root> <output exe path>
# Intended to be run inside the isolated MSYS2 UCRT64 environment.
set -euo pipefail

if [ "$#" -ne 3 ]; then
    echo "usage: $0 <amd-zen3|x64> <mame-source-root> <output-exe>" >&2
    exit 2
fi

PROFILE="$1"
SRC="$2"
OUT="$3"
JOBS="${JOBS:-16}"
MAME_COMMIT="babdfe4c79c631064c0fa7c25fec135add75ad85"

case "$PROFILE" in
    amd-zen3)
        ARCHOPTS="-march=znver3 -mtune=znver3"
        ;;
    x64)
        ARCHOPTS="-march=x86-64 -mtune=generic"
        ;;
    *)
        echo "unknown profile: $PROFILE (expected amd-zen3 or x64)" >&2
        exit 2
        ;;
esac

cd "$SRC"
if [ ! -f makefile ] || [ ! -f src/tools/chdman.cpp ]; then
    echo "MAME source tree not found at $SRC" >&2
    exit 2
fi
if [ -z "${MINGW_PREFIX:-}" ]; then
    echo "MINGW_PREFIX is not set; start this script from the MSYS2 UCRT64 environment" >&2
    exit 2
fi

# Same commit, same source options; only ARCHOPTS differs between profiles.
# NEW_GIT_VERSION records the pinned source commit in generated version.cpp
# without editing any MAME source file (the source archive has no .git data).
COMMON=(
    TOOLS=1
    EMULATOR=0
    OPTIMIZE=3
    LTO=1
    IGNORE_GIT=1
    STRIP_SYMBOLS=1
    NEW_GIT_VERSION="$MAME_COMMIT"
    ARCHOPTS="$ARCHOPTS"
)

make "${COMMON[@]}" generate
make "${COMMON[@]}" build/projects/windows/mame/gmake-mingw64-gcc/Makefile
make -R -j"$JOBS" -C build/projects/windows/mame/gmake-mingw64-gcc \
    config=release64 "WINDRES=$MINGW_PREFIX/bin/windres" verbose=1 chdman

mkdir -p "$(dirname "$OUT")"
cp -f chdman.exe "$OUT"
echo "Built $OUT"
