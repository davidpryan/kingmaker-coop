## 2026-12-08 — `protect all` named a dead summon as unprotected (run G, Windows)

`H protect all` failed in `summon-death` ("put on 1 of 8 party member(s); protected 7") and again in `roundsave` ("2 of 9"), and `summon-lists` on the host answered
`ctl9-all9 summon in-ctl,in-all,dead`: dead summons made earlier in the run (`owner-table`, `summon-owner`, killed by `cleanup`) stay in the host's
`ControllableCharacters`/`AllCharacters`, and a dead unit cannot carry the invulnerability buff. `protect all` now leaves a dead unit out and names it
("left out, dead but still in the controllable list"), and names any living unit that did not get the buff ("NOT protected"). Compiled against the real
2.1.7b libraries (`coretypes: ok`); not run in the game here.
NOT fixed, and not guessed: the lingering itself. The host keeps the dead summon; whether the joined copy keeps it too is in `summon-death`'s `expect-same lists`
step, whose result was not in the lines I was given. The game removes a dead summon only through `Destroy()` (see NOTES.md, summons and the character lists),
and the mod never calls it. A reaper (host destroys a dead summon of a party member once it is finally dead) would be the fix if the joined copy has dropped it.
