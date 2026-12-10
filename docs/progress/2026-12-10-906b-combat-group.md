## 2026-12-10 — Run 906b group G1 (combat/sync): six failures sorted; state hash rounds wait, bot ends a held EscMode, three scenario faults with lint rules

The six G1 failures of the 80-scenario rerun (run folder `rerun886/failed906b`, build r906 = main ~fa5554b), each first
checked against "turn-based combat left on" (fixed for later runs by #924):

| Scenario | Cause | What changed |
|---|---|---|
| roundsave (x009) | **TB on**: the fight went turn-based and waited for Linzi's turn (turn 4, round 0), so Amiri's queued Hold Person never ran (0 buffs) | nothing: rerun after #924 |
| reports (x009) | **mod bug**, not TB: "statehash-now" began rounds 1-3 on the host within 0.4 s; the joined copy was still hashing round 1 when round 2 began and **dropped** it, so "player" never had a result (same failure in q886x015) | `src/Shbegins.cs`: a round that begins while one runs waits (at most 4, oldest dropped and counted) and starts when that one is done; cancel takes a waiting one out. Triage label `statehash-round-dropped` |
| tb-surprise-round (x010) | **bot/game**: TB is wanted here. After the bot closed the turn-based tutorial, the joined copy sat in **EscMode with no tutorial window and no Esc menu** for the rest of the chunk ("Pe.. is in the Esc menu"; its RNG lines "[EscMode/combat/tb]"). Nothing ticks there, so the host's kill never applied ("units.dead host=1 here=0"), and timed-buff-clock, turns, twins-switch and ch1-fort-checks could not start. Also seen in roundsave's chunk. | `src/Escwatch.cs` + `GameBridge.Bottutorial.cs`: while the bot runs, EscMode held 2 s with no tutorial window and no window the bot opened is ended as "esc-close" does, with a log line. [IL] HandleOpenDescription starts EscMode before ShowWindow (which returns early on data without pages) and CloseWindow stops it only for windows opened to close by Esc; which path left it on is GUESSED (the joined copy re-locks TBMStarted when it copies the host's flags, so the tutorial can show a second time) |
| ch7-curse-aura (x012) | **scenario fault**: planned on the ch6-cursed-king fixture (CapitalSquare). [IL] `UnitEntityData.IsDirectlyControllable` is true in a capital area only for the main character, so "C attack {mine}" (Valerie) was the game AI's ("control lost") and cancelled on the joined copy; no fight began there at all | header no longer names that fixture (planner now: ch1-olegs); `C need controllable {mine}` guards the fight (new bot word `need controllable <member>`, SKIP when the member takes no orders). Lint rule `capital-orders` (also caught ch7-curse-deadline-4's three "Cn move": now `may-cancel`) |
| ch1-stag-lord-wine, ch1-thylacine-fork (x011) | **scenario fault**: "ids-expect-same 1" counts only host summons (bot spawn, summon spells); the owlbear answer made no unit and the thylacines are encounter units rebuilt on the joined copy | both now compare "mid-state" and "expect-same hostile" (thylacine also "expect-min hostile 1 both"). Lint rule `ids-no-summon` |

Found on the way (not fixed here, reported): the summary of run 906b lists timed-buff-clock, turns, twins-switch and
ch1-fort-checks as PASS although each "cannot start" (q906b010.out: "1 failed, N skipped"); they need a rerun too.

Checks: whole suite (tools/test-quiet.sh): 9525 ok, 0 failed, 247 suites; real build against /mnt/project-files/gamelibs with coretypes ok;
preflight on the 4 changed scenarios (0 findings) and --static; scenariolint selftest 29 cases and all 534 files clean;
triage selftest 82 ok. Nothing here has run in the game.

Rerun: tb-surprise-round, roundsave, reports, ch7-curse-aura, ch1-stag-lord-wine, ch1-thylacine-fork, plus
timed-buff-clock, turns, twins-switch, ch1-fort-checks (could not start in x010), and ch7-curse-deadline-4 (changed).
