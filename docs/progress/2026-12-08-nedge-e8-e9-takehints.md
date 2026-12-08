## 2026-12-08 — n-edge E8, E9: pick-up notes per player; coins from the container the player named

- **E9** (`docs/risks/n-player-edge-cases.md`): the host's "took it from this container" notes ("stash.from" with a
  count) were kept per item only, so one player's pick-up could use up another player's note (wrong container, refusal
  counted against the wrong take). The rule is now game-free in `src/Takehints.cs`: notes are per (player, item) and
  a take only uses the asker's own notes. `IGame.TakeLoot` / `TakeGold` take the player; `Session` passes the sender.
  The "that container first" order hint of the stash part is keyed per player too (`Takehints.Key`).
- **E8**: the client's "stash.from" already names the coin blueprint when coins move out of a container (IL:
  `ItemsCollection.Transfer(item, count, to, noAutoMerge)` returns what `Remove` returned, so the stash postfix sees
  a non-null item even though `ItemsCollection.Add` turns coins into money and returns null). `TakeGold` now takes the
  noted coins from that container only; what it no longer holds is not taken from another body, the take finds less,
  and the session's A7 line tells the player. No note (older build): the old way. Containers changed by `TakeGold`
  are now marked dirty (their contents are sent again).
- Tests: `TakehintsTest` (rules: per-player notes, coins, partial cover, unknown container, expiry, older sender; and a
  three-player session check that each pick-up reaches the host's TakeLoot/TakeGold with the sender's id). Twin
  `takehints_any_player` (the old per-item keying) is caught. Whole suite: see the pull request.
- Not run in the game. Guessed: one coin item is one gold (as the old TakeGold assumed; `MoneyReplacement.Cost` of
  the coin blueprint not read); that the loot window moves coins with `Transfer` like other items.
