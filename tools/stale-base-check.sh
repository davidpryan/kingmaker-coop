#!/bin/bash
# Would this branch, once merged, silently undo something main gained recently? (Seen on PRs built on an old base or
# with a merge of main resolved the wrong way: the PR's files carry main's older text.)
# A line is flagged when it (1) is in origin/main, (2) was added to main within the last WINDOW commits (default 150), before the merge base (the branch should have it),
# (3) is missing from this branch's files. A file is flagged from MIN (default 8) such lines: fewer is an ordinary edit
# of recent code, more is a stale copy or a merge resolved towards the old text. (A deliberate revert also shows; say so in the PR.)
#   tools/stale-base-check.sh [MAINREF]    exit 1 and list the files when such lines exist; 0 otherwise
set -uo pipefail
cd "$(dirname "$0")/.."
main="${1:-origin/main}"; window="${WINDOW:-150}"; min="${MIN:-8}"
base=$(git merge-base "$main" HEAD) || { echo "stale-base: no merge base with $main"; exit 0; }
echo "stale-base: $(git rev-list --count "$base..$main") commit(s) of $main are not in this branch"
since="$main~$window"; git rev-parse -q --verify "$since" >/dev/null || since=$(git rev-list --max-parents=0 "$main" | tail -n1)
t=$(mktemp -d); trap 'rm -rf "$t"' EXIT
bad=0
for f in $(git diff --name-only "$since" "$base" -- . ':!docs/progress' ':!PROGRESS.md' ':!HANDOFF.md' ':!NOTES.md' ':!docs/generated'); do
  git diff --quiet "$main" HEAD -- "$f" && continue
  git diff -U0 "$since" "$base" -- "$f" | grep '^+[^+]' | sed 's/^+//' | awk 'length($0)>12' | sort -u > "$t/added"
  git diff -U0 "$main" HEAD -- "$f" | grep '^-[^-]' | sed 's/^-//' | sort -u > "$t/missing"
  comm -12 "$t/added" "$t/missing" > "$t/hit"
  # a line that moved or repeats elsewhere in the branch's file is not lost
  git show "HEAD:$f" 2>/dev/null | sort -u > "$t/headlines"; comm -23 "$t/hit" "$t/headlines" > "$t/hit2"; mv "$t/hit2" "$t/hit"
  n=$(wc -l < "$t/hit")
  if [ "$n" -ge "$min" ]; then bad=$((bad+1)); echo "UNDOES $n recent line(s) of $main in $f:"; head -3 "$t/hit" | sed 's/^/    /'; fi
done
[ "$bad" = 0 ] && { echo "stale-base: ok"; exit 0; }
echo "stale-base: $bad file(s) would lose recent changes of $main. Merge $main into the branch and keep main's lines."
exit 1
