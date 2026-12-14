## 2026-12-14 — Rerun 2026-12-14: the host's answers were only suggestions (dlgspeaker), and "answer 0" went round a hub

Failures (PC rerun 2026-12-14, pairs): ch7-word-battle `retry 240 H answer check until-closed -> ... still open at cue Cue_0061 (try 120)`,
ch7-prize-choice `retry 180 H answer 0 until-closed -> chose 'Answer_0008' ... still open at cue Cue_0003 (try 90)`, ch7-storyteller
(`Answer_0014`, Cue_0002, try 60) and ch1-end-chapter-switch `retry 30 H answer Answer_0023 walk -> no answer 'Answer_0023' offered
(... Answer_0006, Answer_0020, ...)`.

Cause (scenario fault, not a sync bug; from the code and the blueprint dump, no log of those steps came back): each scenario starts
with `H pick mine 0|any` + `H assign {mine} C`: party index 0, the main character, goes to the joined player. `dialog-open` starts the
conversation with the main character as initiator (`StartDialogWithoutTarget(dialog, null, MainCharacter)`), and switch "dlgspeaker"
(decision D1) gives the answers to the player who controls the initiator. So every `H answer` was a suggestion that ran nothing
(`OnDialogAnswer` -> `DlgspeakerHostMayRun` false), while the step still said "ok: chose". Proof in the dump: Answer_0008 of
LK_FinalDungeon_FinalDialog and Answer_0020 of OlegDialog_OTPnormal are ShowOnce and were still offered after being "chosen"; the game
records an answer in `LocalSelectedAnswers`/`SelectedAnswers` only when SelectAnswer runs. Continue answers run for anyone, which is why
"walk" still reached Cue_0004. The game's answer history is not at fault, and the mod holds the host's answer only by the D1 rule.
Second cause for storyteller: Collector_FinalDungeon_dialog Answer_0014 -> Cue_0015 -> the same AnswersList_0003, so "answer 0
until-closed" would loop even when run; "answer check" took the same check answer (LKBattle Answer_0030 -> Check_0031) each time.

Changes:
- Scenarios ch7-word-battle, ch7-prize-choice, ch7-storyteller, ch1-end-chapter-switch(-4) and, found by the new lint rule,
  ch1-envoy-choice, epilogue-end, raven-refuse-name: `H dlgspeaker hand host` (+ `expect me`) once the conversation is open;
  until-closed loops use the new `answer fresh`.
- Bot (`src/Answerpick.cs`, `tests/AnswerpickTest.cs`, game part in the `answer` action of GameBridge.cs): `answer fresh` = first answer
  not chosen yet in this conversation, then one with no next cue, then the last; `answer check` prefers a check answer not chosen yet.
  A host answer while another player picks: plain steps say "ok: ... only a suggestion here ... not run"; `until-closed` and `walk`
  fail at once (`TestBot.RetryNever`). `dlgspeaker hand` with no conversation open is a skip.
- Checks (every mistake becomes a check): scenariolint `answer-suggestion` (4 selftest cases); triage label `answer-only-suggestion`
  (setup) with a selftest line.

Verified in the 2.1.7b IL: `DialogController.LocalSelectedAnswers` (public HashSet<BlueprintAnswer>), `SelectAnswer`,
`StartScheduledDialogImmediately` checks `BlueprintDialog.Conditions`, then `FirstCue.Select()`. Guessed: an answer with an empty
NextCue ends the conversation (Collector Answer_0010).
Checked: AnswerpickTest, BotTest; scenariolint selftest 77 cases 0 wrong, all scenarios 0 findings; triage selftest; preflight --static
and full preflight on the changed scenarios (0 findings); real build with the game's dlls (coretypes: ok); whole suite (see the PR).
Not run in the game. Rerun on the PC: ch7-word-battle, ch7-prize-choice, ch7-storyteller, ch1-end-chapter-switch,
ch1-end-chapter-switch-4, ch1-envoy-choice, epilogue-end, raven-refuse-name.
