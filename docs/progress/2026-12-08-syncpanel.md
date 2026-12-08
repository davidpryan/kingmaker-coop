# 2026-12-08: syncpanel - a player list under the sync light

**Step:** the in-game indicator asked for in the project thread (connection, sync state, ping), shown on each copy,
built as one row per player so it carries to 4 players.

**Done**
- `src/Syncpanel.cs` (game-free): `Row` (connection, sync state, ping, differences), the sync state from a joined
  copy's light code, row colour and words, the advice line ("press Sync to Host" for a joined copy that stays out of
  step; the host sees who can), and a tracker that keeps a dropped player listed as disconnected for two minutes.
- `Session.SyncRows()` / `SyncPanelText()`: the host lists itself and every joined player (sync state from the
  player's reported light, ping from its round trip); a joined copy lists itself (sync state), the host (ping) and the
  other players (connection only, their sync state is not guessed); a copy that is reconnecting lists itself and the host
  as reconnecting. Switch `syncpanel` (on by default, both sides, changes nothing in the game).
- `src/Main.cs`: `SyncLightView` draws the rows under the corner light (colour dot per row, advice line at the end);
  the existing "Show the sync light" toggle hides both.
- Bot: `sync-panel [text]` reads the panel as words and checks it contains the text; scenario `tests/scenarios/sync-panel.txt`.
- `tests/SyncpanelTest.cs`: rule checks and a three-copy flow (host + two joined, one leaves).

**Not done / unknown:** never run in the game; the layout (font 11, under the light) is a guess. The ping shows the
host's smoothed round trip; the panel has no per-player ping on a joined copy for other joined players (the host alone
measures them). Jitter and packet loss are not shown.

**Ran:** see the commit message for the suite count.
