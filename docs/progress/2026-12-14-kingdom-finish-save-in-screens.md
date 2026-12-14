## 2026-12-14 — Rerun round 3: kingdom-finish saved inside the kingdom screens

Failure (PC rerun round 3, main aa6b95ba, qa31ee7f21016): `H backup-save prefinish -> fail: the game cannot be saved now (...; game
mode Kingdom, the game's own save check says allowed; in combat False, ...)` (step label 13), right after `H kingdom-day 1` inside the
kingdom screens. Failing since 12-09 (12-09 was PASS-SKIPS before that).

Cause (scenario fault, read from the code): the bot's saves (`backup-save`, `fixture-save`, `own-save`) and the mod's own saves require
`GameBridge.QuietMoment`: the game's `SaveManager.IsSaveAllowed()` AND mode Default, Pause, or the world map standing still. Mode
Kingdom is none of these, so the save is refused although the game's check allows it. `kingdom-finish` itself works in mode Kingdom
and Default (`BotKingdomHostCheck`). Not changed in the mod: a save made inside the kingdom screens is not a quiet moment for the
joined copies (they would load into the host's screen state).

Changes: the scenario leaves the screens (`H kingdom-leave`, `wait 20`), saves with `retry 60 H backup-save prefinish` (the return may
still be loading), enters again and waits for the joined copy's `expect-host-activity kingdom`, as its second half already did.
Checks (every mistake becomes a check): scenariolint `save-in-kingdom` (an `H backup-save|fixture-save|own-save` after `H kingdom-enter`
with no `kingdom-leave` or load between; 3 selftest cases; it finds only kingdom-finish:32 in 560 scenarios) and triage label
`save-in-kingdom` (setup) ahead of `save-not-allowed`, with a selftest line.

Checked: scenariolint selftest 85 cases 0 wrong, all scenarios 0 findings; triage selftest 0 wrong, and on the round-3 results it now
labels kingdom-finish setup-error; preflight --static --changed and full preflight (gamelibs), 0 findings; datacheck 0; fullsuite
budget ok; whole suite (see the PR). Not run in the game. Rerun on the PC: kingdom-finish.
