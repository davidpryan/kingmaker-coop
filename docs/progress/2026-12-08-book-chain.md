## 2026-12-08 — bot action `book-chain` and scenario `book-chain-checks` (the name `book-chain` was taken on main by PR 636) (COVERAGE: Addendum 8, illustrated book event check chains)

New game-typed action `book-chain [name part]` (src/Game/GameBridge.Bookchain.cs): walks the open conversation (or a named dialog from its first cue) and prints the
skill checks ahead (type:DC), whether a fight follows, and the acting member; scenario `book-chain-checks` (the name `book-chain` was taken on main by PR 636) starts `BookEvent_TestOfPain` (Trial by Pain; swap in
`BookEvent-TestOfStrength-NEW` for Strength) and compares cue, checks ahead and acting member on both copies after each choose-character step.
Members read from the game's IL (BlueprintCheck.Type/DC/Hidden/Success/Fail, BlueprintDialog.FirstCue, DialogController.CurrentCue/Answers/ActingUnit); names from the
blueprint list. Guessed: that Trial by Pain has two or more choose-character steps on the bot's path; that checks are host-rolled and arrive as the next cue. No
Abandoned Keep dialog name was found in the blueprint list. Built with tools/build-mcs.sh against the game libs, `coretypes: ok`. Not run in the game.
Tests: whole suite 6513 ok on the tree with all three of this round's PRs (book-chain, align-shift/quest-party-gate, memory/projects) before the split; BotTest after it.
