## 2026-12-08 — review of the 2026-12-07 merges: sync core (five fixes, three open findings)

An independent read of the sync-core parts merged on 2026-12-07 (authority core, zonehost, scenesteps, clickhost,
syncbutton, savedelta/saveworker, summonowner, respec, decisions, save handoff, rejoin). Findings in
`docs/reviews/2026-12-08-sync-core.md`. Fixed here: the host no longer uses a map object for a character dead or
unconscious in its game; late zone and trigger events go over the decision channel's budget instead of as skips; the
zone's TriggerConditions are checked once on the host and the joined copy runs the actions by the host's verdict (new
hooks on ScriptZone.OnUnitEnter/OnUnitExit); the Sync to Host button waits only when a sync went out. New: scenario
zone-fight, bot option "decisions <domain> noskip", default-path host-leaves-mid-transfer tests in SaveworkerTest.
The zone drift fix is #664's. Built against the 2.1.7b libraries (`tools/build-mcs.sh`, coretypes ok). Not run in the game.
