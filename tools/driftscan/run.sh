#!/bin/bash
# Drift sweep (docs/research/unhooked-drift.md): every game method that draws randomness (UnityEngine.Random,
# System.Random, LinqExtensions.Random/Shuffle/WeightedRandom, rule dice) or reads a clock (Time.*, DateTime.Now,
# Stopwatch, Guid.NewGuid), whether the mod hooks it, and the hooked methods up to 5 calls above it. Game-free; needs
# mono, mcs, Mono.Cecil (mono-devel) and the game's Assembly-CSharp.dll.
#
#   tools/driftscan/run.sh <Managed>                       writes $KC_DRIFT_DIR/scan.tsv (default /tmp/drift)
#   tools/driftscan/run.sh <Managed> callers <T::M> ...    direct callers of members (nested types with +, ctor .ctor)
#   tools/driftscan/run.sh <Managed> il <pattern> ...      IL of methods whose "Type::Method" contains the pattern
set -euo pipefail
cd "$(dirname "$0")/../.."
[ $# -ge 1 ] || { sed -n '2,9p' "$0"; exit 2; }
M="$1"; shift; W="${KC_DRIFT_DIR:-/tmp/drift}"; mkdir -p "$W"
CECIL=$(ls /usr/lib/mono/gac/Mono.Cecil/0.11.*/Mono.Cecil.dll 2>/dev/null | head -1)
[ -n "$CECIL" ] || { echo "driftscan: Mono.Cecil.dll not found (it comes with mono-devel)" >&2; exit 2; }
cp "$CECIL" "$W/"
mcs -nologo -out:"$W/scan.exe" -r:"$CECIL" tools/driftscan/Scan.cs
mcs -nologo -out:"$W/il.exe" -r:"$CECIL" tools/driftscan/Il.cs
A="$M/Assembly-CSharp.dll"; H=$(ls hooks/hooks-*.txt | head -1)
case "${1:-}" in
  callers) shift; mono "$W/scan.exe" "$A" "$H" "$@" ;;
  il) shift; mono "$W/il.exe" "$A" "$@" ;;
  *) mono "$W/scan.exe" "$A" "$H" > "$W/scan.tsv"
     echo "driftscan: $(wc -l < "$W/scan.tsv") methods ($(awk -F'\t' '$3!="cosmetic?"' "$W/scan.tsv" | wc -l) outside UI and visuals); table in $W/scan.tsv" ;;
esac
