#!/bin/bash
# Builds the Mac bundle: tools/mac-installer/make-bundle.sh <UnityModManagerInstaller folder> <out.zip>
# Takes the mod from bin/mcs/ and Info.json; the manager's files from its official download (MIT licence).
set -e
UMM="$1"; OUT="$2"
REPO="$(cd "$(dirname "$0")/../.." && pwd)"
SRC="$REPO/tools/mac-installer"
WORK="$(mktemp -d)"; B="$WORK/Kingmaker Co-op"
mkdir -p "$B/payload/UnityModManager" "$B/payload/loader" "$B/payload/KingmakerCoop"
cp "$SRC/Install Kingmaker Co-op.command" "$SRC/Uninstall Kingmaker Co-op.command" "$B/"
cp "$SRC/READ ME FIRST.txt" "$B/"
cp "$REPO/PLAYING.md" "$REPO/FIRST-SESSION.md" "$B/"
# the same files, from the same places, as the manager's own installer copies for this game
for f in 0Harmony.dll UnityModManager.dll UnityModManager.xml dnlib.dll; do cp "$UMM/$f" "$B/payload/UnityModManager/"; done
cp "$UMM/Harmony/1.2/0Harmony12.dll" "$UMM/Harmony/1.2/0Harmony-1.2.dll" "$B/payload/UnityModManager/"
cp "$SRC/Config.xml" "$B/payload/UnityModManager/Config.xml"
cp "$UMM/libdoorstop.dylib" "$B/payload/loader/"
cp "$SRC/run.sh" "$SRC/Kingmaker-starter" "$B/payload/loader/"
cp "$SRC/LICENSE-UnityModManager.txt" "$SRC/LICENSE-UnityDoorstop-LGPL-2.1.txt" "$B/payload/"
cp "$REPO/bin/mcs/KingmakerCoop.dll" "$REPO/Info.json" "$B/payload/KingmakerCoop/"
chmod +x "$B"/*.command "$B/payload/loader/run.sh" "$B/payload/loader/Kingmaker-starter"
rm -f "$OUT"; (cd "$WORK" && zip -qry "$OUT" "Kingmaker Co-op")
rm -rf "$WORK"; echo "wrote $OUT"
