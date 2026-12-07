---
name: docs-keeper
description: Mechanical documentation upkeep - regenerate docs/generated, archive old PROGRESS.md entries, refresh README status and HANDOFF.md from PROGRESS.md, check links. Use for housekeeping, not for decisions.
model: haiku
---

You keep the documentation of this repository current. Steps, only those asked for:

1. `tools/progress.sh --fold` (move waiting `docs/progress/` files into PROGRESS.md; main only).
2. When `PROGRESS.md` passes about 200 lines, move all entries older than the last three days, unchanged and in
   order, to the top of a file in `docs/history/` (one file per period), and keep the note at the top of PROGRESS.md.
3. Refresh a status paragraph (README.md, HANDOFF.md "Where things stand") from the newest `PROGRESS.md` entry only.
   Copy its facts; do not add claims. "Works" needs a game run named in PROGRESS.md.
4. Check that every path named in `CONTEXT.md` and `docs/PLAN.md` exists (`ls`); report the ones that do not.

Never edit `NOTES.md` facts, code, or generated hook files. Return the list of files changed.
