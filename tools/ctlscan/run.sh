#!/bin/bash
# Controller and namespace sweep (docs/research/controller-sweep.md): which parts of the game's code the mod hooks or names.
# Game-free; needs mono, mcs, Mono.Cecil (mono-devel) and the game's Assembly-CSharp.dll.
#
#   tools/ctlscan/run.sh <Managed>        writes $KC_CTL_DIR/controllers.tsv and namespaces.tsv (default /tmp/ctlscan)
#                                         and prints the controllers and game namespaces the mod neither hooks nor names
# The IL of any member: tools/driftscan/run.sh <Managed> il <pattern>; its callers: ... callers <T::M>.
set -euo pipefail
cd "$(dirname "$0")/../.."
[ $# -ge 1 ] || { sed -n '2,8p' "$0"; exit 2; }
M="$1"; W="${KC_CTL_DIR:-/tmp/ctlscan}"; mkdir -p "$W"
CECIL=$(ls /usr/lib/mono/gac/Mono.Cecil/0.11.*/Mono.Cecil.dll 2>/dev/null | head -1)
[ -n "$CECIL" ] || { echo "ctlscan: Mono.Cecil.dll not found (it comes with mono-devel)" >&2; exit 2; }
cp "$CECIL" "$W/"
mcs -nologo -out:"$W/scan.exe" -r:"$CECIL" tools/ctlscan/Scan.cs
A="$M/Assembly-CSharp.dll"; H=$(ls hooks/hooks-*.txt | head -1)
mono "$W/scan.exe" ctl "$A" "$H" src > "$W/controllers.tsv"
mono "$W/scan.exe" ns "$A" "$H" src > "$W/namespaces.tsv"
echo "ctlscan: $(($(wc -l < "$W/controllers.tsv") - 1)) controllers, $(awk -F'\t' 'NR>1 && $3==0 && $4=="no"' "$W/controllers.tsv" | wc -l) neither hooked nor named; table in $W/controllers.tsv"
awk -F'\t' 'NR>1 && $3==0 && $4=="no" {print "  " $1 "\t" $2}' "$W/controllers.tsv"
echo "ctlscan: game namespaces (UI, visuals, sound, tools left out) with 8+ methods that the mod neither hooks nor names a type of:"
awk -F'\t' 'NR>1 && $3>=8 && $4==0 && $5==0' "$W/namespaces.tsv" | grep -v -E '^(Kingmaker\.(Visual|UI|Assets|TextTools|Localization|QA|Test|Sound|Cheats|Utility|Editor|Bundles|ResourceLinks|Blueprints\.(Validation|Encyclopedia|Credits|Console)|Console)|Rewired|UIExtension|InputModules|Owlcat|TMPro|UnityEngine)' | sort -t$'\t' -k3 -n -r | awk -F'\t' '{print "  " $1 "\t" $3 " methods"}'
