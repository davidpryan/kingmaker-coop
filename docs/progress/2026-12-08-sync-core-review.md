## 2026-12-08 — review of the 2026-12-07 merges: sync core (two fixes, six open findings)

An independent read of the sync-core parts merged on 2026-12-07 (authority core, zonehost, scenesteps, clickhost,
syncbutton, savedelta/saveworker, summonowner, respec, decisions, save handoff, rejoin). Findings in
`docs/reviews/2026-12-08-sync-core.md`. Fixed here: the host no longer uses a map object for a character that is dead
or unconscious in its game (clickhost and the older rolling path; `Clickhost.HostRefusesUser`), and zonehost's drift
check takes a unit the joined copy can no longer find out of the zone's inside set. Built against the 2.1.7b
libraries (`tools/build-mcs.sh`, coretypes ok). Not run in the game.
