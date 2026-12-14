## 2026-12-14 — savebuff: Sleep ends at the first hit; the host's result is read from its save branches

PC rerun round 4 (job 2026-12-14-rerun-round4, main 40acee6f, q31f34fd21002): `retry 20 H ability-buffs spawned Sleep expect on
-> fail: Kobold Sentinel has 0 buff(s) from Sleep here [alive, hp 18, game running, mode Default, 5 buff(s) of all kinds] (try 10)`,
after two casts at DC 60. PR 1024's `area-immortal spawned damage` did not block Sleep (TestImmortalityBuff has only
Fake_TraderImmortality). Set-up fault (timing), not a sync bug.

Cause [data + IL, one link guessed]: Sleep (bb7ecad2...) applies `CloakofDreamsEffectBuff` in the Failed branch of a
ContextActionConditionalSaved (blueprint dump). That buff has `AddIncomingDamageTrigger` -> `ContextActionRemoveSelf`;
[IL 2.1.7b] `AddIncomingDamageTrigger.OnEventDidTrigger(RuleDealDamage)` runs its actions with no check on the amount. The party
fights the spawned, immortal kobold (the nightly of 12-13 saw it killed), so each hit, even one zeroed by the immortality, wakes it.
Guessed: that a zeroed hit still triggers RuleDealDamage (Fake_TraderImmortality clears the bundles inside the damage
calculation; the attack's deal-damage rule still runs). [IL] `RuleSavingThrow.IsSuccessRoll`: a natural 20 passes and a natural
1 fails any DC, so the scenario's DC 1 / DC 60 were never certain either (5% each).

Fix: `savebuff-state` counts, on every copy and with the switch either way, the save branches run and the buff applications made
inside one (`Savebuff.BranchesRun`, `BranchApplies`, counted from the existing hooks; rule `src/Savebuffseen.cs`,
`tests/SavebuffseenTest.cs`), with `mark`, `rolled <n>`, `applied <n>` and `none` (skip, not fail, when a natural 1 put the host's
victim to sleep at DC 1). savebuff now waits for the host's save (`rolled 1`), skips on a natural 1, and judges the second half
by `applied 1` (the host's save failed and the buff was applied there), not by whether the kobold is still asleep.
Guessed: that nothing else on the host runs a save branch with a buff during those seconds (the party's companions do not cast
on their own in real time).
Check added: datacheck `buff-ends-on-hit` (an `ability-buffs ... expect on` for an ability whose applied buff ends itself at the
first damage: AddIncomingDamageTrigger + RemoveSelf, or BuffSleeping; 4 selftest cases; on main it flags savebuff:56 only,
Hold Person scenarios are not affected).

Ran: SavebuffseenTest, SavebuffTest, BotTest; datacheck 0 + selftest (88 cases); scenariolint 0; real build with the 2.1.7b dlls
(coretypes ok); full preflight on savebuff (0 findings); whole suite (see the PR). Not run in the game.
Rerun on the PC: savebuff. Bring back its result lines for `savebuff-state rolled 1`, `none` and `applied 1` (the counts).
