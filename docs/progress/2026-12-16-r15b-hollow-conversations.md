## 2026-12-16 — hollow rerun: four scenarios whose last skip came from the scenario, with two datacheck rules and a lint rule

PC job 2026-12-16-hollow-rerun (main 02433f0c, pairs and tables). Label: **TEST-FAULT** throughout; no sync bug, no mod change.
Sources: blueprint dump bpdump-out2 (dialog.jsonl.gz), the bot's own skip lines, src/Game/GameBridge.cs (answer seek, DialogDistance)
and GameBridge.Questclock.cs (gameover-try).

| Scenario | Skip seen | Cause | Fix | Check |
|---|---|---|---|---|
| dialog-check (and lag-moderate, which includes it: its 12 skips were dialog-check's) | `answer seek check -> no answer here leads to a check (1 offered)` | the only check answer, Answer_0012 (Diplomacy DC 12), shows only after Answer_0010 or Answer_0016 was chosen (AnswerSelected), and its list needs Amiri in the party; the seek measures with CanShow, so it found none | recruit Amiri if absent (backup first; `recruit-undo` and the backup load in always), walk to Answer_0010 (it returns to the same list), then seek | datacheck `seek-gated` |
| ch1-stag-lord-choice-4 | `C3 answer 0 if-open -> no conversation is open here` | StagLordAfterFight has one line with answers, each to a closing line: when C2's crossing click reaches the host first, the host's click answers the closing line and ends the talk (timing) | `retry 15 C3 answer 0 until-closed`; ch1-stag-lord-choice (2 copies) had the same line and only passed by timing: fixed too | datacheck `cross-closes` |
| ch5-war-clock | `C* gameover-try -> the host's game is over (gameover-kingdom) ... not run` | the last gameover-try came after the host's own C51-PitaxWonAndDestroyedYourKingdom; the bot skips it then by design | `retry 60 C* expect-host-activity gameover` (the host's end reached every copy); the gameover-try while the host plays stays | scenariolint `gameover-try-after-end` |

datacheck also read table lines (`C2 ...`, `C*`) as verb `C2` before; they are now read like `C` lines (no new finding over the
562 scenarios). Dialog names with `-` (Dialogue_Start-NEW_Oleg-Tuskgutter) are now taken by the dialog rules.

Guessed: that AnswerSelected (CurrentDialog false) counts Answer_0010 chosen earlier in the same talk; that Amiri's recruit by the
bot satisfies CompanionInParty; that the host's activity reaches the joined copies as gameover-* after a kingdom game over (the
skip line itself showed `gameover-kingdom` there).
Not run in the game. PC rerun: dialog-check lag-moderate ch1-stag-lord-choice ch1-stag-lord-choice-4 ch5-war-clock.
