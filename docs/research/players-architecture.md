# Bigger redesigns for players 2 to 4: options and a decision (research, 2026-12-07)

Research only: no code changed, **nothing here ran in the game**. Each claim is tagged like `docs/game/README.md`:
[run] seen in the game, [IL] read from the game's code, [repo] read from this repository's code or notes,
[guess] an inference not yet checked. Written from six parallel research passes (one per option) weighed together.
Companion: `docs/design/efficiency.md`, the lower-overhead review written in parallel (per-tick cost, message
pipeline); where the two touch, see section 9.

## 1. Short answer

- **Do not** move to deterministic lockstep, a whole-game thin client, a generic replication layer built on the
  game's JSON serialiser, or host migration / a headless host. Each fails on a fact of Kingmaker's engine or costs
  6–12 engineer-months for a payoff the cheaper path mostly gets too (sections 3–8).
- **Do** converge the current design on one idea the playbook calls *single writer per actor*: an explicit
  **authority core** made of four parts that replace scattered per-feature code:
  1. **One entity table** (owner, authority, parent, epoch) in a game-free `src/Entities.cs`, replacing
     `_owners`, `_summoners`, `_departed` and `SummonerLookup` in `src/Session.cs`.
  2. **One request pipeline**: every client ask is a registered *verb* on the existing `src/Hostask.cs`
     (request number, epoch, deadline, idempotent `.done`), with the authority check done once.
  3. **One keyed record stream**: `src/Snapdelta.cs`'s frame / per-player ack / field-mask machinery generalised so
     buffs, item state, the story digest and the entity table register as record types instead of each having its
     own message and dirty check.
  4. **Host-only systems, one controller class at a time** (the "partial thin client" the mod already is for
     damage, AI and dice), next buffs and area effects, then scripted spawns.
- Upfront cost about **8–12 engineer-weeks** spread over many small PRs, each behind a switch, each removable.
  Payoff: ownership, away/drop/rejoin and summons stop being special cases; per-player cost becomes one ack
  baseline per player; roughly 15–25 switches and a dozen ad hoc ask/answer topics fold into the core.
- **First spike** (section 10): the entity table with an authority field, wired under `OwnerOf`, proven in the
  fake game with three joined copies and then by one in-game scenario: player 2's summon, player 2 drops, the host
  takes authority, player 2 rejoins and gets both back.

## 2. Today, and what goes wrong for players 2 to 4

