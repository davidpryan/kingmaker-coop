#!/bin/bash
# Builds KingmakerCoop.dll with Mono's mcs, for machines without the .NET SDK.
# Usage: tools/build-mcs.sh "<folder containing Assembly-CSharp.dll>" "<path to 0Harmony12.dll>" [path to UnityModManager.dll]
# Without the third argument it compiles against tools/UnityModManagerRef.cs, a signatures-only stand-in
# built as a separate assembly named UnityModManager (never compile that file into the mod itself).
set -euo pipefail
MANAGED="$1"; HARMONY="$2"; UMM="${3:-}"
OUT="$(cd "$(dirname "$0")/.." && pwd)/bin/mcs"
mkdir -p "$OUT/ref"
if [ -z "$UMM" ]; then
  mcs -langversion:6 -target:library -nostdlib -noconfig -out:"$OUT/ref/UnityModManager.dll" \
      -r:"$MANAGED/mscorlib.dll" -r:"$MANAGED/System.dll" -r:"$MANAGED/System.Core.dll" "$(dirname "$0")/UnityModManagerRef.cs"
  UMM="$OUT/ref/UnityModManager.dll"
fi
ARGS=(-langversion:6 -target:library -nostdlib -noconfig -out:"$OUT/KingmakerCoop.dll" -r:"$HARMONY" -r:"$UMM"
      -r:"$MANAGED/mscorlib.dll" -r:"$MANAGED/System.dll" -r:"$MANAGED/System.Core.dll"
      -r:"$MANAGED/Assembly-CSharp.dll" -r:"$MANAGED/Assembly-CSharp-firstpass.dll")
for f in "$MANAGED"/UnityEngine*.dll; do ARGS+=("-r:$f"); done
# The windowless level-up call used by the test bot has a JToken parameter.
[ -f "$MANAGED/Newtonsoft.Json.dll" ] && ARGS+=("-r:$MANAGED/Newtonsoft.Json.dll")
cd "$(dirname "$0")/.."
# The generated files (hook list and hook inventory) are made again first, so a merge never leaves them stale.
# COOP_SKIP_REGEN=1 skips it (a build against another game version than the hook list's, for instance).
if [ "${COOP_SKIP_REGEN:-}" != "1" ]; then tools/regen.sh "$MANAGED" | tail -n 2; fi
# The game build check's hook list (thread "hookcheck"; made by tools/hook-inventory), built into the dll.
for f in hooks/hooks-*.txt; do [ -f "$f" ] && HOOKLIST="$f"; done
[ -n "${HOOKLIST:-}" ] && ARGS+=("-resource:$HOOKLIST,KingmakerCoop.hooks.txt")
# Run A on 0.9.4: scenario files copied to the test copies by hand were missing or old. Every tests/scenarios/*.txt is
# built into the DLL (resource KingmakerCoop.scenarios.<name>.txt) and the bot runs the built-in one (src/TestBot.cs).
for f in tests/scenarios/*.txt; do ARGS+=("-resource:$f,KingmakerCoop.scenarios.$(basename "$f")"); done
# The command line is long: on Windows it passes the limit, so the arguments go through a response file (paths made
# relative to the repository so the line stays short).
printf '"%s"\n' "${ARGS[@]}" src/Net/*.cs src/*.cs src/Game/*.cs | sed "s|$(pwd)/||g" > "$OUT/mcs.rsp"
mcs -noconfig @"$OUT/mcs.rsp"
echo "Built $OUT/KingmakerCoop.dll"
# Issue #5/#93: the build fails if GameBridge, Main or Hooks name a feature-only game type at class level (a game
# build without that type would then stop the whole mod at load). COOP_SKIP_CORETYPES=1 skips the check.
if [ "${COOP_SKIP_CORETYPES:-}" != "1" ]; then
  tools/coretypes/run.sh "$MANAGED" "$HARMONY" "$UMM" "$OUT/KingmakerCoop.dll"
fi
