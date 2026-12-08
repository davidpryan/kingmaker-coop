# Design: co-op for up to four players (host + three joined copies)

Status: proposal, nothing built, **nothing here has run in the game**. Written 2026-12-08 from `main` at `55bb420`
(0.9.5) with PR 650 (test pairs) read from its branch. The owner approves each phase (section 10) before it starts.
Tags as in `docs/game/README.md`: [repo] read from this repository's code, [IL] read from the game's code, [run] seen
in a game run, [guess] an inference not yet checked. Companions: `docs/research/players-architecture.md` (the
authority core: entity table, verbs, record stream; this page builds on it and does not repeat it),
`docs/design/efficiency.md` (per-frame cost), `docs/design/host-decisions.md` (the decision channel).

## 0. Short answer

- **The code is much closer to N players than "host plus player 2" suggests.** The session already keeps a list of
  players, a connection-to-player map on the host, per-connection send lanes, per-player snapshot ack baselines, a
  per-player save recipient set, per-player phases, held requests, repair answers and turn answers, and refuses past
  `MaxPlayers` [repo]. The fuzzer already runs with up to four copies (`COOP_FUZZ_PLAYERS=1..4`) and two fake-game
  suites (`EntitiesTest`, `LinklossTest`) already run a host and three joined players [repo]. Four code sweeps
  (section 8) found **no crash-class single-peer assumption** and about 20 places in the mod and 10 in the bot that degrade with three or four
  players: single timers and flags where one per player is needed, one-line notices, a fixed fallback name, and one
  mercenary hire slot.
- **What really changes for four players is not the wire but the people**: who answers a conversation, who takes an
  away player's characters, who may pause, what three watchers see while one player acts, and the dice race of a
  player's own attacks, which today has one optimistic copy and with four players has one optimistic copy plus two
  watchers (section 4).
- **The test bot is the largest two-copy assumption** (`H`/`C` roles, step-only reply matching, `{client}` = first
  joiner). Turning it into `H`, `C1`..`C3` with addressed lines is the first real piece of work, because nothing
  about three or four players can be claimed without it (section 9).
- **Recommended path** (section 10): P0 small per-player fixes and a stable *seat* per player (game-free, ~1 week);
  P1 the bot and a 3- and 4-copy table on the PC (~1-2 weeks); **M1: three players** = every existing core scenario
  passes with a third, watching copy, plus seven new `n-*` scenarios; P2 the people rules (speaker, stand-in,
  pause); P3 dice for watchers; **M2: four players** = the same on four copies, a 30-minute soak, then Mac + PC across
  the network, then real Steam.
- Estimated total 5-8 engineer-weeks of agent work in small PRs, plus game runs. The authority core of
  `players-architecture.md` (S1-S4, mostly merged or open) is a help, not a prerequisite.

## 1. Networking topology and transport

### 1.1 Today [repo]

- **Star through the host, both transports.** A joined copy has one connection (`_hostConn`, `src/Session.cs:352`;
  P2P: one `_host` peer, `src/Net/P2PTransport.cs:111`). The host has `_connToPlayer` (`Session.cs:351`) and relays
  what others need with `ToPlayers(data, exceptConn)`: orders (`Session.cs:2253`), equipment (2350), auto-pause
  (3392), hold (3444), markers (3953); the pause is echoed to the sender on purpose (2266). Joined copies never talk
  to each other.
- **Lanes per connection.** TCP: each `Conn` has its own priority and bulk queues and its own send and receive
  threads; bulk goes in 32 KB slices with priority packets between them (`Transport.cs:91-112, 270-379`). P2P: each
  `Peer` has `Outbox` and `BulkOutbox`, priority drained first (`P2PTransport.cs:86-100, 292-318`).
- **Ordering**: per connection and per lane only; there is no cross-lane or cross-peer order and none is needed,
  because the host is the only sequencer. Both transports are reliable and ordered (TCP; Steam
  `k_EP2PSendReliable`). There are no transport acks; acks are messages (`SaveGot`, `SnapAck`, `ready`, `req.ack`).
- **Congestion (#258)**: per peer, trim at 4 MB queued, close at 32 MB (`P2PTransport.cs:75`); the session skips a
  snapshot for a connection whose priority backlog is high (`Session.cs:5597-5690`).
- **Limits**: `Session.MaxPlayers = 8` counts joiners (`Session.cs:6303`, message at 2163), while
  `P2PTransport.MaxPlayers = 8` is passed to `CreateLobby` and counts the host too (`P2PTransport.cs:60,195,457`).
  So Steam admits 7 joiners and TCP 8. Neither is a supported number.

### 1.2 Decision: keep the star

A mesh would need every copy to reach every other through NAT (Steam relays would make it possible but double the
links), and it would give up the one property everything else stands on: **one copy orders every decision and every
relayed order.** Cross-client causality comes for free from the star: player 2's order reaches player 3 only after
the host has seen it, so anything the host decides about it is either already in player 3's stream or comes on the
same ordered connection right after. The cost is one extra hop for client-to-client latency (C1 → host → C2), which
matters only for watching another player's character, where a few tens of milliseconds are invisible.

### 1.3 Bandwidth with three joiners

Measured with one joiner in game run C, 15 minutes [run, `docs/design/efficiency.md` section 1]: the host sent about
14 MB, of which save pieces were 44-91% in most five-minute windows. That is ~16 KB/s average with saves, roughly
2-9 KB/s without. (Corrected 2026-12-08, risk C9: this paragraph first quoted run B's 67 MB, an older build with most
opt-ins off, as run C, and so ~70 KB/s and 10-35 KB/s.) Everything except the save scales linearly per joiner (snapshot deltas are per link; the keyframe
is built once and shared, `Snapdelta.cs:466-467`).

| | 1 joiner | 3 joiners | Home upload 10 Mbit/s (~1.2 MB/s) |
|---|---|---|---|
| Steady state (snapshots, game messages, decisions) | 2-9 KB/s | 6-27 KB/s | 0.5-2% |
| One 20 MB save hand-over, whole file | 20 MB | 60 MB | ~50 s for all three |
| Same with `savedelta` (changed zip parts only) | a few MB [guess] | ×3 | seconds |

Conclusions: steady state is not a problem; **save fan-out is**, and it is already the dominant cost with one joiner.
Two changes follow (both in section 7): a newcomer joins the save transfer already running when it is the same save,
and `savedelta` becomes the default path for hand-overs to players who already hold a base.

Host CPU matters more than bandwidth: the host builds and encodes one snapshot delta per link, merges acks per
link, and answers state checks per player. The efficiency review's stage "one delta per distinct ack baseline" (players
on the same baseline share one encoded delta) is worth doing before M2, and the host's frame cost with three links
is a measured gate of M2 (section 10).

