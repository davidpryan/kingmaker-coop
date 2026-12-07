# Design: one ordered channel for the host's decisions

Status (2026-12-06): approved by the owner on 2026-12-02; steps 1-6 built (6: health and damage triggers on the
channel, domain "trigger"), none run in the game. Step 7 (confusion) is left out on purpose: "confusion.round" is
resent every 3 s as the unit's latest state, so a stale or lost one is put right by the next. Step 8 is optional.
Original status: proposal, not built. The owner approves before any step below is started. Written from main at 0.8.8
(`f596366`); every claim is from reading the code unless marked **guess**. Nothing here has run in the game.

## 1. The problem

A joined copy whose host decides outcomes (`Main.HostDecidesOutcomes`, src/Main.cs:893) still runs most of the
game's code, so wherever the game draws a random number or makes a one-off choice, the host's result has to reach
the joined copy and be used *for the same event*. Each feature has built its own message, its own pairing, its own
timeouts and its own counters. Issue #429 shows what goes wrong when the pairing is "next result for this element
name": once the counts on the two copies differ by one, every later result is used for the wrong event and nobody
can tell from the log.

## 2. Survey

Transport facts the design relies on: the Steam transport sends game messages reliable
(`k_EP2PSendReliable`, src/Net/SteamTransport.cs:184), and the test transport keeps per-connection order and
delivers each reliable message exactly once (docs/fuzz.md:17-19). So on one connection results do not reorder
or repeat; they go missing only across a reconnect, a host-side drop, a load, or a store that throws them away.
"Late" and "early" are about the *game event* on the joined copy, not about the network.

