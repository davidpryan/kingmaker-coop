## 2026-12-16 — hollow passes: the cutscene scenarios named scenes the bot refuses (cutscene, cutscene-buff, cutscene-steps)

PC job 2026-12-16-hollow68 (main d968183c). Label: **SETUP-ERROR**. Each scenario's `play-cutscene <name>` was refused by the bot's
own safety rule (Scenepick.Why) and the rest skipped: WereratLeader ("command CommandStartDialog"), TartukCutscene
("CommandAddFogOfWarRevealer"), LinziQ2_BardsFear ("a track repeats"). The headers had read only each scene's first gate.

Walking the whole gate chain in `bpdump-out2/cutscenes.jsonl.gz` (every track's commands, then its `m_EndGate`) gives exactly the
bot's three verdicts. Of the 249 scenes that pass the rule, the only one with no unit at all that lasts 3 s or more is
**LoveEventFadeOut** (CommandLockControls lock, CommandFadeout 1 s, CommandDelay 3 s, one end gate, no parameter): all three
scenarios use it now. `C cutscene-last` became `C cutscene-last need LoveEventFadeOut` (their known.txt print-skip-hollows entries go).

**cutscene round 4 (#364 catch-up) is taken out:** it needs the joined copy's scene still playing CutsceneLagSeconds (20 s) after
the host stopped its own, and no safe unit-free scene lasts more than 3 s, so it could only answer "skip:". It needs a longer
scene that an area's own units play (`play-cutscene pick` in a save that has one); the catch-up rule stays covered by the fake
game only (Scenecatch). cutscene-steps' "host values used" stays 0 (no random wait in this scene; report only).

Check added: datacheck **`cutscene-unsafe`**: `play-cutscene <name>` without `force` is run through Scenepick.Why over the whole gate
chain (SafeCommands read from src/Scenepick.cs); it flags the three old lines and nothing else in the 560 scenarios; selftest cases.

Verified: the gate chains and commands (dump), and the 2.1.7b IL of CommandLockControls (IsContinuous for TypeOfLock Continuous).
Guessed: that a Continuous lock track does not hold the end gate (the game's own WereratLeader and LoveEventFadeOut pair it with a
delay track), so the scene ends after about 3 s; that the round-3 lock lasts long enough for the joined player's move to be refused.

Checks run: whole suite (offset 3000, --par 4), `test-quiet: 10597 ok, 0 failed, exit 0, 283 s`; preflight with the game dlls on the 3 scenarios 0 findings; datacheck
0 (selftest 93 cases); scenariolint 0.
PC rerun: cutscene cutscene-buff cutscene-steps
