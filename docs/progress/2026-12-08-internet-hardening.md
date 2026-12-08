## 2026-12-08 — Internet hardening: shared host upload, line stalls, 4 players on home internet

Round type: hardening (cloud, game-free). Goal: show how 4 players hold up on real home internet (50-250 ms, 1-5 %
loss) instead of the one LAN measurement, and fix what breaks.

**Simulator (`src/Net/Transport.cs`).**
- Shared host upload: PR 770 (risk C7) landed `SharedUploadBytesPerSecond` the same day; this PR's own version was
  dropped in the merge and `LagTransport.ShareUpload()` / `NetProfile.Wrap(..., sharedUplink: true)` / the lag.txt word
  `shared` now turn a profile's per-connection upload into C7's shared one. Before, each connection had the whole limit,
  so a 4-player host had four times its real upload.
- `LagTransport.Stall(seconds)` and `StallEverySeconds`/`StallSeconds`: the line stops (wifi hiccup); what was in flight
  or sent meanwhile arrives at the end, in order. Own random stream, so seeded loss rolls are unchanged.
- Third profile `far-flaky`: 250 +/- 80 ms one way, 2 % loss per Steam packet, 512 KB/s up, a ~2 s stall every ~40 s.
- `LagSettings` parses `autotest/lag.txt`: as before, plus the words `shared` and `stall <every_s> <len_s>`. A `lag.txt` in
  a copy's own mod folder wins over the autotest one, so each copy of a table (one shared autotest folder) can have its
  own line (`docs/test-tables.md`, "Internet conditions on a table").

**Fuzzer (`tests/FuzzTest.cs`).** `COOP_FUZZ_NET=<profile>|mixed`: every copy on a profile for the whole run (the heal
goes back to the profile, not to a perfect link), shared host upload, 1 MB saves (`COOP_FUZZ_SAVEKB`), 1-4 stall
steps. The save worker is now waited for each tick, as in LifeRig (a save of 2 MB or more otherwise "took" a minute of
simulated time). Soak modes `net`, `netbad`, `netfar`, `netcrowd`, `netlong`, `netdelta`. Suite: 10 fixed 4-player seeds
on `mixed`.

**Network tier (`tests/NetprofileTest.cs`).** Uplink and stall checks on the simulator, and per profile a scripted
4-player run: three players play while a fourth joins late into a 4 MB save; every fuzz oracle, only the late player
loads, and the longest snapshot gap of the three playing players stays under a bound made from the profile
(good-wifi 0.6 s, bad-link 1.1 s, far-flaky 3.3 s with its stalls).

**Found and fixed: one player's resync ask sent the save to every player** (a 2-player-era rule: "a client thinks it
has drifted: send everyone a fresh save"). On bad-link with 4 players and a 4 MB save: 64 s on the shared upload, the
three in-step players sat through a loading screen, their own moves made during the transfer were undone by the load,
and all four asked again (a second round; the run also broke the `quiet` oracle). New switch `resyncaskers` (host, on):
the save goes to the players who asked, plus anyone joining or waiting for one, plus any player whose sync light is red
(a key differing in two checks in a row; a copy that loads by hand never asks, and LoopbackTest's opt-out check caught
that on the first full run; a plain "diff" is often a value still on its way and is not enough); asks from players who also differ land in the same settle window (state checks reach everyone at once) or
while the save is written. Saves for a story change
the host saw, travel, or a loaded save still go to everyone. After: loads 0/0/0/2 instead of 2/2/2/2, all oracles hold.

**Soaks (fake game only).** 15 min, 4 shards, 1 MB saves, before the fix: 4,550 seeds over net3, net4, netbad4, netcrowd4,
netdelta4, netfar4, netlong4, 0 failing. A second soak with 4 MB saves (`COOP_FUZZ_SAVEKB=4096`, the save worker's path) on the fixed build, 12 min, 3 shards: 960 seeds over net4, netbad4, netfar4, netcrowd4, netlong4, 0 failing.

**Runs.** Whole suite (`tools/test-quiet.sh`) on the branch merged with main (after PR 770): 8749 ok, 0 failed; earlier, before PR 770: 8109 ok, 0 failed (the run before the opt-out fix: 8108 ok, 1 failed, LoopbackTest "a client can opt out of automatic loading"). Real build against the game's
dlls (`tools/build-mcs.sh`, project files' gamelibs): `coretypes: ok`.

**Seen on far-flaky (not fixed, noted).** With 2-3 s stalls a player's own orders can stay unconfirmed by the host
across two state checks, and the fuzzer's `story.held` key (orders a world holds) then asks for a save by itself. In the
game, story keys change on the host first, so this is mostly the harness; the scripted check counts such a load as the
player's own ask.

**What it does not show.** Nothing here ran in the game. The real Steam transport's behaviour under loss is modelled,
not measured. Next: a PC run with `lag.txt` on each copy (host `far-flaky shared`, players `bad-link` / `good-wifi`)
and 4 copies, to see the in-game numbers (frame cost, snapshot gaps, join time) under it.
