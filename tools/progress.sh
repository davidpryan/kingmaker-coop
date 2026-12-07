#!/bin/bash
# Progress entries live one per file in docs/progress/ (so parallel pull requests never conflict), older ones in PROGRESS.md.
#   tools/progress.sh          print the newest entry file (or the top entry of PROGRESS.md if none are waiting)
#   tools/progress.sh --all    print every waiting entry file, newest first
#   tools/progress.sh --fold   move the waiting files into the top of PROGRESS.md, oldest first so the newest ends on top
#                              (housekeeping on main only; never in a feature pull request)
set -euo pipefail
cd "$(dirname "$0")/.."
files=$(ls docs/progress/2*.md 2>/dev/null | sort -r || true)
case "${1:-}" in
  --fold)
    [ -n "$files" ] || { echo "progress: nothing to fold"; exit 0; }
    # insert after the header paragraph: before the first "## " line of PROGRESS.md
    tmp=$(mktemp); first=$(grep -n '^## ' PROGRESS.md | head -1 | cut -d: -f1)
    { head -n $((first-1)) PROGRESS.md; for f in $files; do cat "$f"; echo; done; tail -n +$first PROGRESS.md; } > "$tmp"
    mv "$tmp" PROGRESS.md; rm -f $files; echo "progress: folded $(echo "$files" | wc -l) file(s) into PROGRESS.md" ;;
  --all) for f in $files; do cat "$f"; echo; done ;;
  *) if [ -n "$files" ]; then cat "$(echo "$files" | head -1)"; else awk '/^## /{n++} n==1' PROGRESS.md; fi ;;
esac
