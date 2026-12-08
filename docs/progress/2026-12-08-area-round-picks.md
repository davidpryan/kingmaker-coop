## 2026-12-08 — Random picks in area effect rounds paired by area, unit and round

Blueprint scan row 2 (docs/risks/blueprint-scan-random.md, PR 654): a `RandomAction` inside an area effect's round
(WildGazeAreaEffect) was paired with the host's by its element name and a count of runs on each copy. Every gaze of that
blueprint, every unit inside and every round shared the count, so one unit inside on one copy only for one round, two
gazes whose rounds come in another order, or an area that ended a round earlier moved every later pick onto the wrong
run, silently.

- `src/Arearound.cs` (new, game-free): the area's tag (blueprint, caster's host id, and the target's host id for an area
  on a unit or the point for one on the ground, the host's point when "areafollow" paired the areas), the subjects, a
  stack of open rounds, forgetting ended areas (60 s after their last round, not while live), and the pick log for the bot.
- `src/Decisions.cs`: domain `arearound`; `DecisionHost.DecideAt` / `DecisionStore.AskAt` take the occurrence from the
  call site (the area's round number) instead of counting; `ForgetSubjects` on both; the drift rule never rebases such
  a subject. The rounds themselves are counted on the channel (`round|<tag>`), so the host's epoch table carries them
  to a copy that loads the host's save mid-area.
- `src/Game/GameBridge.Arearound.cs` (new) + hook on `BlueprintAbilityAreaEffect.HandleRound` (prefix/postfix, owner
  "scriptrolls"); `GameBridge.Scriptroll.cs` now builds a "site" per run: keyed inside an area round (RandomAction,
  RollSkillCheck, RollPartySkillCheck, RandomPartyUnit), counted elsewhere. Outside area rounds the count's subject now
  also names the loaded game area (`Scriptroll.KeyIn`), so Varnhold and VarnholdBefore, which share two element names,
  count apart.
- Bot: `area-spawn <bp> on <spawned|spawned-prev|member> [secs N]`, `area-rounds`, `area-picks <from> <to> [only <member>]
  [expect-host]`; `spawned-prev` names the unit spawned before the last one. Scenario `gaze-random-pick` (two gazes made
  in opposite orders on the two copies, a walker stepping in and out, under `bad-link` lag).
- IL read for this: NOTES.md "Read from the 2.1.7b IL on 2026-12-08 (area effect rounds)".

Ran: `tools/test-quiet.sh` (whole suite: 6525 ok, 0 failed); `tools/build-mcs.sh` against the game dlls in
the project files folder (built, `coretypes: ok`). `ArearoundTest`'s simulation (host + 1 and + 3 joined copies, lag
150-250 ms with jitter, other round order, units in or out on one copy only) shows the old count pairing using another
event's pick for 100 of 100 picks and the keyed pairing for none (40 seeds, 4 players). **Not run in the game**: the
scenario `gaze-random-pick` is the next step (owner's Mac, with `autotest/lag.txt` = `bad-link`).

First game run of `gaze-random-pick` (PC, bad-link, PR 667 build): 43 passed, 3 failed, no pick ran at all. Step 23
`area-spawn ... on spawned-prev` found no unit (most likely the protected party had already killed the first enemy),
so one gaze was made, ran 11 rounds on both copies and sent nothing. Fixed in the scenario: both enemies get the
invulnerability cheat buff right after their spawn (new bot word `area-immortal`, taken off at the end); `area-spawn`
now says why a unit word found nobody (id, destroyed, dead); `area-rounds` counts the rolls that ran inside area
rounds (keyed or counted), so a run without picks says whether no enemy was inside or the unit could not be read.

Second PC run (bad-link, 48 passed, 2 failed): both gazes ran 11 rounds, but `area-rounds` said "0 keyed, 190 counted"
on the host: every roll fell back to the count. The subject spelled the whole area tag out (blueprint 32 characters,
caster, target and unit ids of 36 each) and went past the channel's 200-character limit. Now subjects carry a 17-character
key of the tag (`Arearound.Key`, 64-bit FNV-1a, the same on every copy): a Wild Gaze pick's subject is 110 characters.
The fallback log line now says whether the unit was missing or the subject too long. A test pins the game-sized case.

Third PC run (bad-link, 49 passed, 1 failed): the rolls are keyed (host "185 keyed, 0 counted", sent 185; joined used
149 of 151, 2 own with a log line each, expired 22 for rounds a unit was inside on the host only), but the host's
`area-picks` listed nothing. Cause: `ScriptForget`, which a host runs every tick, also cleared the area round pick log
and tags (so the host never pruned either). The area round part now clears them only when there is no session.

Fourth PC run (bad-link, 49 passed, 1 failed): every pick both copies listed matched the host's (still member, rounds
1..6 of both gazes); the joined copy used 179 host results, rolled 5 itself. The one difference: the joined copy had no
round 0 of either gaze. Round 0 runs on the area's first tick, before "areafollow" pairs the new area with the host's,
and an unpaired area keeps everybody outside, so nobody was inside on the joined copy. Expected behaviour; the scenario
now compares rounds 1..6.

Fifth PC run (head c49d2d6, bad-link on both copies, mansion save): `gaze-random-pick` 50 passed, 0 failed. [run]
