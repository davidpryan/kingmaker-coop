#!/bin/bash
# Issue #5: checks that the mod's root classes (GameBridge, Main, Hooks) name no feature-only game type at class
# level, so a game build without that type switches off one feature instead of stopping the mod at load.
# Build the mod first (tools/build-mcs.sh). Reads the assemblies with reflection only.
# Usage: tools/coretypes/run.sh "<Managed folder>" "<path to 0Harmony12.dll>" "<path to UnityModManager.dll>" [mod dll]
set -euo pipefail
MANAGED="$1"; HARMONY="$2"; UMM="$3"
cd "$(dirname "$0")/../.."
DLL="${4:-bin/mcs/KingmakerCoop.dll}"
OUT=bin/coretypes; mkdir -p "$OUT"
mcs -langversion:6 -out:"$OUT/coretypes.exe" tools/coretypes/CoreTypes.cs
mono "$OUT/coretypes.exe" "$MANAGED" "$(dirname "$HARMONY")" "$(dirname "$UMM")" "$DLL"
