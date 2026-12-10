#!/bin/bash
# Makes the game build check's hook list from the mod's source and the game's own assemblies (read-only):
#   hooks/hooks-<version>.txt          built into KingmakerCoop.dll by tools/build-mcs.sh and the .csproj
#   tools/hook-inventory/inventory.txt every Hook(...), manual Patch and reflection lookup, with its feature switch
#   hooks/callers-<version>.txt        the game methods that call each catch rule's target (src/Catchpath.cs), from the IL
# then checks the new list against the same assemblies, as the mod does at load (it should say "all same").
# Usage: tools/hook-inventory/run.sh "<folder containing Assembly-CSharp.dll>" <game version as the game reports it, e.g. 2.1.7b>
# Run it again after adding a hook or a lookup by name (the tests fail until the list knows it), and for a new game version.
set -euo pipefail
MANAGED="$1"; VERSION="$2"
cd "$(dirname "$0")/../.."
OUT=bin/hook-inventory; mkdir -p "$OUT"
# every game-free source file (the src/ part of tools/test-files.sh), so new ones are never missed
SRC=()
while IFS= read -r __l; do SRC+=("$__l"); done < <(tools/test-files.sh | grep '^src/')
mcs -langversion:6 -nowarn:618 -out:"$OUT/hook-inventory.exe" tools/hook-inventory/HookInventory.cs "${SRC[@]}"
rm -f hooks/hooks-*.txt hooks/callers-*.txt
mono "$OUT/hook-inventory.exe" . "$MANAGED" "$VERSION"
