#!/bin/bash
# AGENTS.md asks for the coop-anything playbook to be reread at the start of a session. Rereading ~6000 lines each
# time costs a lot; this says whether there is anything new to read. It compares the playbook's current commit with
# the one AGENTS.md records ("It was last read at commit ...") and, when they differ, lists the changed files under
# playbook/ and AGENTS.md so only those are read. Network: one git fetch of github.com/cranebeaker/coop-anything into
# local/coop-anything (git ignores local/). Exit 0 = unchanged, 1 = changed (read the listed files, then update the
# commit in AGENTS.md), 2 = could not check.
set -uo pipefail
cd "$(dirname "$0")/.."
URL="https://github.com/cranebeaker/coop-anything.git"
recorded=$(grep -oE 'last read at commit `[0-9a-f]{40}`' AGENTS.md | grep -oE '[0-9a-f]{40}')
[ -n "$recorded" ] || { echo "playbook-check: no recorded commit in AGENTS.md"; exit 2; }
head=$(git ls-remote "$URL" HEAD 2>/dev/null | cut -f1)
[ -n "$head" ] || { echo "playbook-check: could not reach $URL"; exit 2; }
if [ "$head" = "$recorded" ]; then echo "playbook-check: unchanged since $recorded; nothing to reread"; exit 0; fi
dir=local/coop-anything
if [ ! -d "$dir/.git" ]; then git clone -q --filter=blob:none "$URL" "$dir" || { echo "playbook-check: clone failed"; exit 2; }
else git -C "$dir" fetch -q origin || { echo "playbook-check: fetch failed"; exit 2; }; fi
echo "playbook-check: changed: $recorded -> $head. Read these (git -C $dir diff $recorded $head -- <file>):"
git -C "$dir" diff --stat "$recorded" "$head" -- AGENTS.md playbook/ 2>/dev/null || echo "  (recorded commit not found in the clone; reread AGENTS.md and the playbook index)"
exit 1
