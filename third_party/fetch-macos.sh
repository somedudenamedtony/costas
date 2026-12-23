#!/usr/bin/env bash
# Costas - a station-centric FT8/FT4 client.
# Copyright (C) 2026 Costas contributors. GPLv3; see LICENSE.
#
# Fetches what Costas runs beside it on macOS (Apple Silicon) into third_party/:
#   wsjtx/bin      jt9, wsprd, ft8code and the libraries they load (lib/), from the official WSJT-X arm64 installer
#   hamlib/bin     rigctld and rigctl, Hamlib 4.6.5 built from its source release (every radio)
#   hamlib47/bin   rigctld and rigctl, Hamlib 4.7.2 built the same way (the Yaesu FTX-1 alone; see fetch.ps1)
#   portaudio/lib  libportaudio.2.dylib, PortAudio 19.7.0 built from its source release (the audio backend)
# Each download is checked against a SHA-256 pinned below and the script stops on a mismatch. Hamlib and PortAudio are
# built for macOS 12 and later, Hamlib statically (one rigctld file, no libraries to carry) and without the optional
# libusb, readline and libxml2, so nothing they run needs Homebrew or anything else outside macOS itself.
# Needs the Xcode command line tools (clang, make) and cmake. Run on a Mac; CI runs it on its macOS runner.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")" && pwd)
dl="$ROOT/.download"
mkdir -p "$dl"
[ "$(uname -s)" = Darwin ] || { echo "fetch-macos.sh runs on macOS" >&2; exit 1; }
export MACOSX_DEPLOYMENT_TARGET=12.0
jobs=$(sysctl -n hw.ncpu)

# Downloads $2 to .download/$1 once and checks it against $3.
fetch() {
  local file="$dl/$1" url="$2" want="$3"
  if [ ! -f "$file" ]; then
    curl -fsSL --proto '=https' --tlsv1.2 -A Wget -o "$file.part" "$url"
    mv "$file.part" "$file"
  fi
  if [ "$(shasum -a 256 "$file" | cut -d' ' -f1)" != "$want" ]; then
    rm -f "$file"; echo "$1 does not match its pinned SHA-256" >&2; return 1
  fi
}

# Fails when a program or library loads anything from outside macOS itself and its own folder.
check_self_contained() {
  local f bad
  for f in "$@"; do
    bad=$(otool -L "$f" | tail -n +2 | awk '{print $1}' | grep -vE '^(/usr/lib/|/System/Library/|@loader_path/|@rpath/|@executable_path/)' || true)
    if [ -n "$bad" ]; then echo "$f loads libraries from outside macOS and its bundle:" >&2; echo "$bad" >&2; return 1; fi
  done
}

# WSJT-X 3.0.1 for Apple Silicon. Its installer puts the command-line programs in /usr/local/wsjtx with their libraries
# in /usr/local/wsjtx/lib, found through @loader_path/lib, so that folder is relocatable as it is. The installer is only
# unpacked (pkgutil), never run. SHA-256 of wsjtx-3.0.1-arm64-macOS.pkg (64,200,476 bytes), computed from a download of
# the SourceForge URL below on 2026-12-17.
wsjtx_version=3.0.1
fetch "wsjtx-$wsjtx_version-arm64-macOS.pkg" \
  "https://sourceforge.net/projects/wsjt/files/wsjtx-$wsjtx_version/wsjtx-$wsjtx_version-arm64-macOS.pkg/download" \
  31cf41da282148490d442e33bc8f377886ab3184df55fb70d1776e1ad761166e
if [ ! -x "$ROOT/wsjtx/bin/jt9" ] || [ "$(cat "$ROOT/wsjtx/VERSION" 2>/dev/null)" != "$wsjtx_version" ]; then
  tmp=$(mktemp -d)
  pkgutil --expand-full "$dl/wsjtx-$wsjtx_version-arm64-macOS.pkg" "$tmp/pkg" > /dev/null
  src="$tmp/pkg/wsjtx-component.pkg/Payload/usr/local/wsjtx"
  rm -rf "$ROOT/wsjtx"
  mkdir -p "$ROOT/wsjtx/bin"
  cp "$src/jt9" "$src/wsprd" "$src/ft8code" "$ROOT/wsjtx/bin/"
  cp -R "$src/lib" "$ROOT/wsjtx/bin/lib"
  mkdir -p "$ROOT/wsjtx/licences"
  cp "$tmp/pkg/wsjtx-component.pkg/Payload/Applications/wsjtx.app/Contents/Resources/COPYING" "$ROOT/wsjtx/licences/COPYING" 2>/dev/null \
    || find "$tmp/pkg" -name COPYING -path '*wsjtx*' -exec cp {} "$ROOT/wsjtx/licences/COPYING" \; -quit
  echo "$wsjtx_version" > "$ROOT/wsjtx/VERSION"
  rm -rf "$tmp"
fi
check_self_contained "$ROOT/wsjtx/bin/jt9" "$ROOT/wsjtx/bin/wsprd"

