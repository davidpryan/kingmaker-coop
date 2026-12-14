## 2026-12-14 — the bot's immortality made spawned enemies immune to Hold Person: 'area-immortal ... damage' (buffparams)

PC rerun 2026-12-14 (job 2026-12-14-rerun-round3, qa31ee7f21019): `buffparams` failed at `retry 20 H ability-buffs spawned
HoldPerson expect on` with "Kobold Sentinel has 0 buff(s) from HoldPerson here [alive, hp 18 ...]" at DC 60. Before this it
was a hollow pass (the cast never ran). A set-up fault made by the bot, not a sync bug.

Cause (data verified, one link guessed): `area-immortal` puts `BlueprintRoot.Cheats.Iddqd` on the unit. The only cheat
immortality buff in the 2.1.7b data is `CheatImmortalityBuff` (c3d503cf...). Its components are `Fake_TraderImmortality`
(IL: clears every RuleCalculateDamage bundle), `BuffDescriptorImmunity` 570425600 = Poison | Paralysis | Death (enum read from
Assembly-CSharp), `AddConditionImmunity` Paralyzed and Petrified, and drain immunities. `HoldPersonBuff` is MindAffecting |
Compulsion | Paralysis | MovementImpairing, so it cannot land. Guessed: that Cheats.Iddqd is that buff (it is the only one;
NOTES.md already had the guess for negative levels). PR 993 added the immortality to five scenarios; it affects roundsave,
timed-buff-clock and buffparams (Hold Person), and savedie (Phantasmal Killer, Death) on the joined copy, which takes the buff copy.

Fix: `area-immortal <unit> damage` puts `TestImmortalityBuff` (4ab24e52d768a9243938a462c9f38b15) on the unit instead. Its
only component is Fake_TraderImmortality [data], so hits do nothing and spells still land. `off` takes either buff off. The
word rule is game-free (`src/Immortalpick.cs`, `tests/ImmortalpickTest.cs`). buffparams, roundsave, timed-buff-clock,
savedie and savebuff use `damage`. gaze-random-pick keeps the cheat (nothing is cast at its gazers).
Check added: scenariolint `immortal-immune` (a cast at, or a buff expected on, a unit under the plain word; 3 selftest
cases). It flags the 5 old scenarios and 0 after the change. Triage already labels a dead target (`spawned-target-dead`);
a living one with 0 buffs stays UNKNOWN on purpose, because it can also be a buff-sync fault.

Ran: whole suite (see the PR), real build + coretypes ok, full preflight on the 5 scenarios 0 findings, datacheck 0,
scenariolint 0 + selftest. PC: rerun buffparams, roundsave, timed-buff-clock, savedie, savebuff.
