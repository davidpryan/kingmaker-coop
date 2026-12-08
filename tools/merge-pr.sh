#!/bin/bash
# Merge a pull request without breaking main (docs/ci.md, "Merging"). The PR's own CI run tested it against main as it
# was when the PR was last pushed; with many sessions merging, main has often moved since, and two PRs that each
# passed can fail together (2026-12-08: #803 + #806 left a topic undeclared, then #813 + #784 declared one twice).
# This script tests the PR merged into main as it is now, seconds before merging:
#   1. the PR's check "tests" must have passed on its head (skip with --no-ci);
#   2. main + the PR are merged in a throwaway worktree (a conflict stops: merge main into the branch first);
#   3. there it runs the cross-file suites (CROSS below: declarations, owners, switches, wiring, the file list) and the
#      suites of every file that the PR or main changed since they split (tools/test-quiet.sh --changed logic);
#      when a shared file changed (src/Session.cs, src/Net/, ...) that would be the whole suite: it runs CROSS and the
#      suites of the PR's other files instead and says so (the PR's CI ran the whole suite);
#   4. it squash-merges through the API with the head it tested (sha=), only if main has not moved since step 2;
#      if main moved, it goes back to step 2; the third check merges even if main moved again meanwhile.
#
#   tools/merge-pr.sh <number> [--no-ci] [--dry-run] [--method squash|merge|rebase]
#
# Needs git, gh (REST only) and Mono. Uses COOP_TEST_PORT_OFFSET if set, else a random one, so it can run beside a suite.
set -uo pipefail
cd "$(dirname "$0")/.."
REPO="${REPO:-davidpryan/kingmaker-coop}"
CROSS="WiringTest,TestfilesTest,TopicdriftTest,HookcheckTest,BotswitchesTest,ProtocolTest"
pr=""; ci=1; dry=0; method=squash
while [ $# -gt 0 ]; do
  case "$1" in
    --no-ci) ci=0 ;;
    --dry-run) dry=1 ;;
    --method) method="$2"; shift ;;
    [0-9]*) pr="$1" ;;
    *) echo "merge-pr: unknown argument $1"; exit 2 ;;
  esac; shift
done
[ -n "$pr" ] || { sed -n '2,17p' "$0"; exit 2; }
say() { echo "merge-pr #$pr: $*"; }

info=$(gh api "repos/$REPO/pulls/$pr" --jq '"\(.state) \(.merged) \(.draft) \(.head.sha) \(.head.ref) \(.base.ref)"') || { say "cannot read the PR"; exit 1; }
read -r state merged draft head ref baseref <<< "$info"
[ "$merged" = true ] && { say "already merged"; exit 0; }
[ "$state" = open ] || { say "PR is $state"; exit 1; }
[ "$draft" = false ] || { say "PR is a draft"; exit 1; }
[ "$baseref" = main ] || { say "PR targets $baseref, not main"; exit 1; }

if [ "$ci" = 1 ]; then
  verdict=$(gh api "repos/$REPO/commits/$head/check-runs?per_page=100" --jq '[.check_runs[] | select(.name == "tests")][0] | "\(.status) \(.conclusion)"')
  [ "$verdict" = "completed success" ] || { say "check \"tests\" on ${head:0:7} is '$verdict', not passed (wait for it, or --no-ci)"; exit 1; }
  red=$(gh api "repos/$REPO/issues?state=open&labels=main-red&per_page=1" --jq '.[0].number // empty')
  [ -n "$red" ] && say "note: main is red (issue #$red); merge only if this PR fixes it or does not touch what failed"
fi

export COOP_TEST_PORT_OFFSET="${COOP_TEST_PORT_OFFSET:-$(( (RANDOM % 14 + 1) * 1000 ))}"
wt=$(mktemp -d "${TMPDIR:-/tmp}/merge-pr-$pr-XXXX")
cleanup() { git worktree remove --force "$wt" >/dev/null 2>&1; rm -rf "$wt"; }
trap cleanup EXIT

