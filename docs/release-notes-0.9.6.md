# Kingmaker Co-op 0.9.6 — release notes

Playtest build for Pathfinder: Kingmaker 2.1.7b. Built from `main` after #873 (2026-12-09). Goal: stable co-op for up to 4 players.
Everyone in the session installs the same zip (the host refuses a different build). Quick start: `docs/QUICKSTART.md`.

## What changed since 0.9.5

**Fixed after game runs on 2 to 4 copies**
- Enemies no longer die early on joined copies while the host still has them alive (`hpgap`, #863).
- A refused save in combat no longer blocks every later save; a save that never called back is forgotten (#860).
- Internet hardening: shared host upload, line stalls, 4 players on home internet; a resync goes only to the copy that asked, so one resync no longer reloads everyone (#810). A joined copy no longer goes deaf after a report upload (#849).
- A failed game save no longer drops the game to the main menu (#822).
- A copy that rejoins gets the units the host made while it was away (`rejoinunits`, #866).
- A joined copy's cutscene no longer waits for a conversation the host already ended (#871); the end of a conversation reaches every copy (#843).

**Spells and rolls wait for the host:** cast results (#824, #868), dispel (#842), ray and touch attacks (#872), spell resistance (#802).

**Four players:** per-player load limits (#766), per-recipient save cursor so a slow link does not pace the others (#774), travel lines per player (#829), rest and time-skip state corrected in place (#821), stand-ins found by player tag (#854), exit warnings per asker (#819).

**Saves:** saves and the mod's files carry over to newer mod versions (#837); the host's kept saves outlive the session (#815); a copy left at the main menu asks the host for its save (#867).

**Other:** hired mercenaries are released when a player leaves (#841), joined copies follow the host's alignment (`alignsync`, #781), level guards spot the party on the host only (#811), ghost loot bags removed (#813), broken objects and containers in the state check (#826), playtest report improvements (stall report, scrubbed machine name, crash hook, #823), stall watch logs where a frozen game was (#859), the playtester quick-start guide (#830).

## Known issues

- **Host freeze:** one unexplained host freeze was seen once during a reload-state run. The stall watch now logs where the main thread was; if you see it, send the report.
- **ch3-varnhold:** loading the area by one of its two entrances crashes the area load (a game-side crash; the scenario uses the other entrance, #865). Avoid it if you can.
- **Summoned creatures** may not be linked to their summoner on joined copies (a fix is in progress).
- The 1 h, 4-copy soak had no mod errors, a few auto-repaired drifts, and four single slow frames (290 to 410 ms). Four game-side NullReferenceExceptions were seen (ObstaclesHelper.TryConnectUnits, Player.AddCharacterToLists).
- **Test coverage:** targeted game runs on 2 to 4 copies passed 317 and failed 19 before the final fixes; the reruns and a 423-scenario full suite were still running when this was cut. Late chapters (5 to 7) and the DLCs are covered by fixtures only, not by long play.
- Mac zip is not built.
