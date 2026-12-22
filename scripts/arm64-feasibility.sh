#!/usr/bin/env bash
# Costas - a station-centric FT8/FT4 client.
# Copyright (C) 2026 Costas contributors. GPLv3; see LICENSE.
#
# Roadmap story #295 (Costas Blackbox, Raspberry Pi feasibility), the part that needs no Pi: on a Linux ARM64 machine,
# check that Costas builds and its receive-side tests pass, that the distribution's ARM64 jt9 and rigctld work with it,
# and time FT8/FT4 decodes of the sample recordings. Writes a Markdown report to artifacts/arm64-report.md.
# A cloud ARM64 server is much faster than a Raspberry Pi, so these times are a floor, not a Pi measurement.
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p artifacts
report=artifacts/arm64-report.md
cli=tools/Ft8Client.DecodeCli/bin/Release/net10.0/Ft8Client.DecodeCli.dll

{
  echo "# ARM64 feasibility run"
  echo
  echo "- Date (UTC): $(date -u +%Y-%m-%dT%H:%MZ)"
  echo "- Machine: $(uname -m), $(nproc) cores, $(lscpu 2>/dev/null | sed -n 's/^Model name: *//p' | head -1)"
  echo "- OS: $(. /etc/os-release && echo "$PRETTY_NAME")"
  echo "- .NET: $(dotnet --version)"
  echo "- jt9: $(dpkg-query -W -f='${Package} ${Version} ${Architecture}' wsjtx 2>/dev/null || echo 'not from a package') ($(command -v jt9 || echo missing))"
  echo "- rigctld: $(rigctld --version 2>/dev/null | head -1 || echo missing)"
  echo "- PortAudio: $(dpkg-query -W -f='${Package} ${Version} ${Architecture}' libportaudio2 2>/dev/null || echo missing)"
  echo
} > "$report"

dotnet build -c Release
# The receive side and the radio link: Core, decoding (jt9), rig (rigctld) and audio. The App tests need no ARM64
# specific check beyond building, and take longest.
for p in Core Decoding Rig Audio; do
  if dotnet test --project "tests/Ft8Client.$p.Tests" -c Release --no-build > "artifacts/arm64-tests-$p.txt" 2>&1; then r=passed; else r=FAILED; fi
  summary=$(grep -E '^\s*(total|failed|skipped):' "artifacts/arm64-tests-$p.txt" | xargs || true)
  echo "- Tests $p: $r ($summary)" >> "$report"
done

# The app itself for linux-arm64 (Avalonia, Skia and SQLite natives included): it must publish, not just build.
if dotnet publish src/Ft8Client.App -c Release -r linux-arm64 --self-contained -o artifacts/costas-linux-arm64 > artifacts/arm64-publish.txt 2>&1; then
  echo "- App publish linux-arm64: ok ($(du -sh artifacts/costas-linux-arm64 | cut -f1))" >> "$report"
  for lib in libSkiaSharp.so libHarfBuzzSharp.so libe_sqlite3.so; do
    f=$(find artifacts/costas-linux-arm64 -name "$lib" | head -1)
    if [ -n "$f" ]; then echo "  - $lib: $(file -b "$f" | cut -d, -f1-2)"; else echo "  - $lib: missing"; fi >> "$report"
  done
else
  echo "- App publish linux-arm64: FAILED (see arm64-publish.txt)" >> "$report"
fi

# Decode times through the distribution's jt9: one jt9 per file (as a first decode does), then one jt9 kept running
# with shared memory (as the app does).
decode() { # mode-flag folder extra-args...
  local flag=$1 dir=$2; shift 2
  dotnet "$cli" "$flag" --golden --time "$@" "$dir" 2>&1 | tee -a artifacts/arm64-decodes.txt | sed -n 's/^# \([0-9.]*\) s$/\1/p'
}
stats() { sort -n | awk '{a[NR]=$1} END {if (NR==0) {print "no decodes timed"; exit} printf "%d files, median %.2f s, max %.2f s", NR, a[int((NR+1)/2)], a[NR]}'; }
{
  echo
  echo "## Decode times (sample recordings, depth 3)"
  echo
  echo "- FT8, one jt9 per file: $(decode --ft8 samples/ft8 | stats)"
  echo "- FT8, jt9 kept running: $(decode --ft8 samples/ft8 --keep-running | stats)"
  echo "- FT4, one jt9 per file: $(decode --ft4 samples/ft4 | stats)"
  echo "- FT4, jt9 kept running: $(decode --ft4 samples/ft4 --keep-running | stats)"
  echo
  echo "An FT8 decode that starts at the 13.6 s cut-off has about 1.4 s before the next slot begins, and FT4 slots are"
  echo "half as long: times well under that leave room for a slower Pi, times near it do not."
} >> "$report"

cat "$report"
if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then cat "$report" >> "$GITHUB_STEP_SUMMARY"; fi
grep -q FAILED "$report" && exit 1 || exit 0
