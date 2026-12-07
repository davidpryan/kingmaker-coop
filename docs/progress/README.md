# Progress entries not yet folded into PROGRESS.md

One file per finished or abandoned step, named `<yyyy-mm-dd>-<short-slug>.md`, starting with a `## <date> — <title>`
line (same shape as an entry in `PROGRESS.md`). Never edit `PROGRESS.md` in a feature pull request: two pull requests
that both add at its top always conflict, two pull requests that each add their own file never do.
`tools/progress.sh` lists the newest entries; `tools/progress.sh --fold` (docs-keeper, on main only, not in a feature PR)
moves every file here into the top of `PROGRESS.md` and deletes it.
