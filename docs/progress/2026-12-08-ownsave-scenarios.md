## 2026-12-08 — Bot scenarios for a host's save and a refusal landing in a player's own save

For confirming PR 738 (and 736) in the game: two scenarios that time the case on purpose instead of waiting for luck.

- `tests/scenarios/hostsave-during-own-save.txt`: player 2's quicksave starts on the first frame the host's keep-alive
  says the host is saving (`C when host-busy 60 game-save quick`), then the host makes a hand-over save, so the host's
  save reaches player 2 inside player 2's own save. Checks `C ownsave-report` waited >= 1 (or skips: no overlap this
  time), in step afterwards, nobody left paused.
- `tests/scenarios/refusal-during-own-save.txt`: the host sends a test refusal (`refuse-players`, through
  `Session.Refuse`) on the first frame it sees player 2 busy (`H when player-busy ...`), as player 2 quicksaves.
  Checks held-replayed >= 1 (or skips) and `ownsave-report refusals=1` (counted exactly once).
- New bot words (src/Game/GameBridge.BotSaves.cs, rules in src/Savepaths.cs `BotLater.ArmWhen`, tests in
  SavepathsTest): `when host-busy|player-busy <max s> <action>`, `refuse-players <text>`, `ownsave-mark`,
  `ownsave-report [refusals=<n>]`.

Runs: the real build against the game's dlls (tools/build-mcs.sh, coretypes ok); the scenarios have not run in the game.
