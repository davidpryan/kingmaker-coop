## 2026-12-08 — Review of the 2026-12-07 bot code and scenarios

Reviewed the bot and the 77 scenarios added or changed on 2026-12-07 (`docs/reviews/2026-12-08-scenarios.md`, ranked).
Fixed: fixture chapter check and `chapter-set` read `Player.Chapter` as chapter x 10 + part; switches a scenario changed
are put back before the next scenario and at the run's end; advisor-row compares the seats (it compared the word "day");
rations are `BlueprintRoot.RestItem` (the name test counted Restoration items); five scenarios load their backup back;
`calendar-print`/`wear-same` fail on a joined copy that lacks what the host has; `negl-apply`/`negl-clear` fail when the
count does not move; `summon-lists` prefers the living summon. Not run in the game. Built with the game's dlls from the
project files (`coretypes: ok`); whole suite (see the pull request for the count).
