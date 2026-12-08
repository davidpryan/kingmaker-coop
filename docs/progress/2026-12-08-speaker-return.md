## 2026-12-08 — Conversation speaker: back after a take-over (n-edge D4), told again after a rejoin (n-edge B7)

- D4: the host took over from a speaker who was away (Esc menu, a tutorial window) or gone; when that player is present
  again and no real answer was picked since (a "continue" does not count), the role goes back to them (why: "is back").
  A hand-over or a real answer after the take-over makes it stand. Rule in `src/Dlgspeaker.cs`
  (`TakenFrom`, `GiveBack`; `TakeOver` gained one line that remembers whom it took from).
- B7: with "seats" the speaker who reconnects keeps the same id inside one Hello and was never seen gone, so the fresh
  copy never heard it answers. The host now watches `Session.Arrivals`; a player who arrived during an open
  conversation is noted (`Arrived`) and, once present (`RetellDue`), everyone is told the speaker again with
  `again=1`: copies that knew it show nothing, the newcomer's fresh copy shows "you pick the answers".
- Game part (`src/Game/GameBridge.Dlgspeaker.cs`) only calls the rule from `DlgspeakerTick` and marks the re-tell.
- Checks: `DlgspeakerTest` Back() and Newcomer(); twins `dlgspeaker_never_gives_back` and `dlgspeaker_newcomer_untold`
  both caught. Whole suite: `test-quiet: 7814 ok, 0 failed, exit 0, 641 s` (offset 4000; real build `coretypes: ok, no feature-only game type at class level`).
- Not run in the game. A run of `n-dialog` is the nearest scenario (no scenario yet makes the speaker leave and rejoin).
