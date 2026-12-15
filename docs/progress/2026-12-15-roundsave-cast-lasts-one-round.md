## 2026-12-15 — roundsave: the cast Hold Person lasted one round; the host keeps it now ("ability-buffs ... keep")

PC rerun 2026-12-15 (job rerun-round6, main 24a69391, qda69da901001), with PR 1053's lines: `retry 20 C ability-buffs spawned
HoldPerson expect on` passed at 03:36:26 ("HoldPersonBuff ... (the host's, copied)"), then from 03:36:35 on `C roundsave-state`
said "buffs that save each round here: none", "asked 0 time(s)", and `H roundsave-state` said "asked 1 time(s)" in about 40 s.

Cause: scenario fault, not a sync bug. `ability-add` sets only the DC (AbilityData.OverrideDC; AbilityData has no caster-level
override in 2.1.7b), so the cast is at caster level 1 (the joined copy's log: "HoldPersonBuff on Kobold Sentinel, CL 1, DC 60").
HoldPerson's ContextActionApplyBuff (blueprint dump) lasts `Rate Rounds`, `BonusValue` = rank (MechanicsContext.RecalculateRanks
fills ranks only from ContextRankConfig; read in the IL): at most one round. The host's hook was asked once (that round), the buff
ended on the host, and MatchBuffs rightly took the copy from the joined copy before a round passed there (its copy came ~3 s
after the cast). Which of "ended by time" or "a natural 20" freed it is not proven by the run; one ask in 40 s fits the first.

- Bot: `ability-buffs <member|spawned> <ability> [expect on|off] [keep]`: `keep` (host only) makes each buff from the ability on
  that unit permanent (Buff.MakePermanent) when it is seen; every buff in the answer now says its time left ("N s left",
  "permanent", "kept (permanent)"). Words and text in game-free `src/Buffkeep.cs` (`tests/BuffkeepTest.cs`, 10 checks, one reads
  the scenario).
- Scenario: `retry 20 H ability-buffs spawned HoldPerson expect on keep`. Remaining chance: a natural 20 on the host's first
  round save (5%) frees the kobold before the joined copy's first round; noted in the scenario.
- Check: scenariolint `cast-short` ('roundsave-state expect left' after an 'ability-use' with no host 'ability-buffs ... keep');
  2 selftest cases; it flags the old roundsave:63 and nothing else.

Game members verified (2.1.7b IL, compiled in the real build): Buff.MakePermanent() (public), Buff.IsPermanent, Buff.TimeLeft,
MechanicsContext.RecalculateRanks, ContextDurationValue.Calculate. Guessed: that a permanent host buff's copy on the joined copy
gets the host's end (buffends: "negative for permanent") and keeps ticking there.
Ran: BuffkeepTest, RoundsaveTest; scenariolint 560 files 0 findings, selftest 0 wrong; real build (build-mcs, coretypes ok);
whole suite (line in the PR). Not run in the game.
PC rerun: roundsave. Bring back the `H ability-buffs spawned HoldPerson expect on keep` line, the `C ability-buffs` line and both
`roundsave-state` lines.
