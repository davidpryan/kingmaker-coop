## 2026-12-08 — story party screens: the host picks (risk S9, switch "partysel")

Risk S9 of the blueprint state scan: the game's `ShowPartySelection` action (GateOutside after `TeleportParty`, Well1_BAT
twice) opened the party screen on every copy that ran the action list, so a joined copy could choose a party.
Read in the 2.1.7b IL: the action raises `IGroupChangerHandler.HandleCall(go, null, true)` and returns; the screen's
confirm runs `SetGroup` (the party), closes, then `go` brings out-of-game party members into play; `Close()` does nothing.

- New switch `partysel` (on by default like the other opt-ins, not MustMatch: a mismatch only brings back the old
  behaviour on that copy). Rule and tests: `src/Partysel.cs`, `tests/PartyselTest.cs`; game part
  `src/Game/GameBridge.Partysel.cs`; hook prefix `PartyselPrefix` on `ShowPartySelection.RunAction` (owner in `src/Partysel.cs`).
- A welcomed joined copy skips the action (no screen, a line instead) and waits; the host's `players.party.done`
  ("partyask") is marked `finish=1` when the host confirmed a story screen, and the joined copy then puts the host's
  party on and brings it into play (`BringPartyIntoPlay`, the action's own finish). Without "partyask" the state check
  brings the host's party. Every joined copy takes the same done (N players).
- Bot: `partysel-mark`, `partysel-report [skipped|finished|host-story|waiting|not-waiting|closed|open]`, and
  `party-screen open-ui` (the screen by the UI call, not the story action); the joined copy's lines in party-change,
  party-ask, party-ask-save and party-ask-out now use `open-ui`.
- Scenario `tests/scenarios/party-selection-gate.txt` runs the game's action on either copy on any save that has a
  companion to recruit. Never run in the game (written 2026-12-08).
- Tests: see the commit message for the whole-suite line; real build ends `coretypes: ok`; hooks/hooks-2.1.7b.txt regenerated (one hook added).
