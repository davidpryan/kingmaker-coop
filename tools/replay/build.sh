#!/bin/bash
# Builds tools/replay/replay.exe (game-free: the session code, the recorder and the tests' fake game).
# Usage: tools/replay/build.sh, then: mono tools/replay/replay.exe timeline <rec.bbx> --quiet
# The file list is the test build's (tools/test-files.sh), plus tools/replay/Replay.cs.
set -euo pipefail
cd "$(dirname "$0")/../.."
FILES=()
while IFS= read -r __l; do FILES+=("$__l"); done < <(tools/test-files.sh)
[ ${#FILES[@]} -gt 0 ] || { echo "build.sh: tools/test-files.sh listed no files" >&2; exit 1; }
mcs -langversion:6 -main:ReplayTool -out:tools/replay/replay.exe "${FILES[@]}" tools/replay/Replay.cs
echo "Built tools/replay/replay.exe"
