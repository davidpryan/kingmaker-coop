#!/bin/bash
# Makes the playtest release files from the current commit: tools/release.sh <out folder> [options]
#   --managed <folder>   the game's Managed folder (Assembly-CSharp.dll ...); build the mod first from it. Without it the
#                        existing bin/mcs/KingmakerCoop.dll is used when it is newer than src/ and Info.json.
#   --harmony <file>     0Harmony12.dll      (with --managed)
#   --umm-dll <file>     UnityModManager.dll (with --managed)
#   --installer <folder> Unity Mod Manager's installer download (needed for the Windows and Mac zips; see
#                        tools/windows-installer/README.md). Without it only the mod-only zip is made.
#   --doorstop <file>    libdoorstop.dylib for the Mac zip when the installer folder has none (it is in the manager's Mac
#                        download, or in Doorstop's own 4.x macOS release zip). Without it the Mac zip is skipped with a warning.
#   --fetch-doorstop     download the pinned official Doorstop 4.5.0 dylib (tools/mac-installer/fetch-doorstop.sh, hash-checked)
#                        when none is given; never downloads without this option.
#   --allow-dirty        build from a tree with uncommitted changes (the files then say so; do not publish them)
# Writes into <out folder>: KingmakerCoop-<version>-ModOnly.zip (Unity Mod Manager mod format: drop the KingmakerCoop
# folder into Mods/), and with --installer the -Windows.zip and -Mac.zip, plus SHA256SUMS.txt and RELEASE-NOTES.md
# (version, build fingerprint, commit, install steps). The build fingerprint is the first 8 hex digits of the dll's
# SHA-256: the same text the mod shows in "Check before playing" and compares at join, so a player can read it off the
# release page. Nothing is published here: see docs/PLAYTEST.md "Making a release".
# The zips hold the mod, Unity Mod Manager's own files and the docs, never a file of the game: this script checks it.
set -euo pipefail
CALLER="$PWD"; REPO="$(cd "$(dirname "$0")/.." && pwd)"
[ $# -ge 1 ] || { sed -n '2,10p' "$0" >&2; exit 2; }
OUT="$1"; shift
MANAGED=""; HARMONY=""; UMMDLL=""; INSTALLER=""; DIRTY=0; DOORSTOP=""; MAC=0; FETCH=0
while [ $# -gt 0 ]; do
  case "$1" in
    --managed) MANAGED="$2"; shift 2;; --harmony) HARMONY="$2"; shift 2;; --umm-dll) UMMDLL="$2"; shift 2;;
    --installer) INSTALLER="$2"; shift 2;; --doorstop) DOORSTOP="$2"; shift 2;; --fetch-doorstop) FETCH=1; shift;; --allow-dirty) DIRTY=1; shift;;
    *) echo "release: unknown option $1" >&2; exit 2;;
  esac
