# datacheck: scenario assumptions against the game's data (cloud, no game)

```
python3 -I tools/datacheck/check.py /mnt/project-files [scenario.txt ...]   all 513 scenarios in ~3 s
python3 -I tools/datacheck/selftest.py                                      made-up data, 64 cases; needs no game data (CI)
```
The data folder holds `blueprint-names.tsv`, `areas.jsonl.gz` and `bpdump-out2/*.jsonl.gz` (the project files; they are not
in git, so only the selftest can run in GitHub CI). Rules: a guid in a step exists and has the type its verb needs; `spawn`,
`goto-area`, `buff-apply` names exist; a header claim "Name (BlueprintBuff, guid)" is true; `buff-list`/`buffs` filters match
at least one buff; `start-dialog <Name>` names a BlueprintDialog (`dialog-missing`) and `fixture-set flag <Name>` a BlueprintUnlockableFlag (`flag-missing`); `goto-same-area`: a `# fixture:` scenario whose first `goto-area` goes to the area the manifest says the fixture already stands in starts no trip, so its later `goto-area home` skips (PC run 9e3c674a, gate-area-needs-companion); `# assume:` header lines (`exists <Type> <Name>`, `buff-condition <Buff> <Condition>`,
`area-has-entry <Area>`); `kingdom-event start <part>` matches a kingdom event, project, upgrade or claim blueprint name (not its display title). Unfixed findings go in `known.txt` as `<scenario>:<line>: <rule>`; a stale entry is an error.
First run on main (2026-12-10): 0 findings in 513 scenarios; berserk-round now states the two facts its q886 fix rests on.

Second batch (2026-12-10, "lint scenarios against game data"): `set-flag`/`get-flag`/`unflag` flag names (`flag-missing`); `fixture-set objective`
(`objective-missing`, `objective-state`) and `fixture-check quest/objective` (`quest-missing`); `dialog-open` (`dialog-missing`);
`answer Answer_NNNN` exists (`answer-missing`) and is reachable from the last conversation the scenario opened by name
(`answer-unreachable`); `play-cutscene` name or guid (`cutscene-missing`); `ability-use`/`ability-add` name as the bot's resolver reads it
(`ability-missing`, `ability-ambiguous`; guids by type); `give <guid>` is an item; `npc-fate <part>` (`unit-part-missing`); and
`dialog-closed`: the first conversation a `# fixture:` scenario opens by name is evaluated (flag conditions only, other conditions count as
"can't tell") against the flags of the newest fixture save in `<data>/fixtures` plus the flags the scenario set before; if no first cue can play
the conversation ends at once on the PC. First run: 1 finding (dlc2-centaur-check: the new-game fixture never met the centaurs; now sets
CentaurIntroAttacked). The dump has no condition types besides flags, chapter, quest/objective status, companions and a few more, so
a "closed" verdict is certain only when every first cue fails on a flag.


`dialog-closed` now also reads `CurrentChapter` (Player.Chapter == Chapter, the game's own 11/21/... numbers), `QuestStatus` and `ObjectiveStatus` (state equality; a quest or
objective missing from the save is `None`) from the fixture save, as the game's IL compares them (Assembly-CSharp, 2026-12-10). Companion conditions are not readable from
the save and stay "can't tell". A scenario that moves the story before the dialog (goto-area, answer, load, fixture-set chapter/objective) switches the check off.
`dialog-flag-host-only` (2026-12-14, rerun dlc2-centaur-check: client cue 'none'): `H dialog-open D` after a host-only `set-flag X` or
`fixture-set flag X` with no `expect-instep` and no joined-copy `set-flag X` between, where X is in D's own or first-cue conditions: a
joined copy plays the host's start with its own flags, so no first cue can play there. `dialog-start-unread` (ch6-house-mirrors: the
host never began FirstMirror_HATEOT_dialog): when the fixture save is not in the project files, a flag that D's own Conditions need and
that the scenario neither sets nor checks (`fixture-check flag X ...`) before its first dialog-open.

`no-random-answer` / `no-choose-answer` (PC job 2026-12-16-hollow68: raven-refuse-name sought a random-speaker answer in
Dialogue_Raven_FirstTalk, dlc2-bulette-flag a choose-character answer in Bulette_DLC2_GMBE; neither has one, so each skipped and passed
hollow): a `dlgactor-seek` after `dialog-open`/`start-dialog` D, or a `book-to-choose` / `book-answer choose` after `book-start ... D`,
where no answer reachable in D has CharacterSelection Random, or Manual. In the whole dump only ForgottenCache_SwampThing has Random answers.
`seek-gated` (PC job 2026-12-16-hollow-rerun dialog-check, and lag-moderate, which includes it): an `answer seek check` after
`dialog-open`/`start-dialog` D where every answer of D that leads straight to a BlueprintCheck has an AnswerSelected show condition on
an answer the scenario has not given by name before (Dialogue_Start-NEW_Oleg-Tuskgutter's Answer_0012 shows only after Answer_0010 or
Answer_0016). Other show conditions are not evaluated. `cross-closes` (same job, ch1-stag-lord-choice-4): a joined copy's answer and the
host's on adjacent lines (crossed clicks), then an `answer ... if-open`, in a conversation whose one line with answers leads by every
answer to a closing line (StagLordAfterFight): when the joined click lands first, the host's answers the closing line and the if-open
answer skips the rest; answer with `until-closed`. Table lines (`C1`..`C3`, `C*`) are now read like `C` lines by every rule.
`cutscene-unsafe` (PC job 2026-12-16-hollow68: cutscene, cutscene-buff and cutscene-steps named WereratLeader, TartukCutscene and
LinziQ2_BardsFear from the first gate of each scene; the bot refused all three): `play-cutscene <name>` without `force` is checked with
Scenepick.Why over the whole gate chain of `cutscenes.jsonl.gz` (every track's commands, then its `m_EndGate`): background, a repeating
track, or a command not on `Scenepick.SafeCommands` (read from `src/Scenepick.cs`). Units and parameters are not checked (they depend on the area).
