# 2026-12-08: DLC fixtures load, preset builds save, twins join the party

PC run of the Varnhold's Lot and Wildcards scenarios (branch of PR 784) showed four faults; fixed here:

- `fixture-load` skipped every fixture with a `-` in its tag: the game writes the file name with `-` as `_`
  (`SaveManager.PrepareSave`, read in its code). `Fixture.FileTag` reads both spellings; `FixtureTest` covers the game's
  own names (`Manual_7_Coop_fixture_varnhold_lot.zks`) and a shorter tag never taking a longer tag's file.
- `build-varnhold-lot` and `build-wildcards-taldor`: `fixture-dialog-close` before the save (refused in Dialog mode).
- `build-varnhold-lot` / `check-varnhold-lot`: no Maegar Varn or Cephal check (the preset party is the pregen alone).
- `twins-link`: makes room in a full party and puts Kalikke in it, fails if neither twin is in the party;
  `twins-switch` and `n-twins-switch` check `party-has Kalikke` on the joined copies.

Not mine: `ch3-capital` (C not in the host's area, then GameOver at the save).

Ran: `tools/test-quiet.sh` full suite (see the commit), `tools/build-mcs.sh` against the 2.1.7b dlls: `coretypes: ok`.
Nothing here has run in the game yet: requeued with the PC thread.
