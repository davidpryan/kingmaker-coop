## 2026-12-08 — Joined copies caught up after time skips (switches rearm, readyonce, mapcatch)

**Seen in the game (PC, PR 712 run, artisan-tier, both logs read).** Before any skip, story.map differed (host
revealed 2 locations, joined copy 1): the reveal happened on arrival on the world map, after the arrival save was made
in the loading screen. The host recorded that save's story.map as "" or "travelling", which compares as "not
comparable", so it kept answering the joined copy's asks with the same out-of-date save ("sending the one kept ready
... story unchanged since", three times), and the joined copy stopped ("Still out of step after 3 reloads"). The host
then skipped 30 kingdom days in the kingdom screen; back on the map the joined copy differed in story.hours (12 vs
732), story.quests (12 vs 19), story.kingdom (turn 0 vs 4) and story.map, but the stop held until a clean check, so no
reload came. One unpatchable key (story.map) also kept every other key from being corrected in place.

**Fixes (rules game-free and tested; game part compiled against 2.1.7b; nothing run in the game):**
- `rearm` (client, `src/Rearm.cs`): after automatic reloads stopped, a story key that differs and was not among the
  stopped asks starts fresh tries (in place first, then the host's save). The same key whose host value only moves
  stays stopped (the cap's purpose). Counter `Session.Rearms`; log "a new story difference (...) since automatic
  reloads stopped for ...".
- `readyonce` (host): the save kept ready goes to the same player once (`Rearm.ReadyBook`, keyed by path and write
  time, recorded for every save sent); a second ask gets a fresh save. A kept save whose story.map could not be judged
  when it was recorded ("" or "travelling") is out of date once the value differs (`Mapkey.ReadyStale`).
- `mapcatch` (both, `src/Mapkey.cs`, `src/Game/GameBridge.Mapcatch.cs`): story.map off the world map is
  `offmap|revealed|opened|closed` (places compared, position not), closed locations are a third places part, and
  story.map is correctable in place: the host's detail lists the places; a joined copy sets `LocationData.IsRevealed`
  through its private setter and calls `RevealLocation` only to draw, so no reveal actions run twice. Refused (host's
  save) when the party stands elsewhere on the map or this copy has a place the host lacks.
- Bot: `map-reveal any` (first unrevealed location on that copy). Scenarios `map-catchup` (reveal on the host only,
  joined copy corrects in place) and `skip-catchup` (host rests 168 h; pair or table up to 4).

Tests: `RearmTest` (rules, ReadyBook, 2- and 4-copy flows of the PC case, the cap still holding for the same key,
readyonce on/off, the loading-screen kept save), `MapkeyTest` (offmap, closed, ReadyStale, the plan). Real build
`tools/build-mcs.sh` against the 2.1.7b libraries in the cloud: `coretypes: ok`; hook list regenerated (one lookup,
owner mapcatch). Whole suite: see the PR. NOTES.md has the IL facts and what is still left to the host's save.

Next: in the game, `map-catchup` and `skip-catchup` on a pair and a table of 4, then rerun `artisan-tier`.
