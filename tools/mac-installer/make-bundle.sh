#!/bin/bash
# Builds the Mac bundle: tools/mac-installer/make-bundle.sh <UnityModManagerInstaller folder> <out.zip>
# Takes the mod from bin/mcs/ and Info.json; the manager's files from its official download (MIT licence).
set -e
[ $# -eq 2 ] || { echo "usage: $0 <UnityModManagerInstaller folder> <out.zip>" >&2; exit 2; }
UMM="$1"
# the zip is written after a cd into a temporary folder, so make the output path absolute first
OUTDIR="$(dirname "$2")"
[ -d "$OUTDIR" ] || { echo "make-bundle: the folder $OUTDIR does not exist" >&2; exit 1; }
OUT="$(cd "$OUTDIR" && pwd)/$(basename "$2")"
REPO="$(cd "$(dirname "$0")/../.." && pwd)"
DLL="$REPO/bin/mcs/KingmakerCoop.dll"
[ -f "$DLL" ] || { echo "make-bundle: $DLL is missing; build the mod first (tools/build-mcs.sh)" >&2; exit 1; }
NEWER="$(find "$REPO/src" "$REPO/Info.json" -newer "$DLL" -type f | head -n 1)"
[ -z "$NEWER" ] || { echo "make-bundle: $DLL is older than $NEWER; build the mod again first" >&2; exit 1; }
# libdoorstop.dylib is not in Unity Mod Manager's Windows download: it comes from the manager's Mac download, or from
# Doorstop's own release (NeighTools/UnityDoorstop, a 4.x macOS zip), given as $DOORSTOP_DYLIB. Exit 3 when it is missing.
DYLIB="${DOORSTOP_DYLIB:-$UMM/libdoorstop.dylib}"
[ -f "$DYLIB" ] || { echo "make-bundle: libdoorstop.dylib is missing (not in $UMM; set DOORSTOP_DYLIB=<file> or use the manager's Mac download)" >&2; exit 3; }
VERSION="$(sed -n 's/.*"Version": *"\([^"]*\)".*/\1/p' "$REPO/Info.json")"
SRC="$REPO/tools/mac-installer"
WORK="$(mktemp -d)"; B="$WORK/Kingmaker Co-op"
mkdir -p "$B/payload/UnityModManager" "$B/payload/loader" "$B/payload/KingmakerCoop"
cp "$SRC/Install Kingmaker Co-op.command" "$SRC/Uninstall Kingmaker Co-op.command" "$B/"
cp "$SRC/READ ME FIRST.txt" "$B/"
cp "$REPO/tools/tested-builds.txt" "$B/payload/tested-builds.txt"
cp "$REPO/PLAYING.md" "$REPO/FIRST-SESSION.md" "$B/"
# the one-page setup guide (#470), its links pointing at the files beside it in the bundle
[ -f "$REPO/docs/SETUP.md" ] && sed 's#](\.\./#](#g' "$REPO/docs/SETUP.md" > "$B/SETUP.md"
# the same files, from the same places, as the manager's own installer copies for this game
for f in 0Harmony.dll UnityModManager.dll UnityModManager.xml dnlib.dll; do cp "$UMM/$f" "$B/payload/UnityModManager/"; done
cp "$UMM/Harmony/1.2/0Harmony12.dll" "$UMM/Harmony/1.2/0Harmony-1.2.dll" "$B/payload/UnityModManager/"
cp "$SRC/Config.xml" "$B/payload/UnityModManager/Config.xml"
cp "$DYLIB" "$B/payload/loader/libdoorstop.dylib"
cp "$SRC/run.sh" "$SRC/Kingmaker-starter" "$B/payload/loader/"
cp "$SRC/LICENSE-UnityModManager.txt" "$SRC/LICENSE-UnityDoorstop-LGPL-2.1.txt" "$B/payload/"
cp "$REPO/bin/mcs/KingmakerCoop.dll" "$REPO/Info.json" "$B/payload/KingmakerCoop/"
chmod +x "$B"/*.command "$B/payload/loader/run.sh" "$B/payload/loader/Kingmaker-starter"
rm -f "$OUT"; (cd "$WORK" && zip -qry "$OUT" "Kingmaker Co-op")
rm -rf "$WORK"
[ -s "$OUT" ] || { echo "make-bundle: $OUT was not written" >&2; exit 1; }
echo "wrote $OUT (Kingmaker Co-op $VERSION)"
