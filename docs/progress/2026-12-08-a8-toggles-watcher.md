## 2026-12-08 — Toggles: a watcher takes the host's immediate answer (A8); standin text (A11)

- A8 (`docs/risks/n-player-edge-cases.md`): with 3+ players a copy that neither hosts nor owns the character
  ignored the host's immediate `toggles.state`, so it saw another player's Rage/Power Attack only with the next 1 s
  host list. New game-free rule `Togglesync.Route`: a watcher takes an answer with no refusal (`why` empty, no
  `follow`) like the host list (`TogglesFromHostList`, still held off for 2 s after its own click on that toggle);
  the owner path is unchanged. `GameBridge.Toggles.cs` only calls the rule.
- A11: the `standin` switch description now says the game in the background (and the player's own windows) do not
  count as away, as `Standin.Away` does. Text only.
- Checks: TogglesyncTest (A8, fails with the old watcher behaviour), StandinTest (A11, fails on the old text).
- Whole suite (offset 1000): `test-quiet: 7799 ok, 0 failed, exit 0, 644 s`; build: `coretypes: ok`.
- Not run in the game. The watcher case needs three copies (not a bot scenario); owner path: `run.txt` line `toggles`.
- PR 759.
