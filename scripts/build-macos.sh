#!/usr/bin/env bash
# Costas - a station-centric FT8/FT4 client.
# Copyright (C) 2026 Costas contributors. GPLv3; see LICENSE.
#
# Builds the Mac version (Apple Silicon): Costas.app with jt9, Hamlib and PortAudio inside it, signed ad hoc, in a disk
# image to drag into Applications. Run on a Mac after third_party/fetch-macos.sh.
# Output: artifacts/Costas-<version>-macos-arm64.dmg and its .sha256.
#
# Ad hoc signing is not a Developer ID: it only gives Apple Silicon the signature it needs to run any code. Gatekeeper
# still blocks the first start of a downloaded copy until the operator allows it in System Settings › Privacy &
# Security, and each new version is a new signature to macOS, which may ask again for the microphone and keychain.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd)
cd "$ROOT"
[ "$(uname -s)" = Darwin ] || { echo "build-macos.sh runs on macOS" >&2; exit 1; }
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
# Release builds are <major>.<minor>.<CI run number>, as on Windows and Linux.
[ -n "${1:-}" ] && version="${version%.*}.$1"
art="$ROOT/artifacts"
name="Costas-$version-macos-arm64"
work="$art/macos"
app="$work/Costas.app"
rm -rf "$work" "$art/$name.dmg" "$art/$name.dmg.sha256"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
for need in wsjtx/bin/jt9 wsjtx/bin/wsprd hamlib/bin/rigctld hamlib47/bin/rigctld portaudio/lib/libportaudio.2.dylib; do
  [ -e "third_party/$need" ] || { echo "third_party/$need is missing: run third_party/fetch-macos.sh first" >&2; exit 1; }
done

dotnet publish src/Ft8Client.App -c Release -r osx-arm64 --self-contained -o "$app/Contents/MacOS" "-p:Version=$version"
rm -f "$app/Contents/MacOS/"*.pdb "$app/Contents/MacOS/"*.xml
[ -x "$app/Contents/MacOS/Costas" ] || { echo "Costas missing from the publish output" >&2; exit 1; }

# What Costas runs beside it, where it looks: third_party/<name>/bin beside the app (Jt9Locator, HamlibModels), and
# PortAudio beside the app (PortAudioLibrary).
mkdir -p "$app/Contents/MacOS/third_party"
cp -R third_party/wsjtx third_party/hamlib third_party/hamlib47 "$app/Contents/MacOS/third_party/"
rm -f "$app/Contents/MacOS/third_party/wsjtx/bin/ft8code"
cp third_party/portaudio/lib/libportaudio.2.dylib "$app/Contents/MacOS/"
mkdir -p "$app/Contents/MacOS/third_party/licences"
cp third_party/portaudio/LICENSE.txt "$app/Contents/MacOS/third_party/licences/portaudio.txt"
cat > "$app/Contents/MacOS/third_party/THIRD-PARTY.txt" <<'TXT'
Costas for Mac carries these programs, unmodified, as separate executables:

jt9 and wsprd (the FT8/FT4 and WSPR decoders), with the libraries they load, from the official WSJT-X 3.0.1
installer for Apple Silicon (wsjtx-3.0.1-arm64-macOS.pkg). WSJT-X - GNU GPL version 3.
Source: https://sourceforge.net/projects/wsjt/files/  Licence: wsjtx/licences/COPYING

rigctld and rigctl, Hamlib 4.6.5 (hamlib) and 4.7.2 (hamlib47, the Yaesu FTX-1 only), built from Hamlib's source
releases. Hamlib - GNU LGPL version 2.1 and GPL version 2. Source: https://github.com/Hamlib/Hamlib/releases

libportaudio.2.dylib, PortAudio 19.7.0, built from its source release. MIT licence: licences/portaudio.txt.
Source: https://files.portaudio.com/
TXT
cp LICENSE "$app/Contents/Resources/LICENSE.txt"

# The icon: the master drawing at every size macOS asks for (sips scales the 256 px drawing up for the 512 px ones).
iconset="$work/costas.iconset"
mkdir -p "$iconset"
for s in 16 32 128 256 512; do
  sips -z "$s" "$s" src/Ft8Client.App/Assets/costas-256.png --out "$iconset/icon_${s}x${s}.png" > /dev/null
  d=$((s * 2))
  sips -z "$d" "$d" src/Ft8Client.App/Assets/costas-256.png --out "$iconset/icon_${s}x${s}@2x.png" > /dev/null
done
iconutil -c icns "$iconset" -o "$app/Contents/Resources/costas.icns"

# NSMicrophoneUsageDescription is what lets macOS ask the operator for the microphone (every audio input counts); an app
# without it is refused without asking.
sed "s/@VERSION@/$version/g" packaging/macos/Info.plist > "$app/Contents/Info.plist"
plutil -lint "$app/Contents/Info.plist" > /dev/null

# Ad hoc signatures, innermost first: every file in Contents/MacOS, then the program, then the bundle, which seals the
# rest. codesign counts every file in Contents/MacOS as code, .NET assemblies too, so each is signed on its own (as
# Avalonia's macOS deployment guide does); a file that is not Mach-O keeps its signature in extended attributes.
find "$app/Contents/MacOS" -type f ! -path "$app/Contents/MacOS/Costas" -print0 |
  while IFS= read -r -d '' f; do
    if file -b "$f" | grep -q Mach-O; then
        # Remove the old signature first: some .NET runtime libraries carry one whose Apple timestamp and signing time
        # are about three minutes apart, and codesign refuses to replace that ("timestamps differ by 182 seconds").
        codesign --remove-signature "$f" 2>/dev/null || true  # an unsigned file has nothing to remove
    fi
    codesign --force --timestamp=none --sign - "$f"
  done
# The program itself carries only the linker's signature, which has no timestamp, so it is replaced in place.
codesign --force --timestamp=none --sign - "$app/Contents/MacOS/Costas"
codesign --force --timestamp=none --sign - "$app"
codesign --display --verbose=2 "$app"
codesign --verify --deep --strict "$app"

# The disk image: Costas.app and a link to Applications to drag it onto.
img="$work/image"
mkdir -p "$img"
ditto "$app" "$img/Costas.app"
ln -s /Applications "$img/Applications"
cp packaging/macos/README.txt "$img/Read me first.txt"
# hdiutil sometimes fails with "Resource busy" on a fresh runner while macOS still holds the image's files or a
# just-detached volume; trying again a few seconds later works.
for attempt in 1 2 3; do
    if hdiutil create -volname Costas -srcfolder "$img" -fs HFS+ -format UDZO -ov "$art/$name.dmg" > /dev/null; then
        break
    fi
    if [ "$attempt" -eq 3 ]; then
        echo "hdiutil could not create the disk image after 3 tries" >&2
        exit 1
    fi
    echo "hdiutil failed (try $attempt of 3); trying again in 10 s" >&2
    sleep 10
done
(cd "$art" && shasum -a 256 "$name.dmg" | cut -d' ' -f1 > "$name.dmg.sha256")
echo "$art/$name.dmg"
