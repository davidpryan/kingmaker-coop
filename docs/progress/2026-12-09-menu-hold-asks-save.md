# 2026-12-09: menu-hold off asks for the host's save (first PC run of n-join-menu)

- PC, main ce3c63d3, table of 4: the 240 s cap passed ("still loading after 240 s; unpaused, playing on", C1 moved).
  Then the run hung for over 30 min: no save was sent while C3 sat at the menu, so "menu-hold off" had nothing to load,
  the host kept C3 as loading (2024 s) and "always C3 rejoin" never answered.
- `menu-hold off` on a copy out of the game with no save waiting now asks the host for its save (a stuck copy's
  resync), and the scenario waits for every copy with `expect-instep 240` instead of rejoining.
- Tests: `NedgeTest` "C6 bot menu-hold" (no save sent at the menu: off brings the copy back), `BotswitchesTest`,
  `BotTest`. Not rerun in the game yet.
