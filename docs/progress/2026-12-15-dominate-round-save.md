## 2026-12-15 — ch5-dominate-owned hollow: the member threw Domination off by its own round save; buff-apply takes "dc <n>"

PC rerun 2026-12-15 round 7 (main 5437b8c4, qf8c76c511001): ch5-dominate-owned 35/0/11. `buff-list 1 Dominate -> ok: Valerie
buffs DominatePersonBuff` on both copies at 05:46:31-32, then `H buff-drop 1 Dominate -> skip: Valerie has no buff named like
'Dominate'` at 05:46:54 (step 46 [ch5-dominate-owned:37]) and the steps after it skipped.

Cause (scenario set-up, not a sync bug): DominatePersonBuff (c0f4e1c2...) has AddFactContextActions whose NewRound runs a Will
save and ContextActionRemoveSelf when it passes [blueprint dump bpdump-out2/abilities]. `buff-apply` used the plain
AddBuff(blueprint, caster, duration), whose context has AbilityParams.Empty, DC 11 [IL 2.1.7b, noted in GameBridge.Buffparams.cs],
so Valerie made a save after the unpause and the game removed the buff. Not a wrong name and not another member.

- Bot: `buff-apply <unit> <name> [dc <1-99>]`; with dc the buff is added under a parent MechanicsContext whose m_Params.DC is n
  (the same reflection Buffparams uses on joined copies); the answer says the buff's DC ("its DC 99, wanted 99") and fails when it
  differs. Rule game-free in `src/Buffapply.cs`, `tests/BuffapplyTest.cs` 5 checks.
- A natural 20 still passes: RuleSavingThrow.IsSuccessRoll returns true for d20 == 20 before the DC [IL 2.1.7b]. So dc 99 ends
  it in 1 of 20 rounds; the window is about 4 rounds.
- Scenario: `dc 99` on the buff-apply, and the buff given again before buff-drop so the steps after the drop always run.
- Check: datacheck `buff-apply-round-save` (buff-apply without dc of a buff whose NewRound save removes it); selftest 3 cases;
  it flags ch5-dominate-owned:37 on main, 0 findings after the change (560 scenarios).

Game members verified (2.1.7b IL; compiled in the real build): BuffCollection.AddBuff(BlueprintBuff, MechanicsContext, TimeSpan?),
MechanicsContext ctor and private m_Params, AbilityParams.DC, Buff.Context.Params, RuleSavingThrow.IsSuccessRoll. Guessed: that
the copied buff context's Params come from the parent here as on joined copies (Buffparams, not yet seen in a run); the answer's
"its DC" line shows it.
Ran: BuffapplyTest; datacheck selftest 91 cases 0 failed; scenariolint 560 files 0 findings; real build (coretypes ok); whole
suite `test-quiet: 10460 ok, 0 failed, exit 0, 279 s`. Not run in the game.
PC rerun: ch5-dominate-owned. Bring back both `H buff-apply` lines (the "its DC" part), every `buff-list {victim} Dominate`
line, `H last-order {victim} expect control lost` and `buff-drop`.
