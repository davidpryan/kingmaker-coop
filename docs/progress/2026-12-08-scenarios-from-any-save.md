# 2026-12-08 held-switch and lootwin run from any save

The PC's runs of PR 715 showed that held-switch and lootwin both assumed a party position the mansion save does not have:
at the save spot zone 0 is inactive, and the chest is 31 m away, so the loot window opened only after the scenario's fixed `wait 6`.

- `mid-zone-go` and `mid-zone-in` now take `active` in place of an index: the first active script zone in the area,
  or `skip:` when none is active. held-switch uses it.
- `lootwin-window open` fails while no loot window is open (plain `lootwin-window` still answers ok), so lootwin now
  does `retry 40 C lootwin-window open` after `loot-chest` and waits for the walk instead of a fixed time.
- The zone pick is a loop, not `FindIndex` with a lambda, so coretypes stays ok.

Ran: `tools/test-quiet.sh` whole suite, 7794 ok, 0 failed; `tools/build-mcs.sh` with `coretypes: ok`.
Not run in the game yet: the PC thread reruns held-switch, lootwin, cutscene and camp-ask once this merges.