# Hamlib, static, into third_party/$2.
build_hamlib() {
  local version="$1" folder="$2" sha="$3" tmp
  fetch "hamlib-$version.tar.gz" "https://github.com/Hamlib/Hamlib/releases/download/$version/hamlib-$version.tar.gz" "$sha"
  if [ -x "$ROOT/$folder/bin/rigctld" ] && [ "$(cat "$ROOT/$folder/VERSION" 2>/dev/null)" = "$version" ]; then return; fi
  tmp=$(mktemp -d)
  tar -xzf "$dl/hamlib-$version.tar.gz" -C "$tmp"
  (
    cd "$tmp/hamlib-$version"
    ./configure --prefix="$tmp/out" --disable-shared --enable-static --without-cxx-binding --disable-winradio \
      --without-libusb --without-readline --without-xml-support --without-indi > /dev/null
    # Hamlib's many compiler warnings go to a log, shown only if the build fails.
    make -j"$jobs" > build.log 2>&1 || { tail -50 build.log >&2; exit 1; }
    make install > /dev/null 2>&1
  )
  rm -rf "${ROOT:?}/$folder"
  mkdir -p "$ROOT/$folder/bin"
  cp "$tmp/out/bin/rigctld" "$tmp/out/bin/rigctl" "$ROOT/$folder/bin/"
  cp "$tmp/hamlib-$version/COPYING" "$tmp/hamlib-$version/COPYING.LIB" "$ROOT/$folder/" 2>/dev/null || true
  echo "$version" > "$ROOT/$folder/VERSION"
  rm -rf "$tmp"
}
# SHA-256 of the GitHub release source tarballs: 4.6.5 computed from a download on 2026-12-17 (2,947,731 bytes); 4.7.2
# as CI's Linux job pins it (it matches the SHA-1 SourceForge publishes).
build_hamlib 4.6.5 hamlib 90d6f1dba59417c00f8f4545131c7efd31930cd0e178598980a8210425e3852e
build_hamlib 4.7.2 hamlib47 ae1fcf2dbc80ea0786ea8f047b09399c3f7737d1930442f61a031708ed33e88f
check_self_contained "$ROOT/hamlib/bin/rigctld" "$ROOT/hamlib47/bin/rigctld"

# PortAudio 19.7.0, the last stable release. SHA-256 of pa_stable_v190700_20210406.tgz, computed from a download of the
# URL below on 2026-12-17. Its install name is @rpath/libportaudio.2.dylib; Costas loads it by its full path.
fetch pa_stable_v190700_20210406.tgz https://files.portaudio.com/archives/pa_stable_v190700_20210406.tgz \
  47efbf42c77c19a05d22e627d42873e991ec0c1357219c0d74ce6a2948cb2def
if [ ! -f "$ROOT/portaudio/lib/libportaudio.2.dylib" ] || [ "$(cat "$ROOT/portaudio/VERSION" 2>/dev/null)" != 19.7.0 ]; then
  tmp=$(mktemp -d)
  tar -xzf "$dl/pa_stable_v190700_20210406.tgz" -C "$tmp"
  cmake -S "$tmp/portaudio" -B "$tmp/build" -DCMAKE_BUILD_TYPE=Release -DCMAKE_OSX_ARCHITECTURES=arm64 \
    -DCMAKE_OSX_DEPLOYMENT_TARGET="$MACOSX_DEPLOYMENT_TARGET" -DPA_BUILD_SHARED=ON -DPA_BUILD_STATIC=OFF -DCMAKE_POLICY_VERSION_MINIMUM=3.5 > /dev/null
  cmake --build "$tmp/build" -j "$jobs" > /dev/null
  lib=$(find "$tmp/build" -name 'libportaudio*.dylib' -type f | head -1)
  [ -n "$lib" ] || { echo "PortAudio built no library" >&2; exit 1; }
  rm -rf "$ROOT/portaudio"
  mkdir -p "$ROOT/portaudio/lib"
  cp "$lib" "$ROOT/portaudio/lib/libportaudio.2.dylib"
  install_name_tool -id @rpath/libportaudio.2.dylib "$ROOT/portaudio/lib/libportaudio.2.dylib"
  cp "$tmp/portaudio/LICENSE.txt" "$ROOT/portaudio/LICENSE.txt"
  echo 19.7.0 > "$ROOT/portaudio/VERSION"
  rm -rf "$tmp"
fi
check_self_contained "$ROOT/portaudio/lib/libportaudio.2.dylib"

# Programs and libraries copied or built here are not quarantined, but install_name_tool invalidates a signature, so
# everything is signed again ad hoc, which Apple Silicon needs before it runs any code.
find "$ROOT/wsjtx" "$ROOT/hamlib" "$ROOT/hamlib47" "$ROOT/portaudio" -type f \( -perm -u+x -o -name '*.dylib' -o -path '*/lib/*' \) \
  -exec codesign --force --sign - {} \; 2> /dev/null
"$ROOT/hamlib/bin/rigctld" --version
"$ROOT/hamlib47/bin/rigctld" --version
"$ROOT/wsjtx/bin/jt9" -h > /dev/null 2>&1 || [ $? -le 1 ] || { echo "jt9 did not start" >&2; exit 1; }
echo done
