#!/bin/bash
# The game's own code under plain Mono, engine stubbed (docs/fast-verification.md, D). Loads saves with the game's own
# types and save reader, then runs the mod's state-hash code on them. Cloud or PC; needs mono, mcs and the game dlls.
#
#   tools/savemodel/run.sh <Managed> load   <save.zks|folder> ...     load every json of each save, round-trip check
#   tools/savemodel/run.sh <Managed> digest <save A> [<save B>]       the mod's statehash sums: A twice, or A against B
#   tools/savemodel/run.sh <Managed> check [<folder of .zks>]         every save: loads, and its sums are the same twice
#                                                                     (default folder: /mnt/project-files/fixtures)
# A save is a .zks, an unzipped one, or a joined copy's / the host's "state-dump" folder (Mods/KingmakerCoop/logs/state/,
# written at the end of every failing scenario): `digest <host's folder> <joined copy's folder>` compares two copies.
#
# <Managed>: the game's Managed folder (cloud: /mnt/project-files/gamelibs, which also holds UnityModManager/).
# Blueprint names: $KC_BP_NAMES (default /mnt/project-files/blueprint-names.tsv; made by the bpdump tool on the PC).
# Everything is made in a scratch folder ($KC_SAVEMODEL_DIR, default /tmp/kc-savemodel), never in the repository.
# Never point it at the owner's real install or saves: copy saves out first. Saves (*.zks) are never committed.
set -euo pipefail
cd "$(dirname "$0")/../.."
[ $# -ge 2 ] || { sed -n '5,10p' "$0"; exit 2; }
M="$1"; MODE="$2"; shift 2
if [ "$MODE" = check ]; then
    F="${1:-/mnt/project-files/fixtures}"; bad=0; n=0
    for z in "$F"/*.zks; do
        [ -f "$z" ] || continue; n=$((n+1))
        if out=$("$0" "$M" digest "$z" 2>&1); then echo "ok   $(basename "$z"): $(echo "$out" | grep -c ': in step (') sections in step twice"
        else bad=$((bad+1)); echo "FAIL $(basename "$z")"; echo "$out" | tail -15 | sed 's/^/     /'; fi
    done
    echo "savemodel check: $n saves, $bad failed"; [ $n -gt 0 ] && [ $bad -eq 0 ]; exit $?
fi
[ $# -ge 1 ] || { sed -n '5,10p' "$0"; exit 2; }
NAMES="${KC_BP_NAMES:-/mnt/project-files/blueprint-names.tsv}"
W="${KC_SAVEMODEL_DIR:-/tmp/kc-savemodel}"; RUN="$W/run"; mkdir -p "$RUN/data" "$W/saves"
H12="$M/UnityModManager/0Harmony12.dll"; [ -f "$H12" ] || H12=$(dirname "$M")/UnityModManager/0Harmony12.dll
UMM="$(dirname "$H12")/UnityModManager.dll"
CECIL=$(ls /usr/lib/mono/gac/Mono.Cecil/0.11.*/Mono.Cecil.dll 2>/dev/null | head -1)
[ -n "$CECIL" ] || { echo "savemodel: Mono.Cecil.dll not found (it comes with mono-devel)" >&2; exit 2; }
HERE=tools/savemodel

# 1. engine-free copies of the game's dlls (once per game version; about 10 s)
if [ ! -f "$RUN/Assembly-CSharp.dll" ] || [ "$HERE/Prep.cs" -nt "$RUN/Assembly-CSharp.dll" ]; then
    mcs -nologo -out:"$W/prep.exe" -r:"$CECIL" $HERE/Prep.cs
    mono "$W/prep.exe" "$M" "$RUN" "$RUN/data" | tail -1
    cp "$H12" "$UMM" "$RUN/"
fi
# 2. the mod (digest only), built against the real dlls
if [ "$MODE" = digest ]; then
    DLL=bin/mcs/KingmakerCoop.dll
    if [ ! -f "$DLL" ] || [ -n "$(find src -name '*.cs' -newer "$DLL" | head -1)" ]; then
        tools/build-mcs.sh "$M" "$H12" "$UMM" > "$W/build.log" 2>&1 || { tail -20 "$W/build.log"; exit 1; }
        git checkout -q -- hooks/ 2>/dev/null || true
    fi
    cp "$DLL" "$RUN/"
fi
REFS=(); for f in "$RUN"/*.dll; do REFS+=("-r:$f"); done
if [ "$MODE" = load ]; then
    mcs -nologo -nowarn:1701,1702,1685 "${REFS[@]}" -out:"$RUN/load.exe" $HERE/Load.cs src/StateHash.cs
    EXE=load.exe
else
    mcs -nologo -nowarn:1701,1702,1685 "${REFS[@]}" -out:"$RUN/digest.exe" -main:Digest $HERE/Digest.cs $HERE/Load.cs
    EXE=digest.exe
fi
# 3. saves: a .zks is unzipped into the scratch folder
DIRS=()
for s in "$@"; do
    if [ -d "$s" ]; then DIRS+=("$(cd "$s" && pwd)"); continue; fi
    d="$W/saves/$(basename "$s" .zks)"; rm -rf "$d"; mkdir -p "$d"; unzip -oq "$s" -d "$d"; DIRS+=("$d")
done
cd "$RUN"
exec mono "$EXE" "$NAMES" "${DIRS[@]}"
