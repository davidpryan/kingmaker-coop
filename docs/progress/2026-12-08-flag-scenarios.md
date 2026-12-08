## 2026-12-08 — flag scenarios for four partly covered risks (romance cutoffs, DLC flag, Nyrissa branch, Lantern King reveal)

`romance-cutoff`, `dlc-flag-guest`, `nyrissa-branch-flags`, `lantern-phase-flags`: the host sets the row's story flags (real names from the game's blueprint list) with
`set-flag`, the joined copy's `get-flag` must show the same value (`expect-same =`). They test only that story flags reach the joined copy, which the owner saw work in
2026-11; the fights, the four phases and the cutoff scene logic still need fixtures or new hooks. WRITTEN, NOT RUN in the game. Whole suite run before commit.
