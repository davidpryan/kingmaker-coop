## 2026-12-08 — U5: a story box in a conversation is answered by its speaker (switch "boxspeaker")

Finding U5 (docs/risks/n-player-edge-cases.md, sweep F): with "dlgspeaker" on, an "Are you sure?" box
(ShowDialogBox) that a conversation answer opens was answered on the host only, so the player who picked the answer
did not confirm it. Decision (made for the owner by the lead): the box belongs to the conversation's speaker; the host
stays authoritative.

- Rule, game-free: `StoryBoxOwners` in `src/Storybox.cs` (owner of a box, the speaker's copy shows it, the host checks
  a `box.ask`: still held and from its owner; the host takes a held box back when the owner leaves, stops being the
  speaker, is away 10 s or does not answer in 45 s, and at the session's end). 25 new checks in `StoryboxTest`; three
  mutation twins (`boxspeaker_always_host` = the old behaviour, `boxspeaker_anyone_answers`, `boxspeaker_never_late`),
  all caught.
- Game part, `src/Game/GameBridge.Storybox.cs`: host holds the wrapped callback and box type instead of showing the
  box; `box.ask` runs it (which sends `box.answer` as before); a taken-back box is shown with
  `UIUtility.ShowMessageBox(text, boxType, callback, null)`. The speaker's copy shows its box with a click that sends
  `box.ask` and runs nothing there; every joined copy follows `box.answer` as before. The prefix on
  `UIUtility.ShowMessageBox` now also takes `boxType` (`src/Main.cs`).
- New opt-in switch `boxspeaker` (both copies, must match); acts only with `storybox` and `dlgspeaker` on.
- Not run in the game. No bot scenario yet (needs a conversation started by a joined player whose answer opens a
  ShowDialogBox; `script-box` runs outside a conversation).
