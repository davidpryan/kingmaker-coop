# 2026-12-08: bot words menu-hold and load-pause; scenario n-join-menu

- `menu-hold on|off` (joined copy, `Session.BotHoldLoad`): the host's saves wait instead of loading, so a copy sent to
  the main menu with `to-menu` stays there and the host sees a long loader; off loads the save that waited.
- `load-pause [text]` (host): the load-pause line, whether the pause is active, pauses taken.
- Scenario `n-join-menu` (table of 4): C3 at the menu, the host's load pause ends at 240 s with others in the game
  (C5/C6, PRs 766, 777), then C3 rejoins. This was the check the PC could not automate.
- Tests: `NedgeTest` "C6 bot menu-hold", `BotswitchesTest`, `BotTest` (scenarios parse). Not run in the game.
