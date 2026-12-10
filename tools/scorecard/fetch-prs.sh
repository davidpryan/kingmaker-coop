#!/bin/bash
# Merged pull requests as "number<TAB>merged_at<TAB>title" (input prs.tsv of scorecard.py). Needs gh with REST access.
#   tools/scorecard/fetch-prs.sh > <data>/prs.tsv
set -euo pipefail
repo="${1:-davidpryan/kingmaker-coop}"
page=1
while :; do
  out=$(gh api "repos/$repo/pulls?state=closed&per_page=100&page=$page" \
        --jq '.[] | select(.merged_at != null) | "\(.number)\t\(.merged_at)\t\(.title | gsub("\t"; " "))"')
  n=$(gh api "repos/$repo/pulls?state=closed&per_page=100&page=$page" --jq 'length')
  [ -n "$out" ] && echo "$out"
  [ "$n" -lt 100 ] && break
  page=$((page + 1))
done | sort -n
