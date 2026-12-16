## 2026-12-16 — hollow passes: conversations that ended before their steps (start-dialog speakers, seek over a Continue, "answer stay")

PC job 2026-12-16-hollow68 (main d968183c, pairs): five scenarios passed with skipped steps because the conversation they
answered had ended, or the step looked for an answer the line could not offer. Label: **SETUP-ERROR** (bot and scenario), no
sync bug. Only the SKIP lines came back (bring-back.txt); the causes below are read from the blueprint dump and the 2.1.7b IL.

- **dialog-cue** ("no conversation is open here" at the 2nd answer): `start-dialog Dialogue_ScaredTrader` started it without a
  target; its second line is ScaredTrader's, who is not in the area, and [IL] `BlueprintCue.CanShow` refuses a line whose speaker
  blueprint is missing unless `DialogController.IgnoreRequiredSpeakers` is set, so the conversation ended there. **start-dialog now
  takes the same speakers-not-required token as dialog-open** (`BotSpeakersNotRequired`, released by dialog-state/end-dialog
  once the conversation was seen and ended, or after 30 s). Between answers the scenario takes `answer stay`.
- **dialog-check** ("no answer here leads to a check (1 offered in 'Dialogue_Start-NEW_Oleg-Tuskgutter')"): its first two lines
  offer only the game's Continue, whose answer has no next cue of its own ([IL] `DialogController.AddAnswers` adds
  `Dialog.GetContinueAnswer()` and keeps the cue in m_ContinueCue), so the seek measured nothing. **`answer seek` on a line
  that offers only the Continue now measures the line's own next cues, continues when they lead there, and answers "fail: not
  yet"** so `retry 20 H answer seek check if-open` walks to the answers (`Answerpick.SeekOrContinue`, tested).
- **auto-check-memory** (same message, 'Dialogue_StrenghtCheck'): the first seek took Answer_0002 and its Strength check ran; the
  line after the check offers only the exit, so the SECOND seek of each run skipped the rest. One seek per run. Check:
  scenariolint **`seek-after-seek`** (flags both old lines; selftest case).
- **spawn-dialog** (C's `answer 0 if-open` after the host's): the host's answer 0 ended the spawned talker's conversation. New
  answer mode **`stay`** (src/Answerpick.cs): an answer that leads on, not chosen yet if possible; as `fresh` only when every
  answer ends the conversation (4 test cases).
- **dialog-pay** ("H need trip -> not on a field trip"): the trip line was left over from field-dialog; the conversation is
  started by name. Removed; the party gets 50 gold first (Answer_0014 needs 10), `retry 30 H answer Answer_0014 walk` passes the
  three opening lines, and a backup puts gold and flags back.

Verified: [IL 2.1.7b] `DialogController.AddAnswers` (Continue / Exit answers), `SelectAnswer` -> `ScheduleCue` (the next cue plays
on a later tick, so a step cannot walk several lines at once), `BlueprintAnswer.CanShow`, `MakeSpeakersNotRequired` (already used
by dialog-open). Guessed: that the speakers-not-required setting lets Dialogue_ScaredTrader's and the Linzi peddler's later lines
show here as it did for dialog-open's conversations (not seen in the game for start-dialog).

Checks run: whole suite `COOP_TEST_PORT_OFFSET=3000 tools/test-quiet.sh --par 4` (10606 ok, 0 failed); real build + coretypes ok;
preflight on the 5 changed scenarios 0 findings; datacheck 0; scenariolint 0 (selftest 164 cases).
PC rerun: dialog-cue dialog-check auto-check-memory spawn-dialog dialog-pay.
