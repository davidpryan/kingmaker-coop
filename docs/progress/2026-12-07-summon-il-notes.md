## 2026-12-07 — dead-summon question: IL read (summons are in the character lists), cause of the host/joined difference still open

Read the IL of `Player`, `RuleSummonUnit`, `EntityDestructionController`, `UnitEntityView.HandleDeath` (details in NOTES.md, "Read from the IL ... summons").
A summon is spawned into its summoner's entity state and `UpdateCharacterLists` takes every unit of the cross-scene state, so a real summon is probably
in `ControllableCharacters`/`AllCharacters` (not as #445 guessed), and only `Destroy()` takes a dead one out; its callers depend on the view being visible
or on buff data. Whether the host keeps a normally killed summon is therefore possible but NOT shown; `summon-death` decides it. No fix written.
`tools/build-mcs.sh` against the real libraries (main at this point) ended `coretypes: ok`, so the Botsummon part compiles.

