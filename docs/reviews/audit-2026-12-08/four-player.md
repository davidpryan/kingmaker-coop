# Four-player build: edge cases not in N-PLAYER.md section 8 (audit, 2026-12-08)

Read-only audit of `main` at `6729366` (working tree), plus the branches of open PRs 695 (P0 seats/cap/waits),
700 (dlgspeaker, standin), 683 (bot tables) and 668 (rejoinhold), read with `git show` / `git diff`. Nothing here
has run in the game or in the test suite; nothing "works". Tags: **[read]** = seen in the code at the cited lines,
**[guess]** = inference not checked. Line numbers are `main` unless a PR branch is named.

Already covered and not repeated: everything in N-PLAYER.md section 8 (single `_awaitingSince`, `_newcomerWaiting`,
notices, `TravelSay`, `MaxPlayers`, `Loadlimit`, `Mercask` slot, `Joincheck` "player 2", bot `C` lines), and the
fixes PR 695 makes (per-player `_awaitingSinceFor`, `Loadlimit` per player, `_checkAnsweredFor`, seats, cap 4).

Ranked by how likely each is to bite a real 3-4 player session (or the 3-4 copy test table, where marked).

| # | Title | Sev. | Fix risk | Effort | Open PR covers? |
|---|---|---|---|---|---|
| 1 | One player's join or resync makes every joined copy load | high | med | S-M | no |
| 2 | Stand-in takes a player's characters while they are in their own inventory / level-up window | high | low | S | introduced by 700 |
| 3 | Test table on one Steam account: all joined copies are one "person" | high (test table) | low | S | no (683 fixes names only) |
| 4 | Save pieces go at the pace of the slowest connection, even one that is not a recipient | med-high | med | S / M | no |
| 5 | A newcomer during a whole-party save transfer is sent its tail | med | low | S | no |
| 6 | Seats are off by default, but stand-in and speaker are keyed by player id | med | med | M | partly (695 seats, off) |
| 7 | Two joiners' camp asks inside one walk: two camp fires | med | low | S | no |
| 8 | Story yes/no boxes stay the host's inside a joined speaker's conversation | med | med | M | no (700 does dialogue only) |
| 9 | Held-order cap of 32 is shared by all joiners | low-med | low | S | no |
| 10 | Per-player state that survives a leave (and is inherited by a returning seat) | low-med | low | S | partly (695 `ForgetSeatState`) |
| 11 | Full table has no slack: a ghost peer blocks a substitute, silently | low-med | low | S | no |
| 12 | Test gaps: what is still 2-player only | — | — | M | partly (683, 695) |

---

## 1. One player's join or resync makes every joined copy load

**Scenario.** Host + C1 + C2 playing in step. C3 joins from the main menu (or C2 rejoins from another area, or C2's
state check asks for a fresh save and the save kept ready is out of date).

**What the code does [read].**
- Hello: if the ready save cannot be used (`TrySendReadySave` refuses when `_handoff != Idle`, `_saveQueue` busy, story
  changed, in a fight, ...; `Session.cs:8446-8462`), the host calls `RequestHandoff(name + " joined", player.Id)`
  (`Session.cs:2209-2214`). A resync ask does the same (`Session.cs:2340-2342`).
- `RequestHandoff` records the asker in `_handoffFor` (`Session.cs:5091-5092`), but that set is only read by
  `DropPlayer` (`Session.cs:6619`). When the save is written, `HandoffTick` calls `SendLatestSave()`
  (`Session.cs:5175-5180`), which calls `SendSaveFile(newest)` with `only = null` (`Session.cs:2919`), so
  `to` = every connected player (`Session.cs:3000`) and `_saveFor = null`, which also clears everyone's `_joining`,
  `_needSave`, `_saveDelivered` and puts **all** of them in `_awaitingReady` (`Session.cs:3059-3062`).
- Every recipient with auto-load loads it; the client has no "this save is not for me / I am in step" skip
  (`Session.cs:2616-2630`, `LoadHostSaveNow`).
