#!/bin/sh
# Run inside a clone of davidpryan/kingmaker-coop with push rights. Deletes the remote branches listed in
# branches-to-delete.txt: their work is on main (fully merged, or the branch tip equals the head of a closed pull
# request). Listed 2026-12-06 by a cloud session whose proxy refused deletes. Review the list first.
set -e
cd "$(dirname "$0")"
xargs -n 50 git push origin --delete < branches-to-delete.txt
