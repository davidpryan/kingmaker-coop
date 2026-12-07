#!/bin/bash
# Kingmaker Co-op installer for macOS. Double-click to run.
# Installs Unity Mod Manager 0.33.3 (its "Doorstop" method: no game file is patched) and the Kingmaker Co-op mod
# into the Steam copy of Pathfinder: Kingmaker. Never touches saves. Undo with "Uninstall Kingmaker Co-op.command".
MARK="kingmaker-coop-launcher"
HERE="$(cd "$(dirname "$0")" && pwd)"
PAYLOAD="$HERE/payload"
LOG="$HERE/install-log.txt"
: > "$LOG" 2>/dev/null || LOG=/dev/null

say()  { echo "$*"; echo "$*" >> "$LOG"; }
dialog() {   # message, then optional "stop" icon
    local icon="note"; [ "$2" = "stop" ] && icon="stop"
    command -v osascript >/dev/null 2>&1 && osascript -e "display dialog \"$1\" with title \"Kingmaker Co-op\" buttons {\"OK\"} default button \"OK\" with icon $icon" >/dev/null 2>&1
}
fail() { say ""; say "NOT INSTALLED: $1"; dialog "Not installed: $1" stop; exit 1; }

say "Kingmaker Co-op installer ($(date))"
[ -d "$PAYLOAD" ] || fail "the payload folder is missing next to this file. Unzip the whole download and run it from there."
# Files from a download carry a quarantine mark that would stop the loader from being used.
command -v xattr >/dev/null 2>&1 && xattr -dr com.apple.quarantine "$HERE" 2>/dev/null

# ---------- find the game
find_app() {
    local roots="$HOME/Library/Application Support/Steam"
    local vdf="$HOME/Library/Application Support/Steam/steamapps/libraryfolders.vdf"
    if [ -f "$vdf" ]; then
        while IFS= read -r p; do roots="$roots
$p"; done < <(sed -n 's/^[[:space:]]*"path"[[:space:]]*"\(.*\)".*/\1/p' "$vdf")
    fi
    local found="" r
    while IFS= read -r r; do
        [ -z "$r" ] && continue
        if [ -d "$r/steamapps/common/Pathfinder Kingmaker/Kingmaker.app" ]; then found="$r/steamapps/common/Pathfinder Kingmaker"; break; fi
    done <<< "$roots"
    echo "$found"
}
GAME=""
if [ -f "$HERE/.game-path" ]; then GAME="$(head -n 1 "$HERE/.game-path" | sed "s#^~#$HOME#")"; say "Using the game folder named in .game-path (test setup)."; fi
[ -z "$GAME" ] && GAME="$(find_app)"
if [ -z "$GAME" ] || [ ! -d "$GAME/Kingmaker.app" ]; then
    say "The Steam copy was not found in the usual places; asking where it is."
    GAME="$(osascript -e 'POSIX path of (choose folder with prompt "Choose the Pathfinder Kingmaker folder (in Steam: right-click the game > Manage > Browse local files)")' 2>/dev/null)"
    GAME="${GAME%/}"
fi
[ -n "$GAME" ] && [ -d "$GAME/Kingmaker.app" ] || fail "Pathfinder: Kingmaker was not found (no Kingmaker.app in the folder)."
APP="$GAME/Kingmaker.app"
MANAGED="$APP/Contents/Resources/Data/Managed"
EXE="$APP/Contents/MacOS/Kingmaker"
say "Game: $GAME"
[ -d "$MANAGED" ] && [ -f "$MANAGED/Assembly-CSharp.dll" ] || fail "this does not look like the Mac version of the game (no Managed folder)."
[ -f "$EXE" ] || fail "the game's program file is missing ($EXE)."
# Warn (never block) when Assembly-CSharp.dll is not a build listed in tested-builds.txt (an empty list says nothing).
TESTED="$PAYLOAD/tested-builds.txt"
if [ -f "$TESTED" ]; then
    KNOWN="$(grep -Eio '^[[:space:]]*[0-9a-f]{64}' "$TESTED" | tr -d '[:space:]' | tr 'A-F' 'a-f' | fold -w64)"
    if [ -n "$KNOWN" ]; then
        GOT="$(shasum -a 256 "$MANAGED/Assembly-CSharp.dll" 2>/dev/null | cut -d' ' -f1)"
        if [ -n "$GOT" ] && ! printf '%s\n' "$KNOWN" | grep -qx "$GOT"; then
            say "WARNING: this game build (Assembly-CSharp ${GOT:0:12}...) is not one the mod was tested with. Installing anyway; if the game misbehaves, tell whoever gave you this."
        fi
    fi
fi