done
# Paths given relative to where the script was started, not to the repository (fourth review pass: a relative
# --doorstop resolved against the repository, and a wrong one became only a "no Mac zip" warning).
abs() { case "$1" in ""|/*) printf '%s' "$1";; *) printf '%s' "$CALLER/$1";; esac; }
OUT="$(abs "$OUT")"; MANAGED="$(abs "$MANAGED")"; HARMONY="$(abs "$HARMONY")"; UMMDLL="$(abs "$UMMDLL")"
INSTALLER="$(abs "$INSTALLER")"; DOORSTOP="$(abs "$DOORSTOP")"
if [ -n "$DOORSTOP" ] && [ ! -f "$DOORSTOP" ]; then echo "release: --doorstop $DOORSTOP: no such file" >&2; exit 2; fi
cd "$REPO"
mkdir -p "$OUT"; OUT="$(cd "$OUT" && pwd)"
STATE="$(git status --porcelain --untracked-files=no)"
if [ -n "$STATE" ] && [ "$DIRTY" != 1 ]; then echo "release: uncommitted changes; commit first or pass --allow-dirty (never publish such a build)" >&2; exit 1; fi
COMMIT="$(git rev-parse --short=12 HEAD)"; [ -n "$STATE" ] && COMMIT="$COMMIT-dirty"
if [ -n "$MANAGED" ]; then
  [ -n "$HARMONY" ] || { echo "release: --managed needs --harmony" >&2; exit 2; }
  tools/build-mcs.sh "$MANAGED" "$HARMONY" ${UMMDLL:+"$UMMDLL"} | tail -n 2
fi
DLL="$REPO/bin/mcs/KingmakerCoop.dll"
[ -f "$DLL" ] || { echo "release: $DLL is missing; pass --managed to build" >&2; exit 1; }
NEWER="$(find src Info.json -newer "$DLL" -type f | head -n 1)"
[ -z "$NEWER" ] || { echo "release: the dll is older than $NEWER; pass --managed to build again" >&2; exit 1; }
VERSION="$(sed -n 's/.*"Version": *"\([^"]*\)".*/\1/p' Info.json)"
BUILD="$(sha256sum "$DLL" | cut -c1-8)"
rm -f "$OUT"/KingmakerCoop-"$VERSION"-*.zip

# the mod-only zip: Unity Mod Manager's mod format (a folder with the dll and Info.json)
W="$(mktemp -d)"; mkdir "$W/KingmakerCoop"
cp "$DLL" Info.json "$W/KingmakerCoop/"
cp PLAYING.md FIRST-SESSION.md "$W/KingmakerCoop/" 
(cd "$W" && zip -qr "$OUT/KingmakerCoop-$VERSION-ModOnly.zip" KingmakerCoop)
rm -rf "$W"
if [ -n "$INSTALLER" ]; then
  tools/windows-installer/make-bundle.sh "$INSTALLER" "$OUT/KingmakerCoop-$VERSION-Windows.zip"
  # only with --fetch-doorstop (a download), when no dylib is given or in the installer folder: take the pinned official Doorstop 4.5.0 (hash-checked)
  if [ "$FETCH" = 1 ] && [ -z "$DOORSTOP" ] && [ ! -f "$INSTALLER/libdoorstop.dylib" ]; then
    DOORSTOP="$OUT/.libdoorstop.dylib"
    tools/mac-installer/fetch-doorstop.sh "$DOORSTOP" || { echo "release: WARNING: could not fetch libdoorstop.dylib" >&2; DOORSTOP=""; }
  fi
  rc=0; DOORSTOP_DYLIB="$DOORSTOP" tools/mac-installer/make-bundle.sh "$INSTALLER" "$OUT/KingmakerCoop-$VERSION-Mac.zip" || rc=$?
  if [ "$rc" = 0 ]; then MAC=1
  elif [ "$rc" = 3 ]; then echo "release: WARNING: no Mac zip (libdoorstop.dylib missing; pass --doorstop <file>); the rest goes on" >&2
  else exit "$rc"; fi
fi

rm -f "$OUT/.libdoorstop.dylib"
# no game file may be in a release (the repository rules forbid publishing them)
BAD='Assembly-CSharp|UnityEngine[^/]*\.dll|mscorlib|Kingmaker_Data|\.sav$|\.zks$|Managed/System'
for z in "$OUT"/KingmakerCoop-"$VERSION"-*.zip; do
  if unzip -Z1 "$z" | grep -Eq "$BAD"; then echo "release: $z holds a game or save file:" >&2; unzip -Z1 "$z" | grep -E "$BAD" >&2; rm -f "$z"; exit 1; fi
done

(cd "$OUT" && sha256sum KingmakerCoop-"$VERSION"-*.zip > SHA256SUMS.txt)
MACLINE="- **Mac:** not in this release (no Mac zip was built)."
[ "$MAC" = 1 ] && MACLINE="- **Mac:** unzip \`KingmakerCoop-$VERSION-Mac.zip\`, quit the game, double-click **Install Kingmaker Co-op.command**."
cat > "$OUT/RELEASE-NOTES.md" <<NOTES
# Kingmaker Co-op $VERSION (build $BUILD)

Playtest build for Pathfinder: Kingmaker 2.1.7b (Steam). Built from commit \`$COMMIT\`.

**Everyone in the session installs the same zip.** The host refuses a player whose build differs, even with the
same version number. **Check before playing** shows the build (\`$BUILD\` for this release).

## Install

- **Windows:** unzip \`KingmakerCoop-$VERSION-Windows.zip\`, quit the game, double-click **Install Kingmaker Co-op.bat**.
$MACLINE
- **Already use Unity Mod Manager:** unzip \`KingmakerCoop-$VERSION-ModOnly.zip\` into the game's \`Mods\` folder.
- Start the game, press **Ctrl+F10** (laptop: Fn+Ctrl+F10) for the co-op window. One-page quick-start: \`docs/QUICKSTART.md\`. Full guide: \`docs/PLAYTEST.md\`.

No game files are in these zips. Check them against \`SHA256SUMS.txt\`.
NOTES
echo "release: version $VERSION build $BUILD commit $COMMIT"; ls -l "$OUT"
