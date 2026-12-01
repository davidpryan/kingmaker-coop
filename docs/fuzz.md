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
  `FuzzOrder` keeps the real transports' order on top of it (nothing overtakes an earlier priority message, and bulk
  data never overtakes earlier bulk data); `LagTransport` alone lets a later bulk message overtake an earlier priority
  one under jitter, which neither TCP nor Steam can do (#345). Duplicates are not injected: both real transports deliver a
  reliable message exactly once. What the real network can do is drop or reorder an unreliable message, so one step
  marks snapshots unreliable for the rest of the run.
- **Steps** (15 to 45, a few seconds apart): orders for own and other players' characters, the host giving a
  character to someone, pauses from any copy, host saves, host loads its newest save, a player asking for the host's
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

A known bug may be counted as `KNOWN` in the coverage line instead of failing the run, with `COOP_FUZZ_STRICT=1` failing
on it instead; when the bug is fixed, remove that exception so the rule is checked again. Today there is none (#344, an
order reaching the host during its own loading screen, was the first; it is fixed and checked normally).

## Running it

In the suite (the test command in `AGENTS.md`), `FuzzTest.Run()` runs 100 fixed seeds (a few seconds) and a
self-check: a planted bug (`COOP_FUZZ_MUTANT=apply-twice`: a player's copy runs a relayed order twice) must be caught
by the `twice` oracle and shrunk to at most 3 steps.

Long runs and replays use environment variables (on the full suite, or on a build whose `Main` calls only
`FuzzTest.Run()`):

    COOP_FUZZ_RUNS=5000 COOP_FUZZ_SEED=1000 mono test.exe          # seeds 1000..5999
    COOP_FUZZ_PLAYERS=2                                            # always 2 players (1 or 2; default alternates)
    COOP_FUZZ_SEED=127 COOP_FUZZ_RUNS=1 COOP_FUZZ_KEEP=3,17        # replay a shrunk reproduction exactly
    COOP_FUZZ_MUTANT=apply-twice                                   # the planted bug, to see the fuzzer fail
    COOP_FUZZ_STRICT=1                                             # known bugs fail instead of being counted

A failure prints the seed, the first broken rule, the shrunk steps and the exact replay line, for example (#344,
before its fix):

    [fuzz] seed 78 (1 player(s)): refusal: order 1002 from P1 reached the host at 18.95; it was not run there and P1 was not told
    [fuzz] shrunk from 30 to 2 step(s) (...):
    [fuzz]   t=16.98 host goes to area Woods
    [fuzz]   t=18.35 P1 orders u-amiri
    [fuzz] replay: COOP_FUZZ_SEED=78 COOP_FUZZ_RUNS=1 COOP_FUZZ_PLAYERS=1 COOP_FUZZ_STRICT=1 COOP_FUZZ_KEEP=5,7

The coverage line (`info [fuzz] coverage: ...`) counts what the runs caused (orders run, refusals, loads, catch-ups,
reconnects, snapshots dropped as out of order, story repairs, holds while saving, messages held to keep the
transport's order). A counter at 0 means that defence was never tried.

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