- While anyone loads, the host pauses the whole table, in and out of combat, for up to 240 s (`AnyoneLoading`,
  `Session.cs:5792-5795`, `MaxLoadPauseSeconds = 240` at 5762).
- Only the ready-save path (#37, `Session.cs:8465`) and the fallback path (`Session.cs:2972`) send to the asker alone.

**Consequence.** With one joiner "everyone" was the asker, so this never showed. With three, each join, each rejoin
from another area and each per-player fresh-save ask gives two bystanders a loading screen (seconds to ~160 s on a
background copy, NOTES) and pauses the host for the slowest. A late joiner during a hand-over makes C1/C2 load twice in
a row (see item 5). Multiplies the dominant cost of the efficiency review (save fan-out) by three for no reason.

**Fix.** In the `Saving -> Idle` step send `only = _handoffForAll || _travelDue ? null : _handoffFor ∪ _joining ∪ _needSave`
(the newcomer and urgent askers), as the ready-save path already does. Also make `RequestHandoff` add `forPlayer` to
`_handoffFor` **before** the `if (_handoff == Handoff.Saving) return;` at `Session.cs:5090` (today harmless because the
save goes to all; with the fix, an asker who arrives while the host is writing would get nothing). Decision epochs
are already per recipient (`DecideEpochForSave(to, ...)`, `Session.cs:4104-4113`). Keep "everyone" for travel and
story-wide changes.

**Risk** med (a bystander that really was out of step now waits for its own state check; the #37 partial path is
already in use, so the rest of the machinery supports it). **Effort** S-M. **Covered by an open PR:** no.

**Test.** Fake game (`NplayerTest` from PR 695, or `LoopbackTest.cs:670-684`, which already joins three but only
counts `SavesStarted`): C1, C2 in step; C3 joins from the menu with the ready save stale; assert `j1.Loads`,
`j2.Loads` unchanged and `j3.Loads == 1`. Fuzzer: a `bystander` oracle (a player who asked for nothing and was in
step loaded a save). Bot: `n-late` (design 9.4) with `C1 expect-loads 0`.

## 2. Stand-in takes a player's characters while they are in their own inventory or level-up window (PR 700)

**Scenario.** C1 names C2 as stand-in. C1 opens the inventory (or character sheet, spellbook, vendor, level-up) for
more than 5 s and changes gear or levels up.

**What the code does.**
- `Standin.Away(code)` is `Orderorigin.IsAwayCode(code) && code != Activity.Away` (PR 700 `src/Standin.cs`, `Away`)
  [read]; `IsAwayCode` is true for every non-empty, non-game-over code (`Orderorigin.cs:154-161`) [read]; a
  full-screen window (inventory, character sheet, spellbook, journal, map, level-up, vendor, rest camp) gives a
  window code (`GameBridge.Activity.cs:12-14, 64`) [read].
- `StandinTick` grants all of C1's units to C2 after `AfterSeconds = 5` (PR 700 `Session.cs`, `StandinTick`,
  `StandinApply`) [read].
- `OwnerOf` and `AuthorityOf` both return `ControlOf` = the grant holder (`Session.cs:668-675, 864-867`) [read]. So
  during the grant: C1's `Equip` is ignored with a log line only (`Session.cs:2346-2347`) [read]; C1's level-up is
  refused by `LevelUpOwnerWhy(OwnerOf(...), fromPlayer)` (`GameBridge.cs:2264`) and C2's level-up of C1's character
  is **accepted** [read]; C1's toggles are refused (`GameBridge.Toggles.cs:136`) [read]; on C1's own copy the party
  list says C2 controls them, so `ItemuseNotYours` stops C1's own item use before sending (`GameBridge.Itemuse.cs:31`)
  [read; that the party list carries the grant: PR 700 text "the party list (OwnerId = who controls)"].
- The switch text says "the game in the background" counts as away; the code excludes it. [read, PR 700
  `Session.cs` switch row vs `Standin.Away`]

**Consequence.** The most common reason to open a window (manage your own gear, level up) hands your party to
someone else and silently undoes what you did there; a stand-in can level up a character that is not theirs.

