# 2026-12-16 r17a: key-chest: the unprotected party was wiped by TrollLair_Exterior's trolls (TEST-FAULT)

PC job 2026-12-16-r16-rerun (main 22f9f782), chunk q10b0a9281001: step 101 `retry 30 H keychest state unlocked` -> "locked key
ChestKey x1" for 15 tries (the joined copy the same); then `always H cleanup` (step 108): "killed 3 (Greater Trollhound, Branded
Troll, Branded Troll) ... 3 deaths still not applied by the host's game ... (game mode GameOver: units are not ticked in it)".

Why the r16 fix (close the arrival conversation, unpause before the walk) did not hold: this time the walk ran into the area's trolls.
The scenario hands the main character (`pick mine 0`) to the joined player and never protects the party; `clear-enemies 80` on
arrival left enemies beyond 80 m (or roaming in), the party was defeated while the member walked, and after a game over nothing
opens. The chest is also NotInCombat (scenario header, scene tour), so any fight at the walk keeps it shut.

Fix: `H protect all` before the trip (`always H protect all off`), `clear-enemies 500` on arrival and again right before the walk,
`retry 20 H combat-state out` before the open. `keychest state` now adds the game mode and "the party is in combat" when it fails, so
TestBot.RetryNever gives up at once on "mode GameOver" and triage labels it game-over. Check: scenariolint `travel-unprotected` (a
member's walk after `H goto-area <place>` with no `H protect all` before it); it flagged key-chest and walkup-chest on main, and
walkup-chest gets the same two lines.

Verified: nothing new in the game's members (CurrentMode, Player.IsInCombat used elsewhere in GameBridge); built with
tools/build-mcs.sh, coretypes ok. Guessed: that the trolls (and not something else) ended the game; when the wipe came. Not run in
the game. PC rerun: key-chest walkup-chest. Bring back: `keychest|clear-enemies|combat-state|GameOver|game over|protect` lines of the host.
