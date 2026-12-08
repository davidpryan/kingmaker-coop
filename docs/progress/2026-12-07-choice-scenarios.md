## 2026-12-07 — irreversible story choices: `choice-print` and five scenarios

Risk items `walkthrough-early.md` 17 and `walkthrough-middle.md` 34 to 37. New game-free rule `src/Storychoice.cs` (filter,
sorted entries, `count:hash` tokens, diff, log text) with `tests/StorychoiceTest.cs`; game part `src/Game/GameBridge.Botchoice.cs`
(`choice-print`: flags, quests, kingdom events, roster, alignment; one dispatch line in `GameBridge.cs`); scenarios
`choice-curse-branch`, `choice-alliance`, `choice-exit-event`, `choice-faction`, `choice-unrecruit`; `docs/risks/choice-scenarios.md`.
Alignment is a section of its own (`UnitDescriptor.Alignment`, read from the IL; the dialogue thread's `align-print`, PR 616, reads the same). Builds against the game's dlls (`tools/build-mcs.sh`, coretypes ok), never run in the game. Kingmaker has no etude system, so no etudes section. Fixtures (`ch2-curse`, `ch4-rage-end`, `ch3-tomb-exit`, `ch3-renown`) must be made by
hand on a Mac. Tests: whole suite (fake game) 6122 ok, 3 failed: loadinggap #529.3 and two rejoinnote checks, which fail the same without this change (timing; PR 613 saw one of them too).
