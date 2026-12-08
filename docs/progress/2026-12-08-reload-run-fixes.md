## 2026-12-08 — Fixes for the four failures of the PC reload runs (PR 738 scenarios)

The owner's PC ran the reload scenarios twice on main 027117ee (table of 3): 267 passed, 4 failed, the same both times.

- reload-state:3, `negl-apply` NullReferenceException: the game's `UnitPartNegativeLevels.UpdateBuff` does not handle a
  refused buff. The bot now answers "fail:" with the reason (and names the "protect" buff when the member carries it)
  instead of the exception, passes Fortitude as the saving throw, and the scenario takes "protect" off `{who}` before.
- scene-reload-race:9: `goto-area GoblinShrines|Goblin Shrine` (a name is one word): now `goto-area GoblinShrines try`.
- scene-reload-race:19, host "reserve Nok-Nok,Nok-Nok": the party was full (six), so the game put Nok-Nok in the
  reserve, and the bot's `dismiss` of that reserve member called `Player.RemoveCompanion`, which adds to
  RemoteCompanions without checking (IL, NOTES.md). A bot bug, not a co-op one: `dismiss`, `recruit-undo` and
  `story-break party` now touch party members only, and `recruit ... room` sends the last member to the reserve first
  (brought back by `recruit-undo`) so the scenario gets Nok-Nok into the party as it intends.
- scene-reload-race:35, "party screen is open but no screen object": the mod's open flag stayed true after the screen's
  object went away without `Show(false)`. This one reaches players: while stale, in-place repairs and the host's
  answers to party asks were refused for the session. `GroupScreenOpen` now checks for the object (at most twice a
  second while the flag says open) and clears the flag, logged once.
- "Host's save arrives during the joined copy's own save": covered by PR 743's two scenarios (4/4 in the game).

Ran: `tools/build-mcs.sh` against the game's libraries (project files), coretypes ok, hook list unchanged; the whole
suite (`tools/test-quiet.sh`, count in the PR). Not run in the game yet: the PC reruns reload-state and scene-reload-race.
