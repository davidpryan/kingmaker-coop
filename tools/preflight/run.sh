#!/bin/bash
# Scenario preflight (thread "preflight"): every scenario line through the mod's real bot handlers, built against the
# game's dlls, with no game running. Catches lines the bot would fail on in any save (a number out of range, a word the
# verb does not know, a step for the wrong side) in about a minute, before they cost a chunk on the PC.
#
#   tools/preflight/run.sh <Managed> [--map] [scenario.txt|folder ...]   (default: tests/scenarios)
#   tools/preflight/run.sh <Managed> --changed [<base>]                 only scenarios changed since <base> (origin/main)
#   tools/preflight/run.sh --static [--changed [<base>]|scenario.txt ...] no game files, no build: every log line a scenario
#                                                                       waits for is still printed by src/; fixture build
#                                                                       and check steps agree (seconds; CI runs it)
#   tools/preflight/run.sh --selftest                                   the line reader and the sorting, no game files
#
# <Managed> is the game's Managed folder (in a cloud session: /mnt/project-files/gamelibs, which also holds
# UnityModManager/). Needs mono and mcs. Builds with tools/build-mcs.sh when bin/mcs/KingmakerCoop.dll is missing or
# older than src/ (KC_PREFLIGHT_NOBUILD=1 uses what is there). All copies and stubs go to a temporary folder.
set -euo pipefail
cd "$(dirname "$0")/../.."
HERE=tools/preflight
QUIET='cant resolve internal call|out of sync|update one from git|the other too|Do not report this as a bug|broken mono install|If you see other errors|fix your mono install|^$'
TMP=$(mktemp -d "${TMPDIR:-/tmp}/preflight.XXXXXX"); trap 'rm -rf "$TMP"' EXIT

if [ "${1:-}" = "--selftest" ]; then
    mcs -nologo -main:PreflightSelftest -out:"$TMP/selftest.exe" $HERE/Lines.cs $HERE/Static.cs $HERE/Selftest.cs
    exec mono "$TMP/selftest.exe"
fi
if [ "${1:-}" = "--static" ]; then
    # No game files and no build: log lines waited for, fixture build/check agreement (Static.cs). CI runs this.
    shift
    mcs -nologo -out:"$TMP/static.exe" $HERE/Static.cs
    if [ "${1:-}" = "--changed" ]; then
        BASE="${2:-origin/main}"; ONLY=()
        while IFS= read -r f; do [ -f "$f" ] && ONLY+=(--only "$f"); done < <(git diff --name-only "$BASE" -- 'tests/scenarios/*.txt'; git ls-files --others --exclude-standard -- 'tests/scenarios/*.txt')
        [ ${#ONLY[@]} -gt 0 ] || { echo "static: no scenario changed since $BASE: ok"; exit 0; }
        exec mono "$TMP/static.exe" "${ONLY[@]}"
    fi
    exec mono "$TMP/static.exe" "$@"
fi
[ $# -ge 1 ] || { sed -n '5,10p' "$0"; exit 2; }
M="$1"; shift
[ -f "$M/Assembly-CSharp.dll" ] || { echo "preflight: no Assembly-CSharp.dll in $M" >&2; exit 2; }
H12="$M/UnityModManager/0Harmony12.dll"; [ -f "$H12" ] || H12=$(dirname "$M")/UnityModManager/0Harmony12.dll
UMM="$(dirname "$H12")/UnityModManager.dll"

ARGS=()
if [ "${1:-}" = "--changed" ]; then
    BASE="${2:-origin/main}"
    while IFS= read -r f; do [ -f "$f" ] && ARGS+=("$f"); done < <(git diff --name-only "$BASE" -- 'tests/scenarios/*.txt'; git ls-files --others --exclude-standard -- 'tests/scenarios/*.txt')
    [ ${#ARGS[@]} -gt 0 ] || { echo "preflight: no scenario changed since $BASE: ok"; exit 0; }
else
    ARGS=("$@")
    [ ${#ARGS[@]} -gt 0 ] && [ "${ARGS[*]}" != "--map" ] || ARGS+=(tests/scenarios)
fi

DLL=bin/mcs/KingmakerCoop.dll
if [ -z "${KC_PREFLIGHT_NOBUILD:-}" ] && { [ ! -f "$DLL" ] || [ -n "$(find src -name '*.cs' -newer "$DLL" | head -1)" ]; }; then
    echo "preflight: building the mod first (tools/build-mcs.sh)"
    tools/build-mcs.sh "$M" "$H12" "$UMM" > "$TMP/build.log" 2>&1 || { tail -20 "$TMP/build.log"; exit 1; }
    git checkout -q -- hooks/ 2>/dev/null || true   # the build regenerates the hook list; preflight changes nothing
fi

CECIL=$(ls /usr/lib/mono/gac/Mono.Cecil/0.11.*/Mono.Cecil.dll 2>/dev/null | head -1 || true)   # || true: set -e + pipefail ended the script where the folder is missing (Windows, 2026-12-11)
[ -n "$CECIL" ] || CECIL=$(find / -name Mono.Cecil.dll -path '*gac*' 2>/dev/null | head -1 || true)
[ -n "$CECIL" ] || CECIL=$(find "$(dirname "$(command -v mono)")/.." -name Mono.Cecil.dll 2>/dev/null | head -1 || true)
[ -n "$CECIL" ] || { echo "preflight: Mono.Cecil.dll not found (it comes with mono-devel)" >&2; exit 2; }
RUN="$TMP/run"; mkdir -p "$RUN"
for f in "$M"/*.dll; do case "$(basename "$f")" in mscorlib.dll|System.dll|System.Core.dll|System.Xml.dll|System.Configuration.dll|System.Security.dll|Mono.Security.dll|Mono.Posix.dll) ;; *) cp "$f" "$RUN/";; esac; done
cp "$H12" "$UMM" "$CECIL" "$RUN/"
mcs -nologo -out:"$RUN/stub.exe" -r:"$CECIL" $HERE/Stub.cs
mono "$RUN/stub.exe" "$M/Assembly-CSharp.dll" "$RUN/Assembly-CSharp.dll" "Kingmaker.Game::.cctor=void" "Kingmaker.Game::get_Instance=null"
mono "$RUN/stub.exe" "$DLL" "$RUN/KingmakerCoop.dll" "KingmakerCoop.GameBridge::get_InGame=true"
REFS=(); for f in "$RUN"/*.dll; do case "$(basename "$f")" in Mono.Cecil.dll) ;; *) REFS+=("-r:$f");; esac; done
mcs -nologo -nowarn:1701,1702,1685 -out:"$RUN/preflight.exe" "${REFS[@]}" $HERE/Lines.cs $HERE/Runner.cs
ABS=(); for a in "${ARGS[@]}"; do case "$a" in --*) ABS+=("$a");; *) ABS+=("$(cd "$(dirname "$a")" && pwd)/$(basename "$a")");; esac; done
cd "$RUN"
set +e
mono preflight.exe "${ABS[@]}" 2>"$TMP/stderr.txt" | grep -v -E "$QUIET"
rc=${PIPESTATUS[0]}
[ $rc -le 1 ] || { grep -v -E "$QUIET" "$TMP/stderr.txt" | tail -20; }
exit $rc
