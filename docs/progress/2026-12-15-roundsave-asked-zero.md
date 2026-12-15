## 2026-12-15 — roundsave: "asked 0 time(s)" after Hold Person landed; the step now says why (needs a rerun)

PC rerun 2026-12-15 (job rerun-round5, main 37390a8d, q94663c491001): for the first time Hold Person landed on the host's
spawned kobold (`retry 20 H ability-buffs spawned HoldPerson expect on` passed; PRs 993/1024/1044 fixed the hollow and dead
target runs), and `retry 30 C roundsave-state expect left` failed: "none left to the host since the mark (0); ... units covered
17; switch on; asked 0 time(s), kept here 0". So the joined copy's prefix on BuffStatusCondition.OnNewRound never ran, for any
unit, in the whole session. Not decided: sync bug or not. Three causes fit and the run kept no line that tells them apart:

1. the host's HoldPersonBuff never reached the joined copy's kobold (MatchBuffs; the scenario never checked the joined copy);
2. the joined copy's game stood still (paused, or no game time) so no round ticked there;
3. the buff was there and ticking but the hook did not run (not installed).

Read in the 2.1.7b IL: a buff's round components run from `Buff.TickMechanics` (RoundNumber + 1, then
`CallComponents<ITickEachRound>` when Active and not IsSuppressed, NextTickTime += TickTime), called only by
`BuffCollection.Tick`, on game time. Blueprint dump: HoldPersonBuff (11cb2fe4...) is BuffStatusCondition Paralyzed,
SaveEachRound true, Will; Frequency Rounds. So any copy holding the buff should be asked every 6 s of game time.

- Scenario: `retry 20 C ability-buffs spawned HoldPerson expect on` after the host's check (cause 1 fails there, with
  "game paused/running" in its bracket).
- `roundsave-state` ends with what the copy has: game paused or running, mode, combat, every buff that saves each round on
  any unit (round count, next tick, active, suppressed) and a verdict naming the first cause (game-free `Roundsave.HereLine`/
  `BuffLine`, 8 new checks in RoundsaveTest; game part `RoundsaveHere` in GameBridge.Roundsave.cs).
- No lint or triage rule: the cause is not known to be a set-up fault yet.

Game members verified (2.1.7b IL/member lists, compiled in the real build): Buff.RoundNumber, Buff.IsSuppressed, Fact.Active,
BuffStatusCondition.SaveEachRound, BuffSaveOrDieEachRound, BuffPoisonStatDamage, TimeController.GameTime. Buff.NextTickTime has a
non-public getter (the compiler refused it), so it is read by reflection; the lookup is in hooks/hooks-2.1.7b.txt (tools/regen.sh).
Guessed: nothing new.
Ran: RoundsaveTest; real build (build-mcs, coretypes); scenariolint 0; preflight --static and full preflight on roundsave;
whole suite (line in the PR). Not run in the game.
PC rerun: roundsave. Bring back the `C ability-buffs spawned HoldPerson` line and the last `C roundsave-state` line (its "here:" part).