**Fix.** Count only the Esc menu (and a drop) as "away" for the stand-in, not full-screen windows; or keep windows
but let owner-only verbs (`levelup`, `Equip`, `spellprep.*`, `item.use`, toggles) check `HomeOf` (owner) instead of
`AuthorityOf`. Fix the switch text either way.

**Risk** low. **Effort** S. **Covered:** no (the problem is introduced by PR 700).

**Test.** `StandinTest`: owner activity `inventory` for 6 s, then an `Equip` and a `levelup` from the owner are
accepted and a `levelup` from the stand-in is refused. Bot: `n-standin` + `C1 fullscreen Inventory`, wait 7 s,
`C1 equip ...`, `expect-same equipment`.

## 3. Test table on one Steam account: every joined copy is the same "person" (test table)

**Scenario.** A table of 3-4 copies on one PC (PR 683, `docs/test-tables.md`), Steam signed in on that PC.

**What the code does [read].**
- `PlayerKey` is the Steam id whenever Steam is up, whatever the transport (`Main.cs:1070`, `Main.cs:1956`,
  `SteamTransport.cs:61`).
- The memory key is the key alone when there is one: `MemoryKey` → `PartyMemory.Current` = `"<key>|"`
  (`Session.cs:7197-7202`, `PartyMemory.cs:70-75`). Names do not enter it, so PR 683's per-copy bot names
  (`Client bot <tag>`, PR 683 `Botsteam.cs:240-247`) do not separate copies.
- `NoteSharedIdentity` only handles key-less identities (`Session.cs:7121`).
- Effects: `DropPlayer` merges the leaver's units into `_departed[key]` (`units.Union(before)`, `Session.cs:6612`),
  so a rejoining C2 can get C1's characters too; PR 695 `SeatFor` gives the second live copy
  a fresh id it does not remember (PR 695 `Session.cs`, `SeatFor`), so after a double drop a copy can take another's
  seat; PR 668 `DropIdentityBack` matches by `MemoryKey` (PR 668 `Session.cs` ~line 221 of its diff), so the drop pause
  ends at once because another copy with the same key is still connected.