| Feature (switch) | Topic | How a joined copy pairs a result with its event | Late / early / missing / duplicate | Counted |
|---|---|---|---|---|
| Scripted checks and picks (`scriptrolls`, opt-in) | `script.roll` {key, kind, value} | Key = kind + element name (src/Scriptroll.cs:78); FIFO queue per key, oldest fresh result used (Scriptroll.cs:147-154). No per-run identity. | Cannot wait: `RunAction` is synchronous (src/Game/GameBridge.Scriptroll.cs:27-29). Missing: rolls own, logs (first 20), remembers own; a later host result is compared and dropped (Scriptroll.cs:128-145). Early: kept 30 s (Scriptroll.cs:33), **at most 16 per key, oldest evicted** (Scriptroll.cs:121,174). Host sends at most 30/s, the rest silently not sent (Scriptroll.cs:35; GameBridge.Scriptroll.cs:61). Not cleared when a joined copy loads a save (only `LoadSave` clears dialog steps, src/Game/GameBridge.cs:1553; `ScriptForget` runs only when not a client, GameBridge.cs:292). | received, used, waiting, expired, own, late same/differs, gate-dropped (bot `script-rolls`) |
| Dialog skill checks (always on while mirroring) | `dialog.check` {passed, stat} | Pure FIFO across all checks of the conversation (src/Game/GameBridge.cs:1862,1866-1873,1730-1731). The `stat` sent is never compared with the check being run. | Missing: the joined copy rolls its own **silently** (GameBridge.cs:1730, no log, no count). Early: waits in the step queue; cleared on pause, dialog end and load (GameBridge.cs:1884,1967,2003,1553). Late: a check result that comes after the joined copy rolled its own is used for the *next* check. | ChecksSent, ChecksForced only |
| Pit spells (`pithost`, opt-in) | `pit.roll` {unit, kind evade/climb, ok} | Unit + kind, **one slot**: a second result for the same unit overwrites the first (src/Pitwire.cs:82). | Can wait: holds the creature in ReadyToEvade up to 3 s, then rolls own (Pitwire.cs:20; GameBridge.Pit.cs:52-56). Early: kept 10 s (Pitwire.cs:21). Climb never rolls own (GameBridge.Pit.cs:91). A late evade result after an own roll stays in the slot and can answer the creature's *next* evade within 10 s. | received, used, expired, timed out, own rolls |
| Confusion rounds (`confusionhost`, opt-in) | `confusion.round` {unit, state, at} | Unit id; latest state wins; `at` (the host's round start, game seconds) tells a new round from a resend (src/Game/GameBridge.Confuse.cs:96-101). | Not a pick the joined copy makes: its controller is skipped (src/Confusewire.cs:61-69), so no own roll. Resent every 3 s (Confusewire.cs:20). Refused when the unit is not confused here yet (Confusewire.cs:72-79), counted once in the log. | rounds, resends, applied, refused |
| Health/damage triggers (`healthtrig`, opt-in) | `trigger.fired` {kind, fact, index, owner...} | The component found among this copy's subscribers (src/Healthtrig.cs, `Matches`). Run on arrival. | The joined copy never fires these itself (damage is skipped there). A duplicate (e.g. after a reconnect replay, **guess**) would run the actions twice; nothing detects it. Missing component: logged once. | once-per-key log lines only |
| World-map encounter (`encounterfollow`) | `map.encounter` | One pending note (src/Encounterwire.cs:136-162). | Waits up to 60 s for the copy to be ready (Encounterwire.cs:140), then dropped with a screen line. A second note replaces the first. | none beyond the line |
| Camp attackers, script units | `camp.units`, `script.units` | Area + host ids; one pending list (src/Campwire.cs:101-140, 170-263). | Kept 120 s / 30 s, then dropped; "the host's save brings them". | waiting, dropped |
| Mirror image, death's door, weather, buff params, castfix, prone, stealth | `mirror.state`, door list, `weather`, `buff.params`, `castfix.ask`, `prone.state`, ... | **State, latest wins**, resent periodically (src/Mirrorwire.cs:20-24; src/Door.cs:13-16). Castfix is ask/answer of whole counts (src/Castfix.cs:22-25). | Nothing to pair: a newer state replaces an older one. | per feature |
| Damage and healing | none | `OutcomePrefix` skips `RuleDealDamage.OnTrigger` on a joined copy (src/Main.cs:677; src/Game/GameBridge.Blocked.cs:101); hit points come with the host's unit state. | n/a | n/a |
| src/Rng.cs | `rng.window` | Report only: meters Unity's one unseeded stream on each copy (src/Rng.cs:8-18). | n/a | windows |

**Likely cause of #429 (guess, fits every counter in the issue).** The bot ran 20 checks and 20 picks on the
host first, so all 40 results reached the joined copy before it ran its own 20 of each (received 40). The per-key
cap of 16 (Scriptroll.cs:174) threw away the 4 oldest results of each key. The joined copy then used host results
5..20 for its picks 1..16 (used 32 = 2 x 16) and rolled its own for the last 4 of each (own 8 = 2 x 4). That gives
`client[k] == host[k+4]`, which is what the issue shows. Checks did not show it because all 20 passed. The one
thing that does not fit is that three, not four, "rolled its own" lines were logged for the pick. With a
sequence number per run, a cap would drop the newest results, not shift them.

**What the survey shows.** Two kinds of traffic are mixed up today. *Decisions* (a check, a pick, a save throw, a
firing) happen once per event and need pairing. *States* (images left, marks, weather) are latest-wins and work
as they are. Only decisions need the shared channel. Of the decision features, three pair by "next one for this
name" (scriptroll, dialog.check, pit), and that breaks when the counts differ. Each feature also counts different
things, and dialog.check counts nothing that matters.

## 3. Proposal

A game-free `src/Decisions.cs` (with `tests/DecisionsTest.cs`) holds the store, the key rules and the counters.
Each feature keeps its own hooks in `src/Game/` and asks the store one of two questions.

### 3.1 Result key

`(epoch, domain, subject, occurrence)`, plus a host sequence number `seq`.

- **domain**: `script`, `dlgcheck`, `pit`, `confuse`, `trigger`, ... (one per feature).
- **subject**: what the event belongs to, the same on both copies. Scripted roll: kind + element name (as today).
  Dialog check: dialog blueprint + cue + stat. Pit: host unit id + kind. Confusion: host unit id.
- **occurrence**: how many times this subject has decided since the epoch began, counted on each copy
  separately (host when it decides, joined copy when it reaches the event). Confusion can keep the host's `at`.
- **epoch**: a number the host raises on its own load and on each save it sends for loading. With the epoch, the
  host sends its occurrence table (subject -> count). A joined copy that loads that save takes over the table.
  Results from an older epoch are dropped and counted.
- **seq**: increases by one for each result the host sends in a session. It is used only to find duplicates and
  gaps and to write the log. It is never used to pair.

The host's tick or game time was rejected as a key. Copies do not share frames, and the game clock drifts (#426).

### 3.2 One wait-or-roll-own policy

Each call site declares `CanWait` and `WaitSeconds`. The store answers:

| Situation on the joined copy | Answer | Counter |
|---|---|---|
| Result for this key is there | use it once | `used` |
| Not there, site can wait, waited < WaitSeconds | hold the event this frame | `held` (frames) |
| Not there, cannot wait or wait ran out | roll own, record the own value under the key | `own`, `timedOut` |
| Result comes for a key already rolled own | compare, **never reuse**, drop | `lateSame`, `lateDiffers` |
| Result for a key not reached yet | keep until reached, the epoch changes, or the per-domain cap | `early`, `expired` |
| Same `seq` again | drop | `dup` |
| Gap in `seq` | count only | `gaps` |
| Older epoch | drop | `stale` |
| Host says it skipped (see 3.4) | roll own at once, no wait | `hostSkipped` |
| Result cannot be applied here (natural 1/20 clamp, unit not a candidate) | keep own, log once | `unforced` |

The cap evicts by occurrence distance, never shifting: when it is full, the result furthest ahead is dropped.

**Drift.** The occurrence counts of a subject can differ for good when an element runs on one copy only. That
this happens is a **guess**; how often is **unknown**. Rule: if 3 results in a row for a subject come late-differs,
or come at least 3 occurrences ahead of the joined copy, the copy adopts the host's count for that subject, logs it
and counts `rebased`. The epoch table also corrects it at the next loaded save.

### 3.3 Logging and counters

There is one line format: `Co-op: host decision <domain> <subject>#<occ>: <what>`. Each domain logs its first 20
lines and then every 100th. Once a minute it writes a summary line when `lateDiffers`, `rebased`, `stale` or `gaps`
grew. One bot action, `decisions [domain]`, answers all the counters above, so scenarios can `expect` on them
(for example `lateDiffers 0`, `used == sent`). The state check gets a report-only key per domain,
`info.decide.<domain>.differs`. The RNG meter (src/Rng.cs) is unchanged. It explains why own rolls differ; it does
not pair anything.

### 3.4 Host side and wire format

- There is one game topic, `host.decide`, and the host sends at most one message per frame. Values: `v`=1 (format),
  `e` epoch, `s` first seq, `n` count, then per item `d<i>` domain, `k<i>` subject, `o<i>` occurrence, `x<i>`
  value. Above 64 items the batch is split into more messages. The 30-a-second gate (Scriptroll.cs:35) is replaced
  by a byte budget. If the host must still drop items, it sends a `skip` item with the same key, so the joined copy
  does not wait for a result that will never come.
- `host.decide.epoch` {e, table} is sent on Welcome, on the host's load, and just before each save sent for
  loading. A reconnecting copy re-bases from it.
- The message type stays `MsgType.Game`, so `Protocol.Version` (17, src/Net/Protocol.cs:188) does not change.
  `v` lets later formats be refused cleanly. Copies with other mod versions are refused at join by default anyway,
  and each feature's own switch is compared between copies (#409).

### 3.5 Saves and held messages

- `HeldGameTopics` (src/Session.cs:2991) holds *player requests* on the host while it saves. Decisions go the other
  way and are not held there. A request replayed after the save decides after the save, under occurrences above the
  table that went out with it. A copy that loads that save therefore keeps them as early results, which is correct.
- A joined copy holds the host's game messages while it writes its own save (#381, `ClientHoldsNow`,
  src/Session.cs:1647). `host.decide` should be **exempt**: the store is game-free data and touches no game state,
  so taking it in during a save is safe, and it avoids late results right after the save.
