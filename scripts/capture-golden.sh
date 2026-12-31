#!/usr/bin/env bash
# Captures golden decoder output for each sample WAV by running jt9 directly with the
# same options Jt9Decoder uses. Re-run only when the pinned jt9 version changes on purpose.
# Usage: scripts/capture-golden.sh [path/to/jt9] [series]
# With a series (such as 3.0), writes <sample>.golden-<series>.txt, which GoldenDecodeTests uses for a jt9 of that
# WSJT-X series (its decodes differ a little from 2.7's in order, signal reports and a priori flags); without one,
# <sample>.golden.txt, used for every other version.
set -euo pipefail
JT9=${1:-$(command -v jt9 || echo third_party/wsjtx/bin/jt9)}
SERIES=${2:-}
ROOT=$(cd "$(dirname "$0")/.." && pwd)
VERSION=$("$(dirname "$JT9")/wsjtx_app_version" -v 2>/dev/null || echo unknown)

# Per-sample decode context (my call, grid, dx call, qso progress). Default: none.
declare -A CTX=(
  [260101_000030]="-c W7LIT -G DN40"
  [260101_000045]="-c W7LIT -G DN40"
  [260101_000100]="-c W7LIT -G DN40 -x K1ABC -Q 1"
)

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
for wav in "$ROOT"/samples/ft8/*.wav "$ROOT"/samples/ft4/*.wav; do
  name=$(basename "$wav" .wav)
  case "$wav" in */ft4/*) mode=(-5 -p 7) ;; *) mode=(-8) ;; esac
  ctx=${CTX[$name]:-}
  q=""
  # shellcheck disable=SC2086
  set -- $ctx
  # Mirror Jt9Decoder.BuildArguments ordering.
  args=("${mode[@]}" -d 3 -L 200 -H 3000 -f 1500)
  while [ $# -gt 0 ]; do
    case "$1" in -Q) q="$2"; shift 2 ;; *) args+=("$1" "$2"); shift 2 ;; esac
  done
  [ -n "$q" ] && args+=(-Q "$q")
  cp "$wav" "$work/"
  out="${wav%.wav}.golden${SERIES:+-$SERIES}.txt"
  {
    echo "# jt9 golden output. $VERSION"
    echo "# args: $ctx"
    (cd "$work" && "$JT9" "${args[@]}" -e "$(dirname "$JT9")" -a "$work" -t "$work" "$(basename "$wav")")
  } > "$out"
  echo "$out: $(grep -c -v '^[#<]' "$out") decodes"
  rm -f "$work"/*
done

# FT2 has no jt9 mode of its own here: Costas decodes it as FT4 from audio stretched to twice its length
# (docs/12-ft2.md), so its golden output is what DecodeCli prints through that path, decodes already mapped back to
# FT2 ('*' lines, frequency doubled, DT in the FT2 slot). Whole-band FT2 decodes reach 4 kHz.
for wav in "$ROOT"/samples/ft2/*.wav; do
  [ -e "$wav" ] || continue
  out="${wav%.wav}.golden${SERIES:+-$SERIES}.txt"
  {
    echo "# jt9 golden output through the FT2 stretch. $VERSION"
    echo "# args: -H 4000"
    dotnet run --project "$ROOT/tools/Ft8Client.DecodeCli" -- --ft2 --high 4000 --jt9 "$JT9" "$wav"
  } > "$out"
  echo "$out: $(grep -c -v '^[#<]' "$out") decodes"
done
