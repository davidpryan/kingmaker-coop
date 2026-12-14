#!/bin/bash
# Every check that runs in a cloud session, in one command, before a pull request is handed to the PC
# (docs/fast-verification.md; owner, 2026-12-10: "run the code in the cloud as much as possible").
#
#   tools/cloud-check.sh [--base <ref>] [--all]
#
# 1. the whole test suite (tools/test-quiet.sh --par 4: its shards at the same time, ~4 min instead of ~12; the run a commit
#    needs; COOP_TEST_PAR=1 runs it in one process as before, another number sets the shards)
# 2. scenario preflight on the scenarios changed since <base> (tools/preflight; all with --all)
# 3. replay corpus, when tools/replay/corpus.sh and /mnt/project-files/replay-corpus exist (golden master of sync rules)
# 4. savemodel: every fixture save loaded with the game's own code and the mod's statehash run on it twice, when the
#    state check, its rules or the save model changed since <base> (always with --all)
# 5. fixture audit: each fixture save is the point src/FixtureManifest.cs names (tools/fixtures/audit.py; q886)
# 6. scenario lints against the game data and the model of the bot: tools/datacheck (names, flags, objectives, dialogs, answers,
#    cutscenes, abilities, conversations that cannot open on their fixture) and tools/scenariolint; no game dlls needed
# 7. set-up guards: static preflight and the selftests of scenariolint, datacheck, triage and the fixture audit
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

step "1/7 whole test suite"
PAR="${COOP_TEST_PAR:-4}"
if [ "$PAR" -ge 2 ] 2>/dev/null; then tools/test-quiet.sh --par "$PAR" || FAILED+=("test suite"); else tools/test-quiet.sh || FAILED+=("test suite"); fi

step "2/7 scenario preflight"
if ! have_game; then SKIPPED+=("preflight (no game dlls at $M)")
elif [ -n "$ALL" ]; then tools/preflight/run.sh "$M" || FAILED+=("preflight")
else tools/preflight/run.sh "$M" --changed "$BASE" || FAILED+=("preflight"); fi

step "3/7 replay corpus"
if [ -x tools/replay/corpus.sh ] && [ -d /mnt/project-files/replay-corpus ]; then
    tools/replay/corpus.sh /mnt/project-files/replay-corpus --check || FAILED+=("replay corpus")
else SKIPPED+=("replay corpus (tools/replay/corpus.sh or /mnt/project-files/replay-corpus missing)"); fi

step "4/7 savemodel on the fixture saves"
if ! have_game || [ ! -d /mnt/project-files/fixtures ]; then SKIPPED+=("savemodel (no game dlls or no /mnt/project-files/fixtures)")
elif [ -n "$ALL" ] || [ -n "$(changed src/StateHash.cs src/Statetier.cs src/Game/GameBridge.StateHash.cs tools/savemodel)" ]; then
    tools/savemodel/run.sh "$M" check /mnt/project-files/fixtures || FAILED+=("savemodel")
else SKIPPED+=("savemodel (the state check did not change since $BASE; --all runs it)"); fi

step "5/7 fixture audit: every fixture save against src/FixtureManifest.cs (area, chapter, campaign, flags)"
if [ ! -d /mnt/project-files/fixtures ]; then SKIPPED+=("fixture audit (no /mnt/project-files/fixtures)")
elif ! python3 -I tools/fixtures/audit.py /mnt/project-files/fixtures --quiet; then
    # the cloud copies come from the PC and can be older than its rebuilt fixtures: a wrong one fails the check only when
    # this change touches the manifest, the audit or a build script; otherwise it is reported (queue its rebuild on the PC)
    if [ -n "$ALL" ] || [ -n "$(changed src/FixtureManifest.cs tools/fixtures 'tests/scenarios/build-*.txt')" ]; then FAILED+=("fixture audit")
    else SKIPPED+=("fixture audit failed on the cloud copies, which this change does not touch: rebuild those fixtures on the PC (see above)"); fi
fi

step "6/7 scenario lints: tools/datacheck (game data) and tools/scenariolint (what the bot can do)"
if [ -f /mnt/project-files/blueprint-names.tsv ]; then python3 -I tools/datacheck/check.py /mnt/project-files || FAILED+=("datacheck")
else SKIPPED+=("datacheck (no /mnt/project-files/blueprint-names.tsv)"); fi
python3 -I tools/scenariolint/lint.py || FAILED+=("scenariolint")

step "7/7 set-up guards (no game): static preflight and the self-tests of every set-up check, so a broken check is not trusted"
# 2026-12-14 ("prevent test setup failures"): most of a night's failures were set-up faults. Each guard below has a selftest
# of its own; run them all here so a change to one cannot silently stop catching its mistake. docs/scenario-rules.md.
tools/preflight/run.sh --static || FAILED+=("preflight --static")
python3 -I tools/scenariolint/lint.py --selftest || FAILED+=("scenariolint selftest")
python3 -I tools/datacheck/selftest.py || FAILED+=("datacheck selftest")
python3 -I tools/triage/triage.py --selftest || FAILED+=("triage selftest")
python3 tools/fixtures/audit.py --selftest >/dev/null || FAILED+=("fixture audit selftest")

echo; echo "== cloud-check summary"
for s in "${SKIPPED[@]+"${SKIPPED[@]}"}"; do echo "left out: $s"; done
if [ ${#FAILED[@]} -gt 0 ]; then echo "FAILED: ${FAILED[*]}"; exit 1; fi
echo "cloud-check: ok"
