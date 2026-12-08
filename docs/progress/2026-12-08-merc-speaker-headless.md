## 2026-12-08 — Mercenary chooser is the conversation's speaker; headless answers pass the speaker rule (D6, D11)

Sweep D of `docs/risks/n-player-edge-cases.md`, two small corrections to existing rules (no new switch):

- **D6** (`src/Mercask.cs`, `Mercask.Chooser(lastAnswerFrom, speaker, hostId, present)`): while "dlgspeaker" has a
  conversation open, the player who makes a hired mercenary is the conversation's speaker, not whoever ran the last
  plain "continue" (anyone may run continue). A speaker who is not here falls back to the host. Game part: one line in
  `GameBridge.Mercask.cs` (`MercOnHire`).
- **D11** (`src/Dlgscope.cs`, `DialogScope.Judged`): the host's speaker rule judges only answers of the conversation
  on screen (a system answer or one among `DialogController.Answers` of the main controller). [IL, 2.1.7b]
  `HeadlessDialog.RunDialog` makes its own `DialogController(true)` and selects from that controller's `Answers`, so a
  kingdom-AI or cutscene rank-up answer during an open conversation with another speaker now runs instead of being
  cancelled and shown as "Host suggests ...". Game part: `DlgspeakerHostMayRun`.

Tests: `MercaskTest` (4 new D6 checks) and the new `DlgscopeTest` (10 checks); 5 of them fail with the old rules.
Full suite and build results are in the pull request. Nothing of this has run in the game. Whether a hire sits behind a
continue, and whether a headless dialog can run while a conversation is open, are still guesses (blueprint data not
read).
