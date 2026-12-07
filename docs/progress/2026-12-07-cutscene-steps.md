## 2026-12-07 — cutscenes follow the host's steps (switch "scenesteps", game-data scan row 2)

Each copy played its own cutscene: random waits (`CommandDelay`, 6,120 uses), random animation loops, RandomTrack
gate picks and frame-dependent ends meant a `CommandAction` inside a scene ran at another moment, or on another branch,
on player 2's copy. New `src/Scenestep.cs` (game-free) + `src/Game/GameBridge.Scenestep.cs` + three hooks
(`TrackData.StartNextCommand`, `GateData.Activate`, `GateData.StopExtraTracksOnStart`, read from the 2.1.7b IL with
Mono.Cecil). The host sends each track's progress ("scene.step": its cutscene id, gate, track, activation, index, the
random value taken, "skipped"); `cutscene.start`/`end` now carry the host's entity id and whether it sends steps. A
joined copy pairs its cutscene with the host's (same id after the host's save, else oldest unmatched of the blueprint),
starts each command no earlier than the host's track got there, takes the host's random values, skips the tracks the
host's gate skipped (its own pick waits), ends tracks in the host's order, and plays on by itself with one log line
when the host never started it (10 s), finished it, sends no steps, or was silent 60 s outside a conversation.
Background cutscenes and repeating tracks are left alone. Bot: `cutscene-steps [synced|reset]`; scenario
`tests/scenarios/cutscene-steps.txt` (never run). Tests: ScenestepTest (70 checks); whole suite after merging main (up to #629) 6182 ok and 1 failed: `botrest: time-weather-leg: puts back what it changed with an 'always' line`, which fails on main the same way (main's `tests/scenarios/time-weather-leg.txt` from #609 has no `always` line); nothing of this change touches it.
Built in the cloud against the test copy's 2.1.7b dlls with `tools/build-mcs.sh`: compiles, `coretypes: ok`, hook files
regenerated from that build. Never run in the game.
