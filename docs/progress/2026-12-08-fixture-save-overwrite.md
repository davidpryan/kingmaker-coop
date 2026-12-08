# 2026-12-08 fixture-save overwrites

PC: five rebuilt fixtures were saved as "Coop fixture <tag> 1" because the old save of the same name was in the folder; loading `<tag>`
would have given the old one. `fixture-save` now deletes an earlier save of that exact name (the game's own `DeleteSave`) before it
creates the new one. The eleven build recipes that go to an area but had no `fixture-dialog-close` before their save now have it
(wildcards-taldor was refused in game mode Dialog). Not run in the game.
