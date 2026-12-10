## 2026-12-10 — Early chapters with 4 players: the ch1-end fixture had no Oleg, five more table ports

Owner's ask: find where 3-4 players fail in the prologue to chapter 3 and Varnhold's Lot, and fix them cloud-first.

- **Where it stood** (PC history to q946t001): all five table scenarios of these areas passed (prologue-split-travel-4,
  ch1-end-chapter-switch-4, ch2-region-claim-skip-4, soul-jar-choice-4, dlc2-hire-4). ch1-end-chapter-switch-4 (and its
  2-copy original) were PASS-SKIPS that never reached their point: 22 steps skipped, "nobody within 200 m ... in
  OlegsTradingPost has a conversation to offer". No 3-4 player failure in these areas; the gap was coverage (one table
  scenario per area) and this hidden skip.
- **Cause (set-up fault, from the blueprint dump):** `build-ch1-end` only completed 12_DefeatStagLord. The game's own preset
  OlegsTradingPost_StagLord_Killed_Preset has OTP_State 2 (which loads OlegsTradingPost_DefaultState, the post with Oleg) and
  13_ShareGoodNewsWithOleg started; the fixture had OTP_State unset, so the area was empty. The scenario also waited for
  chapter 2, but the real switch is Oleg's OlegDialog_OTPnormal: Answer_0020 (share the news) then Answer_0023, whose
  Cue_0038 ends with SwitchChapter 12 and TeleportParty RestovJamandiOffice_Enter (chapter code 21 comes only with Troll Trouble).
- **Fixes:** build-ch1-end gives objective 13, sets OTP_State 2 and fixture-checks both before saving; both ch1-end scenarios
  open OlegDialog_OTPnormal by name, take the two answers and expect chapter code 12 and the same area on every copy.
  New bot form `answer <AnswerName> walk` (GameBridge.cs): continues through lines until the named answer is offered (for retry).
- **Every mistake becomes a check:** the manifest entry for ch1-end now asks for `flag OTP_State 2 objective
  13_ShareGoodNewsWithOleg started`; `tools/fixtures/audit.py` on the project's fixtures now says BAD for the current save
  (before: ok), and the bot's fixture-verify fails the scenario at once instead of skipping its point. **The PC must rebuild
  the fixture**: `build-ch1-end` (2 copies), then ch1-end-chapter-switch and ch1-end-chapter-switch-4.
- **New table ports** (from 2-copy scenarios that passed on the PC; C1-C3 each own a member, `C*` reports, members given
  back): ch1-oleg-defence-4, ch1-stag-lord-choice-4 (three joined players click crossed answers), choice-curse-branch-4
  (chapter 2), choice-faction-4 (chapter 3), dlc2-lostlarn-traps-4 (each joiner follows two portal travels).
- **Code sweep** of story-flow sync (scripted travel, chapter, cutscene, story boxes, scene talk) for one-joiner assumptions:
  nothing real. The shared newcomer wait timer (`_newcomerWaiting`/`_blockedFor`) sends the fallback save to every waiting
  player at once (SendFallbackSave), so a second joiner waits less, not forever.
- **Two single-joiner assumptions in the suite's scenario lints**, found by the ports: BotTest's travel check wanted
  `retry <s> C expect-with-host` only, StorychoiceTest counted only `C choice-print`; both now accept C, C1-C3 (and C*).
- Whole suite: `test-quiet: 9656 ok, 0 failed, exit 0, 694 s`.
- Checks: scenariolint 539 files 0 findings; preflight --static 0 findings; preflight with the game dlls on the 8 changed
  files 0 findings (the build ran, coretypes included). Never run in the game.
