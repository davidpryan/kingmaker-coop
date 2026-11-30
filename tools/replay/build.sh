#!/bin/bash
# Builds tools/replay/replay.exe (game-free: the session code, the recorder and the tests' fake game).
# Usage: tools/replay/build.sh, then: mono tools/replay/replay.exe timeline <rec.bbx> --quiet
# The file list is the test command in AGENTS.md (the one list kept up to date), plus tools/replay/Replay.cs.
set -euo pipefail
cd "$(dirname "$0")/../.."
CMD="$(grep -o 'mcs -out:test.exe [^&`]*' AGENTS.md | head -n 1 || true)"
[ -n "$CMD" ] || { echo "build.sh: the test command (mcs -out:test.exe ...) was not found in AGENTS.md" >&2; exit 1; }
FILES=()
for f in ${CMD#mcs -out:test.exe }; do
    case "$f" in *.cs) [ -f "$f" ] || { echo "build.sh: $f (from AGENTS.md) does not exist" >&2; exit 1; }; FILES+=("$f");; esac
done
# a game-free source file missing from that list would break this build (and the tests) later: say so now
for f in src/*.cs src/Net/*.cs; do
    case "$f" in src/Main.cs|src/Net/SteamTransport.cs) continue;; esac
    case " ${FILES[*]} " in *" $f "*) ;; *) echo "build.sh: warning: $f is not in the AGENTS.md test command" >&2;; esac
done
mcs -langversion:6 -main:ReplayTool -out:tools/replay/replay.exe "${FILES[@]}" tools/replay/Replay.cs
echo "Built tools/replay/replay.exe"
