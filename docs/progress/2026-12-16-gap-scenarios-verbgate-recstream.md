## 2026-12-16 — Issue #1116 (part): scenarios for verbgate, recstream, resyncaskers, saveworker; lobbysearch and cloudskip placed

Coverage gap of #1116: these switches are on in every PC run, but no scenario set up the case each one is for. This step
adds one bot scenario each for four of them, places `lobbysearch` in the Steam scenario that already makes its case, and
lists `cloudskip` in `BotTest.NoScenarioYet` with the reason. (`dlgreplace`, `dialogfix` and `itemtrig` are a separate step.)

New scenarios (each with its `# features:` line; none has run in the game):
- `tests/scenarios/verbgate-refuse.txt` (`verbgate`): a joined copy asks about a toggle of the host's character; exactly one
  `toggles.set` is stopped at the host's gate and the asker gets the refusal line. A background `castfix.ask` is stopped
  once with no line on screen. A toggle of the asker's own character passes the gate.
- `tests/scenarios/recstream-gap.txt` (`recstream`, must match): a joined copy forgets the host's records it kept, then
  the host reassigns one member five times in a row. The copy's next delta names a frame it lacks, it asks (rec.key),
  and the host sends the whole set. After that the `party:` digest is the same on every copy. Not covered: a player
  more than 32 frames behind. Its acks would have to stop while the host makes 33 changes, and no bot step can do that
  because the host's steps wait for that copy. `RecordstreamTest` covers it without the game.
- `tests/scenarios/resync-askers-3.txt` (`resyncaskers`, `# players: 3`): C2 asks for a save while C1 walks its own
  character. The host's log must say `... to 1 player(s) of 2`, C2 must load one save and C1 none, and every copy must
  end in step. The host's `readysave` is switched off for the scenario (an `always` line puts it back): with it on,
  the kept ready save answers the ask without a handoff, and the rule under test never runs.
- `tests/scenarios/save-worker-big.txt` (`saveworker`, fixture `ch6-cursed-king`, about 2.4 MB): `H handoff` while C
  walks the main character. The host makes the parts on the save worker, and C stores the save on its worker and loads
  it. Both copies must end in step. `perf` is printed, but no frame-cost bound is checked because no bot word for one
  exists.
- `tests/scenarios/steam-lobby-recreate.txt`: `# features: lobbysearch` and `C feature-expect lobbysearch on` before the
  drop. This scenario already makes the switch's case (#327: re-created lobby, joiner not a friend, public search).
- `BotTest.NoScenarioYet`: `cloudskip`. It acts only on a real install's Steam Cloud replicator, and the test copies
  have the cloud off (`GameBridge.Cloudoff.cs`). Links #351, #352, #327.

New bot words, all game-free in `src/Botswitches.cs` and tested in `tests/BotswitchesTest.cs` with a host and two
joined copies over PartyHub:
- `verb-ask <topic> <member>` (joined copy): sends a request in the shape a copy with an out-of-date ownership table
  would send.
- `verb-gate [mark|<topic> <n>]` (host): requests stopped at the gate since the mark.
- `records [mark|<counter> <n>]`: counters since the mark. Host: sent, keyframes, asked, behind. Joined copy: taken,
  missing.
- `records-forget` (joined copy): calls `Session.BotForgetRecords`.
- `save-worker [mark|at-least <n>]`: host parts made / joined saves stored on the worker. Gives SKIP when the newest
  save sent was under 2 MB (new `Session.LastSaveSentBytes`).
- `save-loads [mark|at-most <n>|at-least <n>]` (joined copy): host saves loaded since the mark.

`RecordHost` now counts `AskedKeyframes` (after a rec.key) and `BehindKeyframes` (a base that aged out, within 30 s)
separately, with new checks in `tests/RecordstreamTest.cs`. No game member is called by the new code, so there is no
coretypes rule to add.

Sync bug found: none. The record-gap path heals as designed in the fake-game test (a delta from a base the copy lacks,
then rec.key, then a keyframe, then the tables match).

Checks run (cloud; nothing ran in the game):
- `python3 -I tools/scenariolint/lint.py`: 0 findings.
- `tools/preflight/run.sh --static`: 0 findings.
- `tools/preflight/run.sh /mnt/project-files/gamelibs --changed`: 0 findings.
- datacheck on each new or changed scenario: 0 findings.
- `fullsuite.py --budget HEAD --strict`: exit 0.
- Real build (`tools/build-mcs.sh` with the project's dlls): `coretypes: ok`.
- `COOP_TEST_PORT_OFFSET=9000 tools/test-quiet.sh --changed`: every suite ran (the Session.cs change pulls them all in),
  303 suites, 10681 ok, 0 failed.
- `tools/test-quiet.sh Bot`: 222 ok, 0 failed.
