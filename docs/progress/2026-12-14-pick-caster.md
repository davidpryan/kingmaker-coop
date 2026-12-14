## 2026-12-14 — Hollow Hold Person casts: "pick ... caster" passes over members who may not cast

PC rerun round 4 (job 2026-12-14-rerun-round4, main 40acee6f): buffparams (q31f34fd21002, first in its chunk), roundsave and
timed-buff-clock passed hollow on `H ability-use 2 HoldPerson at spawned -> skip: Amiri cannot use HoldPerson now` (roundsave and
timed-buff-clock also in round 3). `pick hosts 2|1|any owned H` took Amiri, a barbarian. Set-up fault, not sync.

Cause [IL + data, one link guessed]: `AbilityData.IsAvailableForCast` (2.1.7b IL) is false for a spell while
`UnitState.SpellCastingForbidden` is set, and for a polymorphed body; `StandartRageBuff` carries `ForbidSpellCasting` (blueprint
dump) and rage is a toggle (`StandartRageActivateableAbility`). Guessed: that Amiri's rage switched on when the spawned enemy
started the fight. HoldPerson's own data has no caster checker or material component that would explain it (dump).

Fix: `pick <name> ... caster` (TestBot) passes over members the game says may not cast while another member fits; with none, the
old choice stands and the pick says why. The game part `cast-blocked <member>` answers from SpellCastingForbidden (naming the
buffs with ForbidSpellCasting), IsPolymorphed and the member's toggles whose buff forbids spells, on or off (rule and answer
words in game-free `src/Castready.cs`, `tests/CastreadyTest.cs`; BotTest checks the pick with a fake game that blocks Amiri).
`ability-use`'s skip now names what is in the way. The 29 picks whose member is later used by `ability-use` end with `caster`
(buffparams, roundsave, timed-buff-clock, savebuff, savedie, fizzle, pit, combat-check, confusion-cast, area-follow, castwait,
castwait-4, n-summon, soak-fight, sr-roll, sr-wait, ray-wait, mirror, polymorph, crowd-aoe, dispel-roll, reload-buffs,
area-moving-target).
Checks added: scenariolint `caster-pick` (an `ability-use {x}` whose pick lacks `caster`; 3 selftest cases, 5 cast-walk cases
updated; it flags the old buffparams, roundsave, timed-buff-clock, savebuff, combat-check, fizzle, ...); triage skip label
`caster-cannot-cast`.

Game members verified (2.1.7b IL): UnitState.SpellCastingForbidden (CountableFlag, implicit bool), UnitDescriptor.Body.IsPolymorphed,
UnitDescriptor.ActivatableAbilities (.Enumerable as Toggles.cs uses it), ActivatableAbility.IsOn/.Blueprint,
BlueprintActivatableAbility.Buff, Kingmaker.UnitLogic.FactLogic.ForbidSpellCasting, BlueprintBuff.ComponentsArray, Buff.Blueprint.
Ran: CastreadyTest, BotTest; real build (coretypes ok); full preflight on the 23 changed scenarios (0 findings); datacheck 0;
scenariolint 0 + selftest; triage selftest; whole suite (see the PR). Not run in the game.
Rerun on the PC: buffparams, roundsave, timed-buff-clock, savebuff, savedie. Bring back each `pick hosts` result line (who was
taken) and, if a skip remains, its `ability-use` line (now with the reason).
