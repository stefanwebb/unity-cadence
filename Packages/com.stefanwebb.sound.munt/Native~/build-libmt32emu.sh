#!/usr/bin/env bash
# Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.
#
# Builds Munt's libmt32emu (LGPL-2.1-or-later) as a shared library for the Sonority MT-32 (Munt) add-on
# and copies it into the package's Plugins folder. Nothing from Munt is stored in this repository: the
# source is cloned at a pinned release tag into a temporary build folder.
#
# Usage:  Native~/build-libmt32emu.sh [--tag libmt32emu_X_Y_Z] [--out <dir>] [--universal] [--keep]
#   --tag        Munt release tag to build (default below).
#   --out        Folder that receives the library (default: ../Plugins/macOS or ../Plugins/Linux/x86_64).
#   --universal  macOS only: build a universal (arm64 + x86_64) dylib. Default: the host architecture only.
#   --keep       Keep the build folder (Native~/build/) afterwards.
#
# Requirements: git, CMake 3.5+ and a C++ compiler (Xcode command line tools on macOS, gcc/clang on Linux).
# Output names: libmt32emu.dylib (macOS) / libmt32emu.so (Linux), which is what [DllImport("mt32emu")] loads.
set -euo pipefail

TAG="libmt32emu_2_8_6"
REPO="https://github.com/munt/munt.git"
UNIVERSAL=0
KEEP=0
OUT=""

while [ $# -gt 0 ]; do
  case "$1" in
    --tag) TAG="$2"; shift 2 ;;
    --out) OUT="$2"; shift 2 ;;
    --universal) UNIVERSAL=1; shift ;;
    --keep) KEEP=1; shift ;;
    -h|--help) sed -n '2,16p' "$0"; exit 0 ;;
    *) echo "Unknown argument: $1" >&2; exit 2 ;;
  esac
done

HERE="$(cd "$(dirname "$0")" && pwd)"
PKG="$(cd "$HERE/.." && pwd)"
BUILD="$HERE/build"
OS="$(uname -s)"

case "$OS" in
  Darwin) LIBFILE="libmt32emu.dylib"; DEFAULT_OUT="$PKG/Plugins/macOS" ;;
  Linux)  LIBFILE="libmt32emu.so";    DEFAULT_OUT="$PKG/Plugins/Linux/x86_64" ;;
  *) echo "Unsupported OS '$OS'. On Windows use build-libmt32emu.ps1." >&2; exit 1 ;;
esac
OUT="${OUT:-$DEFAULT_OUT}"

command -v git >/dev/null || { echo "git not found" >&2; exit 1; }
CMAKE="${CMAKE:-cmake}"
command -v "$CMAKE" >/dev/null || { echo "cmake not found (install CMake 3.5+ or set CMAKE=/path/to/cmake)" >&2; exit 1; }

echo "== Fetching Munt $TAG"
rm -rf "$BUILD"
mkdir -p "$BUILD"
git -c advice.detachedHead=false clone --quiet --depth 1 --branch "$TAG" "$REPO" "$BUILD/munt"

CMAKE_ARGS=(
  -S "$BUILD/munt/mt32emu" -B "$BUILD/out"
  -DCMAKE_BUILD_TYPE=Release
  -DCMAKE_POLICY_VERSION_MINIMUM=3.5
  -Dlibmt32emu_SHARED=ON
  -Dlibmt32emu_C_INTERFACE=ON
  -Dlibmt32emu_CPP_INTERFACE=OFF
  -Dlibmt32emu_WITH_VERSION_TAGGING=OFF
  -Dlibmt32emu_WITH_SYMBOL_VERSIONING=OFF
  -DBUILD_TESTING=OFF
)
if [ "$OS" = "Darwin" ]; then
  CMAKE_ARGS+=(-DCMAKE_OSX_DEPLOYMENT_TARGET=11.0)
  if [ $UNIVERSAL -eq 1 ]; then CMAKE_ARGS+=("-DCMAKE_OSX_ARCHITECTURES=arm64;x86_64"); fi
fi

# Only the library sub-project (mt32emu/) is configured, so the Qt GUI, smf2wav and the ALSA/Windows
# drivers in the Munt repository are never built.
echo "== Configuring"
"$CMAKE" "${CMAKE_ARGS[@]}" >/dev/null
echo "== Building"
"$CMAKE" --build "$BUILD/out" --config Release --target mt32emu --parallel

# CMake produces a versioned file plus symlinks (libmt32emu.2.8.6.dylib, libmt32emu.so.2...). Copy the real
# file under the unversioned name Unity and [DllImport] expect.
BUILT="$(find "$BUILD/out" -maxdepth 2 -name "libmt32emu*" -type f \( -name "*.dylib" -o -name "*.so*" \) | head -n 1)"
[ -n "$BUILT" ] || { echo "Build finished but no library was found in $BUILD/out" >&2; exit 1; }
mkdir -p "$OUT"
cp "$BUILT" "$OUT/$LIBFILE"
if [ "$OS" = "Darwin" ]; then
  install_name_tool -id "@rpath/$LIBFILE" "$OUT/$LIBFILE"
  # install_name_tool invalidates the ad-hoc signature that Apple silicon requires; re-sign it.
  codesign --force --sign - "$OUT/$LIBFILE" >/dev/null 2>&1 || true
fi

echo "== Built $(file -b "$OUT/$LIBFILE" 2>/dev/null || echo "$LIBFILE")"
echo "   -> $OUT/$LIBFILE"
[ $KEEP -eq 1 ] || rm -rf "$BUILD"
echo "Done. Munt $TAG is LGPL-2.1-or-later: see THIRD-PARTY-NOTICES.md before shipping it with a game."
