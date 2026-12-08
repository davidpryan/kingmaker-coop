## 2026-12-08 — run G (Windows): the game keeps dead summons in the character lists on both copies; `protect all` and `summon-lists` made to cope

`H protect all` failed in `summon-death` ("put on 1 of 8 party member(s); protected 7") and in `roundsave` ("2 of 9"). `summon-death` showed why:
`summon-lists` answered `ctl8-all8 summon in-ctl,in-all,dead` on BOTH copies before the scenario's own summon (7 members and a dead summon left by an earlier
scenario), `ctl9-all9` after the summon and after its death, and every `expect-same lists` passed. [run] So the game itself keeps a dead summon in
`ControllableCharacters`/`AllCharacters` on both copies (the IL reading in NOTES.md said only `Destroy()` removes one, and nothing calls it): there is no host/joined
desync in this run, and run F's difference (host kept it, joined copy dropped it) did not repeat. Not reproduced, so not fixed.
Changes: `protect all` leaves a dead unit out and names it ("left out, dead but still in the controllable list") and names any living unit that got no buff
("NOT protected"); `summon-lists` reports the newest summon of the member, living ones first, not the first one found. Compiled against the real 2.1.7b libraries
(`coretypes: ok`); the new lines have not run in the game.
Open: other code that walks `ControllableCharacters` counts dead summons (levels, party digests, owner checks); run F's 11-against-10 level difference is the one
symptom seen, once.
