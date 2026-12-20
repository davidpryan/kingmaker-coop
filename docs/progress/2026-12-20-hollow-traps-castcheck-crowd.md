# 2026-12-20 - hollow and flaky scenarios read in the cloud: traps, castcheck, crowd-aoe fixed; vendor-buyers-4 guessed; hour-of-rage-late is the fixture

From the nightlies of 12-18 to 12-20 (PC queue history), no log lines (the nightly keeps none):
- **traps** (SKIPPED three nights, "no trap within 40 m"): it passed on 12-13 only because field-traps-go ran just before it in the chunk. It now backs up,
  goes to the bandit camp by the Thorn river, walks to 10 m short of the nearest armed trap (`find-traps go 10`), asks `needs trap 40`, runs its steps and
  loads the backup (as `vendor` does). Whether that area really holds an armed trap is from the field-trap-hunt run of 2026-11-30 (#206).
- **castcheck** (SKIPPED since 12-15, "Vyleen has no ability resource"): member 0 is the main character. It picks Amiri (rage), else Ekundayo, Valerie, any, as `{res}`.
- **crowd-aoe** (FAIL 12-18, 12-19, PASS 12-20: "living 11 vs 10"): the counts were read in a running fight. They are read paused now; the scenariolint
  known.txt entry `crowd-aoe:36 crowd-count-running` is gone.
- **vendor-buyers-4** (PASS-SKIPS 12-19, 12-20: no vendor within 300 m right after the walk): GUESS, not seen: the vendor is not loaded 8 s after the load on a table of
  four. The wait is 20 s. If it still skips, the log lines (`H people`) are the next thing to bring back.
- **hour-of-rage-late** (PASS-SKIPS every night): step 2's `kill-pool` over the wave groups finds no living member in the fixture. A fixture limit, not
  fixable in the scenario file; it needs a late save in which the groups still live (or a spawn of them). Open.

Ran: scenariolint 584 files 0 findings; datacheck on the four files 0 findings; preflight --changed (real game libraries) 4 scenarios 0 findings;
whole suite in the PR. Not run in the game: PC rerun queued after the merge.
