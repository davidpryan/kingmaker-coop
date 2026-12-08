## 2026-12-08 — bot action `align-shift`, scenarios `align-shift` and `quest-party-gate` (COVERAGE: item 10 align-shift, Addendum 18/32 party-gated quests)

`align-shift <Direction> [value]` (src/Game/GameBridge.Alignshift.cs, host only) calls `UnitAlignment.Shift(AlignmentShiftDirection, int, IAlignmentShiftProvider)` (public; read in
the game's IL; returns at once for 0) on the host's main character. Scenario `align-shift` compares `align-print` and the dialog answers on both copies before, after
`ChaoticEvil 50` and after `LawfulGood 50`. Scenario `quest-party-gate` gives a companion to player 2, then compares party, quest list and conversation answers on both copies
before, after `dismiss` and after `recruit`; it does not start a gated quest (that needs the real quest giver in place). The blueprint list has the Amiri, Tristian,
Valerie and `Q2_Harrim_Unbreakable_Metal` quests but no Lost Brother or Nok-Nok quest names.
Overlap: PR 635 adds `alignment-print`/`alignment-set` (one copy only) and `ch2-taxes-alignment`; names differ, nothing collides.
Guessed: the provider passed to Shift is the first BlueprintCue found (the history record reads `provider.AlignmentShift`; not checked that it is harmless); the joined copy
picks up the shift within the wait; `recruit {theirs}` takes a name from a pick. The `# features:` lines were copied from siblings. Not run in the game.
Tests: build with tools/build-mcs.sh, coretypes ok; BotTest and Partybot suites; whole suite 6513 ok on the tree with all three of this round's PRs.
