## 2026-12-08 — Load-existing scenarios make their own save first (PC run: 84 skipped)

The first PC run of PR 713's scenarios skipped almost everything: the test copies hold no save of the player's own. New bot word
`own-save <name>` (host; a plain manual save, name not starting with "Coop") and the four scenarios now write their save first:
`load-quicksave` and `load-autosave` with `game-save quick|auto`, `load-manual-plain` with `own-save`, `load-older-save` with two
`own-save` (the clock moved between). `load-combat-save` and `load-varnhold-save` still need a hand-made save and skip without one.
Not run in the game.
