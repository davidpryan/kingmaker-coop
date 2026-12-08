## 2026-12-08 — DLC enable days (risk #25): from the game's blueprints, there are no days

Read the DLC blueprints dumped on the PC (settings and 64 named blueprints). The DLC kingdom events fire on conditions (quest
states, flags, `IsDLCEnabled`), not on a day delay, so the wiki's "N days after" has no number behind it and no day table was made.
Real numbers found: the Tiefling and Varn story events auto-fail after 200 kingdom days; `IsDLCEnabled` is per copy, so only a host
that owns the DLC sees them. Details and a scenario idea in `docs/risks/deadline-calendar.md`. Docs only; no code changed, no tests run.
