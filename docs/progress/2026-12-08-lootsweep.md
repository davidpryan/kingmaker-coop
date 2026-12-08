## 2026-12-08 — Ghost loot bags removed; topic gaps rechecked

- Gap `lootwin.gone` (docs/sync-lessons.md) is closed. A joined copy asks for the area's whole bag list every 60 s
  (`src/Lootsweep.cs`, `GameBridge.Lootwin.cs`). Once every part of one list has arrived, a bag on this copy that the
  list lacks, and that the host did not announce since the ask, is removed as if the host had said "gone". A bag made
  here for the host counts under the host's id. The bot's `lootwin-stats` shows "ghosts removed". Twin
  `lootsweep_keeps_ghosts`.
- Rechecked two gaps and found them covered: `trigger.fired` is the old topic (firings now go on host.decide), and
  `local.hostlist` (the save ask, `local.objects`, one-sided units).
- `cast.fizzle` stays a gap. It needs an srwait-style hold, which is a design step. Its description is in the lessons
  doc.
- Not run in the game. In-game check: scenario `lootwin` or `field-lootwin`, with a joined copy that loads while the
  host removes a bag.
- Single-joiner sweep (every host-side send gate, relay and per-player field outside the bot). No real 3-4 player bug
  was found. Two slow paths were fixed: party xp lines and item states are now sent in full as soon as a player
  arrives (`Session.Arrivals`), not at the next periodic resend. Worth a second look later: `GameBridge.Campnote.cs`
  (`_campOpen` across a join mid-camp), `Zonesync`, `Newgame` (`_ngSaveAsked`), `Clickhost`.