### 1.4 Changes

| # | Change | Where |
|---|---|---|
| N1 | One supported cap: a setting `maxjoiners` (default 3), used for both the session check and `CreateLobby(maxjoiners + 1)`; the refusal says "this session is for 4 players". | `Session.cs:6303`, `P2PTransport.cs:60` |
| N2 | Per-link priority for the host's upload when one link is congested: snapshots of a slow link are skipped (exists); a slow link's save must not hold the others'. The transports already keep peers apart (TCP has one thread per connection; P2P's `BulkBytesPerPoll` budget is per peer, `int sent = 0` inside `SendQueued(p)`, and Steam refusing one peer stops only that peer). The coupling is in the session: `PumpSave` hands each piece to every recipient and waits for the fullest lane (`BulkQueued()` takes the max over all connections), risks C1/C2 in `docs/risks/n-player-edge-cases.md` (corrected 2026-12-08, C9) [repo; effect guess]. | `Session.cs` (`PumpSave`, `BulkQueued`, `ToSaveRecipients`) |
| N3 | Shared delta per ack baseline (efficiency review stage 4). | `Snapdelta.cs` |

## 2. Ownership and control of characters

### 2.1 Today [repo]

- `src/Entities.cs` (S1 of the authority core) holds owner, grants, summons and authority per unit id; values are
  **player ids**. `Verbs.Decide(verb, unit, asker, authority)` checks the asker against `AuthorityOf` in one place.
  Summons follow their summoner's owner (#445). The away rule (#378): while a player is in a full-screen window the
  host fights with their characters.
- The assignment UI cycles through every player (`Main.cs:1514-1519`, `(index + 1) % players.Count`) and the player
  list loops over `Session.Players` (`Main.cs:1233-1252`): N-correct already.
- **Player ids are not stable.** Every Hello gets `_nextPlayerId++` (`Session.cs:2169`); a rejoin is a new id, and
  `_departed` (identity → characters, `Session.cs:5952`) gives the characters back (`GiveBackCharacters`). With two
  players that bookkeeping touches one player; with four, every drop and rejoin rewrites the owner of a third of the
  party through a side table.

### 2.2 Seats

Introduce a **seat**: a number 1..3 for a joined player, stable for the campaign, keyed by the player's identity (the
verified Steam id or `PlayerKey`, the same identity `_departed` uses). The host hands out the lowest free seat at the
first join and remembers it in the party memory it already keeps (`PartyMemory`, `_departed` storage); the host is
seat 0. Then:

- The entity table stores **owner = seat**. A rejoin is "seat 2 is connected again"; no give-back table, no rewrite.
  `_departed` shrinks to "seats with no connection".
- Player ids stay as connection-session ids for messages, but every rule that outlives a connection (ownership, bot
  letters, colours, per-player counters in reports) uses the seat.
- Seat → colour and label in the window, the party portraits and the markers ("Seat 2 · <name>").
- The bot's letters are the seats: `C1` is seat 1, and so on (section 9).

### 2.3 Who controls what