- [guess] whether the PC's table copies run with Steam signed in; PR 683's note ("a rejoining C2 got no character back
  while the copies shared 'Client bot'") suggests that run had no key.

**Consequence.** `n-drop`, `n-join` and the rejoinhold scenarios can pass or fail for the wrong reason on a table;
the first 3-4 copy evidence (gate M1) would be misleading. Real sessions (one account each) are not affected.

**Fix.** When `table.txt` says size > 2, the bot sets `PlayerKey = <steamid> + "#" + CopyTag(modFolder)` (test-only),
or extend `NoteSharedIdentity` to keyed identities seen on two live connections at once (then warn, as for names).

**Risk** low. **Effort** S. **Covered:** no.

**Test.** `LinklossTest` rig, three joiners with the same `PlayerKey` and different names: C2 drops and rejoins and
gets exactly its own characters; `RejoinholdTest`: the hold for C2 does not end while C1 (same key) is connected.

## 4. Save pieces go at the pace of the slowest connection, even one that is not a recipient

**Scenario.** A save to C1 and C2 while C3 is on a slow or congested link (or C3 is not a recipient but has a catch-up
pack queued in its bulk lane).

**What the code does [read].** `PumpSave` stops queuing pieces when `BulkQueued() + next > MaxBulkQueuedBytes`
(512 KB) (`Session.cs:1304-1308`, constant at 384). `BulkQueued()` is the **maximum** over every connected player
(`Session.cs:4695-4703`), recipients or not. Each piece is then queued to every recipient at once
(`ToSaveRecipients`, `Session.cs:2929-2936`).

**Consequence.** The fastest recipient receives at the slowest connection's rate; a partial save to a newcomer
(#37) waits for an unrelated player's backlog. With a 20 MB save and one far peer this is the 50 s figure of
N-PLAYER 1.3 for everyone instead of for one. (N-PLAYER N2 / 7.6 name the P2P transport's shared poll budget; this
is a separate, session-level gate.)

**Fix.** Step 1 (S, low): pass the recipients to `BulkQueued` (`_saveFor`) so non-recipients never gate. Step 2 (M,
med): per-recipient piece cursors, so a full lane skips that recipient instead of holding all (the source is one
file or one in-memory payload; each lane already queues independently).

**Covered:** no. **Test.** `NetprofileTest`/`LagTransport`: three joiners, one at a low upload speed; the other two
finish within the fast link's time; a non-recipient with 1 MB queued does not delay a newcomer-only save.

## 5. A newcomer during a whole-party save transfer is sent its tail

**Scenario.** The host is streaming a save to C1 and C2 (`_saveFor == null`, "everyone"); C3 says Hello.

**What the code does [read].** `_saveFor` is null whenever the save goes to all players connected at its start
(`Session.cs:3059`). `ToSaveRecipients` and `AnySaveRecipient` read the live `_connToPlayer` each piece
(`Session.cs:2929-2936, 1825-1830`), so C3 gets every remaining `SaveChunk` and the `SaveEnd`. Its client drops them
(no `SaveBegin`: `_incomingSave == null`, `Session.cs:2557-2558, 2569`). The Hello path does not narrow `_saveFor`
(`Session.cs:2170-2214`). PR 695's `ForgetSeatState` removes a returning seat from a non-null `_saveFor` only.

**Consequence.** Up to ~20 MB of wasted upload to the newcomer, competing with the real recipients (and gating them,
item 4); C3's own save then waits for C1/C2 to finish loading (`_awaitingReady`) and, with item 1, makes them load
again.

**Fix.** Always set `_saveFor = new HashSet<int>(to)` (never null) when a transfer starts. **Risk** low (the field is
only read by the recipient filters, `Session.cs:1827, 2933, 5618`). **Effort** S. **Covered:** no.

**Test.** Fake game: start a 2 MB save to two joiners, welcome a third mid-transfer; assert the third connection got
no `SaveChunk`/`SaveEnd` and the first two got the whole file.

## 6. Seats are off by default, but stand-in and speaker are keyed by player id

**Scenario.** PRs 695 + 700 + 668 merged with defaults: `seats` off ("14 existing rejoin checks fail", PR 695 body),
`standin` and `dlgspeaker` on. C2 is C1's stand-in; C2's link blips (668 reconnects in 0.5-8 s).

**What the code does [read].** Without seats every Hello gets `_nextPlayerId++` (`Session.cs:2170`). `StandinBook`
keys by player id (PR 700 `Standin.cs`: "Keyed by player id, which the switch seats makes stable"). C1's client keeps
`_standinWanted = 2` and sends it again after each Welcome (PR 700 `Session.cs`, Lobby handler), but the host refuses
it once id 2 is gone ("that player is not in the session", `StandinBook.Name`) and C1 falls back to the host. The
conversation speaker is a player id too (PR 700 `Dlgspeaker.cs`, `_speaker`); a speaker who blips returns with a new id
and the 10 s away/gone rule hands the conversation to the host, even when the 668 hold brought them back in 3 s.

**Consequence.** Every short drop silently resets who stands in for whom and who speaks; the 3-4 player features
quietly degrade to the host rule after the first blip.

**Fix.** Either finish seats (rework the 14 rejoin checks, then default on) before 700's features default on, or key
`StandinBook` and `DialogSpeaker` by `MemoryKey(identity)` and map to the current player id at use.

**Risk** med (touches rejoin paths). **Effort** M. **Covered:** partly (695 introduces seats, off).

**Test.** `StandinTest` with `seats` off: the stand-in drops and rejoins; C1's choice holds. `DlgspeakerTest`: the
speaker drops for 3 s under `rejoinhold` and is the speaker again.

## 7. Two joiners' camp asks inside one walk: two camp fires

**Scenario.** C1 and C2 both click "camp" within a second (different spots).

**What the code does [read].** `ApplyCampAsk` refuses only when `CurrentMode == Rest` (`GameBridge.cs:4245-4246`);
the debounce is per asker (`ConfirmCampAskDue`, key `"camp.ask|" + fromPlayer`, `GameBridge.Confirm.cs:219-224`).
Between C1's ask and the party reaching the fire the mode is not `Rest`, so C2's ask runs `SpawnCampPlace` again
(`GameBridge.cs:4262-4263`) and re-targets the leader (`GameBridge.cs:4269-4280`).

**Consequence** [guess on the game's behaviour]: two camp fires in the area, the leader walks to the second, C1 is told
"placed" and nothing happens at their spot. N-PLAYER 5.4 assumes the second asker gets "already resting"; that holds
only after the party is in `Rest`.

**Fix.** A host-wide "camp being placed (by X) until Rest starts or 15 s" in `CampNotes`; the second ask is answered
"the party is already going to camp (asked by X)". **Risk** low. **Effort** S. **Covered:** no.

**Test.** Game-free rule in `Campnote` with `CampnoteTest`: two asks 0.5 s apart, the second refused with the
first asker's name. Bot: `n-camp` with `C1 camp-ask` and `C2 camp-ask` in one step; `H expect camp-fires 1`.

## 8. Story yes/no boxes stay the host's inside a joined speaker's conversation

**Scenario.** C2 started a conversation (speaker under D1, PR 700); one of its answers raises a `ShowDialogBox`
("Are you sure?", a story choice).

**What the code does [read].** Story boxes are answered by the host only; a joined copy shows no box and waits for
the host's click (`Storybox.cs:4-17`). PR 700's speaker rule covers conversation answers only (`Dlgspeaker.cs`
`Ask`).

**Consequence.** The speaker picks the answer, then the host must confirm it, or the host's idle box blocks the
party. The owner's decision D1 is broken exactly at the irreversible choices.

**Fix.** While a conversation is open and its speaker is a joined player, route the box answer to the speaker (the
same suggestion line for the others); host otherwise. **Risk** med. **Effort** M. **Covered:** no.

**Test.** Game-free: `StoryBoxes` with a speaker id; the speaker's `box.answer` is taken, another joiner's is a
suggestion. Bot: `n-dialog` extended with a box answer (scenario `dialog-story-state` style).

## 9. Held-order cap of 32 is shared by all joiners

**What the code does [read].** While the host writes a save, orders are held up to `HoldWhileSavingMax = 32` in one
list for all players (`Session.cs:4263, 4334-4338`); past that each order is refused "too many orders while the host
was saving".

**Consequence.** With three joiners clicking in a fight during an autosave, one fast clicker fills the list and the
others' orders are refused (their copies stop the unit). Was sized for one joiner.

**Fix.** Per-player cap (e.g. 32 per player, or 32 × players). **Risk** low. **Effort** S. **Covered:** no.

**Test.** `LoopbackTest`/`NplayerTest`: three joiners send 20 orders each while `SaveInProgress`; every player gets
its orders replayed, in its own order.

## 10. Per-player state that survives a leave, and is inherited by a returning seat

**What the code does [read].** `DropPlayer` (`Session.cs:6582-6646`) does not remove `_playerAct` (`Session.cs:7521`,
cleared only in `ResetActivity` 7570), `_playerLight`, `_catchUpAnsweredAt`, `_reportWrittenAt` (cleared only in
`ResetRecover`, 7504), `_refusalTimes` (4587), `_heldEpisode`. PR 695's `ForgetSeatState` covers the save and
handoff dictionaries but not these. Game side keyed by player id and never forgotten on leave:
`_tbClientSettings` (`GameBridge.Turns.cs:121`, its warnings stay in `Session.Warnings`, whose cap of 20 is shared,
`Session.cs:3306`), `_tbmoreClientAuto` (`GameBridge.Tbmore.cs:215`), `_rngTheirs*` (`GameBridge.Rng.cs:74-76`),
`_portraitsHeld` (`GameBridge.Portraits.cs:104`), `_shHostSums` (`GameBridge.StateHash.cs:114`).

**Consequence.** With seats on, a returning seat starts with its old activity (e.g. `esc`) until its first
keep-alive, so the stand-in and speaker rules (item 2, 6) may see it as away for a moment; a leaver's turn-based
mismatch warning stays in the host's window. Mostly cosmetic, but it grows with every rejoin of three players.

**Fix.** One `ForgetPlayer(id)` hook called from `DropPlayer` and `SeatFor` that every per-player dictionary
registers with (self-registering, like `OwnerPart`). **Risk** low. **Effort** S. **Covered:** partly (695).

**Test.** `NplayerTest` with seats: C1 reports `esc`, drops, rejoins; `PlayerActivity(1) == ""` before its first
keep-alive; the host's warnings hold no line for a player who left.

## 11. Full table has no slack: a ghost peer blocks a substitute, silently

**What the code does.** PR 695 sets the lobby to 4 members and the P2P host to accept at most 3 peers
(`P2PTransport.cs` on the PR branch, `_peers.Count >= MaxPlayers - 1`) [read]. A refused `KConnect` is dropped
without an answer (`P2PTransport.cs:452-456`) [read], so the joiner only sees its own 30 s connect timeout
(`ConnectTimeoutSeconds`, `P2PTransport.cs:80, 282`) [read]. A player who crashed keeps a `Peer` until the host's
silence timeout and [guess] a lobby seat until Steam notices; the same account restarting is handled (`Run` check,
`P2PTransport.cs:449`), a **different** person replacing them is not.

**Consequence.** "A swaps in for B" in a full four-player game fails with a generic timeout for as long as the ghost
holds the slot.

**Fix.** Answer a refused connect with a reason packet (`KReject` "the session is full"), and let the host drop a
peer that has been silent > N s when a lobby member asks to connect. **Risk** low. **Effort** S. **Covered:** no.

**Test.** `P2PTest`: three peers, one goes silent; a fourth lobby member's connect gets the "full" reason, and is
accepted once the silent one is dropped.

## 12. Test gaps: what still runs only with two players

[read unless marked]
- **Fuzzer** (`tests/FuzzTest.cs`): 3 and 4 joiners run 20 fixed seeds each (`FuzzTest.cs:1007-1012`). Its step kinds
  (`FuzzTest.cs:593`) are order, assign, pause, save, load, resync, area, story, check, cut, hostcut, lag, unreliable
  snapshots; no dialogue, loot, equipment, vendor, camp, level-up, mercenary, stand-in or speaker steps. A join is only
  ever by the last player (`FuzzTest.cs:581`). Steps are spread at random, 0-4 s apart (`FuzzTest.cs:596`), so two
  joiners acting on the same target in the same frame is rare by construction. No oracle catches item 1 (a bystander
  load) or item 5 (tail pieces); `settle`/`quiet` only look at the end.
- **Fake-game suites with three joiners**: `LinklossTest` rig, `EntitiesTest`, PR 695 `NplayerTest`, PR 668
  `RejoinholdTest`, PR 700 `StandinTest`, PR 683 `BotTest.Tables` (two joined). `LoopbackTest.cs:670-684` joins three
  but asserts only the host's save count.
- **Two-player only**: equipment wearer contest (#382), loot window refusals, vendor stock, spell preparation, toggles,
  item use, camp, party ask, level-up, mercenary, story boxes, rejoin give-back with a reassigned character, the save
  delta per recipient base (N-PLAYER 7.2 says unverified), decision epochs for a partial save while another copy loads.
- **Bot** (PR 683): METRICS keep C1's counters only and the soak is two-copy (PR 683 body); no `n-camp`, `n-equip`,
  `n-late` yet (design 9.4 lists `n-late`, `n-save`, `n-merc`).

**Suggested additions (M).** A fuzzer `simul` step (two joiners, same timestamp, same unit/target/item), loot and
equipment steps on the fake inventory, a `bystander` oracle; `NplayerTest` checks for items 1, 4, 5, 9, 10; bot
scenarios `n-late` (C3 joins during C1's load: item 1 and 5), `n-camp` (item 7), `n-standin-window` (item 2).
