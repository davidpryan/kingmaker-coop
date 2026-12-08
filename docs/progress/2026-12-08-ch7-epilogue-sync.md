## 2026-12-08 — chapter 7 and epilogue: sync scenarios, and the epilogue's end reaches every copy

Scope (agreed with the chapter 6 thread): risks-late `ch7-epilogue.md` and `gap-ch5-7.md` sections B-D, i.e. the Cursed
King (the game's chapter 6, the web notes' chapter 7), the Lantern King, the Battle of Words, the prize choice and the
epilogue. The House at the Edge of Time and Nyrissa are the chapter 6 thread's.

Found and fixed (game-free, `src/Activity.cs`, `src/Showgameover.cs`): the `Epilogues` book's FinishActions end the game
with `GameOver(Won)` (blueprint dump; `GameOverReasonType.Won` = 4 read from the 2.1.7b assembly). The host's activity
code for it was `gameover-other`, which "showgameover" does not copy, and a joined copy's own GameOver(Won) is refused by
"hostgameover" while the host's game is not over yet. A joined copy whose book closed first therefore never reached the
end screen. Won is now the code `gameover-won`, copied with the reason Won; its on-screen lines say the story is finished
instead of "wait for the host to load a save". Mutation twin `showgameover_won_unmapped` (caught by ShowgameoverTest).

New bot word: `answer <n>|check until-closed` (src/Game/GameBridge.cs) answers while a conversation is open and says
"fail" until it has closed, so `retry <s> H answer 0 until-closed` clicks through a long book.

New scenarios (all `C*`, so they run on tables of 2 to 4 copies; none has run in the game):
- `epilogue-end` (fixture epilogue): the Epilogues book with crossed clicks, then every copy in mode GameOver, host
  activity `gameover-won`. Ends the game: run it last.
- `ch7-prize-choice` (fixture ch6-cursed-king): LK_FinalDungeon_FinalDialog, crossed clicks; Chapter7_Finale, Nyrissa
  flags, quests, alignment the same everywhere.
- `ch7-word-battle` (fixture ch6-cursed-king): LKBattle_FinalDungeon_dialog: skill checks from the host, the kingdom-gated
  answers, the whole-party detach, VulnerabilityCurseBuff/LanternKingBuff on every copy, ownership kept.
- `ch7-curse-aura` (any save): only the curse's aura buff on the host; every copy's members get the same stage's effect,
  stage 2 -> 3 leaves no old effect, the same spell slots, the d20 chances agree in a short fight.
- `ch7-curse-deadline` (fixture ch6-cursed-king): 06_DoomCounter_short fails on a joined copy's clock only (must not), then
  on the host's (GameOver QuestFailed on every copy). Ends the game: run it last.
- `ch7-lantern-clones` (any save): five of the same clone blueprint at once; ids, fates after two kills the same.
- `ch7-storyteller` (fixture ch6-cursed-king): Collector_FinalDungeon_dialog turn-in, flags and quests the same.

Tests: whole suite 7803 ok, 0 failed in 195 suites (`tools/test-quiet.sh`); `tools/build-mcs.sh` against the 2.1.7b libraries in the
cloud ended `coretypes: ok`. Game runs queued for the PC (order: ch7-lantern-clones, ch7-curse-aura, ch7-storyteller,
ch7-word-battle, ch7-prize-choice, then ch7-curse-deadline and epilogue-end last, each with its fixture built first).
