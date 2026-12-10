#!/bin/bash
# Compares two saves (.zks) as the state check compares live copies (thread "savediff"; docs/fast-verification.md, E).
#   tools/savediff/run.sh <host.zks> <other.zks> [more pairs] [--max N]
#   tools/savediff/run.sh --selftest
# Game-free: builds tools/savediff/savediff.exe from src/StateHash.cs and this folder with mcs, runs it with mono.
set -euo pipefail
cd "$(dirname "$0")/../.."
EXE=tools/savediff/savediff.exe
if [ ! -f "$EXE" ] || [ src/StateHash.cs -nt "$EXE" ] || [ tools/savediff/SaveDiff.cs -nt "$EXE" ]; then
    mcs -nologo -langversion:6 -out:"$EXE" -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll src/StateHash.cs tools/savediff/SaveDiff.cs >&2
fi
ARGS=(); for a in "$@"; do case "$a" in --*|[0-9]*) ARGS+=("$a");; *) ARGS+=("$(cd "$(dirname "$a")" && pwd)/$(basename "$a")");; esac; done
exec mono "$EXE" "${ARGS[@]}"
