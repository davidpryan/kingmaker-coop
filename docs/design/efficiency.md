# Design: a lighter mod (architecture-level cost cuts)

Status: proposal (2026-12-07). Stages 1 (`src/Cadence.cs`) and 2 (`src/Statetier.cs`, owner's OK 2026-12-07) are built
in the same pull request as this page; the later stages wait for the owner's OK, one at a time. Nothing here has run in the game. Numbers marked **[run C]** come from
game run C (branch `runs/runC`, two copies on one Mac, 127.0.0.1, every opt-in switch on); numbers marked **[read]**
are estimates from reading the code; **[fake]** are fake-game benchmarks in the suite.

This page is the architecture companion of `docs/research/speed.md` (the ranked micro-fixes, owned by the thread
"Cut the mod's per-frame cost", which also owns the decision on the `statehash` default). It does not repeat those
items; where a stage below would absorb one, it says so. For the ownership table, the keyed record stream and the
host-only controllers, see `docs/research/players-architecture.md` (thread "bigger redesigns for extra players"):
stage 7 here is meant to be built inside that stream, not beside it.

## 1. What run C measured

Run C is the first run with the ~120 former opt-ins really on (#552). Run B had most of them off.

| | run B host | run C host | run B client | run C client |
|---|---|---|---|---|
| mod ms/frame, soak average | 5.1 | 14.5 | 2.6 | 12.3 |
| worst in-play frame | 1.27 s (snapshot, collector) | 3.2 s (messages, collector) | 0.26 s | 2.7 s (messages, collector) |
| heap growth while the mod ran, 15 min | 0.63 GB | **2.55 GB** | 0.32 GB | **2.21 GB** |
| collector frames per 5 min (mod time in them) | — | 3-7 (2.8-8.7 s) | — | 1-6 (1.7-8.3 s) |
| sent / received | 67 MB sent | 14 MB sent | 63 MB recv | 14 MB recv |

Five-minute lines, host, run C (`coop-8824.log`): top parts per frame were `bridge.statehash` 3.7-17.4 ms,
`session.snapshot` 1.6-2.6, `session.messages` 0.5-2.5, `session.messages.game` 1.0-2.4, `bridge.notices` 0.5-1.3,
`session.belongings` up to 0.85, `session.digest` ~0.6. Bandwidth by type: `SaveChunk` 44-91% of what the host sent in
most windows, `Game` 63-68% in two. One statehash round on the area: 186 items, 8.7 MB of JSON, serialize 5.3 s +
normalize 4.9 s over 153 frames, longest item 1.5 s. Frame time of the game itself was ~117 ms (about 8 fps with two
copies on one Mac), so the mod's share went from ~4% to ~12%.

Three things stand out:

1. **The worst frames are the collector, not the mod's own code.** Every multi-second frame in the run C logs says
   "collector ran". Unity 2018's Mono uses the Boehm collector: not generational, stop-the-world, and its pause grows
   with the heap (500-880 MB here). So the lever on the worst frame is how much the mod allocates, which went up 4x
   from run B to run C. The meter puts the pause on whichever part was running, so "session.messages" being the
   worst part is mostly bad luck of timing.
2. **One report-only feature costs more than everything else together.** `statehash` serializes live game objects
   with the game's JSON settings, parses the text back, normalizes and hashes it, on the main thread, for every item
   of a section, on both copies, every 60 s. That is most of the average and, by its size (~9 MB of strings per area
   round plus the parse trees), likely most of the allocations.
3. **Saves dominate bandwidth and make the single worst frames around loads.** The save pipeline reads, hashes,
   rebuilds and writes whole files in one frame on both sides (`PartsPlan`, `SaveEnd`, `KeepPartsBase`).

## 2. Why: the shape of the code

Read from the code by four read-only sweeps (2026-12-07); `python3 tools/outline.py` finds each named part.

- **Per-frame polling, one hand-written timer per feature.** `GameBridge.Tick` calls about 70 part ticks every frame,
  each in its own try/catch, each with its own float timer or flag. About 25 are a single compare when idle; about 20
  do some work every frame with no interval (UI and mode reads, `TurnBasedSetting()` three times a frame, `AreaId`
  several times, small per-frame allocations such as `Keys.ToList()` and closures). Switch checks are not always
  first. Nothing stops two heavy steps from landing in the same frame, and nothing gives a step a budget except
  statehash (4 ms, checked only between whole items, so a 1.5 s item runs whole) and the message pump (50 ms).
- **The same collections are walked many times.** All area units: Prone and Mirror (0.25 s), Abil and Stealth (1 s),
  each with its own new lists and dictionaries and its own `HostId` per unit. The party: Door, Partywatch, Partyxp,
  WeaponSet, Castfix (and `CastcheckParty` from two more places), Itemstate. Items: Itemstate, Stash, Lootwin,
  HostIdent, each on its own timer.
- **Snapshots are rebuilt from scratch and round-tripped per player.** The host captures a new `UnitSnapshot` (with
  two lists) per unit 4 times a second; per player it diffs, encodes, decodes its own delta back and merges it into a
  new frame (`SnapdeltaHost.For`). The joined copy merges into another new frame, then `ApplySnapshot` builds a
  dictionary of every game unit each time.
- **Small messages are string dictionaries.** `Game` messages carry a topic string and a `Dictionary<string,string>`:
  `snap.ack` (4/s), `alive` (every 2 s per link) and `host.decide` (every frame while rolls are pending, 3-4 string
  entries per roll) are the hot ones. Each is a fresh dictionary, a fresh encode and a recorder entry.
- **Byte buffers are copied, never reused.** P2P receive copies a message up to four times (packet, partial,
  `ToArray`, deliver), TCP bulk three; every copy is a new array, large ones on the large-object heap. The recorder
  scans and hashes every message on the main thread.
- **Blanket report-only hooks.** The autonomy log puts a prefix on about 50 rule types' `OnTrigger`, on top of the
  real feature hooks (so damage, heal, attack, skill check run two patches each; `Dice.D` and `ActionList.Run` two to
  three). Cheap when inactive, but it is paid on every rule on a joined copy.
- **Only the TCP transport has worker threads, and they only move bytes.** Decode, handling, file IO, hashing and zip
  all run on the main thread.

## 3. Outside practice

The co-op playbook (`cranebeaker/coop-anything`, read at 836ec31) says retrofits are host-authoritative state sync
because the engine cannot be made deterministic (lockstep is ruled out here too: `docs/research/rng.md`), to add
interest management only when measured, and, for desync detection, to keep a **bucketed digest**: hash each
(key, value) entry and add it into 256 buckets, "one changed value changes exactly one bucket, and the digest can be
kept up to date one entry at a time ... so you never walk the whole world"; record it every few seconds; budget the
detector's overhead and test it (their recorder fails a test above 100 µs a frame). Its game pages add priority by
"priority × age" for snapshots that do not fit a budget (Far Cry), nearest-N interest (Shadow of Mordor), and reading
the game's own agent lists instead of scanning (Far Cry 2).

Established netcode practice agrees: deltas against the last acknowledged baseline (Quake 3, already done here),
priority accumulators for per-object rates (Gaffer on Games, "State synchronization"), dirty tracking instead of full
scans, a cheap continuous checksum with the heavy dump only after a mismatch (Factorio's desync reports work this
way), time-sliced budgets, and moving pure-byte work (compression, hashing, file IO) to worker threads while game
objects stay on the main thread. With Boehm, pooling buffers and snapshot objects is the standard answer to pauses.

## 4. Proposed changes, ranked

Gain is the expected effect on the run C figures; risk is the chance of a sync change or a crash; effort counts
rounds. Ranked by gain over (risk × effort).

| # | Change | Gain | Risk | Effort |
|---|---|---|---|---|
| A | Statehash in two tiers: cheap digest always, JSON only after a mismatch | very high: most of 4-17 ms/frame and most allocations | low (report only) | 1-2 rounds |
| B | Allocation pass: pools for snapshot objects and byte buffers, no LINQ or closures in per-frame paths | high: fewer collections, each 1-2 s | low-medium | 2 rounds |
| C | One planner for periodic work (`Cadence`): staggered lanes, switch as the gate, per-frame budget | medium: worst-frame smoothing, ~20 always-on ticks go idle | low | stage 1 done; 1-2 rounds for the bridge |
| D | Shared views: one unit walk per 0.25 s and one party walk per 1 s, `HostId` cached per unit | medium | medium (game side) | 1 round |
| E | Saves off the main thread: read, hash, zip, rebuild and write on a worker; main thread starts and collects | high for worst frames around loads | medium (threads) | 1-2 rounds |
| F | Message records: binary records for `snap.ack`, `alive`, `host.decide`; ack folded into the next message; pooled receive buffers; recorder off the main thread | medium on the client | medium (protocol bump) | 2 rounds |
| G | Diagnostics profile: report-only features (`autonomy`, `rng`, `statehash`, `quietsample`, `framecost` alloc meter) on in bot runs, sampled in play | low-medium | low | under a round |
| H | Snapshots: one delta per distinct baseline, no encode-decode-merge round trip on the host, client unit map kept between snapshots | medium now, high with 3-4 players | medium-high (silent divergence) | 2-3 rounds |

### A. Statehash in two tiers

Today's design does the expensive thing first. Proposal, following the playbook's bucketed digest:

1. **Tier 1, always:** per item, a hash of a few cheap fields read directly (no JSON): for a unit its blueprint,
   HP and damage, alive/dead, buff blueprints and remaining rounds, facts count, level, position rounded to a metre,
   inventory signature (Itemstate already has an allocation-free one); for player items the counts and versions the
   digest already reads. Sum them into 256 buckets keyed by item key. Host and joined copy exchange the 256-bucket
   vector (about 1 KB) once a minute; per item cost is microseconds and the walk can run in `Cadence` slices.
2. **Tier 2, only on a mismatching bucket, or on request:** today's JSON path for the items in that bucket, with a
   size cap per item (skip and log items whose serialized text exceeded N KB last time) and with the rechecks it has
   now.

Gain: tier 1 for 186 area items should cost well under 1 ms in total and allocate nearly nothing; tier 2 runs only
when a bucket differs. Risk: tier 1 can miss a difference only tier 2 would see; that is the trade the playbook makes, and
`statehash-now` keeps the full path for the bot. The thread "Cut the mod's per-frame cost" decides whether the switch
stays on by default meanwhile; this change is what would make "on" cheap.

### B. Allocation pass

Targets in order of bytes: statehash (A removes most), the host's snapshot capture and per-player merge (reuse
`UnitSnapshot` objects keyed by unit id, clear and refill; keep the merged frame's list and arrays between snapshots),
the receive copies (one pooled buffer per link, messages handed out as segments), `Protocol.Encode` (a pooled
`MemoryStream` per thread), and the per-frame allocations listed in the sweep (Statehash's two `Keys.Where.ToList`
per frame, `Healthtrig` drain list, Lootwin client `Keys.ToList()`, Stealth LINQ, `CastcheckParty`). Several of the
smaller ones are already on the micro list (speed.md items 4-8); this stage is the rest and a rule for new code:
no allocation in a per-frame path, checked by a suite that runs the fake game for a while and reads
`GC.GetAllocatedBytesForCurrentThread` around `Session.Update` (as `SpawnpaceTest` does for decoding).

### C. One planner for periodic work

`Cadence` (built in stage 1) owns the timers: each periodic step is a lane with an interval, a gate (its switch and
mode), and a weight (heavy, deferrable). Frame(dt) decides which lanes run; a deferrable lane does not share a short
frame with a heavy lane or another deferrable lane, and waits at most one frame. Stage 4 moves the bridge's ticks onto
it: a lane whose switch is off costs nothing at all (today ~20 ticks run something every frame regardless), the
statehash and scan lanes get a per-frame budget that shrinks in a frame where a snapshot ran, and the five-minute line
can name which lane was largest. Everything stays on the main thread.

### D. Shared views

A `UnitView` refreshed once per 0.25 s on the host (id, `HostId`, alive, in combat, a few flags the scans read) and a
`PartyView` once per 1 s; Prone, Mirror, Abil, Stealth, Partywatch, Partyxp, Castfix, Door and WeaponSet read the
views instead of walking the game's lists themselves. The game-free part (the view's rows and change detection) is
testable; the refresh is one game-side loop. This is also where "dirty" tracking starts: a scan that compares its
rows with last time's can skip work for unchanged rows.

### E. Saves off the main thread

Everything in the save pipeline after the game has written the file is pure bytes: reading, SHA-256, the zip
central directory, `SaveDelta` build and rebuild, writing the `.part` file, `KeepPartsBase`. Move them to a worker
with a completion queue polled by `Session.Update`; the main thread keeps the game calls and the decisions. The
"preparing" stage in speed.md item 11 is the host half of this. Target: no save step in a frame over 50 ms; today a
100 MB save can mean hundreds of MB of reads, writes and hashing in the frame `SaveEnd` arrives.

### F. Message records

Keep `Game` for rare topics. For the hot ones: `snap.ack` becomes a field of the next message the joined copy sends
anyway (or a 6-byte record); `alive` is skipped on a link that sent anything else in the last 2 s; `host.decide`
becomes a binary batch (kind byte, id, value). Receive: one growable buffer per link, decoded in place; the recorder
writes to a queue drained by a worker (it already takes a lock). Needs a protocol version bump and both copies.

### G. Diagnostics profile

The report-only features exist to find problems in test runs. In normal play they should sample: `autonomy` already
samples after 600 s; give `rng`, `statehash` tier 2, `quietsample` and the alloc meter the same profile switch,
on for bot runs (`autotest/run.txt` sets it) and sampled otherwise. Candidates to merge while doing so: Maptravel and
Campnote (both set the host's doing line every frame), Loot and Lootwin, the three `CastcheckParty` callers.

### H. Snapshots

With two players there is one baseline, so the per-player cost is small; it grows with players. Proposal: group
players by acknowledged baseline and build one delta per group; build the host's own record of what a player holds
directly with the same quantization instead of encoding and decoding it back (speed.md item 10, with a test that
compares against the decode); on the joined copy keep the unit map between snapshots and update it on spawn and
removal. Also decide the snapshot rate on purpose: the timer restarts at 0 after it fires, so at 8 fps the host
sends about 3.2 snapshots a second, not 4 **[fake]**. Build this inside the keyed record stream of
`players-architecture.md`, not as a second mechanism.

## 5. Staged migration and targets for the next soaks

Each stage is one pull request, its own switch where behaviour changes, and a soak afterwards compared with run C
(`tools/gamerun.sh` summary, same 15-minute soak and run.txt).

| Stage | Content | Target in the next soak after it |
|---|---|---|
| 1 (this PR) | `Cadence` with the session's snapshot and belongings steps | no frame holds both steps (fake: 351 → 0 shared frames in 15 min at 8 fps); session parts' worst in-play frame no worse than run C |
| 2 | A: statehash tier 1, tier 2 on mismatch | `bridge.statehash` average under 0.5 ms/frame, no statehash frame over 50 ms; host heap growth under 1.2 GB / 15 min |
| 3 | B: allocation pass | heap growth under 0.4 GB / 15 min on each copy; collector frames in play halved from run C; no in-play frame over 500 ms |
| 4 | C+D: bridge ticks on `Cadence`, shared views | `bridge` total (without statehash) under 1 ms/frame on the host |
| 5 | E: saves on a worker | worst frame around loads under 300 ms; no handoff frame over 50 ms in the save steps |
| 6 | F+G: message records, diagnostics profile | client `session.messages` under 1 ms/frame; `Game` under 30% of received bytes |
| 7 | H: snapshots by baseline (with the record stream) | `session.snapshot` per player not growing with players in a 3-copy run |

End state to aim for (the soak's own red flags): host mod average at or under 2 ms/frame and client at or under
2 ms/frame with every switch on, worst in-play frame under 100 ms.

## 6. Stage 1 as built

`src/Cadence.cs` (game-free, `tests/CadenceTest.cs`). A lane's timer works exactly like the old ones (add dt, due at
the interval, back to 0), so with no overlap nothing changes. A deferrable lane that would share a frame with a heavy
lane, or with another deferrable lane kept in that frame, waits one frame, only when the frame was shorter than
0.2 s and only once; when it runs it keeps the frame it waited, so it does not get rarer. A lane's gate is asked only
when its timer is due. `Session.Update` now plans the host's snapshot step (heavy; its gate is "someone to send to,
in a game") and the belongings step (deferrable; it includes the digest) with it.

Fake-game benchmark (`CadenceTest`, 15 simulated minutes, jittered frame times, run C's per-run costs of 3.5 ms and
5.4 ms): frames holding both steps 351 → 0 at 8 fps, 113 → 0 at 30 fps, 53 → 0 at 60 fps; the worst frame of the
two steps 8.9 → 5.4 ms; run counts unchanged within 0.3%. In a loopback host session at 0.1 s frames the snapshot
step still runs every third frame and belongings about once a second, with no shared frame. Not run in the game.

## 7. Stage 2 as built

`src/Statetier.cs` (game-free, `tests/StatetierTest.cs`) and `src/Game/GameBridge.StateHash.cs`. Different from A in
section 4 in one way: instead of a 256-bucket vector, the quick round sends one quick sum per item (about 20
characters each, ~4 KB for an area), so the client's existing `StateHash.Compare` names the differing items directly
and the existing recheck (`statehash.want` / `statehash.json`) is tier 2. A unit's quick sum reads blueprint, damage,
dead, level, experience, in game and its buffs' blueprints (any order); quests, story flags, inventory and stash fold
their content by blueprint guid; other items only their type. Every 4th round of a section (per area for "area")
and every forced round is deep (today's JSON for every item); in a deep round that is not forced, items whose JSON
was over 1.5 M characters last time on the host are left out, by a list the host sends in `statehash.begin`. The
switch's default (off since PR 564, thread "Cut the mod's per-frame cost") is unchanged here.

Fake-game benchmark, one 186-item area round: deep normalize-and-hash (the game's serialization not counted) ~700 ms
and ~570 MB allocated; quick 0.1 ms and 21 KB (the game's field reads not counted). Average per round with one deep
round in four: ~175 ms against ~700 ms. **The game part was not compiled here** (no game libraries in the cloud): build
with `tools/build-mcs.sh` on the Mac first. Target for the next soak with `statehash` on: `bridge.statehash` average
under 0.5 ms/frame outside deep rounds, and heap growth well under run C's.

## 8. Stage 3 as built (first part: the session's own churn)

`tests/ChurnTest.cs` measures what the session's snapshot path allocates in the fake game (160 fight units, a fifth
changing per snapshot, timed buffs running down) and fails above set ceilings, so churn cannot creep back unseen.
Before this stage: host 102 KB per player per snapshot, joined copy 70 KB, a small `Game` message 3.2 KB to encode and
decode. Changes:

- **The host's record of what a player holds is merged without carrying buff times** (`Snapdelta.Merge(..., carry:
  false)`, `UnitSnapshot.BuffHours`, not on the wire). Before, every unit with a timed buff was copied with new buff
  objects on every snapshot just to move its times to the new game hour; now an unchanged unit stays the same object
  and names the hour its times were measured at, and `Diff` carries on the fly. A test runs 300 snapshots (buffs
  added, removed, running down, long steps) through both records and requires the same deltas every time.
- `UnitSnapshot`'s two lists are no longer made and thrown away for each copy (`Clone`) and for each delta unit `Make`
  builds (`DeltaUnit.Values` is set by its maker).
- `Protocol.Encode` reuses one stream and writer per thread (save pieces keep their own presized stream).
- Per frame on the game side: the joined copy's health-trigger drain fills a kept list instead of a new one; the loot
  bag sweep and the state hash's old-round sweep make no lists while there is nothing to sweep (game part not
  compiled here).

After: host 37 KB per player per snapshot (-64%; 3 players: 336 → 105 KB per snapshot), joined copy 60 KB (-14%), a
small message 2.4 KB. At 4 snapshots a second that is about 230 MB less on a 15-minute soak's host with one joined
player. The joined copy's remaining churn is the carried copy of each unit with timed buffs in the frame it applies;
removing it needs the game side's buff matching to read `BuffHours` (next part, with a Mac build). Not run in the game.

## 9. Stage 3 as built (second part: the joined copy's frames)

The joined copy now keeps its rebuilt frames the way the host keeps its records (stage 3 part 1): `SnapdeltaClient`
merges without carrying buff times, so an unchanged unit is no longer copied with new buff objects on every snapshot.
What reads buff times of the applied frame reads them as of that frame: `Snapdelta.LeftAt(unit, buff, hours)` with
`Session.AppliedGameHours` (set just before `ApplySnapshot`); the game side's two readers (`MatchBuffs`, which also
feeds `buffends`, and `Buffstacks`) use it. Fake game: joined copy 60 → 17 KB per snapshot (about 150 MB less on a
15-minute soak). The snapshot tests compare buff times as of the frame; their final "exact" comparison now allows
1 ms on buff times (a direct carry instead of a chain of carries rounds differently). Game part (two lines) not
compiled here.

Left for later: the host's capture (`GameBridge.Snapshot`) still makes a new `UnitSnapshot` per unit per snapshot;
reusing them needs care with what the motion and facing parts keep, and a Mac build to check.

## 10. Stage 4, first step: name the costly ticks, and keep deep state-hash steps off the snapshot frame

Run C gives `bridge.notices` 0.5-1.3 ms a frame on the host for about 35 small ticks together, and every other bridge
part under about 1.4 ms; the meter cannot say which notice tick costs, and moving 70 ticks onto the planner blind
would be a large game-side change for an unknown gain. So this step measures first:

- `src/Ticksample.cs` (game-free, `tests/TicksampleTest.cs`): each of the 37 notice ticks in `GameBridge.Tick` is
  timed on its own in one frame of 16 (about 0.2 µs a frame for the sampler in the fake game). The five-minute
  frame-cost line ends with the four costliest: "ticks sampled in N frames, per frame: activity 41 us (worst 300), ...".
- `Cadence.HeavyDue`: true in a frame where the snapshot step runs. A deep (JSON) state-hash step skips such a frame
  on the host, so the two heaviest periodic steps no longer add up in one frame.

Next, from the next soak's tick line: move the ticks it names onto `Cadence` lanes with their switch as the gate,
and only then share unit and party walks where two or more named ticks walk the same list. Game part not compiled
here.

## 11. Stage 5 as built (first part: the host's parts plan on a worker)

`src/Saveworker.cs` (game-free, `tests/SaveworkerTest.cs`): one background thread per session that runs jobs in the
order they were started; a job gets its inputs when it starts, touches nothing else, and its result is picked up by
`Session.Update`. With "savedelta" on (on by default since 2026-12-06), every handoff used to read the save whole,
hash it (SHA-256), read its zip directory and build the changed parts in the one frame the save was ready
(`PartsPlan`). That is now three steps: `PartsChoose` (main thread: which earlier save every recipient keeps),
`PartsCompute` (worker: the byte work), `PartsApply` (main thread: counters, what the host remembers each player
gets, the stream to send). `SendSaveFileAs` queues a mark in SaveBegin's place, so every caller's "a save is being
sent" (`_saveQueue.Count > 0`) holds while the worker runs; `PumpSave` sends nothing until the job is done, then
puts SaveBegin with the real size in place of the mark. A save replaced, or every recipient gone, drops the job; its
file is closed when the worker is done with it. While the worker runs the host sends no state summary (digest), so
none describing the state after the save reaches a player before its SaveBegin (P2PTest caught this). A save under
2 MB is still planned in the frame (a few milliseconds). New switch "saveworker" (opt-in, on by default; off: the three steps
run in that one frame, as before). The bytes sent are the same either way.

Fake-game benchmark (loopback session, 16 MB save of incompressible entries, first whole then as parts): the host's
longest main-thread step around the two handoffs 188 ms with the switch off, 20 ms on (the rest of `SendSaveFileAs`:
opening the file, the disk-room check and the parts measurement line); the worker took 170-200 ms per save. Not run
in the game. LifeTest's rig counts the worker as done within one host frame (its clock is simulated, so real
milliseconds on the worker would otherwise be many simulated seconds).

## 12. Stage 5 as built (second part: the joined copy stores the save on the worker)

After SaveEnd, with "savedelta" on, the joined copy used to do in that one frame: read the parts and the kept copy,
rebuild the save and hash it, write it, then write the kept copy again and (for a whole save) hash it
(`KeepPartsBase`). With "saveworker" on (now "both" sides) that byte work is `StoreCompute` on the save worker; the
file is first renamed to `.part.store`, so a new SaveBegin can open the `.part` file again. Until the job is done the
copy counts as receiving the save (`ReceivingSave`, used by the sixteen checks that read "a save is arriving": the
host's summaries are held, no catch-up, no story correction, the phase stays "receiving the save"). The Update that
sees it done does the rest as before (`SaveStored`: the received save's name, the host told it arrived and which copy
is kept, the load). A new SaveBegin, or the session ending, waits for the job first, so saves are stored and loaded
in order. Saves (or kept copies) under 2 MB stay in the frame.

Fake-game benchmark (same 16 MB saves as part 1): the joined copy's longest main-thread step 208 ms with the switch
off, 11 ms on; the worker took about 190 ms. A damaged kept copy is still refused and the whole save follows, with the
switch off and on. Not run in the game.