| Kind | Owner | Authority (who orders it now) | Today | Change |
|---|---|---|---|---|
| Party member (companion, main character) | assigned seat | owner, or the stand-in when the owner is away | owner, host when away (#378) | seat; stand-in rule below |
| Summon | parent's owner | parent's authority | follows summoner (#445, `summonids`) | none beyond seat |
| Animal companion / pet | master's owner | master's authority | [guess] treated as a party member, assigned on its own | make it a child of its master (`Parent`), like a summon; IL check of the master link (#330 mentions pet level-up) |
| Charmed / dominated enemy | the caster's owner while the buff lasts | host | unknown [guess] | `Kind=Charmed, Authority=host` until a scenario shows the game's own link |
| Mercenary | the hirer (`HireBook` per player, `Mercask.cs:85`) | owner | per player | seat |
| Spawned / scripted ally | host | host | host | none |

**Distribution.** Six party slots among four people: one or two characters each. Add a "deal" button that assigns
round-robin by seat (main character to the host), and a check line "seat 3 has no character" in the window. The host
can still assign any unit to anyone.

**Stand-in for an away or dropped player.** Today the host takes over (#378). With four players the host may be busy
with two characters already. Proposal: the stand-in is the host by default, and the owner of the away seat can name
another seat as stand-in in the window ("while I'm away, seat 3 plays my characters"). Implementation is one field
per seat in the entity table's authority rule; ownership never changes. **D3: default taken, the host (section 11).**
Built in P2 as switch `standin` (`src/Standin.cs`, `Session.StandinTick`): a grant with reason `standin` after 5 s away
(Esc menu or the kingdom screens; not a player's own inventory, sheet or level-up window, and not the game in the
background, which test copies on one machine always are), taken back when the owner is present; for a gone owner the host's `left` grant moves to the stand-in and back.
Tested game-free with three joined players (`tests/StandinTest.cs`); not run in the game.

## 3. Host approval and state-check fan-out

### 3.1 Requests

Every joined player's action that changes shared state is a request the host approves (`docs/design/client-requests.md`,
`Hostask`, `Verbs`); answers go to the asker with `SendGameTo(player.Id, ...)` and the result reaches everyone through
the normal streams [repo]. That shape is already N-player. What changes with several askers:

- **Contention.** Two players can ask for the same thing in the same second: the same loot stack, the last gold in a
  shop, the same party slot, the kingdom advisor seat. The host serialises in arrival order (one main thread), so the
  second asker is answered from the state after the first. Each verb's refusal must then name the winner ("taken by
  seat 2"), not a generic failure. Checklist item for every verb: does `Validate` read the state *after* earlier
  requests in the same frame? (Today `TakeLoot(itemGuid, count)` returns what it actually took, which is right.)
- **Single-slot verbs.** The mercenary hire is one slot for the whole host (`_mercBusy`, `GameBridge.Mercask.cs:29`)
  and the hire window goes to the last answerer (`_mercLastChooser`, line 28). Key both per conversation.
- **Held requests while the host saves** are already per player (`_heldWhileSaving`, `Session.cs:4317-4337`).

### 3.2 State checks, repair and resync

Each joined copy compares its digest with the host's and repairs in place or asks for a save [repo]. Per player
already: `_repairAnsweredAt`, `_lastResync`, phases. To fix:

- `_checkAnsweredAt` is one 1-per-second limiter for all players' check requests (`Session.cs:7848`). It only sets
  `_digestUrgent`, so the effect is small; make it per player or drop it.
- **Resync storms.** A story event that two or three joined copies miss together (a cutscene step, a script zone)
  makes each ask for the host's save within a second of each other. Today each ask can start its own hand-over.
  Rule: the host collects save asks for a short window (2 s, scaled by `Loads`) and makes **one** save for all of
  them (`only` = the union), as `SendFallbackSave` already does for newcomers (`Session.cs:2972-2988`).
- **Drift detector cost.** `statehash` runs on every copy and the host answers each joined copy's digest; with three
  joiners the host's share triples. The bucketed digest from the efficiency review (a vector kept current, the JSON
  only after a mismatch) is a gate for M2.

## 4. Dice and decision ordering with several joiners

### 4.1 Today [repo, `src/Decisions.cs`, `src/Game/GameBridge.Attackroll.cs`]

- The host draws, stamps each result with (domain, subject, occurrence, seq, epoch) and flushes batches to **every**
  copy as one ordered stream (`Decisions.cs:196-253`, `Session.cs:4133`). Subjects use the host's unit ids
  (`Attackroll.Subject` = `attacker>target`); occurrences count per (domain, subject).
- A joined copy asks its store when the game rolls. Host result there: used. Not there: wait up to the caller's
  `waitSeconds` if `canWait`, else roll its own (`Decisions.cs:524-574`). A host result that comes after an own roll
  is compared and counted (`LateSame`/`LateDiffers`), never applied (446-466); the outcome on that copy is then fixed by
  corrections (hit points, buffs, `visiblehold`).
- **The known race**: attack rolls are `canWait = false` on purpose (`GameBridge.Attackroll.cs:25-31`), because
  holding the rule means holding every swing of player 2's own characters by a round trip. Player 2's copy runs its
  own character's order first (it is the owner and sends the order), so its animation lands first and it rolls its
  own; the host's result arrives later and is dropped. Enemies' attacks are fine: the host runs them first.

### 4.2 What four players change

For one attack by a character owned by seat 1, there are now three kinds of copy:

| Copy | When the swing lands | Host's result there in time? | Today |
|---|---|---|---|
| Host | after the order arrives (½ RTT after seat 1) | it is the result | truth |
| Seat 1 (owner) | first | no (needs a full RTT) | own roll; corrected |
| Seats 2, 3 (watchers) | after the relayed order (½ RTT after the host + relay) | usually yes: the decision is flushed in the host's next frame and travels the same ordered connection as the relayed order, ahead of the animation [guess] | uses it when there, else own roll |

So the race does not multiply by the number of players: watchers are behind the host, like they are for enemies.
What multiplies is the **cost of a miss**: an own roll on a watcher is a third copy that can show a different
outcome, and its correction traffic. Two measures:

- **D-1 Watchers may wait.** On a copy that is neither host nor the actor's owner, ask with `canWait = true` and a
  short wait (one RTT from `RoundTripSeconds`, at most 0.3 s). A watcher's hold delays only what it shows of someone
  else's swing. Measure first: the attack counters per role (`used`, `own`, `late-same`, `late-differs`) split by
  "owner" and "watcher", logged in the existing summary line. Game-free part: a fuzzer domain with three joiners.
- **D-2 Owner rolls for its own (experiment; D4 default taken, section 11).** Generalise "the authority of a unit rolls its
  dice": the owner's copy records its attack tape (the same `Attackroll` tape the host records today) and sends it
  with the attack; the host, which lands the same swing about ½ RTT later, replays the owner's tape instead of rolling,
  and forwards it on the decision stream as usual, so watchers get it too. The owner never rolls differently from the
  host, and the host waits at most until the tape arrives (it is usually already there, since the tape leaves when
  the owner's swing lands and the host's lands ½ RTT later) [guess]. Costs: the host trusts a joined copy's dice
  (acceptable between friends; no anti-cheat is in scope), a second path in `Attackroll`, and a fallback (host rolls
  after a bound) that brings today's race back for that one swing. Only for attack rolls and the owner's own saves at
  first; behind a switch `ownerdice`, measured against D-1.
- **Occurrence counting** stays valid as long as subjects use host unit ids and never player ids (player ids change on
  rejoin, section 2.2). Rule for new domains: a subject must name the units, never the asker.
- **Late join** already gets the decision epoch and table with its save (`DecideEpochForSave`, `Session.cs` ~4100).

### 4.3 Other decisions with several answerers

- Dialogue skill checks: host-decided (`dlgdecide`), N-correct.
- Script rolls, random picks (#370, #387): host results on the channel; watchers and owners alike are behind the host
  for scripts, because scripts are triggered by host-decided zones (`zonehost`) [repo; timing guess].
- Initiative, turn order: host (`tb*` switches); per-player settings already in `Dictionary<int,bool>`
  (`GameBridge.Turns.cs:121`, `Tbmore.cs:215`).

## 5. Dialogue, cutscenes, kingdom and camp with several watchers

### 5.1 Dialogue

Today [repo, `GameBridge.cs:1770-1960`]: the host announces the conversation (`dialog.start`); **anyone** may click an
answer; a joined copy's click becomes a `dialog.ask` request, the host checks the cue and runs it, and everyone plays
the answer (`dialog.answer` → `dialog.answered`). A click that crosses another (same cue, already answered) is
dropped without a refusal (`dlgcross`). With two players this is "whoever clicks first". With four it is four people
racing on every line, and a mis-click by anyone picks an irreversible story answer for the party
(`docs/risks/choice-scenarios.md`).

Decided by the owner on 2026-12-08 (**D1**): the player who starts a conversation picks the answers, the others suggest. Switch `dlgspeaker`
(built in P2: `src/Dlgspeaker.cs`, `src/Game/GameBridge.Dlgspeaker.cs`; the answer list is not marked, the suggestion is
a screen line and a mod-window line; not run in the game):

- The **speaker** is the owner of the conversation's initiator unit (`d.Initiator`, already sent as `initiator`); for
  conversations with no party initiator (book events, interchapter, a map object) the host.
- Only the speaker's click runs. Other players' clicks become **suggestions**: the host relays "seat 3 suggests: <answer>"
  to everyone, shown as a line and as a marker on the answer in the list [guess: the answer list's view can be marked;
  the IL check is part of the step].
- "Continue" / system answers: anyone (they carry no choice).
- The speaker can hand the conversation to another seat with one button; an away speaker (menu, dropped) hands it to
  the host after 10 s.
- Fallback without the switch: today's first-click rule, with the crossed-click line naming who won.

The cheaper alternative, a vote, was rejected: Kingmaker dialogues are long and mostly "continue"; a vote on every
line stalls the party, and the speaker rule matches how tabletop groups play (the face of the party talks).

### 5.2 Cutscenes

Host-driven steps (`scenesteps`, `Scenepick` memory per copy) [repo]: N-correct. Watchers that load late get the
cutscene's step from the host's stream as today. **Skip: nothing to build** (P2, 2026-12-08): the game has no
player cutscene skip [IL: no skip, stop or speed-up member on the cutscene, UI or input types; `CutscenePlayerData.Stop`
is called by scripts and cheats only; `NOTES.md` 2026-12-08]. The unanimous-skip rule first proposed here is dropped. The
skips that do exist are the rest camp's phase skip and the kingdom's skip-day (both host-run today) and dialogue lines
(section 5.1).

### 5.3 Kingdom

Host manages the kingdom; joined copies have a view (`Kingdomview`, `Kingdomscreen`) and every change there is refused
(#269, view only) [repo]. P2 keeps that (the host's mod window lists who else is looking) and asks the owner whether a
joined player should be able to take the kingdom over; the lock below is for that later step. With several players: one **kingdom seat** at a time (a lock held by the player whose advisor screen is open,
released on close or after 2 minutes idle), so two players cannot assign the same advisor or start two projects with
the same build points. Everyone else sees the view. The lock is a verb with one holder, shown in the window.

### 5.4 Camp, rest, party screen, vendors, loot

- **Camp**: watch slots and camp roles are per character (`Campnote` loops over slots, `CampnoteAnswer(toPlayer)`)
  [repo]: the owner of each character answers for it; the host starts and ends the rest. Change: none beyond seats.
  Camp ask (`camp.ask`) from several players at once: one rest, the later asks answered "already resting".
- **Party screen opened by the story** (#310): host only; joined copies see the host's pick. Requests from joined
  copies are per player already (`Partyask` with `for`).
- **Level-up**: each owner levels their own characters; independent, already checked per owner (#628 refuses another
  player's respec).
- **Vendors and shared gold**: purchases are host-applied in arrival order (`TakeGold`); two players buying with the
  last gold: the second is refused with the new balance. Shared stash: the host's inventory is the truth.
- **Loot window** (`Lootwin`): takes are requests; the second take of the same stack gets what is left.

### 5.5 Pause and slow-down

Anyone may pause; the host orders pause changes and echoes them (`whopaused`) [repo]. With four people, pauses
cross more often. Keep the rule (pause is cheap and safe) and fix the display: notices become a short queue with the
seat's colour, so "paused by seat 2" is not overwritten by "unpaused by seat 3" (`_pauseByPlayer`, `PauseByNotice`,
`Session.cs:3340-3373`, and `_pauseWhileOut*` at 1943-1968). Hold-to-play already counts holders (`HoldSlow`).

## 6. Join, rejoin and late join

Today [repo]: a Hello is checked (version, mods, DLCs, switches), the player gets an id and their remembered
characters, and the host sends a save to that player only (`_joining`, `_needSave`, `only` sets). The client reconnects
by itself after a link loss (`_rejoinFactory`); the host keeps its characters for it (`_departed`). If the host drops,
each joined copy plays alone and backs up (#550, no host migration).

Changes for several players:

| Case | Today | With N players |
|---|---|---|
| A newcomer while another is still loading | `_newcomerWaiting`, `_blockedFor`, `_handoffRefusedSince` are one flag and one clock for all newcomers (`Session.cs:5055, 5136-5152`); the fallback clears it for everyone | per-newcomer wait (`Dictionary<seat, since>`), or derive the flag from `_joining` |
| A newcomer during a save transfer | waits for the transfer to finish (`SendLatestSave` refuses while `_saveQueue` is busy) | if the save being sent is the one the newcomer needs, add them to the running transfer from piece 0 (the source is a file, the read is shared, each connection has its own bulk lane); else queue |
| Waiting for loaders before the next hand-over | one `_awaitingSince` for all (`Session.cs:272, 3056, 5115`): a later send resets the clock for all; the timeout clears every waiter | per-player since; expire per player; a new hand-over waits only for players in the area it concerns |
| Load-time limits | `Loadlimit._peer` keeps the largest load any player reported, never lowered until the session ends (`Loadlimit.cs:62-72`) | per seat, `Longest` over connected seats |
| Rejoin | new player id, characters given back by identity | same seat, nothing to give back (section 2.2) |
| Late join mid-fight | fallback save after 10 s if the host cannot save (`NewcomerWaitSeconds`) | unchanged; per newcomer |
| Two joiners in one second | handled one at a time in arrival order | unchanged; the save transfer is shared |
| Host drops | each joined copy alone, backup first (#550) | unchanged (D5: no migration); all three keep their backups, and the rejoin flow brings all three back when the host returns |
| Full session | "The session is full (8 players besides the host)" | `maxjoiners` (N1) |

Notices (`LeaveNotice`, `SaveNotice`, `TravelNotice`) are single strings that the next event overwrites
(`Session.cs:6629, 6711, 1316`): replace them with a queue of the last few lines, and the save notice with a summary
("sending the save: seat 1 done, seat 2 63%, seat 3 waiting").

## 7. Save hand-over to N players

Today [repo]: one save is made and streamed to the recipient set (`to`, `Session.cs:2994-2998`) from one open file;
each recipient's progress and delivery are tracked per player (`_sendSentAt`, `_sendStartFor`, `_saveDelivered`);
`savedelta` sends only the zip parts a player lacks (`PartsHave`/`PartsMiss` per player); one hand-over state machine
(`Handoff { Idle, Settling, Saving }`, `Session.cs:411`) and one save in flight (`_saveQueue`, `_saveSource`,
`_saveLeft`).

That is the right shape for N: **one save, many recipients**. Keep one hand-over at a time. Changes:

1. **Join a running transfer** (section 6).
2. **Per-recipient delta.** Each recipient may hold a different base (one loaded the last hand-over, a newcomer has
   none). `savedelta` already answers per player; check that the parts list sent to one recipient is not reused for
   another, and that a recipient with no base gets the whole file in the same transfer. [repo: per-player `NotePartsHave`;
   the sharing of one transfer across different bases is unverified]
3. **Gate per player** (`_awaitingReady`, section 6): one slow loader must not hold the next hand-over for the others
   longer than its own timeout.
4. **Coalesce save asks** from several players (section 3.2).
5. **Timing line per player**: `NoteSaveSent` uses the global `_sendStartedAt` (`Session.cs:1367`) instead of
   `_sendStartFor[id]`; per-player save timing in the log is wrong for late recipients.
6. **Upload budget.** Three 20 MB transfers at once take ~50 s on a 10 Mbit/s upload (section 1.3). The P2P bulk poll
   budget is per peer already; the stall of all by one far peer is the session's one save cursor (N2, risks C1/C2).
   The test link can now show it: `LagTransport.SharedUploadBytesPerSecond` and the `four-home` profile (risk C7).
7. **Backups.** `Solobackup` on every joined copy: each makes its own backup before loading the host's save after a
   solo stretch. No change.

## 8. Inventory: every place that assumes one joined player

Four read-only sweeps on 2026-12-08 (Session.cs; the other game-free rule files; `src/Game/` and `Main.cs`; the
transport, the bot and the harness), then the findings that decide a design point were checked by hand. "Breaks"
means a wrong outcome with three or four players; "degrades" means a worse experience or a slower path; "cosmetic"
means a wrong word. Line numbers are `main` at `55bb420`.

### 8.1 Session and rules (game-free)

| Where | What | Assumption | Effect | Fix (follow-up task) |
|---|---|---|---|---|
| `Session.cs:272, 3056, 5115` | `_awaitingSince` | one clock for every player still loading | degrades: one slow loader's timeout clears all waiters; a later send restarts the clock for all | per-player since (F2) |
| `Session.cs:5055, 5136-5152` | `_newcomerWaiting`, `_blockedFor`, `_handoffRefusedSince` | one newcomer at a time | degrades: a second newcomer inherits the first one's timer; the fallback clears it for both | per newcomer (F3) |
| `Session.cs:5119-5122` (+ 8249, 8370, 8946) | `_awaitingReady.Count == 0` gate | any loader blocks every hand-over | degrades with N | per area / per player (F2) |
| `Session.cs:3000-3010` | `SendSaveFileAs` with a save in flight | one save stream; a newer one replaces the running one | degrades: callers guard it today (`SendLatestSave` at 2909, the hand-over tick at 5122), so a second newcomer waits; becomes "join the running transfer" (section 6) | design step P2 |
| `Session.cs:1367` | `NoteSaveSent` | uses global `_sendStartedAt` | cosmetic (log timing) | `_sendStartFor[id]` (F4) |
| `Session.cs:7848` | `_checkAnsweredAt` | one limiter for all players' check asks | cosmetic | per player or drop (F5) |
| `Session.cs:1943-1968` | `_pauseWhileOut*` | last pause change while the host saves | degrades (attribution only; the final state is right) | keep a list (F6) |
| `Session.cs:3340-3373` | `_pauseByPlayer`, `PauseByNotice` | one "paused by" line | cosmetic | notice queue (F6) |
| `Session.cs:6629, 6711, 1316, 3061` | `LeaveNotice`, `SaveNotice`, `TravelNotice`, `SwitchNotice` | one line per kind | cosmetic | notice queue (F6) |
| `Session.cs:5436-5443` | `TravelSay` | one text to all joined copies | degrades: players already in the area get "follow" text | per player by `_playerArea` (F7) |
| `Session.cs:2169` | `Id = _nextPlayerId++` | id per connection, new on rejoin | degrades: ownership needs the `_departed` side table | seats (P0) |
| `Session.cs:6303`, `P2PTransport.cs:60,195,457` | `MaxPlayers = 8` (two meanings) | none supported; off by one between them | degrades | `maxjoiners` (N1, F1) |
| `Loadlimit.cs:62-72` | `_peer` | one number for every peer, kept as the max until the session ends | degrades: a slow player who left keeps stretching waits | per seat (F8) |
| `GameBridge.Mercask.cs:28-29, 183-201` (rule `Mercask.cs:124`) | `_mercBusy`, `_mercLastChooser` | one hire in flight for the whole host; the window goes to whoever chose the last answer of the conversation | degrades: a second player's hire is refused while another's is made; with several players answering in turn, the window can open for the wrong one [guess] | per conversation and per player (F9) |
| `Joincheck.cs:97, 138, 145` | fallback name `"player 2"` | the only other player | cosmetic, but names the wrong copy in "must change" lines | `"player " + seat` (F10) |
| `Gearowner.cs:128` | wearer contest by ordinal string | ids sort as strings ("10" < "2") | cosmetic with ids 1-4 | numeric/seat order (F11) |
| `Decisions.cs:15` | file comment "Nothing in the mod uses it yet" | stale | cosmetic | fix comment (F12) |
| `Session.cs:10644, 10722`, `Main.cs:356-360` | feature and hook labels "player 2" | wording | cosmetic | "a joined player" (F12) |

### 8.2 Bot and harness

| Where | What | Assumption | Fix |
|---|---|---|---|
| `TestBot.cs:611-614`, `Session.cs:3848-3856` | `C` lines: `SendBot("do|step|text")` → `ToPlayers` | every joined copy runs every `C` line | address: `do|step|letter|text` (B1) |
| `TestBot.cs:421-422` | reply matched by step only | first reply wins | match (step, letter) (B1) |
| `TestBot.cs:113, 349-357, 1009-1021` | `_clientAnnounced`, one `_clientCopy`, one `VersionRefusal` | one client | per letter (B2) |
| `TestBot.cs:139, 437` | `_lastC` | one client result for `expect-same` | per letter (B3) |
| `TestBot.cs:501-502, 649, 668-674, 770-793` | `{client}`, `assign X C`, owner `H`/`C`, `owned C` | first joiner / any non-host | `{c1}`..`{c3}`, `C2` owners (B3) |
| `TestBot.cs:1036, 1047-1055` | `soak-drop`, `rejoin` | every client drops at once | addressed (B1) |
| `TestBot.cs:1206` | `VersionLine(_hostCopy, _clientCopy)` | one client line | one per letter (B2) |
| `TestBot.cs:288-306` | hostlock, one `host.txt` pid | fine for N (first creator hosts) | none; letters from seats |
| `Botsteam.cs:51, 63, 124-139, 265` | one `steam-lobby.txt`; every client joins as `ClientBotName` | two accounts | per-table file; name `Client bot <n>` (B5) |
| `tests/FixtureTest.cs:50-60` | two sessions, pids 311/312 | two copies | a 4-copy variant (B6) |
| PR 650 `docs/test-pairs.md` | "run.txt per copy by construction" | conflicts with the shared autotest folder the roles need (`Botsteam.cs:38-44`, hostlock) | settle in B4 (section 9) |

### 8.3 Checked and already per player (so nobody re-checks them)

`_connToPlayer`, `Players`, `_playerPhases`, `_joining`, `_saveDelivered`, `_needSave`, `_sendSentAt`, `_sendStartFor`,
`_snapSentAt`, `_snapHeld`, `_lastResync`, `_repairAnsweredAt`, `_heardFrom`, `_connLoading`, `_playerArea`,
`_turnAnswers`/`_turnNames`, `_heldWhileSaving`, `_heldEpisode`, `_playerKeys`, `_handoffFor`; relays exclude the sender
(orders, equipment, auto-pause, hold, markers); `ToPlayersInHostArea`; `RoundTripSeconds` is the slowest peer;
precheck per peer (`_theirs`). Rules: `Entities` (player-valued dictionaries), `Verbs.Decide`, `Snapdelta` (one `Link`
per connection, shared keyframe), `Hostask`, `Partyask` (`for`/`ForMe`), `Hostturns`, `Clickhost`, `Onesided`,
`Visiblehold`, `Mercask.HireBook`, `Partywatch`. Game side: player list and assignment UI, `Campnote` slots,
`HoldSlow` counts, turn-based per-player settings, portraits per player, every `PlayerCount >= 2` gate (they mean
"at least one joiner"; `Players` includes the host). Client-only singletons (`_hostConn`, `_hostPeer`, catch-up,
incoming save) are right: a joined copy has one host.

One sweep reported the both-copies switch check as broken because the host does not relay one joined copy's switches
to the others (`Session.cs:2297`). It is not: each joined copy is compared with the host, so two joined copies that
both match the host match each other. Not a finding.

### 8.4 Not swept in depth

`Storychoice`, `Scenestep`, `Campwire`, `Zonesync`, `Activity`, `Orderorigin`, `Areadecide`, `Storybox`,
`Recordstream`, `Solobackup`, `Rejoinnote`, `SaveDelta`, `Kingdomsteps` were grepped, not read; the dialogue
routing in `GameBridge.cs` was read for section 5.1 only. The fake-game N-player suite (P0) is the net for these:
it runs the same flows with three joiners and compares every copy with the host.

## 9. Test harness for four copies

### 9.1 What exists [repo]

- Fake game: `LinklossTest`'s `Rig` (host + `Join(name)` over `PartyHub`, in memory, no ports; `Cut(p)` drops a link)
  and `EntitiesTest`'s copy of it; `LoopbackTest.cs:672-680` joins three over real TCP; the fuzzer takes
  `COOP_FUZZ_PLAYERS=1..4` but its default seeds use one or two.
- Game: two copies on one Mac over TCP 127.0.0.1:7777 (`Protocol.DefaultPort`), one shared `autotest` folder per pair
  (roles by `<run>.hostlock`, `host.txt`), results in `result-<run>.txt`, `done-<run>-<pid>.txt` per copy.
  PR 650 adds `pair.txt` (a pair id and its own save folder `KcSaves-<id>` per copy) and `autotest/port.txt` (a port
  per pair), so two pairs can run side by side on the PC.

### 9.2 Tables instead of pairs

Generalise PR 650's pair to a **table**: N copies (2-4) that play one session. Per copy: its own game folder copy on
D: (project rule), its own save folder (`KcSaves-<copy>`), its own log. Per table: one shared `autotest` folder
(junction on Windows, symlink on the Mac; the hostlock needs one folder), one port, one `run.txt`, one result file.
`table.txt` in the shared folder says `size 4`; the host waits for `size - 1` clients before step 1 (replaces
`await-client`'s first-ready).

Layout on the PC (example; real paths stay in `local/`):

```
D:\kc\copy-h\   game copy, Mods\KingmakerCoop\autotest -> D:\kc\table-a\autotest
D:\kc\copy-1\   same link
D:\kc\copy-2\   same link
D:\kc\copy-3\   same link
D:\kc\table-a\autotest\  run.txt, table.txt (size 4), port.txt (7777), host.txt, results
```

Resource budget [guess]: two copies on one Mac ran at ~8 fps [run, efficiency review]; four on the PC need the
lowest graphics settings, windowed at small size, and `COOP_TEST_SLOW`/`Loads` scaling of the bot's waits. Measure
memory with two, then three, before planning four. If four do not fit, run 3 on the PC + 1 on the Mac, which is also
the cross-machine test.

### 9.3 Bot roles and the scenario language

- Letters: `H`, `C1`, `C2`, `C3`. **`C` stays and means `C1`**, so all 219 scenario files keep their meaning in a
  table of any size. `C*` means every client (the bot waits for all replies). `always`/`retry` take any letter.
- Letter = seat (section 2.2), fixed by join order the first time and remembered with the seat, so a re-run gives
  the same letter to the same copy.
- Wire: `do|step|letter|text`; a client ignores lines for other letters; replies carry the letter; the host matches
  (step, letter) and, for `C*`, collects one per connected client.
- Tokens: `{client}` = `{c1}`; `{c2}`, `{c3}`; owners `owned C2`, `assign X C3`, `owner-is X C2`.
- `expect-same` and `expect-instep` compare the host with **every** client in the table (one line per client in the
  result). This is what makes a third, idle copy useful: it checks every scenario from a watcher's seat for free.
- Header `# players: 3` (minimum table size); a scenario needing more copies than the table has is skipped with
  "needs 3 players".
- The result file gets one version line per client.

### 9.4 New scenarios (`n-*`)

| Scenario | What it shows |
|---|---|
| `n-join` | three clients join, the host deals characters, every seat orders its own, every refusal of another seat's character |
| `n-watch` | `C1` fights with its character; `C2`, `C3` watch; attack counters by role (owner / watcher) in the result (section 4) |
| `n-drop` | `C2` drops mid-fight; the host (or the named stand-in) fights for it; `C1` and `C3` keep playing; `C2` rejoins with the same seat and characters |
| `n-late` | `C3` joins while `C1` is loading the previous hand-over and while the host is in a fight (newcomer timers) |
| `n-save` | a hand-over to three; one slow loader (`C2 load-slow`); the others are not held past its own timeout; save timings per seat |
| `n-dialog` | `C1` is the speaker; `C2` clicks another answer: it becomes a suggestion (with `dlgspeaker`), or crosses and loses (without) |
| `n-pause` | `C1` pauses, `C2` unpauses, `C3` holds slow; every copy shows both notices; the final state is the host's |
| `n-merc` | `C1` and `C2` each hire a mercenary in turn; each window opens on the right copy |
| `n-soak` | the soak with three or four copies, 30 minutes |

### 9.5 Fake game

- New `tests/NplayerTest.cs` on `LinklossTest`'s `Rig` with three joiners: the section 8 findings as failing checks
  first, then fixed one by one (each fix in its own PR with its check).
- Fuzzer: add fixed seeds with `players = 3` and `4` to the default set (a few seconds each).
- `BotTest`: parse letters, `C*`, `# players:`, and check every scenario file still parses with `C` = `C1`.

### 9.6 Across the network and on Steam

- Mac + PC over the LAN (TCP): 2 + 2, the host on either side. This is item 1 of the coordinator's list and the first
  run with real latency and two builds.
- Steam with four accounts needs four licences and four people or machines; it is the last step (M2) and needs the
  owner's friends (#151).

## 10. Phased migration plan

Each step is one PR behind a switch where it changes behaviour, with fake-game tests first; the old path stays until a
game run passes. Never "works" without a run (AGENTS.md).

### P0: per-player state and seats (game-free, ~1 week)

- F1-F12 from section 8 (small, each with a check in `NplayerTest`).
- Seats: `seat` in the entity table, given at first join, remembered with party memory; `GiveBackCharacters` becomes a
  no-op for a returning seat (old path kept behind the switch `seats`).
- Notice queue in the window.
- `maxjoiners` setting (default 3).
- Risks: party memory format change (old memory files must still load: test with a recorded one); seat ids leaking into
  decision subjects (rule: never).

### P1: the bot and the table (~1-2 weeks)

- B1-B6 (section 8.2), `table.txt`, letters = seats, `C` = `C1`, `C*`, `# players:`.
- Settle PR 650's per-copy versus shared folder question by building the table on top of it.
- First run: the whole core list from `HANDOFF.md` on a **three-copy table** with `C2` idle (only `expect-instep`).
- Risks: the PC's capacity (measure first); bot waits too short at 3-4 copies' frame rates; a regression in two-copy
  runs (run the two-copy list once on the new bot before any three-copy run).

### M1: three players

Pass criteria, all in the game on the PC: `n-join`, `n-watch`, `n-drop`, `n-late`, `n-save`, `n-pause`, `n-merc` pass;
the core scenario list passes with an idle third copy; a 15-minute soak with three copies shows no story resync and no
growing drift; the host's mod frame cost with two links is within 1.5x of one link.

### P2: people rules (~1-2 weeks)

- `dlgspeaker` (D1), unanimous cutscene skip, kingdom seat lock, stand-in choice (D3), the deal button, seat colours.
- Join a running save transfer; coalesced save asks; per-recipient delta check (section 7).
- Risks: the dialogue answer list may not be markable without new UI hooks (IL check first); the kingdom lock needs the
  advisor screen's open/close hooks (exists for the view, [guess] for the screen).

### P3: dice for watchers (~1 week + runs)

- Counters by role (owner / watcher) first, one game run, then D-1 (watchers wait) if watchers miss more than a few
  percent; D-2 (`ownerdice`) only with the owner's yes (D4), as an experiment measured against D-1.
- Risks: a watcher hold delaying on-hit effects visibly; D-2 changes who is the truth for some dice, which every
  correction path assumes is the host.

### M2: four players

Pass criteria: M1's list on a four-copy table (or 3 PC + 1 Mac); `n-soak` 30 minutes with four; the host's mod cost
with three links within 2x of one link (N3 and the bucketed digest if not); then a 2 + 2 Mac/PC session over the LAN
driven by the bot; then one human session over Steam with friends (#151 checklist, PR 653).

Risks: host CPU (three links, three digests, three save transfers); upload during hand-overs on a home line; Steam
lobby behaviour with four members (rejoin of a non-friend, #327); a fourth set of DLCs and mods to match at join.

### What is deliberately not in this plan

Lockstep, a mesh, host migration (#550: backups instead), a headless host, interest management (one party in one area),
and splitting the party across areas (the host's area is everyone's area; travel follows the host).

## 11. Decisions for the owner

Answered 2026-12-08: the owner decided D1. D2-D5 were not answered individually; the recommended defaults below
stand until the owner says otherwise.

| # | Question | Status |
|---|---|---|
| D1 | Who answers a conversation with four players? | **Decided by the owner**: the player who starts the conversation (owner of the initiator) picks the answers; the others suggest; the host for book events and conversations with no party initiator |
| D2 | Supported size | default taken: up to 4 (host + 3); the setting refuses more |
| D3 | Who plays an away or dropped player's characters? | default taken: the host; the away player may name another seat |
| D4 | Try "owner rolls its own attack dice" (host replays them)? | default taken: yes, as a switch-guarded experiment after P3's measurement |
| D5 | Host migration | default taken: stays no (#550); backups on every joined copy |

## 12. Follow-up tasks (small, safe refactors found here; not done in this PR)

F1 one `maxjoiners` cap for session and lobby · F2 per-player `_awaitingSince` and area-scoped ready gate ·
F3 per-newcomer wait (`_newcomerWaiting`, `_blockedFor`) · F4 `NoteSaveSent` per-player start · F5 per-player
`_checkAnsweredAt` · F6 notice queue (pause, leave, save, travel, switches) · F7 per-player `TravelSay` text ·
F8 `Loadlimit` per seat · F9 mercenary hire per conversation · F10 `Joincheck` fallback name · F11 `Gearowner` numeric
order · F12 stale comment and "player 2" labels · B1-B6 bot letters (section 8.2) · fuzzer seeds with 3 and 4 players.

Status 2026-12-08 (P0 and P1 pull requests): B1-B6 done (bot tables); F1 (cap 3 joiners, lobby of 4), F2 (per-player
wait for loaders), F5, F8, F10, F12 (switch labels and the Decisions comment; the hook labels in `Main.cs` wait for a
build that can regenerate the hook inventory) and seats (switch `seats`, off by default until 14 rejoin checks pass with it on: a person keeps their player id for the session;
ownership still uses the existing give-back) done. Found not to be needed on a closer read: F4 (every recipient of one
send has the same start), F11 (the keys there are unit ids, not players), the fuzzer item (it already runs 20 seeds each
with 3 and 4 joined players), and F3 is benign (the fallback save goes to every waiting newcomer at once). Left: F3 if
runs show it, F6, F7, F9.
