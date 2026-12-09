## 2026-12-09 - Group M/J (kingdom): advisor-row, deadline-ladder-late, jaethal-news-day, raven-refuse-name

- deadline-ladder-late, jaethal-news-day (verdict a): "the day did not change" (CurrentDay 483/723 set ahead of the clock) is what #887
  fixed: calendar-jump and fixture-set kingdom-day now set StartDay = clock day - day (Fixtureedit.StartDayKeeping, not clamped), so
  KingdomTimelineManager.UpdateTimeline (runs days while CurrentDay < clock day - StartDay) passes days again. Both fixtures use those
  two steps, so they are covered; nothing changed here. Needs a rerun.
- advisor-row (verdict b, bot fault, mod bug not excluded): BotKingdomAdvisors' direct fill took each seat's own LeaderState.PossibleLeaders
  (every blueprint the seat may ever hold: Storyteller, Ekundayo, Jaethal are companions not recruited on the early save) and made
  `new Leader(blueprint)` without a unit. LeaderState.Leader.CharacterName (IL) is the unit's name when a unit is set, else the blueprint's,
  so such seats are not a state a real game reaches and the seats token may differ. Now only the Leaders KingdomState.PossibleLeaders(false)
  offers (recruited party, with their unit) are seated, by Leader.Clone(). If advisor-row still differs on a rerun: read the joined copy's
  kingdom-stats "seats" and the "kingdom differs in ..." line (part names) after `H kingdom-advisors`.
- raven-refuse-name (verdict b): the dlgactor-seek retry (40 s, every 2 s) took answer 0 about 20 times and ended on "fail: not yet" when the
  conversation has no random-member answer, although the scenario header says that is a SKIP. dlgactor-seek now takes at most 8 answers
  and then answers "skip: ..." (counter reset by dialog-open). Whether the raven's refusal is a Random-speaker answer is still unknown.

Tests: COOP_TEST_PORT_OFFSET=4000 tools/test-quiet.sh Bot Dlgactor Kingdomsteps: 241 ok, 0 failed. Not run in the game (nothing here is verified in the game; the game-side edits were not compiled with the game dlls).
