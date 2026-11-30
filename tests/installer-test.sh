#!/bin/bash
# Shell test for the Mac installer and uninstaller (tools/mac-installer), against a fake game folder.
# Runs anywhere with bash (no osascript, xattr or Steam needed): the bundle's .game-path points at the fake folder.
# Covers a Steam "Verify integrity" or game update between install and reinstall/uninstall (issue #9).
# Usage: bash tests/installer-test.sh      Exit 0 when every check passed.
set -u
REPO="$(cd "$(dirname "$0")/.." && pwd)"
SRC="$REPO/tools/mac-installer"
T="$(mktemp -d)"; [ -n "${KEEP:-}" ] || trap 'rm -rf "$T"' EXIT   # KEEP=1 keeps the work folder
FAILS=0; CHECKS=0
check() { CHECKS=$((CHECKS + 1)); if eval "$1"; then echo "ok   installer: $2"; else echo "FAIL installer: $2"; FAILS=$((FAILS + 1)); fi; }

# a bundle as make-bundle.sh lays it out, with placeholder files
B="$T/bundle"
mkdir -p "$B/payload/UnityModManager" "$B/payload/loader" "$B/payload/KingmakerCoop"
cp "$SRC/Install Kingmaker Co-op.command" "$SRC/Uninstall Kingmaker Co-op.command" "$B/"
for f in 0Harmony.dll 0Harmony12.dll 0Harmony-1.2.dll dnlib.dll UnityModManager.dll UnityModManager.xml; do echo "umm $f" > "$B/payload/UnityModManager/$f"; done
cp "$SRC/Config.xml" "$B/payload/UnityModManager/"
echo "doorstop" > "$B/payload/loader/libdoorstop.dylib"
cp "$SRC/run.sh" "$SRC/Kingmaker-starter" "$B/payload/loader/"
echo "mod dll" > "$B/payload/KingmakerCoop/KingmakerCoop.dll"
printf '{\n  "Id": "KingmakerCoop",\n  "Version": "9.9.9"\n}\n' > "$B/payload/KingmakerCoop/Info.json"

GAME="$T/Pathfinder Kingmaker"; APP="$GAME/Kingmaker.app"; EXE="$APP/Contents/MacOS/Kingmaker"
MANAGED="$APP/Contents/Resources/Data/Managed"
echo "$GAME" > "$B/.game-path"
fresh() {   # a clean game folder whose program holds $1
    rm -rf "$GAME"; mkdir -p "$APP/Contents/MacOS" "$MANAGED" "$APP/Contents/Resources/Data/StreamingAssets"
    printf 'real game program %s\n' "$1" > "$EXE"; chmod +x "$EXE"
    echo "game code" > "$MANAGED/Assembly-CSharp.dll"; echo "ui" > "$MANAGED/UnityEngine.UIModule.dll"
}
snap() { rm -rf "$T/$1"; cp -a "$GAME" "$T/$1"; }
same_as() { diff -r "$T/$1" "$GAME" > "$T/diff.txt" 2>&1; }
install()   { bash "$B/Install Kingmaker Co-op.command" > "$T/out.txt" 2>&1; }
uninstall() { bash "$B/Uninstall Kingmaker Co-op.command" > "$T/out.txt" 2>&1; }
verify()    { printf 'real game program %s\n' "$1" > "$EXE"; chmod +x "$EXE"; }   # what Steam does: the program back, extra files left
said() { grep -q "$1" "$T/out.txt"; }
installed() {   # the starter in place, the real program $1 kept beside it, the loader and the mod there
    grep -q kingmaker-coop-launcher "$EXE" && grep -q "real game program $1" "$EXE-original" && [ -f "$APP/run.sh" ] \
        && [ -f "$APP/libdoorstop.dylib" ] && cmp -s "$MANAGED/UnityModManager/UnityModManager.dll" "$B/payload/UnityModManager/UnityModManager.dll" \
        && cmp -s "$GAME/Mods/KingmakerCoop/KingmakerCoop.dll" "$B/payload/KingmakerCoop/KingmakerCoop.dll"
}

# 1. install and uninstall on a clean folder
fresh v1; snap clean1
install; R=$?
check '[ $R = 0 ] && installed v1' "a clean install puts the starter, the loader, the manager and the mod in place"
install; R=$?
check '[ $R = 0 ] && installed v1 && said "already in place"' "installing again over an install keeps the real program"
uninstall; R=$?
check '[ $R = 0 ] && same_as clean1' "uninstall leaves the folder exactly as before the install"
uninstall; R=$?
check '[ $R = 0 ] && same_as clean1 && said "nothing was changed"' "uninstall on a clean folder changes nothing and says so"

# 2. install, Steam verify (same program), install again
fresh v1; install; verify v1
install; R=$?
check '[ $R = 0 ] && installed v1 && ! said "NOT INSTALLED"' "after a Steam verify the installer puts the starter back"
check 'said "same as the one in place"' "and says the program it kept was unchanged"

# 3. install, game update (a new program), install again
fresh v1; install; verify v2
install; R=$?
check '[ $R = 0 ] && installed v2' "after a game update the installer keeps the NEW program as Kingmaker-original"
check 'said "replaced by Steam"' "and says the program was replaced by Steam"
fresh v2; snap clean2   # what a clean folder with the updated program looks like
fresh v1; install; verify v2; install; uninstall; R=$?
check '[ $R = 0 ] && same_as clean2' "uninstall after update and reinstall leaves a clean folder with the new program"

# 4. install, Steam verify or update, then uninstall without reinstalling
fresh v1; snap clean1; install; verify v1
uninstall; R=$?
check '[ $R = 0 ] && same_as clean1' "uninstall after a Steam verify removes the old copy, the loader and the manager"
check 'said "already been undone by Steam" && said "Removed the mod manager" && said "Removed Unity Mod Manager"' "and reports what it removed"
fresh v2; snap clean2; fresh v1; install; verify v2
uninstall; R=$?
check '[ $R = 0 ] && same_as clean2' "uninstall after a game update leaves the new program and nothing else"

# 5. the starter there but its program missing: refused, nothing changed
fresh v1; install; rm -f "$EXE-original"; snap broken
uninstall; R=$?
check '[ $R = 1 ] && same_as broken && said "Verify integrity"' "uninstall refuses when the game's program is missing and points at Verify"

# 6. a mod manager installed by its own Assembly method is left alone
fresh v1; mkdir -p "$MANAGED/UnityModManager"; echo "their umm" > "$MANAGED/UnityModManager/UnityModManager.dll"
echo "ui original" > "$MANAGED/UnityEngine.UIModule.dll.original_"; snap assembly
install; R=$?
check '[ $R = 0 ] && grep -q "their umm" "$MANAGED/UnityModManager/UnityModManager.dll" && ! grep -q kingmaker-coop-launcher "$EXE"' "an Assembly-method manager is kept and no starter is added"
uninstall
check 'same_as assembly' "uninstall then removes only the mod"

[ -n "${KEEP:-}" ] && echo "work folder: $T"
echo "installer: $CHECKS checks, $FAILS failed"
[ $FAILS = 0 ]
