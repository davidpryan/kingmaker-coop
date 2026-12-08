# 2026-12-08 area scripts are held while the area loads

PC run of PR 723 + 687: the joined copy now finds the host's picks for the trader area scripts, but every script
with a pick ran unheld ("not in game yet"), because area scripts run while the area loads, before `InGame`.
Change in `src/Game/GameBridge.Triggerhold.cs`: no "not in game yet" refusal; the hold's area is filled in once the
game reports in-game, and a held script is dropped on an area change only once the area is known. The 3 s limit
still applies. Not compiled here (needs the game's dlls: the PC build does that) and not run in the game.
Expect the joined copy: "held" > 0 and "released" > 0 in `rolls-stats`.
