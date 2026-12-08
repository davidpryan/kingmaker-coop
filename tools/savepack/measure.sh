#!/bin/bash
# Thread "savepack": measure packed size and pack/unpack time of real saves with the game's DotNetZip.
# Usage: tools/savepack/measure.sh "<Managed folder or DotNetZip.dll>" save1.zks [save2.zks ...]
# Needs mcs and mono. Builds into local/savepack/ (gitignored). Reads the saves; writes nothing next to them.
set -euo pipefail
cd "$(dirname "$0")/../.."
DLL="$1"; shift
[ -d "$DLL" ] && DLL="$DLL/DotNetZip.dll"
mkdir -p local/savepack
mcs -langversion:6 -nologo -out:local/savepack/measure.exe -d:SAVEPACK_TOOL tools/savepack/Measure.cs src/Savepack.cs src/SaveDelta.cs
mono local/savepack/measure.exe "$DLL" "$@"
