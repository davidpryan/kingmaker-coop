## 2026-12-07 — parallel PRs stop conflicting in PROGRESS.md and docs/generated

Docs and tooling only; no game or code change, nothing ran in the game. Progress entries are now one file each in `docs/progress/`
(`tools/progress.sh` shows the newest, `--fold` moves them into `PROGRESS.md` on main). `docs/generated/` is gitignored and made by
`python3 tools/gen-docs.py`; `tools/test-quiet.sh` regenerates it instead of checking it. Feature PRs no longer edit `PROGRESS.md`,
`HANDOFF.md` or `docs/generated/`. AGENTS.md, CONTEXT.md, the skills and agents are updated. Tests: none needed (scripts run by hand).
