## 2026-12-07 — scenarios for the uncovered early-chapter risks (walkthrough-early rows of docs/risks/COVERAGE.md, PR 627)

Fifteen new scenarios in `tests/scenarios/`, each needing a fixture save (`# fixture:` header) the owner makes on a test copy, so each is SKIPPED
until then; none has run in the game: prologue-join, prologue-hallway-trap, prologue-split-travel, ch1-thylacine-fork, ch1-thornford-akiros,
ch1-fort-checks, ch1-oleg-defence, ch1-stag-lord-joiners, ch1-stag-lord-wine, ch1-stag-lord-choice, ch1-end-chapter-switch,
jaethal-quest-needs-party, ch2-region-claim-skip, ch2-audience-stuck, ch2-taxes-alignment, camp-cutscene-interrupt, gate-area-needs-companion,
tb-surprise-round, key-companion-death (no fixture: any save). One new game-typed bot action, `alignment-set <name|restore>` and `alignment-print`
(`src/Game/GameBridge.Botalign.cs`, this copy only, for ch2-taxes-alignment): built with `tools/build-mcs.sh` against the game's dlls and `coretypes: ok`,
not run in the game. Where a story script cannot be started by the bot (Oleg's wave, the Stag Lord joiners, the Guardian of the Bloom cutscene) the
scenario stands in with the bot's crowd, spawn and cutscene actions and says so in its header; whether the story's own script differs is unknown.
Tests: `Wiring` and `Bot` suites after the scenarios; whole suite before the commit (see the commit message).
