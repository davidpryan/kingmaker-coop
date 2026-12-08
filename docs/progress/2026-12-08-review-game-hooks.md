## 2026-12-08 — review of the game hooks merged on 2026-12-07; two small fixes

Reviewed the game-facing code of the ~50 merges of 2026-12-07 against the 2.1.7b libraries (Mono.Cecil, cloud):
`docs/reviews/2026-12-08-game-hooks.md`. Mechanical checks all pass (build, coretypes ok, 220/220 hooks and 71/71
lookups resolve, all 312 patch methods' parameters bind, GUIDs in the dump). Fixed: a zone's inside set on a joined copy
kept destroyed units for good (drift repair looked them up in `State.Units` only); the romance state-check key was
unguarded and walked every blueprint every 5 s; clickhost on a key-locked loot container now unlocks it and uses up the
key on the host as the game would (scenario `key-chest`, bot `keychest`). A suspected partywipe gap (scripted game
overs) was wrong on a second look at the IL. Left for a game run: whether clickhost engages often (Direct objects only).
Never run in the game.
