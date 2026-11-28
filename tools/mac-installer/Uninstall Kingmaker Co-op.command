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

if grep -q "$MARK" "$EXE" 2>/dev/null; then
    [ -f "$EXE-original" ] || fail "the game's own program (Kingmaker-original) is missing. In Steam use: right-click the game > Properties > Installed Files > Verify integrity."
    mv -f "$EXE-original" "$EXE" || fail "could not put the game's program back"
    say "Put the game's own program back."
    rm -f "$APP/run.sh" "$APP/libdoorstop.dylib"
    if [ ! -f "$MANAGED/UnityEngine.UIModule.dll.original_" ] || cmp -s "$MANAGED/UnityEngine.UIModule.dll" "$MANAGED/UnityEngine.UIModule.dll.original_"; then
        rm -rf "$MANAGED/UnityModManager"
        say "Removed Unity Mod Manager."
    fi
    rmdir "$APP/Mods" 2>/dev/null
else
    say "The mod manager's starter is not installed (nothing to undo there)."
fi
MOD="$GAME/Mods/KingmakerCoop"
if [ -d "$MOD" ]; then
    rm -f "$MOD/KingmakerCoop.dll" "$MOD/KingmakerCoop.dll.previous" "$MOD/Info.json"
    rmdir "$MOD" "$GAME/Mods" 2>/dev/null
    say "Removed the Kingmaker Co-op mod (its logs, if any, stay in $MOD/logs)."
fi
say "Done. The game starts as it did before."
dialog "Kingmaker Co-op and Unity Mod Manager were removed. The game starts as before. Saves were not touched."
