# Sync fuzzer (game-free)

`tests/FuzzTest.cs` runs the real `Session` code of a host and one or two players in one process, on fake games and
an in-memory network, on one simulated clock. A seed makes a random schedule of what the players do and what the
network does; after it the network heals, nobody acts, and a set of rules ("oracles") is checked. A failing seed is
shrunk to the fewest steps that still break the same rule and printed as readable steps. No game, no ports, no
threads: a run of about four simulated minutes takes some 60 ms. The method follows the coop-anything playbook page
`playbook/fuzzing-coop-sync.md`; the code is this repository's own.

## What a run does

- **Copies:** a host and 1 or 2 players (odd seeds 2 players, even seeds 1, unless `COOP_FUZZ_PLAYERS` says).
  Each is a `Session` on a `FuzzGame` (a `RepairFakeGame` with save and loading screens on the fuzz clock, travel
  that players follow, a catch-up that copies the whole world, and orders that change per-character sums in the
  state check). The set of orders a world holds is part of the world: it is saved, loaded and copied by a catch-up.
- **Network:** every link is the suite's `LagTransport` (latency, jitter, loss as resends) over an in-memory hub.
  `LagTransport` keeps the real transports' order on each connection: once sent, no reliable message overtakes an
  earlier one, from either lane (#345; before that fix the fuzzer had its own ordering layer on top). Duplicates are not injected: both real transports deliver a
  reliable message exactly once. What the real network can do is drop or reorder an unreliable message, so one step
  marks snapshots unreliable for the rest of the run.
- **Steps** (15 to 45, a few seconds apart): orders for own and other players' characters, the host giving a
  character to someone, pauses from any copy, host saves, now and then the host's game making its own quicksave
  (#361; drawn apart, so a seed's other steps are as before), host loads its newest save, a player asking for the host's
  save, host area changes, story changes, an immediate state check, a player's cable pull (the player reconnects by
  itself), the host closing a player's connection, a new lag/jitter/loss profile, snapshots made unreliable.
- **Heal:** perfect links (50 ms, no jitter, no loss), 150 s with nobody acting, then a 60 s quiet window.

## The oracles

| Name | Rule |
|---|---|
| `converge` | After the heal and again after the quiet window: every player is in the session, in the host's area, paused as the host is, and its state-check values equal the host's. |
| `twice` | No copy applies an order its world already holds (also after a load or a catch-up brought it in). |
| `stale` | No player applies a snapshot older than one it applied (judged from 1 s after a Welcome: the session resets its check there, and an unreliable snapshot can overtake the Welcome of a new connection); the host runs no player order given before the host's own load. |
| `echo` | No player is sent back an order it gave itself. |
| `settle` | During the quiet window no resync, catch-up, repair, save, load, rejoin or differing state check. |
| `quiet` | During the quiet window no orders, saves, resyncs, repair or recover messages on the wire (keep-alives, snapshots, inventory and state checks only). |
| `refusal` | Every refusal delivered to a player is counted by it; every order that reached the host was run there, or its player was told (within the refusal limits), or its link went. |

Crowd runs (below) add four more:

| Name | Rule |
|---|---|
| `onesided` | After the heal and after the quiet window: every living unit the host has in its area is on each player's copy (same id, or paired), and no player has a living unit the host has not. |
| `pairs` | Each host unit stands for exactly one local unit, of the same blueprint, dead or alive and of the faction as on the host. |
| `savecap` | No player used all of its loads of the host's save for one-sided units (`Session.MaxOneSidedSaves`, 2 a session) in one scene; and a player that made every unit itself (missed no wave or summon, no host-only wave, no load on either side, no reconnect) spent none: pairing alone must do there. |
| `traffic` | Snapshot bytes a second delivered to each player stay under `FuzzWorld.SnapBudget(units)`: 4 snapshots a second with a quarter more, each at most 120 bytes plus 140 per unit. Checked in the quiet window (the host's units at the end) and over the whole run (the most units one snapshot carried). |

A known bug may be counted as `KNOWN` in the coverage line instead of failing the run, with `COOP_FUZZ_STRICT=1` failing
on it instead; when the bug is fixed, remove that exception so the rule is checked again. #344, an order reaching the
host during its own loading screen, was the first; it is fixed and checked normally. Today there is one, in crowd
runs: **#389**, a `onesided` failure naming a unit of a host-only wave (ids starting with `o`) in a run where a player
missed units. One host-only wave is mended by a load of the host's save; a second miss in the same scene cannot be
(the next such load is allowed 600 s later), so its units stay invisible on the player's copy.

## Crowds and spawn waves (round 20)

A crowd run (`COOP_FUZZ_CROWD=1`; 10 fixed seeds in the suite) is a normal run plus non-party units:

- **Crowd at the start:** each area has its own units, placed in the scene and so with the same ids on every copy
  (Oleg 20 to 120, Woods and Fort 0 to 40, from the seed). Ids, blueprint and faction guids have the game's lengths
  (36 and 32 characters), so snapshot sizes are close to real ones.
- **Spawn waves** (2 to 5 a run, 5 to 30 units each, at most 150 units in the area): a level script fires on every
  copy in the host's area that is not loading (a copy that is saving makes them after its save). Each copy makes the
  units with its own ids, a player's 0.1 to 1.5 s after the host's; a unit made while paused or loading enters on a
  later running tick (as `Spawnwatch` describes the game). A player's copy pairs them with the host's units by
  blueprint when a snapshot names them, as `GameBridge.PairSummons` does (without positions: the first free unit of
  that blueprint). A copy that is loading or in another area when the wave comes misses it; only a load of the
  host's save brings those units (the catch-up applies the host's units like a snapshot but makes no unit, as
  GameBridge's does).
- **Host-only waves** (one wave in six): the trigger fires on the host only, as #386, #387, #388 describe for health
  triggers, random branches and host-only object lists. Today only a load of the host's save mends them (#389).
- **Deaths and faction changes** on the host (1 to 12 units, 1 to 8 units); the players take them from snapshots.
- **Summons** by any copy: each copy makes its own, with its own id and its own run-out time (up to 0.5 s apart).
- **Mid-wave trouble:** after half the waves a player asks for the host's save or loses its link within 2.5 s; in a
  third of the runs the last player joins only mid-scene (it waits at the main menu with the scene's start and joins
  at a random time between 5 and 60 s).
- **The state check:** every copy reports `units.crowd` (living units by faction, dead units). A player with a fresh
  snapshot counts it over the host's units as `GameBridge.Audit` counts `units.dead` and `units.inCombat`: each unit
  as it is here when this copy has it, as the host has it when not, and units only this copy has not at all. So a
  missing or extra unit differs only in `units.oneSided`, which a player reports from the real `Onesided` rule over
  its last snapshot, as `GameBridge.OnesidedKeys` does. (The first version counted this copy's own units; that made
  a missed wave differ in `units.crowd` too, which the game's keys do not, and led to #402, since withdrawn.) So a
  lasting difference goes the session's own way: catch-up, then the host's save as the last resort.
- **The heal unpauses the host** (10 s into it, once a pause on its way has arrived) in crowd runs: a one-sided unit is counted only while the game runs (#194), so a
  scene left paused would never be mended. The heal is also longer (300 s, `FuzzWorld.CrowdHealSeconds`): when a
  catch-up was spent shortly before `units.oneSided` is counted, the next one waits
  `Session.AutoCatchUpGapSeconds` (120 s) before the host's save is asked for.

Typical figures: a crowd run takes about 0.5 s (its heal is 300 s, `CrowdHealSeconds`, see below); with 150 units a player gets about 75 KB of snapshots a second
(about 120 bytes a unit at 4 snapshots a second). The coverage line adds waves, units spawned, waves missed by a
player, units killed, faction changes, summons, units paired, one-sided saves, players joining mid-scene and the
largest snapshot traffic seen.

Self-checks in the suite, on a fixed schedule of two waves of 20 units a minute apart with one player (which passes
as it is): a planted `no-pairing` bug (a player's copy pairs nothing) must fail `onesided` (the first wave is mended
by a load of the host's save, the second cannot be: the next such load is allowed only 600 s later), and a planted
`snap-bloat` bug (every unit carries four buffs nobody asked for, about 150 bytes more) must fail `traffic`.

Two harness rules found on the first long run: a link cut before a player's first Welcome is skipped (the session
then stops by design, "the host closed the connection before letting this player in", and the player presses Join
again); and a copy that is saving still makes a wave's units (after the save), since a save only delays the game.

Things the fake does not model: positions (pairing by distance), units leaving an area alive, a host script whose
outcome differs between copies, corpses being cleared. Whether a copy that loads the host's save mid-wave makes the
wave again after the load is not known for the game; the fake says it does not.

## Running it

In the suite (`tools/test.sh`), `FuzzTest.Run()` runs 100 fixed seeds (a few seconds), 10 crowd
seeds (about 5 s), two crowd self-checks (above) and a self-check: a planted bug (`COOP_FUZZ_MUTANT=apply-twice`: a player's copy runs a relayed order twice) must be caught
by the `twice` oracle and shrunk to at most 3 steps.

Long runs and replays use environment variables (on the full suite, or on a build whose `Main` calls only
`FuzzTest.Run()`):

    COOP_FUZZ_RUNS=5000 COOP_FUZZ_SEED=1000 mono test.exe          # seeds 1000..5999
    COOP_FUZZ_PLAYERS=2                                            # always 2 players (1 or 2; default alternates)
    COOP_FUZZ_SEED=127 COOP_FUZZ_RUNS=1 COOP_FUZZ_KEEP=3,17        # replay a shrunk reproduction exactly
    COOP_FUZZ_MUTANT=apply-twice                                   # the planted bug, to see the fuzzer fail
    COOP_FUZZ_STRICT=1                                             # known bugs fail instead of being counted
    COOP_FUZZ_CROWD=1                                              # crowd runs (spawn waves, deaths, summons, late joins)
    COOP_FUZZ_TRACE=1                                              # with a failure: print the shrunk run's steps and every copy's log
    COOP_FUZZ_HEAL=150                                             # heal seconds (default 150; 300 in crowd runs)

    COOP_FUZZ_LONG=1                                               # long sessions: 150-400 steps with bursts (below)
    COOP_FUZZ_SNAPDELTA=1                                          # snapshot deltas on, as in the game (the suite pins them off)

## Soak runs (tools/fuzz-soak.sh, 2026-12-08)

For spare cloud or PC time: `tools/fuzz-soak.sh [minutes] [shards] [modes]` runs campaigns in parallel shards (one
mono process each, no ports) until the budget is spent, rotating through modes, and writes
`local/fuzz-soak/<time>/summary.txt`: runs and failures per mode, failures per oracle, and every seed's replay line
(the full printout of each failing chunk is beside it as `fail-<mode>-<seed>.txt`). Modes: `p<N>` plain with N
players, `crowd<N>`, `long<N>` (`COOP_FUZZ_LONG=1`), `delta<N>` (`COOP_FUZZ_SNAPDELTA=1`), `longdelta<N>`,
`longcrowd<N>`, `crowddelta<N>`, and the internet modes below (`net<N>`, ...). `COOP_SOAK_SEED` sets the first seed (shard k starts at seed + k x 10,000,000), `COOP_SOAK_CHUNK`
the seeds per process (default 200; 40 keeps the modes turning over). The soak copies test.exe first, so a rebuild
while it runs changes nothing. Example: `COOP_SOAK_CHUNK=40 tools/fuzz-soak.sh 120 4 long4,longdelta4,crowd4,p4`.

A long run (`COOP_FUZZ_LONG=1`) has 150 to 400 steps (some 10 to 25 simulated minutes) and, from a random stream of
its own so the other steps of a seed stay as they were, one burst in six steps: every copy orders at once (one
character for all, or each their own pick); every player's link goes at once (cut, or closed by the host); every copy
presses pause in the same frame; the host gives a character away while its owner and another player order it; the
host travels or loads while players ask for its save; the host saves while every player orders and one loses its
link; a player leaves on purpose and presses Rejoin 1 to 40 s later (a player still away when the schedule ends
presses it at the start of the heal). Typical cost with 4 players: about 1 s a run (plain about 0.2 s, crowd about
2.5 s).

Oracle `owners` (all runs): after the heal and after the quiet window every player's `OwnerOf` and `HomeOf` of each
party member equal the host's. It found the harness's own gap first: FakeGame's party has three members, so the
characters given to P3 and P4 were no party members and those players could not order them; `FuzzGame.GetParty` now
has all five.

A failure prints the seed, the first broken rule, the shrunk steps and the exact replay line, for example (#344,
before its fix):

    [fuzz] seed 78 (1 player(s)): refusal: order 1002 from P1 reached the host at 18.95; it was not run there and P1 was not told
    [fuzz] shrunk from 30 to 2 step(s) (...):
    [fuzz]   t=16.98 host goes to area Woods
    [fuzz]   t=18.35 P1 orders u-amiri
    [fuzz] replay: COOP_FUZZ_SEED=78 COOP_FUZZ_RUNS=1 COOP_FUZZ_PLAYERS=1 COOP_FUZZ_STRICT=1 COOP_FUZZ_KEEP=5,7

The coverage line (`info [fuzz] coverage: ...`) counts what the runs caused (orders run, refusals, loads, catch-ups,
reconnects, snapshots dropped as out of order, story repairs, holds while saving). A counter at 0 means that defence was never tried.

## Internet runs (COOP_FUZZ_NET, 2026-12-08)

The classic runs sit on 50 ms links that heal to perfect before the oracles. Internet runs keep a real home line under
every copy for the whole run, the heal and the quiet window included: `COOP_FUZZ_NET=<profile>` (one of
`NetProfile.All`: `good-wifi`, `bad-link`, `far-flaky`) or `mixed` (host on good-wifi, player i on profile i-1 in
turn). On top of the classic steps:

- **Shared upload.** The host's `LagTransport` has `SharedUplink` on: one upload for all players (connections take
  turns, up to one 32 KB slice each, priority before bulk within a connection). A save to one player takes its share
  from the others' snapshots, as on a real home line; per-connection links gave a 4-player host four times its upload.
- **Saves of a real size.** Each co-op save carries `COOP_FUZZ_SAVEKB` of padding (default 1024 KB in internet runs;
  4096 or more reaches the save worker's path, which runs on real time and is waited for each frame as in `LifeRig`).
- **Stalls.** 1 to 4 steps of `stall` (0.5 to 6 s, the host's line or a player's): everything sent meanwhile arrives at
  its end, in order. `far-flaky` also stalls by itself (about 2 s every 40 s).
- **Heal** goes back to each copy's profile, not to a perfect link.

Soak modes: `net<N>` (mixed), `netbad<N>`, `netfar<N>`, `netcrowd<N>`, `netlong<N>`, `netdelta<N>`. The suite runs 10
fixed seeds with 4 players on `mixed`. `NetprofileTest` adds a scripted 4-player run per profile: three players play
while a fourth joins late into a 4 MB save, with the longest snapshot gap of the three playing players checked.

First soaks (2026-12-08, before and after switch `resyncaskers`): 3,650 seeds over seven internet modes with 1 MB saves,
0 failing. The scripted 4-player run found that one player's resync ask sent the save to all four players: on
bad-link (256 KB/s shared) the 4 MB save took 64 s to everyone, the three in-step players sat through a load, and their
own moves made during the transfer were undone, so all four asked again (a second minute). Since `resyncaskers` the
save goes to who asked.

## The fuzzer fails when the session is broken

Besides the in-suite self-check, three rules were broken on purpose in scratch copies of `src/Session.cs` (never
committed) and 100 seeds run on each:

| Planted bug | Caught by | Seeds failing | Shrunk to |
|---|---|---|---|
| a player's copy runs each relayed order twice (`ClientReceive`, `Command`) | `twice` | 88 of 100 | 1 step ("host orders u-main") |
| the host relays a player's order back to that player too (`HostReceive`, `Command`) | `echo` | 67 of 100 | 1 step ("P2 orders u-linzi") |
| the client applies snapshots without its order check (`SnapshotInOrder` result ignored) | `stale` | 15 of 100 | 4 steps (snapshots made unreliable, a slow link) |

## Limits

- It sees only the session layer and the fake game. It says nothing about the game's own code, the hooks, or the
  real Steam or TCP transports. Passing it is not a run in the game.
- Reproductions are exact for one build: a change to the session or the fuzzer can change what a seed does.
- Before trusting a new failure, check that it is not the harness (the fake game or the network doing something the
  real ones cannot). Do not loosen an oracle to make a seed pass.

## Host decisions (store level, #433)

`tests/DecisionsTest.cs` has its own fuzz case for the decision store of `src/Decisions.cs` (design
`docs/design/host-decisions.md`, section 3.6). Step 1 of the design runs it at the store level, not through Sessions:
a host (`DecisionHost`) and one joined copy (`DecisionStore`) walk the same script of events over an in-order link
with latency. Each run has 1 to 6 subjects (scripted picks that cannot wait, pit saves that may wait 3 s), host
bursts of 1 to 25 decisions in one frame (the #429 case), a byte budget that turns late items into skips, a joined
copy that runs up to 40 events behind or 5 ahead, link cuts (the items on the way are lost), saves sent for loading,
the host's own loads, and in two runs of three a little drift (an event that runs on one copy only).

Oracles: `paired` (every host value used is the one for the same run), `nolate` (a value is never used for a run
after this copy rolled its own for its run), `noshift` (after drift is mended by a load, pairing is exact again),
`ledger` (sent = used + late + skipped + expired + evicted + stale + waiting + lost on the link), `bounded` (the
store never holds more than its cap, and a full store drops the result furthest ahead), `waitcap` (no event is
held longer than its wait). Planted bugs that must be caught: `decide_fifo`, `decide_evict_oldest`,
`decide_late_reused` (also mutation twins for `tools/mutants`).

    COOP_FUZZ_DECIDE=1 COOP_FUZZ_RUNS=2000 COOP_FUZZ_SEED=1 mono test.exe
    COOP_FUZZ_DECIDE=1 COOP_FUZZ_MUTANT=decide_fifo                # must fail

Not modelled yet: a second joined copy, the session's Welcome, holds during saves and reconnects (step 2 puts the
store on the wire).
