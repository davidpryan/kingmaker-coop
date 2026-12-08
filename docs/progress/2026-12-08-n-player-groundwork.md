## 2026-12-08 — N-player groundwork: one-joined-player assumptions, inventory and the safe fixes

Goal: stable co-op for up to 4 players. This round looked for code that assumes exactly one joined copy and fixed
the ones that need no design decision. No behaviour change with one joined player. Fake-game suite only; nothing ran
in the game.

Inventory (host paths of `Session.cs`, every GameBridge handler with a `fromPlayer`, the rule files): the host is
already mostly N-ready. Per-player state lives in dictionaries keyed by player id or connection; relays carry the
sender; every `PlayerCount` test means "anyone joined"; no hard-coded player 2, no `Players.First(p => p.Id != HostId)`
outside the bot.

Fixed here:
- Answers to one player's ask went to every joined copy: `exit.answer`, the asked `parts.enter` (every copy started an
  area-part follow), `loot.contents`, `lootwin.bags`, `stash.answer`, `vendor.refused`, `players.party.answer`. Now
  `SendGameTo` / `SendBulkTo` the asker. Wiring check 4 reads `SendBulkTo(player, topic, ...)`.
- "A player joined, send everything again" was "the player count rose" (Unitlist for prone/stealth, Inspectwire,
  Arealist, Mirrorwire, Weather). With 3+ players a leave and a join between two ticks keep the count. New
  `Session.Arrivals` (host: players let in, only counts up) is passed beside the count; a new check per suite.

Left for after the design (docs/design/N-PLAYER.md):
- One host-wide decision epoch (`DecideEpochForSave`, `Decisions.NewEpochFor`): a save sent to a newcomer only bumps
  it for everyone; probably benign (higher epochs are kept until a load) but needs a 3-copy test.
- `ApplyPartyAsk`: any joined player's party pick replaces the whole party, and can drop a third player's characters.
- Diff reports on the host: `diff-<time>-host.txt` has no player id (two in one second collide) and the 30-report
  budget is shared across players.
- `_pendingExit`, `_pauseWhileOut*`: last asker wins (labels mostly).
- Wording that says "the other player" / "player 2" (Main.cs join lines, Joincheck fallback names, two switch labels).
- The test bot is two copies (H/C) throughout; N copies is its own job.

Tests: `tools/test-quiet.sh` whole suite 6494 ok, 0 failed (162 suites); `tools/build-mcs.sh` against the game dlls with `coretypes: ok`.
