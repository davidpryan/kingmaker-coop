## 2026-12-08 — own-save in combat left the host "writing" for ever (PC run on ce3c63d3)

`H own-save combatplain in-combat` set `_fixtureWriting` and called `Game.SaveGame` in a fight. The game refuses to save in
combat (`SaveManager.IsSaveAllowed`), its save routine returned without calling back, and the flag stayed set: every later
save or load of the run (fixture-save, backup-save, backup-load, own-save) failed with "a save is being written" or "still
loading or saving". That explains the 13 failures and most skips of the run (load-manual-plain and load-varnhold-save found no
save because their own-save never ran; load-quicksave and load-autosave failed only the final backup-load).
Fix: in-combat `own-save` asks `IsSaveAllowed()` first and answers "skip:" without touching any flag; a flag that never
called back is forgotten after 60 s; `load-save ... name <save>` loads one named save so load-combat-save skips cleanly when the
combat save was not made. In combat a real save is out of reach by the game's own rule, so that scenario will skip until a
combat save exists from another source. `load-varnhold-save` still needs a hand-made Varnhold save. Not run in the game.
Not touched: drop-hold-fight (not this thread's; its "no living enemy within 120 m" is the scenario's own).
