#!/usr/bin/env bash
# Costas - a station-centric FT8/FT4 client.
# Copyright (C) 2026 Costas contributors. GPLv3; see LICENSE.
#
# Checks the Mac disk image the way an operator uses it: Costas.app copied out of it starts, finds the jt9, wsprd and
# rigctld inside it, and closes cleanly on SIGTERM (as logging out does), stopping what it started. Also decodes a sample
# through the bundled jt9 and checks the signatures and the microphone prompt text. Run on a Mac after build-macos.sh.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd)
dmg=$(ls "$ROOT"/artifacts/Costas-*-macos-arm64.dmg | head -1)
# /var is a link to /private/var on macOS, and Costas logs the real path.
tmp=$(cd "$(mktemp -d)" && pwd -P)
mnt="$tmp/mnt"
mkdir -p "$mnt"
cleanup() {
  [ -n "${pid:-}" ] && kill -9 "$pid" 2> /dev/null || true
  hdiutil detach "$mnt" -quiet 2> /dev/null || true
}
trap cleanup EXIT

echo "Disk image: $dmg"
[ "$(shasum -a 256 "$dmg" | cut -d' ' -f1)" = "$(cat "$dmg.sha256")" ] || { echo "The .sha256 does not match the image" >&2; exit 1; }
hdiutil attach "$dmg" -nobrowse -readonly -mountpoint "$mnt" -quiet
[ -L "$mnt/Applications" ] || { echo "The image has no Applications link to drag onto" >&2; exit 1; }
[ -f "$mnt/Read me first.txt" ] || { echo "The image has no Read me first.txt" >&2; exit 1; }
ditto "$mnt/Costas.app" "$tmp/Costas.app"
hdiutil detach "$mnt" -quiet
app="$tmp/Costas.app"
macos="$app/Contents/MacOS"

codesign --verify --deep --strict "$app"
plist="$app/Contents/Info.plist"
[ "$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$plist")" = Costas ]
/usr/libexec/PlistBuddy -c 'Print :NSMicrophoneUsageDescription' "$plist" | grep -q 'sound card' \
  || { echo "Info.plist has no microphone prompt text; macOS would refuse every audio input without asking" >&2; exit 1; }
[ "$(file -b "$macos/Costas")" = "Mach-O 64-bit executable arm64" ] || { file "$macos/Costas"; exit 1; }

# Everything Costas runs is inside the app and loads nothing from outside macOS and the app.
for f in "$macos/third_party/wsjtx/bin/jt9" "$macos/third_party/wsjtx/bin/wsprd" "$macos/third_party/hamlib/bin/rigctld" \
         "$macos/third_party/hamlib47/bin/rigctld" "$macos/libportaudio.2.dylib"; do
  [ -f "$f" ] || { echo "Missing from the app: ${f#$macos/}" >&2; exit 1; }
  bad=$(otool -L "$f" | tail -n +2 | awk '{print $1}' | grep -vE '^(/usr/lib/|/System/Library/|@loader_path/|@rpath/|@executable_path/)' || true)
  [ -z "$bad" ] || { echo "${f#$macos/} loads $bad" >&2; exit 1; }
done
"$macos/third_party/hamlib/bin/rigctld" --version | grep -q 'Hamlib 4.6.5'
"$macos/third_party/hamlib47/bin/rigctld" --version | grep -q 'Hamlib 4.7.2'
decodes=$(dotnet run --project "$ROOT/tools/Ft8Client.DecodeCli" -c Release -- --jt9 "$macos/third_party/wsjtx/bin/jt9" "$ROOT/samples/ft8/181201_180245.wav")
echo "$decodes" | tail -3
[ "$(echo "$decodes" | grep -c '~')" -ge 5 ] || { echo "The bundled jt9 did not decode the sample" >&2; exit 1; }

# Start it as the operator would (with a home of its own) and wait for it to say what it found.
home="$tmp/home"
"$macos/Costas" --home "$home" > "$tmp/stdout.txt" 2>&1 &
pid=$!
log=""
for _ in $(seq 1 90); do
  log=$(cat "$home"/logs/*.log 2> /dev/null || true)
  if echo "$log" | grep -q 'WSPR decoder:'; then break; fi
  kill -0 "$pid" 2> /dev/null || { cat "$tmp/stdout.txt"; echo "$log"; echo "Costas exited during start-up" >&2; exit 1; }
  sleep 1
done
echo "$log" | grep -E 'Decoder:|WSPR decoder:' || true
echo "$log" | grep -q "Decoder: $macos/third_party/wsjtx/bin/jt9" || { echo "$log" | tail -40; echo "Costas did not use its own jt9" >&2; exit 1; }
echo "$log" | grep -q "WSPR decoder: $macos/third_party/wsjtx/bin/wsprd" || { echo "Costas did not use its own wsprd" >&2; exit 1; }
if echo "$log" | grep -q 'No audio:'; then echo "$log" | grep 'No audio:'; echo "PortAudio did not start" >&2; exit 1; fi

# SIGTERM closes it like its close button: it exits, and leaves none of the programs inside it running.
kill -TERM "$pid"
for _ in $(seq 1 30); do kill -0 "$pid" 2> /dev/null || break; sleep 1; done
if kill -0 "$pid" 2> /dev/null; then echo "Costas did not close within 30 s of SIGTERM" >&2; exit 1; fi
pid=""
if pgrep -f "$macos/third_party/" > /dev/null; then pgrep -fl "$macos/third_party/"; echo "Costas left programs running" >&2; exit 1; fi
echo "The Mac app starts, finds what it carries and closes cleanly"