if pgrep -f "Kingmaker.app/Contents/MacOS" >/dev/null 2>&1; then
    fail "the game is running. Quit Pathfinder: Kingmaker, then run this again."
fi
[ -w "$APP" ] && [ -w "$MANAGED" ] || fail "this account cannot change the game folder."

# ---------- Unity Mod Manager
ASSEMBLY_UMM=0
# The manager's other method patches UnityEngine.UIModule.dll and keeps the original beside it.
if [ -f "$MANAGED/UnityEngine.UIModule.dll.original_" ] && [ -d "$MANAGED/UnityModManager" ] \
   && ! cmp -s "$MANAGED/UnityEngine.UIModule.dll" "$MANAGED/UnityEngine.UIModule.dll.original_"; then ASSEMBLY_UMM=1; fi
if [ $ASSEMBLY_UMM = 1 ]; then
    say "Unity Mod Manager is already installed (its Assembly method); leaving it as it is."
else
    say "Installing Unity Mod Manager 0.33.3 (Doorstop method)..."
    mkdir -p "$MANAGED/UnityModManager" || fail "could not make $MANAGED/UnityModManager"
    for f in 0Harmony.dll 0Harmony12.dll 0Harmony-1.2.dll dnlib.dll UnityModManager.dll UnityModManager.xml Config.xml; do
        cp -f "$PAYLOAD/UnityModManager/$f" "$MANAGED/UnityModManager/$f" || fail "could not copy $f"
    done
    cp -f "$PAYLOAD/loader/libdoorstop.dylib" "$APP/libdoorstop.dylib" || fail "could not copy the loader"
    cp -f "$PAYLOAD/loader/run.sh" "$APP/run.sh" || fail "could not copy run.sh"
    chmod +x "$APP/run.sh"
    mkdir -p "$APP/Mods"
    # Steam starts Contents/MacOS/Kingmaker. Keep the real one under another name and put a small starter in its
    # place that starts it through the mod manager's loader.
    if grep -q "$MARK" "$EXE" 2>/dev/null; then
        say "The starter is already in place."
    else
        # A Steam update or "Verify integrity" puts the game's program back in place of the starter and leaves the
        # old copy kept here. The program now in place is the current one: it replaces the old copy.
        if [ -f "$EXE-original" ]; then
            if cmp -s "$EXE" "$EXE-original"; then
                say "The starter had been undone (a Steam update or Verify integrity); the old copy of the game's program is the same as the one in place."
            else
                say "The game's program was replaced by Steam (an update or Verify integrity); using the new one."
            fi
        fi
        mv -f "$EXE" "$EXE-original" || fail "could not rename the game's program file"
        cp -f "$PAYLOAD/loader/Kingmaker-starter" "$EXE" || { mv "$EXE-original" "$EXE"; fail "could not place the starter"; }
        chmod +x "$EXE" "$EXE-original"
    fi
    command -v xattr >/dev/null 2>&1 && xattr -dr com.apple.quarantine "$APP/libdoorstop.dylib" "$APP/run.sh" "$EXE" "$MANAGED/UnityModManager" 2>/dev/null
fi

# ---------- the mod
MOD="$GAME/Mods/KingmakerCoop"
mkdir -p "$MOD" || fail "could not make $MOD"
if [ -f "$MOD/KingmakerCoop.dll" ]; then cp -f "$MOD/KingmakerCoop.dll" "$MOD/KingmakerCoop.dll.previous" 2>/dev/null; fi
cp -f "$PAYLOAD/KingmakerCoop/KingmakerCoop.dll" "$MOD/KingmakerCoop.dll" || fail "could not copy the mod"
cp -f "$PAYLOAD/KingmakerCoop/Info.json" "$MOD/Info.json" || fail "could not copy Info.json"
[ -f "$MOD/autotest/enable.txt" ] && mv "$MOD/autotest/enable.txt" "$MOD/autotest/enable.off" && say "Switched off the test bot (autotest/enable.txt renamed)."
command -v xattr >/dev/null 2>&1 && xattr -dr com.apple.quarantine "$MOD" 2>/dev/null
VERSION="$(sed -n 's/.*"Version"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' "$PAYLOAD/KingmakerCoop/Info.json")"
say "Installed Kingmaker Co-op $VERSION in $MOD"
say ""
say "Done. Start Pathfinder: Kingmaker from Steam as usual. In the game press Ctrl+F10 (on a laptop: Fn+Ctrl+F10)"
say "to open the mod window. The first start can take a few minutes. To remove everything, run the uninstaller."
dialog "Kingmaker Co-op $VERSION is installed.\n\nStart Pathfinder: Kingmaker from Steam as usual, then press Ctrl+F10 (laptop: Fn+Ctrl+F10) in the game to open the mod window.\n\nThe first start can take a few minutes."
exit 0
