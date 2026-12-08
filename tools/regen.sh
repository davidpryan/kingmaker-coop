#!/bin/bash
# Makes every generated file of the repository again, in one go. Run it after a merge instead of resolving conflicts
# in these files by hand (take either side, then run this and commit the result):
#   hooks/hooks-<version>.txt           the game build check's hook list (tools/hook-inventory)
#   tools/hook-inventory/inventory.txt  every hook and lookup with its feature switch (tools/hook-inventory)
#   docs/generated/*.md                 the maps agents read instead of the sources (tools/gen-docs.py; skipped
#                                       with a note when python3 is missing)
# Usage: tools/regen.sh "<folder containing Assembly-CSharp.dll>" [game version, e.g. 2.1.7b]
# Without a version it keeps the one of the hook list already in hooks/ (hooks/hooks-2.1.7b.txt: 2.1.7b).
# tools/build-mcs.sh runs it before every build (COOP_SKIP_REGEN=1 skips it). It reads the game's assemblies only.
# The test command's file list (tools/test-files.sh) and the suite list (Suites in tests/LoopbackTest.cs) are made
# when they are used, so there is nothing to regenerate for them.
set -euo pipefail
MANAGED="$1"; VERSION="${2:-}"
cd "$(dirname "$0")/.."
if [ -z "$VERSION" ]; then
  for f in hooks/hooks-*.txt; do [ -f "$f" ] && VERSION="$(basename "$f" .txt)" && VERSION="${VERSION#hooks-}"; done
fi
[ -n "$VERSION" ] || { echo "regen.sh: no game version given and no hooks/hooks-<version>.txt to take it from" >&2; exit 2; }
tools/hook-inventory/run.sh "$MANAGED" "$VERSION"
echo "regen: hooks/hooks-$VERSION.txt and tools/hook-inventory/inventory.txt made again"
# COOP_PYTHON, else the first of python3, python that runs (on Windows python3 is a Store stub that fails; as test-quiet.sh)
py="${COOP_PYTHON:-}"
if [ -z "$py" ]; then for c in python3 python; do if "$c" -c '' >/dev/null 2>&1; then py="$c"; break; fi; done; fi
if [ -n "$py" ]; then "$py" tools/gen-docs.py; else echo "regen: python not found, docs/generated/ not remade (run tools/gen-docs.py later)"; fi