Every copy runs the whole game; the host's game is the truth. A joined copy skips its own outcomes (damage, rolls,
AI, travel, kingdom day) and is corrected toward the host's unit snapshots (4 Hz, deltas with `snapdelta`), story
digest (repair in place or load the host's save) and host decisions (`src/Decisions.cs`). About 131 switch rows in
`docs/generated/features.md` (61 both, 64 client, 6 host) [repo].

| Recurring problem | Where it comes from [repo] |
|---|---|
| Ownership of units and summons | `_owners` holds party members only (`Session.cs:349`); summons are a second table `_summoners` that is **cleared whole when it reaches 256** (`Session.cs:679`) and consulted only with `summonowner` on; a game-side `SummonerLookup` fills gaps (#511). Six-plus consumers re-check ownership on their own (orders, equip, gear owner, party list). |
| Away and dropped players | The host takes a leaver's entries, `_departed` gives them back on rejoin; #378 ("host fights for a player in a menu") is a separate rule. Ownership and "who decides right now" are the same field, so each case is code. |
| Diverging RNG and AI | Inherent: one process-wide `UnityEngine.Random`, wall-clock AI think time, animation-timed hits, threaded A* [IL] (`docs/research/rng.md`). Patched per rule with host decisions. |
| Save handoff on join, rejoin after host drop | ~20 MB save streamed; `savedelta` sends changed zip entries only but reads the save in one frame (~200 ms per 20 MB in the fake game). After a host drop the host's save replaces solo play; #550 keeps a backup. |
| Per-player snapshot cost | One ack baseline per player in `Snapdelta` (good), but buffs, items, digest and ~80 topic strings each have their own format and dirty checks, so each new player multiplies many small streams. |
| Request flows | ~12 ask/answer topics (`camp.ask`, `merc.ask`, `save.ask`, `repair.ask` ...), ~30 player actions classified in `docs/design/client-requests.md`; `Hostask` exists but only part of the flows use it (`Partyask`, `Mercask`, `GameBridge.Requests`). |

## 3. Option (a): deterministic lockstep, one RNG, commands only

**Fit with the engine: poor.** [IL] (`rng.md`, `statehash.md`, README "The frame")
- One shared `UnityEngine.Random` (Xorshift128), never seeded by the game, not in the save; dice share it with ~90
  cosmetic and gameplay callers, several per frame (idle variants, barks, weather, flicker, grain). Frame-rate and
  camera dependent draw counts make seeding useless.
- Variable time step: `TimeController` uses `min(scale/12, Time.deltaTime)`; turn-based time scale depends on the
  acting unit's visibility. AI think time is `Time.time + 0.3 + Random.Range(0, 0.1)`; approach adds a random 0.2–0.6 s.
- Hits land on animation events; A* runs on worker threads; 49 identity-hashed `HashSet` fields (engaged units,
  projectiles); spawned units get `Guid.NewGuid()` ids. Mac (x86-64 under Rosetta) against Windows floats is unmeasured [guess].
- The repo's own verdict, `rng.md` §5: do not pursue seeding the shared stream, lockstep combat, or AI on the client.

**Cost** 6–12+ engineer-months to replace the time step, route every `Random` caller, run AI everywhere on game time,
replace animation-timed hits, serialise A*, order 49 containers, and add a command layer, all through Harmony
[guess]. **Payoff if it worked**: bandwidth O(inputs), joins by save plus command log, no snapshots. **Risk**: one
missed nondeterminism is a permanent desync whose only repair is a save load, which is today's repair anyway.

**What survives**: the *keyed state swap* (`rng.md` §3, prototype `GameBridge.Rnggen.cs`, #6) for self-contained
generators (corpse loot, kingdom day, camp encounter). 2–4 weeks, removes a few correction paths. Worth keeping as a
side line, not an architecture.

**Verdict: rejected.** The cheapest kill check is already built and unrun: the `rng` diagnostic (`rng-check`) and
`statehash-expect-same` on two idle copies. Hundreds of "other" draws a second closes the question for good.

## 4. Option (b): strict host-authoritative thin clients

**Fit: partly there already.** The mod is roughly a thin client for combat outcomes [repo]: AI orders for non-party
units cancelled and the host's replayed; `RuleDealDamage` / `RuleHealDamage` skipped; summons, attacks, area spell
resistance, prone, pits, stealth, confusion, mirror image, initiative, quest clocks, kingdom day, game over moved to
the host. Not thin: scripted `ActionList`s run on every copy whose trigger fires; buffs and area effects run per copy
(matched by blueprint, #324); dialogs and cutscenes run locally fed by host answers; health triggers never fire on
joined copies (#386).

**Why not whole-game**: the controllers are a fixed `IController[]` per game mode [IL], and simulation and view are
entangled. The hit is an animation event; the UI (portraits, action bar, spellbook, inventory, level-up) reads and
writes live `UnitEntityData` / `Spellbook` / `ItemsCollection` directly, and the mod relies on that (spell
preparation calls `Spellbook.Memorize` from the window) [IL]. A thin client therefore needs a full entity mirror
applied onto real game objects, plus host-driven animation, cutscene and dialog timelines. 6–9 engineer-months [guess],
with UI-mutates-sim as the open risk.

**What survives**: the incremental form, one controller class at a time, using the pattern the mod already uses
(prefix returns false on the joined copy, host record writes the state): buffs and area effects next, then scripted
spawns with host ids, then `ActionList` triggers. This is part 4 of the recommendation.

**Verdict: adopt incrementally, reject as a big-bang rewrite.**

## 5. Option (c): entity ownership and authority transfer, one request pipeline

**Fit: good, and half built.** `Hostask` already has pending keys, request numbers, epochs, deadlines, `NewEpoch`,
`_lastDone` idempotency and `req.ack` (169 lines) [repo]. Client-requests §3 specifies request → answer → `.done`
carrying target state. What is missing is the table and the registry.

**Sketch** (game-free, testable without the game):
```
EntityRec { Id (host id), Kind {Companion, Summon, Pet, Charmed, Spawned, Npc}, Owner, Authority, Parent, Epoch }
Resolve(id) -> EntityRec            // OwnerOf becomes a wrapper
Verb { Name, Validate(host, asker, args) -> ok|why, Apply(args) -> target state, Touches[] }
```
- **Owner** is which player the unit belongs to; **Authority** is who decides its orders right now. A player in a
  menu or dropped: authority moves to the host at a new epoch, owner stays; rejoin moves it back. #378, the leaver
  hand-back and `_departed` become table edits.
- Summons copy `Owner` from `Parent` at creation (no cap, no lookup); chains of summons follow; the host creates
  every record and replicates the table as a versioned delta (record type in part 3).
- Every verb checks `Resolve(unit).Authority == asker` in one place; stale-epoch messages are dropped (the playbook's
  `actor-ownership.md` rule, with a reference library in coop-anything `tools/ownership`).
- Pets and charmed / dominated units: unknown in this repo [guess: `Descriptor.Master`-style links; charm changes
  faction mid-fight]. The table can express them (`Kind=Charmed, Authority=host`), the game hooks are research.

**Cost** 600–900 lines with tests for the table and registry, then small per-verb moves. **Payoff**: no "not your
character" refusals for summons; one rule for away, drop and rejoin; a refused request never forces a whole-save
resync (the #425 class); 3–4 players are the same code as 2. Folds ~12–18 switches and the ad hoc ask topics. It does
**not** reduce the ~100 divergence-patching switches (dice, pits, stealth). **Risks**: the table must be right on every
copy at load and rejoin (ids after a load); two paths live side by side until each old switch is deleted.

**Verdict: adopt; this is the core of the recommendation.**

## 6. Option (d): one unified replication layer

**Fit: the layer yes, the game's JSON as its engine no.** About six hand-written serialisation styles exist [repo]:
`UnitSnapshot` and `Snapdelta` (numbered frames, per-player ack, field mask, keyframe every 10 s: already a
baseline/delta/ack layer, for units only), the story digest with field repair (`GameBridge.Repair.cs`), whole-save
streaming, `SaveDelta` (zip entries by CRC), ~80 `Game` topic strings, and the `StateHash` prototype.

Using Owlcat's own serialiser per entity [IL + repo, `statehash.md`]: it can serialise any live object with no side
effects only if `PreSave` is skipped (`Fact.PreSave`, `UnitBody.PreSave` mutate), it misses everything transient
(commands in progress, casts, animation, pathing: exactly what moves in combat), needs a normaliser for `$id`/`$ref`,
order and float noise, and costs ~110 ms per MB of JSON on desktop Mono; game run C saw 4–17 ms per frame with 1–4 s items in Unity
[run, via the efficiency review]. Above all there is
**no safe apply path**: deserialising a section into a running game makes objects the UI, controllers and
subscriptions do not know. Detection yes, repair no.

Interest management buys little: one `Player`, one loaded area, the party moves together [IL/repo]. The useful axis
is ownership priority (a player's own units first) under the P2P congestion cap (#258).

**What survives**: (1) generalise `Snapdelta` into a keyed record stream `(type, key, mask, payload)` with
per-player ack baselines that buffs, item state, digest and the entity table register into; (2) `StateHash` as a slow
background drift detector that triggers targeted repair, never a per-tick path; (3) the host's save stays the join
baseline (`SaveDelta` already attacks its size).

**Verdict: adopt the record stream; reject a generic JSON patch layer.**

## 7. Option (e): host migration, dedicated or headless host

**Constraint**: the owner decided on 2026-12-07 (#550) "no host migration, just keep a backup". This section does
not reopen that; it says what would make it cheap later.

- Headless: nothing in the repo has tried `-batchmode`/`-nographics`; the mod needs a loaded area and the game's
  frame loop, and a background copy already answers in ~1.1 s and loads in ~160 s [run, NOTES]. Expect at best a
  minimised copy, not a true headless one [guess]. A dedicated host needs its own Steam licence and machine [guess].
- Migration: a joined copy is approximately but not faithfully the host (no AI state, no host-only draws, no pending
  asks, random spawn ids, open sync holes #546–548) [repo], so a successor would promote its own drift to truth. Steam
  already moves lobby ownership when the owner leaves and the transport handles it (`P2PTransport`, #256/#257) [repo].
- Precedent: none found beyond OOT True Co-op's "pause 1.5 s, then run local AI" [web, via the playbook].

**Cost** large (the session's `Mode` is fixed per copy; dozens of host-only checks). **Verdict: defer.** The
recommended core makes it cheaper: with an entity table whose `Authority` can be reassigned, stable host ids, and a
record stream every client already holds, a "designated successor" becomes an authority transfer of every record,
not a new mode. Cheap data first: log the digest/statehash difference at `LoseHost` to measure how wrong a takeover
would be.

## 8. Option (f): what other co-op mods did

- **coop-anything playbook** (commit `836ec31`, unchanged since AGENTS.md's record): retrofits onto closed
  single-player games are "almost always host-authoritative state sync" (`how-coop-mods-work.md` §1.6); lockstep
  only where the game already has a deterministic layer (BattleTech). Single writer per actor, host assigns owners,
  epoch on every change, handoff handshake (Transfer → final state → Ack → Commit), joiners get the owner table
  (`actor-ownership.md`, `tools/ownership`). Copy results, not events (Gothic 3). Snapshot on join then deltas; start
  without interest management. Nothing on host migration.
- **Nitrox (Subnautica, Unity + Harmony)**: server-authoritative, typed packets; the Shinkai author's comparison
  reports PhysX drift and recommends seeding shared content and serialising whole affected objects after events.
- **KenshiCoop**: host authoritative for the world, each client for its own squad; one shared save streamed to both;
  two players, warns of desyncs.
- **Bannerlord Coop**: logic in a testable core behind a thin game interface (as here), message broker, protobuf.
- **Solasta II mod**: host assigns characters, each player controls theirs, host alone on the world map, dialogue by
  vote.
- **RimWorld Multiplayer**: the one lockstep retrofit, possible because the game was close to deterministic; its
  recovery is "host saves, clients rejoin".
- **Skyrim Together**: a party leader's world is the truth for quests; saves live with the leader.
- No Owlcat-game multiplayer mod was found (absence not proven).

Every comparable retrofit is host-authoritative with explicit per-actor ownership and a save-based join; none used
lockstep on an engine that was not already deterministic; none migrated hosts. This matches the recommendation.

## 9. Comparison

| Option | Engine fit | Upfront | Payoff for 2–4 | Main risk | Verdict |
|---|---|---|---|---|---|
| (a) lockstep | poor (IL) | 6–12+ months | very high if it worked | one nondeterminism = permanent desync | reject; keep keyed swap |
| (b) thin client, whole game | UI tied to live sim | 6–9 months | high | UI mutates sim, cutscenes | incremental only |
| (c) ownership + pipeline | good, half built | 3–5 weeks | high for ownership, away, rejoin | table drift at load | **adopt** |
| (d) generic JSON replication | detect only | months | medium | no apply path, cost | record stream only |
| (e) migration / headless | weak | large | high for drops | promotes drift to truth | defer |
| (f) precedent | | | | | supports (c)+(d-lite)+(b-incr) |

**Fit with the lower-overhead review** (`docs/design/efficiency.md`, written in parallel; agreed between the two
threads on 2026-12-07):
- The keyed record stream (part 3) is where per-player cost falls. That review proposes, at a later stage, one delta
  per distinct ack baseline shared by the players on it, and dropping the host's encode-decode-merge round trip; both
  fit inside the record stream, and it does not reshape `Snapdelta` in its first stage. The stream is designed once,
  here; the efficiency review cites it.
- `StateHash` must stay off the per-tick path. Game run C measured it at 4–17 ms per frame on average with single
  items of 1–4 s [run, reported by that review], far over the 30 ms per item this doc's section 6 hoped for; the review
  proposes a cheap bucketed digest kept current, with the JSON dump only after a mismatch or on request. That is the
  form the drift detector in part 3 should take.
- Its game-free frame scheduler (`src/Cadence.cs`, stage 1) and shared unit and party views (stage 2) are where the
  record stream's ticks and the entity table's lookups should run; its binary records for the hot topics (`snap.ack`,
  `alive`, `host.decide`) are the wire form record types should reuse. Neither changes who owns what, so the two plans
  do not conflict.

## 10. Migration path and the first spike

Status (2026-12-07): S1 merged (#570); S2 with S1b (#579), S3 (#581) and S4 (#582) are open pull requests, each behind its own switch and
never run in the game. S5 and S6 turned out to be mostly built already (rows below).

Each step is one PR, behind a switch, with fake-game tests; each leaves the old path in place until a game run passes.

| Step | What | Removes | Size |
|---|---|---|---|
| **S1 (spike)** | `src/Entities.cs` table with `Owner`, `Authority`, `Parent`, `Epoch`; `OwnerOf` reads it; `_owners`/`_summoners` become its storage; the away (#378), leave and rejoin rules set `Authority` | the 256-summon clear, `_departed` | ~1 week |
| S2 | Replicate the table as a versioned delta (`entity.table`) instead of ownership inside `party.note`; joiners get the whole table | ownership half of `Party` | ~1 week |
| S3 | Verb registry on `Hostask`; move class A flows one at a time (item use, exit, camp, map), then party screen and level-up (the two that can force a whole-save resync, #425) | ad hoc `*.ask` topics, ~12–18 switches over time | 2–3 weeks |
| S4 | Generalise `Snapdelta` into the keyed record stream; units first (no behaviour change), then buffs, item state, digest | per-stream formats and dirty checks | 2–3 weeks |
| S5 | Host-only buffs and area effects. **Mostly built already** (found while building S1–S4): buff lists with time left ride in every snapshot, `buffends` sets end times from the host, `buffparams` caster level and DC, `savebuffhost` the save outcomes, `visiblehold` holds local rolls, `areafollow` the lingering areas. Left: buff ranks/stacks (#324) | small | ~days, game side |
| S6 | Stable host ids for spawned units. **Mostly built already**: summons get the host's id (`summonids`), script-made units are paired with or made under the host's id (`scriptunits`); the 20 m blueprint match is only the fallback | — | none planned |
| later | keyed RNG swap for loot / kingdom day / camp; designated successor only if the owner reopens #550 | | |

**First spike, S1, and how it proves the direction.**
- Game-free: new `tests/EntitiesTest.cs` with three joined copies over the fake transport: summon inherits owner,
  summon of a summon, 300 summons (no clear), player 2 opens a menu mid-fight (authority to host, owner kept), player 2
  drops (authority to host at a new epoch, stale-epoch order from player 2 refused), player 2 rejoins (authority
  back), the host reassigns a unit while player 2 is away (not undone on rejoin). The existing suite must show
  `OwnerOf` unchanged for every current test.
- In the game: one scenario `authority-drop` on the two test copies: player 2 summons, `C drop`, the host's AI or
  the host's bot fights with player 2's character and summon, `C rejoin`, player 2 orders both again.
- **Kill criterion**: if the table cannot be kept identical on both copies across a save load (ids differ after load),
  stop before S2 and research ids (S6) first.
- **Zero-code data to gather in the same game run** (diagnostics already built, never run): `rng-check` idle and in a
  fight, and `statehash-now` / `statehash-expect-same` on two in-step copies. The first settles option (a) for good; the second
  gives the false-positive rate between in-step copies that a drift detector depends on.

## Sources

Repository: `docs/research/rng.md`, `docs/research/statehash.md`, `docs/research/scripted-actions.md`,
`docs/design/client-requests.md`, `docs/design/host-decisions.md`, `docs/design/order-origin.md`,
`docs/design/motion.md`, `docs/game/README.md`, `docs/generated/features.md`, `src/Session.cs` (ownership 349–725,
departures ~6065–6180), `src/Hostask.cs`, `src/Snapdelta.cs`, `src/SaveDelta.cs`, `src/StateHash.cs`,
`src/Net/Protocol.cs`, `src/Net/P2PTransport.cs`, `src/Solobackup.cs`.
Web: https://github.com/cranebeaker/coop-anything (`playbook/how-coop-mods-work.md`, `playbook/actor-ownership.md`,
`playbook/networking.md`, `playbook/desync-hunting.md`), https://github.com/SubnauticaNitrox/Nitrox,
https://nkga.github.io/post/shinkai-a-subnautica-multiplayer-mod/, https://github.com/nhoral/KenshiCoop,
https://github.com/Bannerlord-Coop-Team/BannerlordCoop/wiki/Project-Architecture-Overview,
https://www.solasta-game.com/news/230-dev-update-25-multiplayer-mod, https://hackmd.io/@rimworldmultiplayer/BJBQwcPPlx,
https://github.com/tiltedphoques/TiltedEvolution, https://github.com/bghill95/OOT-True-Co-op.
