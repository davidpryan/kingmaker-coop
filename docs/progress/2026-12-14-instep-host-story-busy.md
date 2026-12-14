## 2026-12-14 — expect-instep while the host is in a conversation: the FAIL names it (ch1-end-chapter-switch, -4, ch7-prize-choice)

PC rerun round 2 (main 002dd67a): ch1-end-chapter-switch (q861b7dea1001), ch1-end-chapter-switch-4 (q861b7dea1010, C1-C3) and
ch7-prize-choice (q861b7dea1001) failed "expect-instep 90 -> differs (no state check arrived)", with no reason after it.
In both ch1-end runs "where" just before showed every copy in RestovThroneRoom in mode Dialog: after the chapter switch and
the teleport the next conversation was open. The host sends no state check while a conversation or cutscene is open on its
own copy or while it is out of the game (`Session` digest tick: `_game.InGame && !_game.StoryBusy`), and nothing was held on
the joined copies, so `Checkwait.Why` had no reason to give. In ch7-prize-choice the choice plays LK_AndGameScene (locks the
controls; blueprint dump) and the host was out of the game a few steps later (cleanup: "not in a game").
Scenario faults, not sync bugs.

- Bot: the host's bot adds its own reason to a joined copy's "no state check arrived" answer (`Checkwait.HostWhy`/`HostNote`,
  `Session.HostDigestWhy`): "a conversation or cutscene is open on the host ..." or "the host is not in a game".
  CheckwaitTest end to end on two fake copies and bots: the FAIL line names the host's conversation (fails without the
  TestBot line), and the same step passes once the conversation is over.
- Check added: triage label `instep-host-story-busy` (setup) with its selftest case; the old text without the note stays
  `state-check-no-answer`.
- Scenarios: both ch1-end-chapter-switch scenarios close the Restov conversation (`retry 60 H fixture-dialog-close
  after-cutscene`, `wait 10`) before expect-instep; ch7-prize-choice drops the expect-instep after the choice (its flag,
  quest, alignment and Chapter7_Finale comparisons stay) and loads its backup before the other cleanup lines, as
  epilogue-end does.
- Ran: CheckwaitTest, triage selftest, scenariolint (0 findings), preflight --static, full preflight on the 3 scenarios
  against the 2.1.7b dlls (0 findings), datacheck (0). Whole suite `tools/test-quiet.sh --par 4`: 10206 ok, 0 failed. Not run in the game.
- Rerun on the PC: ch1-end-chapter-switch, ch1-end-chapter-switch-4, ch7-prize-choice. Bring back for ch7: the host's log
  lines after the choice that contain "mode", "cutscene", "Won", "main menu" or "GameOver" (does every branch end the game?).
