## 2026-12-10 — Checking sync fixes without full runs: preflight, kept recordings, ranked list

- **Asked:** ways to test co-op fixes that do not need the 8 h in-game suite. Ranked list with what each saves:
  `docs/fast-verification.md`.
- **Built: scenario preflight** (`tools/preflight/`, README there). Every scenario line through the mod's real bot
  handlers, compiled against the real game dlls, with the game stubbed in scratch copies (Mono.Cecil). ~3 s for 513
  scenarios in a cloud session. On the scenarios of the 2026-12-09 full run it reports `backup-restore`
  (`clock-ahead 3600`) and `deadline-rest` (`objective-deadline 7200`), two set-up FAILs of that run; on main: 0
  findings; no false finding on seven older states. 25 % of steps are checked (the rest reach the game first).
- **Changed in the game part:** `GameBridge.BotLocal` reads `Game.Instance.Player.MainCharacter` only when there is a
  player (no change in a game, where `InGame` already holds); this took preflight from 1200 to 2203 checked steps.
  Not run in the game; built with `tools/build-mcs.sh` against the 2.1.7b dlls (`coretypes: ok`).
- **Built: recordings kept for failing chunks** (`tools/fullsuite/fullsuite.py`, `save_recordings`): a chunk with a
  FAIL or a hang copies its copies' `rec-*.bbx` into `<KC_OUT>/rec/<chunk>/<copy>/` before later chunks push them out,
  for `tools/replay` in the cloud (0.2 s for a 322-record recording from the PC). `--selftest` covers it; not yet in a PC run.
- **CI:** shard 0 of `tests` also runs `fullsuite.py --selftest`, `tools/preflight/run.sh --selftest` and the desync
  viewer's test (suggested by the hangs thread, PR 899).
- **Survey and spike** (`docs/fast-verification.md`, "Survey"): ranked methods with plans. Spiked in the cloud: with every
  native `UnityEngine` method rewritten to return an empty value, the game's own save reader reads a fixture's
  `player.json` up to blueprint references (~1 s); a stand-in blueprint library from `blueprint-names.tsv` gets past most
  of them. Spike code not committed (scratch); the plan is in the doc.
- **Proposed, not built:** fixture manifests (about 12 of 2026-12-09's 40 set-up FAILs were names the save lacked),
  words-first bot handlers (widens preflight).
- Tests: whole suite in the cloud 9299 ok, 0 failed (690 s); `tools/preflight/run.sh --selftest`, `fullsuite.py --selftest`.
