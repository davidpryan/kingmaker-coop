#!/bin/bash
# Every check that runs in a cloud session, in one command, before a pull request is handed to the PC
# (docs/fast-verification.md; owner, 2026-12-10: "run the code in the cloud as much as possible").
#
#   tools/cloud-check.sh [--base <ref>] [--all]
#
# 1. the whole test suite (tools/test-quiet.sh; the run a commit needs)
# 2. scenario preflight on the scenarios changed since <base> (tools/preflight; all with --all)
# 3. replay corpus, when tools/replay/corpus.sh and /mnt/project-files/replay-corpus exist (golden master of sync rules)
# 4. savemodel: every fixture save loaded with the game's own code and the mod's statehash run on it twice, when the
#    state check, its rules or the save model changed since <base> (always with --all)
# Steps 2 and 4 need the game dlls (/mnt/project-files/gamelibs, or $KC_MANAGED); without them they are left out and
# say so. Mono: in a cloud container install it without asking (apt-get install mono-mcs mono-devel). Exit 1 if a step failed.
set -uo pipefail
cd "$(dirname "$0")/.."
BASE=origin/main; ALL=
while [ $# -gt 0 ]; do case "$1" in --base) BASE="$2"; shift 2;; --all) ALL=1; shift;; *) sed -n '5,6p' "$0"; exit 2;; esac; done
M="${KC_MANAGED:-/mnt/project-files/gamelibs}"
FAILED=(); SKIPPED=()
step() { echo; echo "== cloud-check: $1"; }
have_game() { [ -f "$M/Assembly-CSharp.dll" ]; }
changed() { git diff --name-only "$BASE" -- "$@" 2>/dev/null; git ls-files --others --exclude-standard -- "$@"; }

step "1/4 whole test suite"
tools/test-quiet.sh || FAILED+=("test suite")

step "2/4 scenario preflight"
if ! have_game; then SKIPPED+=("preflight (no game dlls at $M)")
elif [ -n "$ALL" ]; then tools/preflight/run.sh "$M" || FAILED+=("preflight")
else tools/preflight/run.sh "$M" --changed "$BASE" || FAILED+=("preflight"); fi

step "3/4 replay corpus"
if [ -x tools/replay/corpus.sh ] && [ -d /mnt/project-files/replay-corpus ]; then
    tools/replay/corpus.sh /mnt/project-files/replay-corpus --check || FAILED+=("replay corpus")
else SKIPPED+=("replay corpus (tools/replay/corpus.sh or /mnt/project-files/replay-corpus missing)"); fi

step "4/4 savemodel on the fixture saves"
if ! have_game || [ ! -d /mnt/project-files/fixtures ]; then SKIPPED+=("savemodel (no game dlls or no /mnt/project-files/fixtures)")
elif [ -n "$ALL" ] || [ -n "$(changed src/StateHash.cs src/Statetier.cs src/Game/GameBridge.StateHash.cs tools/savemodel)" ]; then
    tools/savemodel/run.sh "$M" check /mnt/project-files/fixtures || FAILED+=("savemodel")
else SKIPPED+=("savemodel (the state check did not change since $BASE; --all runs it)"); fi

echo; echo "== cloud-check summary"
for s in "${SKIPPED[@]+"${SKIPPED[@]}"}"; do echo "left out: $s"; done
if [ ${#FAILED[@]} -gt 0 ]; then echo "FAILED: ${FAILED[*]}"; exit 1; fi
echo "cloud-check: ok"
