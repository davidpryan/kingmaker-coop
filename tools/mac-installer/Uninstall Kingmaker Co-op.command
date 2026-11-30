#!/bin/bash
# Removes what "Install Kingmaker Co-op.command" added. Never touches saves; keeps the mod's logs.
MARK="kingmaker-coop-launcher"
HERE="$(cd "$(dirname "$0")" && pwd)"
LOG="$HERE/uninstall-log.txt"
: > "$LOG" 2>/dev/null || LOG=/dev/null
say()  { echo "$*"; echo "$*" >> "$LOG"; }
dialog() { local icon="note"; [ "$2" = "stop" ] && icon="stop"; command -v osascript >/dev/null 2>&1 && osascript -e "display dialog \"$1\" with title \"Kingmaker Co-op\" buttons {\"OK\"} default button \"OK\" with icon $icon" >/dev/null 2>&1; }
fail() { say "NOT REMOVED: $1"; dialog "Not removed: $1" stop; exit 1; }

GAME=""
[ -f "$HERE/.game-path" ] && GAME="$(head -n 1 "$HERE/.game-path" | sed "s#^~#$HOME#")"
if [ -z "$GAME" ]; then
    vdf="$HOME/Library/Application Support/Steam/steamapps/libraryfolders.vdf"
    roots="$HOME/Library/Application Support/Steam"
    [ -f "$vdf" ] && roots="$roots
$(sed -n 's/^[[:space:]]*"path"[[:space:]]*"\(.*\)".*/\1/p' "$vdf")"
    while IFS= read -r r; do
        [ -n "$r" ] && [ -d "$r/steamapps/common/Pathfinder Kingmaker/Kingmaker.app" ] && { GAME="$r/steamapps/common/Pathfinder Kingmaker"; break; }
    done <<< "$roots"
fi
if [ -z "$GAME" ] || [ ! -d "$GAME/Kingmaker.app" ]; then
    GAME="$(osascript -e 'POSIX path of (choose folder with prompt "Choose the Pathfinder Kingmaker folder")' 2>/dev/null)"; GAME="${GAME%/}"
fi
[ -d "$GAME/Kingmaker.app" ] || fail "Pathfinder: Kingmaker was not found."
pgrep -f "Kingmaker.app/Contents/MacOS" >/dev/null 2>&1 && fail "the game is running. Quit it first."
APP="$GAME/Kingmaker.app"; MANAGED="$APP/Contents/Resources/Data/Managed"; EXE="$APP/Contents/MacOS/Kingmaker"
say "Game: $GAME"

DONE=""   # what was removed, for the closing message
did() { say "$1"; DONE="$DONE\n- $2"; }
OURS=0    # the mod manager files were put there by this installer
if grep -q "$MARK" "$EXE" 2>/dev/null; then
    [ -f "$EXE-original" ] || fail "the game's own program (Kingmaker-original) is missing. In Steam use: right-click the game > Properties > Installed Files > Verify integrity, then run this again."
    mv -f "$EXE-original" "$EXE" || fail "could not put the game's program back"
    did "Put the game's own program back." "the starter (the game's own program is back in place)"
    OURS=1
elif [ -f "$EXE-original" ] && [ ! -f "$EXE" ]; then
    mv -f "$EXE-original" "$EXE" || fail "could not put the game's program back"
    did "Put the game's own program back." "the starter (the game's own program is back in place)"
    OURS=1
elif [ -f "$EXE-original" ]; then
    # A Steam update or Verify integrity already put the game's program back; the old copy is not needed.
    rm -f "$EXE-original" || fail "could not remove the old copy of the game's program ($EXE-original)"
    did "The starter had already been undone by Steam (an update or Verify integrity); removed the old copy of the game's program (Kingmaker-original)." "the old copy of the game's program"
    OURS=1
else
    say "The mod manager's starter is not installed (nothing to undo there)."
fi
# the loader: ours when the starter or its old copy was there, or when run.sh starts Kingmaker-original
grep -q "Contents/MacOS/Kingmaker-original" "$APP/run.sh" 2>/dev/null && OURS=1
if [ $OURS = 1 ]; then
    if [ -f "$APP/run.sh" ] || [ -f "$APP/libdoorstop.dylib" ]; then
        rm -f "$APP/run.sh" "$APP/libdoorstop.dylib"
        did "Removed the mod manager's loader (run.sh, libdoorstop.dylib)." "the mod manager's loader"
    fi
    if [ -d "$MANAGED/UnityModManager" ] && { [ ! -f "$MANAGED/UnityEngine.UIModule.dll.original_" ] || cmp -s "$MANAGED/UnityEngine.UIModule.dll" "$MANAGED/UnityEngine.UIModule.dll.original_"; }; then
        rm -rf "$MANAGED/UnityModManager"
        did "Removed Unity Mod Manager." "Unity Mod Manager"
    fi
    rmdir "$APP/Mods" 2>/dev/null
fi
MOD="$GAME/Mods/KingmakerCoop"
if [ -d "$MOD" ]; then
    rm -f "$MOD/KingmakerCoop.dll" "$MOD/KingmakerCoop.dll.previous" "$MOD/Info.json"
    rmdir "$MOD" "$GAME/Mods" 2>/dev/null
    did "Removed the Kingmaker Co-op mod (its logs, if any, stay in $MOD/logs)." "the Kingmaker Co-op mod (its logs stay in Mods/KingmakerCoop/logs)"
fi
if [ -z "$DONE" ]; then
    say "Done. Nothing of Kingmaker Co-op or its mod manager was found; nothing was changed."
    dialog "Nothing of Kingmaker Co-op or its mod manager was found in this game folder; nothing was changed. Saves were not touched."
else
    say "Done. The game starts as it did before."
    dialog "Removed:$DONE\n\nThe game starts as before. Saves were not touched."
fi
exit 0
