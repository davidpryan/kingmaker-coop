#!/bin/bash
# Run by .github/workflows/main-watch.yml after each "tests" run on a push to main (docs/ci.md, "Red main").
# Failed: open the issue labelled main-red, or comment on the open one, with the commit, the commits since the last
# green main (the likely culprits: usually two pull requests that crossed), the failed jobs and their FAIL lines.
# Passed: close the open main-red issue. A run that is not the newest finished run on main does nothing, so a late
# old result never reopens or closes the issue against newer news.
# Needs GH_TOKEN, REPO, RUN_ID, RUN_URL, SHA, CONCLUSION (the workflow sets them). DRY_RUN=1 prints instead of writing.
set -uo pipefail
label=main-red
api() { gh api "$@"; }
write() { if [ -n "${DRY_RUN:-}" ]; then echo "DRY_RUN: gh api $*"; else gh api "$@" >/dev/null; fi; }

# The newest finished, not cancelled, run of "tests" on main pushes.
newest=$(api "repos/$REPO/actions/workflows/tests.yml/runs?branch=main&event=push&status=completed&per_page=100" \
  --jq '[.workflow_runs[] | select(.conclusion != "cancelled" and .conclusion != "skipped")][0].id')
if [ -n "$newest" ] && [ "$newest" != "$RUN_ID" ]; then
  echo "main-watch: run $RUN_ID is not the newest finished run on main ($newest); nothing to do"; exit 0
fi

open=$(api "repos/$REPO/issues?state=open&labels=$label&per_page=5" --jq '.[0].number // empty')
short=${SHA:0:7}
footer=$'\n\n---\n_Posted by the main-watch workflow (tools/main-watch.sh)._'

if [ "$CONCLUSION" = success ]; then
  [ -z "$open" ] && { echo "main-watch: main is green at $short, no open $label issue"; exit 0; }
  write -X POST "repos/$REPO/issues/$open/comments" -f body="Main is green again at $short ([run]($RUN_URL)). Closing.$footer"
  write -X PATCH "repos/$REPO/issues/$open" -f state=closed
  echo "main-watch: closed #$open"; exit 0
fi

# Red. The last green commit of main, for the list of suspects.
green=$(api "repos/$REPO/actions/workflows/tests.yml/runs?branch=main&event=push&status=success&per_page=1" --jq '.workflow_runs[0].head_sha // empty')
suspects=""
if [ -n "$green" ]; then
  suspects=$(api "repos/$REPO/compare/$green...$SHA" --jq '.commits[] | "- \(.sha[0:7]) \(.commit.message | split("\n")[0])"') || suspects=""
  suspects=$(printf '%s\n' "$suspects" | tail -n 30)
fi
jobs=$(api "repos/$REPO/actions/runs/$RUN_ID/jobs?per_page=50" --jq '.jobs[] | select(.conclusion == "failure") | "\(.id)\t\(.name)"')
fails=""
while IFS=$'\t' read -r id name; do
  [ -z "$id" ] && continue
  [ "$name" = tests ] && continue   # the summary job only says a shard failed
  # The job log (plain text, a redirect to storage); on failure say why instead of hiding it.
  log=$(api "repos/$REPO/actions/jobs/$id/logs" 2>&1) || log="could not read the job log: $(printf '%s' "$log" | head -c 300)"
  lines=$(printf '%s\n' "$log" | tr -d '\r' | sed 's/^[0-9][0-9T:.Z-]* //' | grep -E '^([0-9]+:)?(FAIL|ERROR|error CS)|^test-quiet: [0-9]|^could not read' | head -n 15)
  fails+=$'\n'"**$name**"$'\n```\n'"${lines:-(no FAIL lines found; open the run)}"$'\n```'
done <<< "$jobs"

# Main may have moved on (runs on main wait their turn in the queue), and a fix may already be merged.
head=$(api "repos/$REPO/commits/main" --jq .sha 2>/dev/null) || head=""
later=""
if [ -n "$head" ] && [ "$head" != "$SHA" ]; then
  later=$(api "repos/$REPO/compare/$SHA...$head" --jq '.commits[] | "- \(.sha[0:7]) \(.commit.message | split("\n")[0])"' 2>/dev/null | tail -n 15) || later=""
  later="Main has moved on to ${head:0:7} since this run started; one of these may already fix it (check before fixing again):
${later:-(could not list them)}
"
fi

body="Main is red at $short ([run]($RUN_URL)).

$later
Commits since the last green main${green:+ (${green:0:7})}:
${suspects:-(could not list them)}

Failed jobs:
$fails

To fix: branch from main, run the failing suites (\`tools/test-quiet.sh <Suite>\`), open a small PR that only fixes
main, and merge it as soon as its checks pass. See docs/ci.md, \"Red main\".$footer"

if [ -n "$open" ]; then
  write -X POST "repos/$REPO/issues/$open/comments" -f body="$body"
  echo "main-watch: commented on #$open"
else
  api "repos/$REPO/labels/$label" >/dev/null 2>&1 || write -X POST "repos/$REPO/labels" -f name=$label -f color=d73a4a -f description="main's test run failed (main-watch)"
  write -X POST "repos/$REPO/issues" -f title="Main is red at $short" -f body="$body" -f "labels[]=$label"
  echo "main-watch: opened a $label issue"
fi