- **Older saves** (a fallback when the game will not save, the save kept ready, the arrival save, a resend): the
  table that goes with the epoch is the one kept when that save was made (`DecisionHost.NoteSave`, keyed by file and
  write time; co-op saves note it when they start), never the host's count now, which would put the joined copy ahead
  by every event since the save. When no table was kept, the epoch says `u` (unknown) and carries none; the copy that
  loads it is `Unsynced`: it rolls its own for every event at once and drops the host's results (counted `unsynced`,
  not as late or drift) until a save with a table is loaded.
- On a joined copy's `LoadSave`, the store drops everything older than the loaded epoch. This also fixes the
  scriptroll and pit leftovers noted in the survey.

### 3.6 Test harness

The fuzz case is `COOP_FUZZ_DECIDE=1`, with a few fixed seeds in the suite. It follows the FuzzTest.cs set-up: real
Sessions on fake games, `LagTransport`, one clock. The fake game has 1 to 6 subjects. Each step makes the host
decide some of them, from 1 to 25 times in one frame (the #429 case). The joined copy reaches the same events before
or after the host by a random offset, now and then skips one event or runs one extra (drift), and has some sites that
can wait. The schedule mixes in host saves with loads, the joined copy's own saves, reconnects and pauses.

Oracles:

- `paired`: every host value used is the one for the same epoch/domain/subject/occurrence.
- `nolate`: no result is used after an own roll for its key.
- `noshift`: once a subject has drifted, it pairs again within the rebase rule.
- `ledger`: when things are quiet, sent = used + late + expired + stale + dup + skipped for each domain.
- `bounded`: the store never grows past its cap.
- `waitcap`: no site holds an event longer than its `WaitSeconds`.

Mutants (`COOP_FUZZ_MUTANT`): `decide_fifo` (the old pairing), `decide_evict_oldest`, `decide_late_reused`. Each
must be caught.

## 4. Migration, one pull request each

1. **Core, no behaviour change**: `src/Decisions.cs`, its tests, the fuzz case, and the AGENTS.md test line.
2. **Epoch and table**: the host sends `host.decide.epoch`, and the joined copy keeps it, re-bases on load or
   reconnect, and adds the `ClientHoldsNow` exemption. The only output is the report and the bot action.
3. **Scriptroll first**, behind its existing opt-in `scriptrolls`. It is the feature that is broken (#429), it
   already has a scenario (`script-roll`) and counters to compare, and it is opt-in, so nobody's default game
   changes. This step replaces the narrow #429 fix. A game run should show equal picks on both copies and
   `lateDiffers 0`.
4. **dialog.check**, behind a new switch, opt-in at first, because today's path is on by default. Its subject
   carries the cue, which also adds the missing own-roll count.
5. **Pit**: keeps its 3 s hold, and the one-slot store goes.
6. **trigger.fired**: duplicate and stale protection only.
7. **Confusion**: counters and the epoch only. Its `at` already works as an occurrence.
8. Optional: the epoch header on `map.encounter`, `camp.units` and `script.units`, so a note from before a load is
   never acted on.

The state topics (mirror, door, weather, buff params, castfix, prone, stealth) and damage are **not** migrated.

## 5. Open questions for the owner

- Should dialog.check move at all (step 4)? It has not been reported as broken. Its risk is the same shift as
  #429 after a local roll.
- The drift threshold (3) is a guess. It should be set from step 2's report in a game run before step 3 relies on it.
- Whether element names are unique per scripted element in the shipped data is **unknown**: the game is said
  to name them `$Type$guid` (src/Scriptroll.cs:11-12), but this is not checked across the blueprints.
