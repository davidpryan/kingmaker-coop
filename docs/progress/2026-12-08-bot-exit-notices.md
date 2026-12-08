# 2026-12-08: bot words and scenarios for the PR 819 fixes

- New bot words: `click-exit [name]` (joined copy: the request a click on the nearest, or named, area exit sends;
  `GameBridge.AskExit`, split out of `RelayExit`), `activity <code>|off` (this copy reports that activity code, e.g.
  `levelup`, so the exit hold can be met without the level-up window the bot cannot keep open; `Session.BotActivity`),
  `notices [n] [text]` (the mod window's notice list; ok when n lines contain the text), and `refusals-new none`.
- New scenarios: `n-exit-hold` (two joined players refused by the level-up hold; the first one's second click goes
  through) and `n-notices` (two joined players leave at once; the host keeps both leave lines).
- Tests: `BotswitchesTest` (activity, notices), `BotTest` (scenarios parse). Real build with the game's dlls compiles
  and coretypes is ok. Not run in the game.
