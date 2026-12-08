## 2026-12-08 — bot actions `check-memory`, `project-list`, `soul-jar` and scenarios `auto-check-memory`, `soul-jar-choice`, `alliance-projects` (COVERAGE: item 15 auto-check-memory, Addendum 12 soul jars, item 34 alliance-projects)

Read-only actions in src/Game/GameBridge.Botmemory.cs: `check-memory [part|part]` prints a count:hash of the game's memory of conversations (`Player.Dialog` AnswerChecks, SelectedAnswers, ShownDialogs);
`project-list [part|part]` prints offered/started/finished kingdom projects; `soul-jar` prints the soul-jar flags (`SoulJarsReleased`, `SoulJarsSold`, `VordakaiSaved`, `VordakaiDefeated`), dialogs
(`SoulJars_bookevent`, `VordakaiTombLevel2_VordakaiSoulJars`) and project `SellingSoulJars`. Scenarios compare both copies: `auto-check-memory` (builds on dialog-check-twice), `alliance-projects`
(builds on choice-alliance, fixture ch4-rage-end; projects such as StrategicPartnershipBrevoy, TradingWithSurtova, AldoriFightingSchool, ClosedBorders), `soul-jar-choice` (needs the fixture
`ch3-soul-jars`, which does not exist yet: the owner or the late-save thread has to make it).
Guessed: "offered" is what `KingdomTimelineManager.CanStartEventInRegion` allows in some claimed region and may differ from the kingdom screen's list (no accessor for it found in the IL); no real
auto-check conversation is named in the repo, so with an empty memory on both copies the scenario passes without proving anything; the soul-jar choice may be a book event, in which case the answers skip;
which answer releases and which sells the jars is unknown. Not run in the game.
Tests: build with tools/build-mcs.sh, coretypes ok; BotTest suite; whole suite 6513 ok on the tree with all three of this round's PRs.
