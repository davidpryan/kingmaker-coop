---
name: finish-round
description: Close a work round on the Kingmaker co-op mod so the next session starts cheaply - whole suite, regenerated maps, PROGRESS entry, rewritten HANDOFF. Use before the last commit of every session in this repository.
---

1. `tools/test-quiet.sh` (whole suite). Note its last line. A failure: fix it or say so; never commit a red suite
   silently.
2. (`docs/generated/` is gitignored; nothing to commit.)
3. Add a dated entry as a new file `docs/progress/<date>-<slug>.md` (never edit `PROGRESS.md`): what was done, what is verified (fake-game or game run, named), the
   suite line. Keep it under about 15 lines.
4. Move facts in `NOTES.md` only when a compiler or game run confirmed or refuted them (AGENTS.md).
5. In a feature PR do not touch `HANDOFF.md` (put next steps in the progress file); the owner/docs-keeper rewrites it from main. Otherwise rewrite `HANDOFF.md`: "Where things stand", the next round's concrete steps (with `run.txt` lines for game runs),
   new owner decisions under "Decisions taken" with the date.
6. If anything in `CONTEXT.md` became wrong (a path, a command, a count), fix it in the same commit.
7. Commit with the attribution lines the session gives, push the branch, open or update the pull request.
