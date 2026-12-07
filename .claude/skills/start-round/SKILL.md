---
name: start-round
description: Start a work round on the Kingmaker co-op mod with the least reading - orient, check the playbook, pick the job, set up tests. Use at the beginning of every session in this repository.
---

1. Read `CONTEXT.md`, `HANDOFF.md`, and the newest progress entry (`tools/progress.sh`). Nothing else yet.
2. Run `tools/playbook-check.sh`. Exit 0: skip the playbook. Exit 1: read only the files it lists; if they disagree
   with `AGENTS.md` or the owner, stop and ask the owner; otherwise update the commit recorded in `AGENTS.md`.
3. List open issues in one line each:
   `gh api "repos/davidpryan/kingmaker-coop/issues?state=open&per_page=100" --jq '.[] | "\(.number) \([.labels[].name]|join(",")) \(.title)"'`
   Open an issue body only for the issues this round works on.
4. Pick the round type from `docs/PLAN.md` section 2 and say it, with the issues, before starting.
5. Check the tools: `which mcs mono` (in the cloud, ask the owner before installing Mono), then
   `python3 tools/gen-docs.py` (makes the gitignored docs/generated/).
6. While working: find code with `docs/generated/codemap.md` and `python3 tools/outline.py`; test with
   `tools/test-quiet.sh <Suite>`; whole suite once before each commit.