for attempt in 1 2 3; do
  git fetch -q origin "pull/$pr/head" || { say "fetch failed"; exit 1; }
  [ "$(git rev-parse FETCH_HEAD)" = "$head" ] || { say "the PR's head moved while checking; run again"; exit 1; }
  git fetch -q origin main || { say "fetch failed"; exit 1; }
  main=$(git rev-parse origin/main)
  git worktree remove --force "$wt" >/dev/null 2>&1; rm -rf "$wt"
  git worktree add -q --detach "$wt" "$main" || exit 1
  if ! git -C "$wt" -c user.name=merge-pr -c user.email=merge-pr@localhost merge -q --no-edit "$head" >/dev/null 2>&1; then
    say "does not merge cleanly into main ${main:0:7}: merge main into the branch, push, and wait for its checks"; exit 1
  fi
  base=$(git merge-base "$main" "$head")
  # Suites for the PR's files and for main's files since the split, as tools/test-quiet.sh --changed picks them.
  mine=$(cd "$wt" && tools/test-quiet.sh --list-changed "$main")
  theirs=$(cd "$wt" && git diff --name-only "$base" "$main" | grep -qE '^(src/Session\.cs|src/Net/|src/TestBot\.cs|src/Blackbox\.cs|tests/LoopbackTest\.cs|tools/test(-files)?\.sh)' && echo ALL || \
           git diff --name-only "$base" "$main" | sed -n 's#^src/Game/GameBridge\.\(.*\)\.cs$#\1Test#p; s#^src/\([^/]*\)\.cs$#\1Test#p; s#^tests/\(.*Test\)\.cs$#\1#p' | while read -r t; do [ -f "$wt/tests/$t.cs" ] && echo "$t"; done | paste -sd, -)
  note=""
  [ "$mine" = ALL ] && { mine=""; note="the PR changes a shared file: the whole suite would run; ran the cross-file suites and the PR's own suites (its CI ran the whole suite)"; }
  [ "$theirs" = ALL ] && { theirs=""; note="${note:+$note; }main changed a shared file since the split"; }
  suites=$(printf '%s\n' "$CROSS" "$mine" "$theirs" | tr ',' '\n' | grep -v '^$' | sort -u | paste -sd, -)
  say "testing ${head:0:7} merged into main ${main:0:7} (attempt $attempt): $suites"
  [ -n "$note" ] && say "$note"
  out=$(cd "$wt" && tools/test-quiet.sh $(echo "$suites" | tr ',' ' ') 2>&1); code=$?
  printf '%s\n' "$out" | grep -E '^([0-9]+:)?(FAIL|ERROR)|^test-quiet: [0-9]' | head -n 30
  [ "$code" = 0 ] || { say "the PR merged into current main fails: fix on the branch (merge main in), not on main"; exit 1; }
  git fetch -q origin main
  now=$(git rev-parse origin/main)
  if [ "$now" != "$main" ]; then
    # Main often moves every minute. Check again against the new main; on the last attempt merge anyway: a check that
    # is a minute old is still far fresher than the PR's CI run, and main-watch reports what slips through.
    [ "$attempt" -lt 3 ] && { say "main moved during the check; checking again"; continue; }
    say "main moved again during the check ($(git rev-list --count "$main..$now") commit(s)); merging on this check"
  fi
  [ "$dry" = 1 ] && { say "dry run: would merge now ($method, sha ${head:0:7})"; exit 0; }
  res=$(gh api -X PUT "repos/$REPO/pulls/$pr/merge" -f merge_method="$method" -f sha="$head" --jq '"\(.merged) \(.sha)"' 2>&1)
  case "$res" in
    "true "*) say "merged as ${res#true }"; exit 0 ;;
    *"Base branch was modified"*|*"405"*) say "main moved at the last moment ($res); checking again"; continue ;;
    *) say "merge refused: $res"; exit 1 ;;
  esac
done
say "main kept moving; gave up. Run again."
exit 1
