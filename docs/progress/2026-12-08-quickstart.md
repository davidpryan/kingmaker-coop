## 2026-12-08 — Playtester quick-start

Added `docs/QUICKSTART.md`, a one-page guide for friends testing a pre-release: install (Windows zip vs mod-only zip),
same build for everyone, Steam host and join, **Check before playing**, what to do on a crash or desync (Mark, Report a
problem, Sync to Host, Save my logs), known limits (no Mac zip). `docs/PLAYTEST.md` links to it, and `tools/release.sh`
now puts the link into every release's notes. Docs and one text line in a script only; full suite: 8413 ok, 1 failed (`[topicdrift] no topic declared twice: loot.closed`, from main, not from this change).
