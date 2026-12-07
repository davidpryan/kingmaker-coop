#!/bin/bash
# Builds the Windows bundle on Linux or a Mac: tools/windows-installer/make-bundle.sh <UnityModManagerInstaller folder> <out.zip>
# Takes the mod from bin/mcs/ and Info.json; the manager's files and its Doorstop loader (winhttp_x64.dll,
# winhttp_x86.dll) from its official download (MIT and LGPL 2.1 licences, both included). Nothing is downloaded at
# install time. Text files get Windows line ends.
set -e
[ $# -eq 2 ] || { echo "usage: $0 <UnityModManagerInstaller folder> <out.zip>" >&2; exit 2; }
UMM="$1"
OUTDIR="$(dirname "$2")"
[ -d "$OUTDIR" ] || { echo "make-bundle: the folder $OUTDIR does not exist" >&2; exit 1; }
OUT="$(cd "$OUTDIR" && pwd)/$(basename "$2")"
REPO="$(cd "$(dirname "$0")/../.." && pwd)"
DLL="$REPO/bin/mcs/KingmakerCoop.dll"
[ -f "$DLL" ] || { echo "make-bundle: $DLL is missing; build the mod first (tools/build-mcs.sh)" >&2; exit 1; }
NEWER="$(find "$REPO/src" "$REPO/Info.json" -newer "$DLL" -type f | head -n 1)"
[ -z "$NEWER" ] || { echo "make-bundle: $DLL is older than $NEWER; build the mod again first" >&2; exit 1; }
for f in 0Harmony.dll UnityModManager.dll UnityModManager.xml dnlib.dll Harmony/1.2/0Harmony12.dll Harmony/1.2/0Harmony-1.2.dll winhttp_x64.dll winhttp_x86.dll; do
    [ -f "$UMM/$f" ] || { echo "make-bundle: $UMM/$f is missing (not Unity Mod Manager's download?)" >&2; exit 1; }
done
VERSION="$(sed -n 's/.*"Version": *"\([^"]*\)".*/\1/p' "$REPO/Info.json")"
SRC="$REPO/tools/windows-installer"
MAC="$REPO/tools/mac-installer"
WORK="$(mktemp -d)"; B="$WORK/Kingmaker Co-op"
mkdir -p "$B/payload/UnityModManager" "$B/payload/loader" "$B/payload/KingmakerCoop"
crlf() { sed 's/\r$//; s/$/\r/' "$1" > "$2"; }   # Windows line ends, also for a file that already has them
crlf "$SRC/Install Kingmaker Co-op.bat" "$B/Install Kingmaker Co-op.bat"
crlf "$SRC/Uninstall Kingmaker Co-op.bat" "$B/Uninstall Kingmaker Co-op.bat"
crlf "$SRC/READ ME FIRST.txt" "$B/READ ME FIRST.txt"
crlf "$REPO/PLAYING.md" "$B/PLAYING.md"; crlf "$REPO/FIRST-SESSION.md" "$B/FIRST-SESSION.md"
# the one-page setup guide (#470) when there is one, its links pointing at the files beside it in the bundle
if [ -f "$REPO/docs/SETUP.md" ]; then sed 's#](\.\./#](#g' "$REPO/docs/SETUP.md" > "$WORK/SETUP.md"; crlf "$WORK/SETUP.md" "$B/SETUP.md"; fi
crlf "$SRC/install.ps1" "$B/payload/install.ps1"
crlf "$REPO/tools/tested-builds.txt" "$B/payload/tested-builds.txt"
crlf "$SRC/WinInstall.cs" "$B/payload/WinInstall.cs"
# the same files, from the same places, as the manager's own installer copies for this game
for f in 0Harmony.dll UnityModManager.dll UnityModManager.xml dnlib.dll; do cp "$UMM/$f" "$B/payload/UnityModManager/"; done
cp "$UMM/Harmony/1.2/0Harmony12.dll" "$UMM/Harmony/1.2/0Harmony-1.2.dll" "$B/payload/UnityModManager/"
crlf "$MAC/Config.xml" "$B/payload/UnityModManager/Config.xml"   # the game's entry from the manager's list (the same on both systems)
cp "$UMM/winhttp_x64.dll" "$UMM/winhttp_x86.dll" "$B/payload/loader/"
crlf "$SRC/LICENSE-UnityModManager.txt" "$B/payload/LICENSE-UnityModManager.txt"
crlf "$MAC/LICENSE-UnityDoorstop-LGPL-2.1.txt" "$B/payload/LICENSE-UnityDoorstop-LGPL-2.1.txt"
cp "$REPO/bin/mcs/KingmakerCoop.dll" "$REPO/Info.json" "$B/payload/KingmakerCoop/"
rm -f "$OUT"; (cd "$WORK" && zip -qry "$OUT" "Kingmaker Co-op")
rm -rf "$WORK"
[ -s "$OUT" ] || { echo "make-bundle: $OUT was not written" >&2; exit 1; }
echo "wrote $OUT (Kingmaker Co-op $VERSION for Windows)"
