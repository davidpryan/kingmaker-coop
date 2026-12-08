## 2026-12-08 — Group rules for 3-4 players (N-PLAYER P2): conversation speaker, stand-in

Step P2 of `docs/design/N-PLAYER.md`, built game-free with thin game parts; **nothing ran in the game**.

- **`dlgspeaker`** (owner's decision D1, default on, host side): the player who controls the party member who started a
  conversation picks the answers (the host for book events and conversations with no party initiator). Another
  player's real answer is not run; the host sends `dialog.suggested` and every copy shows "X suggests '...'" on screen
  and in the mod window. Continue/exit work for anyone. The speaker or the host can hand it on (mod window button,
  `dialog.hand`); a speaker in the Esc menu, loading, in another area or gone for 10 s hands it to the host, and is
  not chosen when not present at the start; a script-chained conversation keeps its speaker (2 s). Rule:
  `src/Dlgspeaker.cs`; game part `src/Game/GameBridge.Dlgspeaker.cs` (four hook lines in `GameBridge.cs`). IL read:
  `DialogController.SelectAnswer` is called by the dialogue UI, book-event picks and the kingdom's `HeadlessDialog`
  only (NOTES.md). The 14 scenarios where player 2 answers the host's conversation switch `dlgspeaker` off.
- **`standin`** (D3, default on, host side, needs `entitytable`): a joined player names another joined player in the
  mod window; while they are in the Esc menu or the kingdom screens for 5 s (not their own inventory or other windows), or gone, the host grants that
  player control (entity-table grant `standin`, or the `left` grant moved); it comes back when they are present. The
  game in the background does not count (test copies on one machine always are). Rule `src/Standin.cs`, host tick in
  `Session.StandinTick`.
- **Cutscene skip**: the game has no player cutscene skip (IL, NOTES.md 2026-12-08); the unanimous-skip rule of design
  5.2 is dropped.
- **Kingdom screen**: unchanged (host runs it, joined copies view only, #269); the host's mod window lists who else is
  looking. Whether a joined player may take the kingdom over was put to the owner (decision card, 2026-12-08).
- Scenarios `n-dialog`, `n-standin` (tables of 3, PR 683's letters; this branch merges PR 683's branch).
- Tests: `DlgspeakerTest` (pure rule), `StandinTest` (host + three joined players on the fake game: grant after 5 s,
  orders by the stand-in accepted, other players refused, back on return, background ignored, both away, drop and
  rejoin, switch off). `FieldtripTest`'s pass count for field-dialog +1 (its new `always` line). Whole suite and
  `tools/build-mcs.sh` with the game's DLLs (coretypes ok) before the commit.
- Not done: the deal button and seat colours (P2 list), joining a running save transfer and coalesced save asks
  (section 7), marking the suggested answer in the game's answer list.
