#!/bin/bash
# The source files of the game-free test build (test.exe), one per line, sorted. tools/test.sh, tools/mutants/run.sh
# and tools/replay/build.sh build from this list, so there is no hand-kept file list to merge.
#
#   tools/test-files.sh             the files that go into test.exe
#   tools/test-files.sh --excluded  the files left out on purpose, each with its reason ("<file> <reason>"; a path
#                                   ending in / stands for the whole folder)
#
# Rule: every src/*.cs and src/Net/*.cs, every tests/*Test.cs and tools/windows-installer/WinInstall.cs, except the
# files below. src/Game/ is never in it (it is the game's side). A new game-free file needs nothing here; a new file
# that names game or Steam types goes into EXCLUDED with its reason. The suite (WiringTest, "testfiles") fails when a
# .cs file under src/ or tests/ is neither built nor excluded here, so nothing can drop out unnoticed.
set -euo pipefail
cd "$(dirname "$0")/.."
EXCLUDED=(
  "src/Main.cs|the mod's entry point: names game, Unity and mod-manager types"
  "src/Net/SteamTransport.cs|the real Steam side: names Steamworks types (tests use the fake Steam in P2PTest)"
  "tests/GameApiStubs.cs|stubs of the game's types for the COOP_STUBS stub build only, not for test.exe"
)
if [ "${1:-}" = "--excluded" ]; then
  for e in "${EXCLUDED[@]}"; do echo "${e%%|*} ${e#*|}"; done
  echo "src/Game/ the game's side: GameBridge and its parts name game types"
  exit 0
fi
skip() { local e; for e in "${EXCLUDED[@]}"; do [ "${e%%|*}" = "$1" ] && return 0; done; return 1; }
{
  for f in src/*.cs src/Net/*.cs tests/*Test.cs tools/windows-installer/WinInstall.cs; do
    [ -f "$f" ] || continue
    skip "$f" || echo "$f"
  done
} | LC_ALL=C sort -u
