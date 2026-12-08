## 2026-12-08 — dialogcue: random conversation cues are the host's

New switch `dialogcue` (both copies): hook on `CueSelection.Select()` for `Strategy` Random only. The host sends the cue it
picked (domain "dcue", subject first cue guid x count); a joined copy shows that cue when it can show it, else picks its own
and compares. The research proposed a new `dialog.cue` message; the decision channel does the same job with the same
occurrence pairing, so none was added. `CharacterSelection` Random (who speaks) is not covered yet. Rule in
`src/Dialogcue.cs`, game part `GameBridge.Dialogcue.cs`. Research: `docs/research/dungeon-dialog-loot-rolls.md`.
Built, coretypes ok, suite run (see commit). Not run in the game.
