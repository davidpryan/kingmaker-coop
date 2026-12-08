# Edge cases with three or four players (sweep of 2026-12-08)

Six read-only sweeps of `main` plus the open PRs 683 (bot tables), 695 (seats, cap of four, per-player waits) and 700
(conversation speaker, stand-ins), checked against `docs/design/N-PLAYER.md` section 8 so that nothing listed there is
reported again. **Nothing here has run in the game.** "Proven" means a fake-game check failed before the fix (the
scratch suites are not committed; the fixed ones are in `tests/NedgeTest.cs`). Line numbers in the sweep sections are
on that merged base (main `6729366` + 683 + 695 + 700), so they drift; search for the named member.

Severity: **stuck** (a player waits on something that does not come), **desync** (copies disagree and nothing repairs
it), **wrong-outcome** (the game does something nobody asked for), **degrades** (slower, noisier, more loads),
**cosmetic** (wrong words). No crash-class finding.

## Ranked: what to fix first

| # | id | what | severity | confidence | where it goes |
|---|---|---|---|---|---|
| 1 | A1 = E3 | A stand-in takes control of the owner's characters while she is in **her own** inventory, spellbook, level-up or character sheet (`Standin.Away` counts those windows); her gear changes are undone, her spell preparation and level-up refused | wrong-outcome | proven | **fixed in PR 700** (d7ba5f5): `Away` is only Esc, save/load, settings and the kingdom screens; the named stand-in gets the same 5 s grace |
| 2 | B2 | A save owed to everyone (camp, hire, a loaded save) is dropped when a rejoiner gets the 10 s fallback save | desync | proven | **fixed in this PR** |
| 3 | E1 | Pick-ups made in another area are taken from the host's area when the copy comes back without a save | wrong-outcome | proven | **fixed in this PR** |
| 4 | D3, D5 | The host never takes the conversation over from a speaker who is connected but loading, in another area or alt-tabbed; a hand-over may go to such a player | stuck | rule proven | **fixed in PR 700**: `DlgspeakerPresent` at start, in the 10 s take-over and for hand-overs |
| 5 | C3 | The host travels while one player still loads: the others get no travel line and no snapshots for 120-1800 s | stuck | proven | **fixed in this PR**: `TravelBlocked` runs in the waiting-for-loaders branch too, with its own wording |
| 6 | C4 | A newcomer at the main menu waits for an unrelated player's load; the 10 s fallback cannot fire | stuck | proven | **fixed in this PR**: a newcomer-only hand-over waits only on its own recipients' loads |
| 7 | B1 | A join or rejoin from another area makes everyone in step load the fresh save | degrades (big with 4) | proven | **fixed in this PR** for hand-overs asked only for joining players; a state check's ask still goes to everyone (others are usually out of step too; an opted-out copy still gets it to load by hand) |
| 8 | C1 | Another player's busy bulk lane holds a newcomer's save | stuck (bounded) | proven | **fixed in this PR** |
| 9 | B3, B4 | A stand-in is remembered by player id: after a host restart it can name the wrong person; with `seats` off it is lost when the stand-in reconnects | wrong-outcome | proven | PR 700 / seats work: name the stand-in by identity |
| 10 | B5, B6 | Seats: an id handed to a second live copy is not recorded, so a new person can inherit its characters; bot copies sharing one Steam key swap characters on a double drop | wrong-outcome | proven | B5 **fixed in PR 714** (with U1); B6 open |
| 11 | E4 | Zone and health-trigger events are used up on a copy in another area or loading | desync | read in code | **fixed in this PR** (game part, compiled, not run): left in the store while the copy is not in the host's area |
| 12 | A2 | One held-while-saving cap for all players: one busy player's 32 orders refuse everyone else's | degrades | proven | **fixed in this PR** |
| 13 | C2 | A save to several players goes at the slowest one's speed (one file cursor) | degrades | proven | design step (section 7, "join a running transfer") |
| 14 | D1, D2 | Speaker forgotten when the previous conversation closes late; a chained conversation silently flips the speaker to the host | degrades | rule proven | **fixed in PR 700** |
| 14b | D4, D7, D6 | The role does not go back to a returning speaker; the take-over goes to the host even when the host is away; any player's "continue" sets the mercenary chooser | degrades / wrong-outcome (guess) | D4 proven, rest read in code | **open** (not changed in PR 700) |
| 15 | E2 | Two players' vendor deals in the same second leave both with wrong gold for 10-16 s | degrades | proven | **fixed in this PR**: the host sends `vendor.done` to the trader; the next copy of the host's belongings ends the hold. A build without it keeps the old rule |
| 16 | A3-A7, E6 | Last asker wins silently: world-map pause toggles twice, a lever used twice, two party picks, two exits, two takes of the last item | wrong-outcome (minor) | read in code | **fixed in this PR** (host decides, game parts compiled, not run): the pause key sends `want=stop/go` and the host toggles only if needed (A3); another player's use of the same object within 2 s is refused (A4: both the click-to-host request and the arrival of a walk-up order on the host, which also covers the host's own characters); a second party pick or a different exit within 10/8 s from another player is refused naming the first (A5, A6/E6, `src/Firstclaim.cs`); A7 as above |
| 17 | U3 | A late joiner whose save holds a running cutscene lets it go for good after 10 s | degrades | rule proven | **fixed in this PR**: a restored scene waits `QuietSeconds` (60 s), not counting an open conversation |
| 18 | B9 | Public lobby: remembered players are asked about again after a host restart (`MustAskHost` looks `_departed` up by the full identity, never matching a keyed one) | not a bug as tested | read in code | **not changed**: the fix broke `steam-public-approval` (BotTest), which expects a remembered player to be refused again from memory after the re-host; the lookup is odd but the behaviour is the tested one |
| 19 | C5 | Every limit uses the slowest player's load time, not the player's own | degrades | read in code | `Loadlimit.ScaleFor(floor, who)` (on PR 695) |
| 19b | A7, E5, A10, C8 | A second take of the same item vanishes without a word; the area's loot list goes to every player instead of the asker; a crossed pause names "the host" when it was another player; "Sent" waits on non-recipients | degrades / cosmetic | A7 proven, rest read in code | **fixed in this PR** |
| 20 | rest | A8-A11, B7, B8, B10, C6-C10, D4, D6-D14, E5, E7-E9, U1, U2, U4, U5 | degrades / cosmetic | mixed | see the sweep sections |
| 21 | D6-D11, D13, D14, E7-E9, U2, U4, U5 | Second-half follow-ups (2026-12-08) | mixed | fake-game checks that fail before | **fixed**: E7 PR 754 (exit held once while another player levels up or trades), D7 PR 757 (take-over to the first present player), D6+D11 PR 758 (hire chooser is the speaker; headless dialogs run), D10 PR 760 (one hand button per player), D8/D9/D13/D14 PR 762 (suggestion bookkeeping), E8+E9 PR 764 (take hints per player, gold by container), U4 PR 765 (players' activity relayed to every copy), U5 PR 767 (speaker answers story boxes, opt-in switch `boxspeaker`), U2 PR 771 (joined copies keep 3 save bases; the first hand-over after a join still sends the whole file). None run in the game. D4 and A9/D12 went to the part-1 thread |

Corrections to N-PLAYER.md section 8 (from the sweeps): `_mercBusy` is set and cleared inside one call, so only the
`_mercLastChooser` half of F9 is real; F5 (`_checkAnsweredAt`) is already per player on PR 695; N2 blames P2P's
shared poll budget, but that budget is per peer, and the real coupling is C1/C2 in the session; section 6's "the host
sends a save to that player only" held only for the kept-ready path (B1, now fixed); 1.3 quotes run B's 67 MB as run C.

## Architecture suggestions (merged from the six sweeps)

1. **One person key** on `PlayerInfo`, made once at the Hello, for everything that outlives a connection: seats,
   `_departed`, the stand-in book, the client's chosen stand-in, bot letters (B3-B6, B10). And **one registered "forget
   this player" place** with a suite check that every player-keyed field is in it (U1).
2. **Explicit recipient sets for every save**, never "null = whoever is connected now" (B1, B2, B8, C1, C4, C8).
3. **Requests carry the state the asker saw or wants** and the host applies them compare-and-set, naming the winner in
   the refusal (A3-A7, E6). Add a fake-game "same object, same tick" fuzz domain with three joiners.
4. **Separate "owns the character" from "controls it now"** in the request gates (A1/E3); personal verbs (equip,
   level-up, spell preparation, item use from the inventory) follow the owner.
5. **One "present" check** (connected, in the host's area, not loading, not away) shared by the speaker rule, the
   stand-in rule and the mercenary chooser, and one rule for decisions with a single owner (speaker, hire, camp, later
   the kingdom seat) (D3, D5, D7, D6, U5, F9).
6. **Per-player quotas for every host-side queue and limiter** (A2, C5).
7. **Re-tell current state on Welcome** (speaker, stand-in, pause-by), since with seats a rejoin no longer looks like a
   change to the host's tick code (B7); catch late joiners up through the record stream (U3, U4).
8. **Per-recipient save cursors** over a shared window of recent pieces, together with section 7's "join a running
   transfer" (C2), and a set of save bases per player so `savedelta` stays useful with 3-4 players (U2).
9. **Test realism**: `LagTransport`'s upload speed is per connection, so with three joiners it gives the host three
   times its real upload and cannot model one slow player (C7). Make it a shared host budget plus per-link caps.


## Sweep A: simultaneous actions and message ordering with 3-4 players (nbase cbedaa9, 2026-12-08)

Scope: requests that several joined players send the host at about the same moment, relays, ack/seq keys, ids made
from per-client counters, and "last sender wins" state. Line numbers are `nbase` (cbedaa9). Proof tests are in the
throwaway worktree `(scratch suite, not committed)` (`COOP_TEST_PORT_OFFSET=3000 tools/test-quiet.sh Sweepa`: 5 "BUG if FAIL"
checks fail as predicted, 3 setup checks pass). Nothing in the repository was changed.

### Findings

| id | where (nbase) | scenario | effect | severity | confidence | proposed fix (small) | small game-free PR? |
|---|---|---|---|---|---|---|---|
| A1 | `Standin.cs:51-58` (Away counts every window code), `Session.cs:5010` (SyncEquipment: "mine" = OwnerOf = control), `Session.cs:2462` (Equip gate: AuthorityOf), `Session.cs:728` (VerbGate), `GameBridge.cs:2269` (level-up: OwnerOf) | P2 names P3 as stand-in (switch `standin`, on by default). P2 opens **her own inventory / spellbook / level-up / character sheet** for > 5 s. `inventory`, `spellbook`, `levelup`, `character`, `vendor` are away codes, so the host grants P2's characters to P3. P2 equips a sword on her Amiri in that window. | P2's copy no longer counts Amiri as hers: it stops sending her equipment and puts back P3's copy's list every second, so **her edit is undone while she makes it**; the host never gets it; after she closes the window the sword is gone everywhere. Her spell preparation (`spellprep.book`) is refused by VerbGate as "Amiri is P3's character"; her level-up commit (`levelup`) and inventory item use (`item.use`) are refused the same way. Meanwhile P3 may level up / re-equip P2's characters. Needs 3+ players (owner, stand-in, host). | wrong-outcome (lost edits, refused level-up) | **proven by test** (SweepaTest.StandinInventory: host and Ann both end with `,` instead of `sword,`; spellprep refused 1) | Narrow `Standin.Away` to Esc / settings / save-load / kingdom / generic `window` (not the party windows where the owner edits her own characters), and/or give the gates an owner path: requests about one's own characters' build (equip, levelup, spellprep, item.use, toggles) pass when `HomeOf(unit) == asker` and the grant reason is `standin`; SyncEquipment treats `HomeOf == LocalId` with a `standin` grant as mine. | yes (Standin.cs + Session.cs; game layer only for the level-up check) |
| A2 | `Session.cs:4381, 4452` (`HoldWhileSavingMax = 32`, `_heldWhileSaving.Count` over all players) | Host writes a save (~10 s). P2 clicks around and sends 32 orders; P3 sends one. | P3's single order is refused ("too many orders while the host was saving") and so is everything else P3 sends until the save ends; P2's spam starves P3 and P4. The cap was sized for one joiner. | degrades | **proven by test** (SweepaTest.HoldCap: held 32, P3's dropped 1) | Count per player: `_heldWhileSaving.Count(h => h.PlayerId == player.Id) >= HoldWhileSavingMax` (keep a global ceiling of `HoldWhileSavingMax * MaxJoiners` for memory). | yes |
| A3 | `GameBridge.cs:2690-2692` (`case "break": rules.OnBreak()`, the game's toggle), `GameBridge.cs:2623-2633` (de-dupe per copy only), `Maptravel.cs:36-42` (refusal only for journey-starting kinds) | World map, party walking. P2 and P3 both press the pause/continue key (space) within a round trip; or the host presses it and P2 does too. | Host toggles twice: stop then resume. Both askers wanted "stop"; the party keeps walking (and the clock and encounter rolls run). Answer lines say "travel paused" then "travel resumed". More likely with each extra player. | wrong-outcome (minor) | read in code | Send the asker's intent with the click (`want=stop/go` read from its own `TravelData.Walking`/`PartyInTravel`), and on the host run `OnBreak` only when the state differs from `want` (else answer "already stopped"). A one-line rule in `MapTravelNotes` (game-free) + two lines in the game layer. | rule part yes; needs a GameBridge line |
| A4 | `GameBridge.Local.cs:643-662` (`ApplyInteractRequest`: runs `c.Interact(user)` for every request, no check of the state the asker saw), `Clickhost.cs:124-135` (request carries tag, user, mode only) | P2 and P3 both click the same Direct lever/button (route Host, nothing done locally) within a round trip. Same for walk-up doors/levers (Approach): each player's relayed `UnitInteractWithObject` runs its own `Interact` on the host. | Host runs two uses: a toggling device or door ends where it started; story triggers on the object fire twice. Both players saw "used". | wrong-outcome | read in code (that a second `Interact` toggles back is a guess from the device/door kinds) | Request carries `seen` = the object state on the asker's copy (`ObjectState(d)`, already computed for `local.objects`); host refuses a mode-`all` use when the host's state no longer equals `seen` ("already used by <player>"). Same idea for the Approach arrival if cheap. | rule part yes (Clickhost.Request/HostRefuses), game line to compare |
| A5 | `GameBridge.Players.cs:184-219` (`ApplyPartyAsk`: the 30 s "chose moments ago" guard at :191 is only set by the host's own screen) | Party screen opens on every copy (story). P2 and P3 confirm different picks within a second (partyask on). | Host takes P2's (answers "taken", sends `.done`), then takes P3's, built from the party before P2's change: P2 was told "taken" and then gets P3's party. Last asker wins silently. | wrong-outcome (confusing; converges) | read in code | When a joined pick is taken, set the same timestamp (`_hostChosePartyAt`, plus who), and refuse other players' picks for 30 s with "<P2> chose the party moments ago"; or carry the party the asker saw and refuse when the host's differs. | game layer (Players.cs) only; the line can live in Partyask |
| A6 | `GameBridge.cs:2510-2549` (`ApplyExitRequest`: `StartExit(best)` for every asker; `_pendingExit` overwritten at :2545) | P2 clicks exit A, P3 clicks exit B a moment later. | P2 is answered "the party walks to A", then the party turns to B. No refusal naming the winner. | wrong-outcome (minor) | read in code | While the host's party is walking to an exit asked by another player in the last few seconds, refuse with "the party is already heading to A (asked by P2)", as `MaptravelHostRefusal` does on the world map. | rule part yes |
| A7 | `Session.cs:2385-2395` (LootTake: `TakeLoot` returns 0, logged on the host only) | P2 and P3 have the same chest open on their copies and both take its one Longsword. | P3 keeps a sword the host never gave; the next inventory totals remove it from P3's copy a second later, without a word. Section 3.1 says the take is right on the host; what is missing is the asker's line. | degrades (cosmetic + an item that blinks) | read in code | When `found < asked` (or gold), `Refuse(player.Id, "<item> was already taken", kind "loot")` so the asker sees why it left; name the winner if cheap. | yes (Session.cs) |
| A8 **fixed in PR 759** | `GameBridge.Toggles.cs:180-186` (`TogglesState`: non-owners return), `GameBridge.cs:685` (relayed ActivateAbility not replayed), `GameBridge.Toggles.cs:202-220` (host list once a second) | P2 turns on Rage/Power Attack and attacks. P3 watches. | The host broadcasts `toggles.state` at once, but a watcher (not owner) ignores it and the relayed order is skipped, so P3 sees P2's toggle only after the next 1 s host list. With one joiner there is no watcher, so this is new with 3+. P3's own rolls in that window use the wrong bonuses (then corrected). | degrades | read in code | In `TogglesState`, a copy that is not the owner and has no own click pending takes the host's answer as the host list (`TogglesFromHostList`), i.e. treat any `toggles.state` with empty `why` like `host=1`. | game layer, 2 lines |
| A9 | `GameBridge.cs:4247-4271` (`ApplyCampAsk`: per-player 3 s de-dupe via `ConfirmCampAskDue`, no check of a camp already being placed) | P2 and P3 press "camp" at about the same time at two spots. | Two `SpawnCampPlace` calls; the leader walks to the second; whether the first fire stays is the game's (guess). | degrades | guess (game behaviour of a second SpawnCampPlace) | Refuse a camp ask while a camp place spawned for another player in the last ~20 s is pending ("P2 already asked to camp"). | game layer |
| A10 | `Session.cs:2545` | P3 pauses; P2's own pause echo is pending, so P2 skips P3's change. | P2's log/notice says "a pause change **from the host** crossed..." though it was P3's. | cosmetic | read in code | Name `PlayerName(m.PlayerId)`. | yes |
| A11 **fixed in PR 759** | `Session.cs:10895` (switch text) vs `Standin.cs:51-58` | - | The `standin` description says "the game in the background" counts as away; the code excludes it on purpose (StandinTest checks it). | cosmetic | read in code | Fix the description. | yes |

### Corrections to N-PLAYER.md section 8

- **`_mercBusy` (8.1, F9) is not a contention point.** It is set and cleared inside one synchronous call
  (`GameBridge.Mercask.cs:198-201`); a second player's `merc.ask` is handled in a later call and never sees it true. A
  second hire is refused only by `Mercask.Decide` on real state (gold, the window, combat), which is right. Only the
  `_mercLastChooser` half of F9 stands (and with `dlgspeaker` on, only the speaker's answers run, so it names the speaker).
- **`_checkAnsweredAt` (8.1, F5) is already per player on nbase** (`_checkAnsweredFor`, `Session.cs:7639, 8097`).

### Checked and fine (so nobody re-checks them)

- Client-made ids that reach the host are namespaced or echoed only: stash `LocalId-n` (`Stash.cs:185`), loot
  `LocalId-ln` (`Loot.cs:191`), catch-up `LocalId-n`, level-up GUID tokens, Hostask/Partyask numbers (only echoed back
  with `for` via `SendGameTo`), bulk assembler keyed by sender (`Session.cs:8088`), portraits by content hash. No
  host dictionary keyed by a bare client counter was found.
- Answers: `SendGameTo` or broadcast + `for`/`by` checked on receipt (party, req.ack, req.held, merc, loot, stash,
  map.answer, levelup.done by token). Hostask `.done` seq is per key on the host and taken by "newer than last applied",
  which is right for N receivers.
- Pause crossing with 3 players: P2's pending echo makes it skip P3's earlier change and apply its own echo in the
  host's order; the final state matches the host in both arrival orders.
- Held-while-saving replay keeps one list in arrival order across players, so the host and all copies replay P2's and
  P3's requests in one order (only the cap, A2, is shared wrongly).
- Concurrent trades, item uses, equipment of one item on two characters, level-ups: each validated on the host against
  the state after the earlier request (`VendorApplyTrade`, `ApplyItemUse`, `WearerRefuse`, `OnLevelUpAsked`).
- Dialogue: two answers on one cue: the second fails the cue check (dlgcross); non-speakers become suggestions.
- Turn-based: `turns.end` is checked against the host's turn seq and the owner; delays answered with `SendGameTo`.
- Relayed orders, equipment, stealth and weapon sets exclude the sender or carry `from`; no echo loops (ApplyingRemote
  guards the hooks).

### Architecture suggestions

1. **Requests say the target, not the toggle.** Generalise Hostask's ".done is a target state, never a delta" to the
   asks: every request about shared state carries what the asker saw or wants (`seen=` / `want=`), and the host
   applies it as compare-and-set. That removes A3, A4, A5, A6 in one pattern and gives every refusal a winner to name
   ("already done by P2"). A small game-free helper (`Hostask.Stale(seen, now)` + a refusal line) would do.
2. **Split owner and controller in the gates.** Today `OwnerOf` *is* control (`Session.cs:671`), so anything that
   grants control (stand-in; later seats with hand-over) also takes away the owner's right to manage her own
   character's build. A `Verb.Personal` flag (equip, levelup, spellprep, item.use from the inventory, toggles) checked
   against `HomeOf` while the grant reason is `standin` keeps combat control and character management apart (A1).
3. **Per-player quotas for every host-side queue and limiter** (held-while-saving, refusals, guards that count
   player-caused work): one player must not be able to use up another's share (A2). Make it the rule for new queues.
4. **A fake-game "same object, same tick" fuzz domain** with three joiners: two players fire the same request kind
   at the same object in one host frame, and the test checks the host ran it once and the loser got a refusal. It
   would have caught A3-A7 without the game.

## Sweep B: drops, the host leaving, seat churn, stand-ins (3-4 players)

Base: `nbase` at cbedaa9 (main + PRs 683, 695, 700). Line numbers are on nbase.
Proof: scratch suite `(scratch suite, not committed)` (copy: `(scratch suite, not committed)`), built on the NplayerTest/StandinTest
rigs (host + 3 joined `Session`s on `RecoverFakeGame` over `PartyHub`). Run: `cd (scratch suite, not committed) && COOP_TEST_PORT_OFFSET=4000 tools/test-quiet.sh Bdrops`
-> every check below marked "proven" FAILS on nbase (fake game, not a run in the game).
Also run: Linkloss, Standin, Entities, Nplayer, Dlgspeaker with `seats` forced on: 237 ok, 0 failed (no new seat failures there).

### Findings

| id | where (nbase) | scenario | effect | severity | confidence | proposed fix | small game-free PR? |
|---|---|---|---|---|---|---|---|
| B1 | `Session.cs:5314` (`HandoffTick` -> `SendLatestSave()` -> `SendSaveFile(newest)` with `only=null`, 3025-3038); `_handoffFor` (5215) is used only to cancel (6756), never to address | P1 host, P2-P4 in one area. P4 rejoins from the menu / another area (e.g. after a crash) and the kept-ready save is stale or off. The host makes a fresh save "P4 joined" and sends it to **all three**: host log `Sending save 'Auto_1.zks' to 3 player(s)`; P2 and P3, in step, load it | every join/rejoin from elsewhere puts every other player through a loading screen (and a `_awaitingReady` gate for all). Two crashers rejoining a few seconds apart = everyone loads twice (second arrives during the transfer -> waits for loaders + 20 s gap -> second save to all). N-PLAYER section 6 says today "the host sends a save to that player only": true only for the kept-ready path (#22/#37, 8616-8640) | degrades (big with 4) | proven (`join-save`) | when the hand-over finishes and `!_handoffForAll`, send to `_handoffFor ∪ _joining ∪ _needSave` (connected) instead of everyone: `SendLatestSave(HashSet<int> only)`; keep `_handoffFor` until the send | yes |
| B2 | `Session.cs:5282-5295` (newcomer fallback branch: `_handoff = Idle` unless `_travelDue`) | P1 host in a fight with a save for everyone owed (`_handoffForAll`: "the party camped", a mercenary hired, a character rebuilt, "the host loaded a save"). P4 rejoins from another area; after 10 s the fallback sends an old save to P4 only and sets the hand-over Idle: the owed save for P2/P3 is dropped; `_handoffReason` was also overwritten to "P4 joined" | P2/P3 never get the camp/hire/loaded save; they stay out of step until their own state check happens to ask (fake game: never). With 2 players this could not happen (the newcomer was everyone) | desync | proven (`owed: ...` - after CanSave returns and 60 s, Ann 0 loads, Bo 0 loads) | keep `_handoff = Settling` when `_handoffForAll` (as for `_travelDue`), and keep the reason of the all-save | yes (one line + test) |
| B3 | client `Session.cs:797, 822, 2525` (`_standinWanted` is a player **id**, kept across sessions); host `StandinBook` keyed by id (`Standin.cs`) | Session 1: P2=1, P3=2, P4=3; P2 names P3 (id 2). Host quits and hosts again; they come back P2, P4, P3 -> P2=1, P4=2, P3=3. P2's copy resends "to=2" after Welcome -> **P4** becomes P2's stand-in, someone P2 never chose | wrong player gets P2's characters when P2 is away/gone | wrong-outcome | proven (`rehost`: named id 2 = Cy, Bo = 3) | name the stand-in by identity/name, not id: client keeps the chosen player's name (or the host resolves the name to the current id on each Welcome); host `StandinBook` keyed by `MemoryKey(identity)` | yes; **fixed in PR 735 (by name) and PR 756** (same-name players: not re-sent) |
| B4 | same as B3, plus `DropPlayer` (6716-6790) never calls `_standins.Forget`; client line 2525 needs `Players.Any(p => p.Id == _standinWanted)` | `seats` off (the default): P3 is P2's stand-in; P3's link is cut and he reconnects (new id 4). Host still has `1->2`; P2's copy wants 2, which no longer exists, so it never re-sends. P2 goes away: the host plays her characters, not P3 | stand-in silently lost after the stand-in's own reconnect; mod window on P2 still says P3 | degrades | proven (`standin-rejoin`: controller 1=host, Bo 4, summary `1->2`) | fixed by B3's identity keying; until then turn `seats` on with `standin`, or let the host re-map `_named` when `AdoptOldCopy`/give-back sees the same identity | yes; **fixed in PR 756** (host re-maps by identity, client re-sends) |
| B5 | `Session.cs:6848-6852` (`SeatFor`: `taken` = `_seatOf.Values` ∪ live ids; a fresh id given to a second live copy / `AdoptOldCopy` heir is never recorded) | `seats` on. Ann's second live copy (or an old-build quick reconnect kept alive < 6 s, then adopted) gets id 2, is given Linzi, leaves. New person Cy joins: gets id **2** (contradicts "an id nobody had this session"); the entity table now shows Cy as Linzi's owner (`owner=2`, grant `left`). Cy leaves and rejoins: `GiveBackCharacters` hands Cy Linzi ("Cy is back: Linzi is theirs again") | a different person inherits a departed copy's characters and party-memory line | wrong-outcome (rare trigger) | proven (`seat-reuse`, 3 checks) | keep a `HashSet<int> _idsGiven` of every id handed out this session and add it to `taken` | yes |
| B6 | `Session.cs:7293` (`NoteSharedIdentity` only for key-less `"|name"`); `MemoryKey` = `"<key>|"` ignores the name (`PartyMemory.Current`) | Bot table on one machine: every copy signs into the same Steam account, so `PlayerKey` (Main.cs:1070/2007) is the same on all joined copies even over TCP. C1 (Amiri) and C2 (Linzi) are cut in the same frame and come back C2 first: C2 gets **both** characters (`_departed["steam|"]` is the union); with `seats` on C2 also takes C1's seat (ids swap 1<->2). PR 683's fix (a distinct name per bot copy) does not help, because the memory key drops the name when a key is present | rejoin give-back wrong on bot tables; seat churn swaps letters' player ids; likely the cause of the PC's "C2 got no character back" note in docs/test-tables.md | wrong-outcome (bot tables; real players have their own accounts) | proven (`shared key` seats off and on) | extend #390 to keyed identities: when two live players share a `MemoryKey` in a session, fall back to the full identity (key+name) for both for party memory and seats; or the bot sets `PlayerKey = key + "#" + copy tag` when `table.txt` > 2 | yes (Session part) |
| B7 **fixed in PR 776** | `src/Game/GameBridge.Dlgspeaker.cs:170-172` (gone = id not in `Players`), `DlgspeakerTell` only on a change (lines 45, 160, 172) | `seats` on: the conversation's speaker P3 is cut and reconnects with `RejoinOf`; `DropStaleCopyOf` + `SeatFor` remove and re-add id 3 inside one Hello, so `DlgspeakerTick` never sees P3 gone: no take-over, and P3's fresh copy is never told it is the speaker | the conversation waits on a player who does not know they answer; the host's own answers are only suggestions until the host hands it to itself | stuck (until the host acts) | read in code (game part; not run) | on a Welcome, send the current speaker to the newcomer (and treat a rejoin of the speaker as "gone" once: hand to host or re-tell) | game part in GameBridge; small |
| B8 | `Session.cs:3047-3053` (`ToSaveRecipients`, `_saveFor == null` = everyone connected *now*), `AnySaveRecipient` 1938 | A save to everyone is being sent (P2, P3); P4 rejoins mid-transfer. P4 gets every remaining `SaveChunk` and the `SaveEnd` without a `SaveBegin`; the client drops them (2675, 2686) but they cost the host's upload on the busiest link; if P2 and P3 both drop mid-transfer, `AnySaveRecipient` stays true for P4 and the whole rest is streamed to nobody useful | wasted upload (up to a full 20 MB save) while a newcomer is waiting for its own save | degrades | read in code | **fixed in PR 769**: set `_saveFor` to the explicit recipient set always (never null while sending) | yes |
| B9 | `Session.cs:6594` (`MustAskHost`: `_departed.ContainsKey(identity)` with the full identity, but `_departed` keys are `MemoryKey` = `"<key>|"`) | Public lobby (ask before letting in). Host quits and hosts again (`ResetJoinAsks` clears `_letInIdentities`); P2-P4 come back: each is remembered in `_departed` (party memory file) but the check never matches a keyed identity, so the host is asked three times | three join prompts for known players after a host restart | degrades/cosmetic | read in code | `_departed.ContainsKey(MemoryKey(identity))` | yes |
| B10 | `TestBot.cs:839-844` (`PlayerOfLetter` fallback) | `seats` off. C1 and C3 are cut and rejoin in swapped order (C3 id 4, C1 id 5) before either answers a step: `PlayerOfLetter(1)` returns the lowest unclaimed id = **C3's** 4; `PlayerOfLetter(3)` returns the host (`_playerOfLetter.Count != 0`). An `H assign x C1` / `owner-is x C3` in that window acts on the wrong player | wrong owner in a bot step after a non-bot-driven double drop (bot-driven `rejoin` steps refresh ids as each copy answers) | wrong-outcome (bot only, narrow window) | proven (BotTest); **fixed in PR 779** (re-`ready` after each Welcome) | map letter -> identity (copy id is already sent in `ready|0@<copy id>`): have the joined bot send its copy id with every answer and resolve letter by the host's `_playerKeys`/name; or make the letter's copy re-send `ready` after a Welcome | yes |

Checked and fine (not findings): two drops in one frame during a `Settling` hand-over for two newcomers (cancelled correctly at 6756);
drops during a load (`_awaitingReady`/`_awaitingSinceFor` removed per player); a rejoin before the host noticed the drop (`RejoinOf` names
the old id, `DropStaleCopyOf` runs before the full check, so a ghost never blocks its own owner's return); the Steam cap (P2P drops
the old peer on a new run before counting); stand-in who leaves (host takes back within one 0.5 s tick); chains A->B->C (by design
the host plays A's characters when B is away; not followed to C); host leaving (each joined copy plays alone with a backup, retries;
no migration, as D5 says).

### Design notes (not bugs)

- Stand-in flapping: the owner gets a 5 s grace before control moves (`AwayLongEnough`), but the named stand-in is judged instantly
  (`Session.cs:854`, `!Standin.Away(PlayerActivity(named))`); StandinTest asserts it ("Bo away again: the grant is taken back" after
  1.5 s). So every time the stand-in opens the inventory, the away owner's characters jump to the host and back, with a
  `standin.note` line to everyone each time. Suggest the same 5 s clock for the stand-in's own absence.
- `SeatFor` comment says ids "stay 1-3"; a person who never returns keeps their seat, so the 4th distinct person in a session gets
  id 4 (NplayerTest asserts it). Fine for logs; worth one line in N-PLAYER 2.2 (bot letters do not use seats anyway; they use copy ids).

### Architecture suggestions

1. **One person key for everything that outlives a connection.** Seats (`_seatOf`), `_departed`, the stand-in book, the client's
   `_standinWanted`, the bot's letters and (B6) the case of one key on several live copies all solve "who is this person" separately,
   by id or by `MemoryKey`. A single `PersonKey` (Steam id, or key+name when a key is shared live, or `|name`) made once at the Hello
   and stored on `PlayerInfo` would make B3-B6 and B10 one rule; ids then stay what the design says they are, connection ids.
2. **Explicit recipient sets for every save.** Replace "null = everyone connected now" (`_saveFor`, `SendSaveFile(only=null)`) with
   a set fixed at send time, built from why the save is due (`_handoffFor`, `_joining`, `_needSave`, or everyone for travel/story).
   B1, B2 and B8 are three faces of the same implicit "everyone".
3. **Re-tell state on Welcome.** Things sent only on change (dialogue speaker, stand-in note, pause-by) need a "send current to the
   newcomer" hook in the Hello path; with seats on, a rejoin no longer looks like a change to the host's tick code.

## Sweep C: bandwidth and loading-screen waits at 3-4 players

Branch `nbase` at `cbedaa9` (main + PRs 683, 695, 700). Line numbers are `nbase`. Read-only on the repo; proofs ran in a
throwaway worktree `(scratch suite, not committed)` with a scratch suite `tests/SweepcTest.cs` (copy: `(scratch suite, not committed)`), run as
`COOP_TEST_PORT_OFFSET=5000 tools/test-quiet.sh Sweepc` -> 8 ok. All proofs use the fake game (`RecoverFakeGame`,
`PartyHub`); none is a run in the game. N-PLAYER section 8 items are not repeated unless the PR 695 fix is incomplete
for them.

### Findings

| id | where (nbase) | scenario | effect | severity | confidence | proposed fix | small game-free PR? |
|---|---|---|---|---|---|---|---|
| C1 | `Session.cs:1420` (PumpSave) -> `BulkQueued()` `4813-4822`; Steam side `P2PTransport.cs:648` | P4 joins from the menu and gets a save for P4 only (#37, `_saveFor={P4}`). P3 is **not** a recipient but has bulk waiting: a state-check dump, a vendor list, a catch-up pack, or over Steam simply Steam's own queue for P3 (`BulkBytesWaiting` = bulk + **all** of Steam's queue for that peer, priority traffic included). `BulkQueued()` takes the max over **every** connection, so once P3 shows more than ~256 KB, `waiting + next piece > MaxBulkQueuedBytes (512 KB)` and no piece goes to P4. | P4's save does not move at all while P3's unrelated lane is busy; the host says "Sending ... to 1 player(s)" all the while. On a slow or congested P3 link this lasts as long as P3's queue (tens of seconds; unbounded if P3's Steam queue never drains below ~256 KB). | stuck (bounded by P3's drain) / degrades | **proven by test** (`NonRecipientHoldsSave`: P3 lane held at 600 KB -> 0 chunks, 0 SaveBegin to P4 for 30 s; released -> loads at once) | In PumpSave pace by the save's recipients only: `max over conns where _saveFor == null \|\| _saveFor.Contains(id)` (a `BulkQueuedFor(IEnumerable<int>)`). Optional: over Steam, pace on bulk-only bytes (`IBulkUnsent`) plus a cap, not Steam's whole queue. | **yes**: ~10 lines in `Session.cs` + one test like the one above |
| C2 | `Session.cs:1416-1423` + `ToSaveRecipients` `3047-3054` | Save to all three. P2, P3 on 1 MB/s down; P4 on 100-250 KB/s down. One shared file cursor; each piece is handed to every recipient at once and the next piece waits until the **slowest** recipient's lane is under 512 KB. | Every recipient gets the save at P4's speed: a 20 MB save takes ~80-200 s for P2 and P3 instead of ~20 s. During it P2 and P3 get one snapshot per 2 s (`SnapshotHold` "save"), the load pause, `_awaitingReady` and every following hand-over wait on the same slow link. With one joiner this coupling did not exist. N-PLAYER N2 puts the cross-peer stall in P2P's poll budget; that is wrong (see C9): it is here. | degrades | **proven by test** (`SlowRecipientPacesAll`, savedelta off: P4 lane at 300 KB -> P2 has 0 of 12 pieces after 20 s; released -> all load) | Per-recipient cursor: keep a sliding window of recent pieces in memory (e.g. up to 8 MB) so fast recipients run ahead; a recipient that falls out of the window is finished from its own re-read of the file (the source is a file or the in-memory parts payload, so a second reader is cheap). Or: split a laggard off into its own transfer after the others finish. Fits section 7 "join a running transfer" (same per-recipient offset). | no: medium (save pipeline, savedelta payloads, `_sendWatch`/timing) |
| C3 | `Session.cs:5259-5262` (`clear` gate) vs `TravelBlocked` `5530` called only in the fallback and refused branches `5282-5306` | P4 (slow machine, or a newcomer's first load) is still loading the last save. Host travels A -> B. P2 and P3 are in game in A. | The travel save waits for P4 (`AwaitReadySeconds` 120 s, scaled up to 2x the **slowest** player's load, max 1800 s). Meanwhile P2/P3 get **no** snapshots (held "elsewhere"), **no** travel line, and travel-follow never starts, because `TravelBlocked`/`TravelSay` run only when the game refuses to save, not when the gate waits for loaders. The fresh arrival save also ages past `ArrivalSaveFreshSeconds`. With one joiner the waiting player was the loader, so this could not happen. PR 695's per-player clocks do not change it (any one loader still closes the gate). | stuck (bounded: 120 s .. 1800 s) | **proven by test** (`TravelHeldBySlowLoader`: 60 s after the host's travel, P2/P3 loads 0, travel line to them `''`; save goes at 120.0 s with "not waiting any longer for Dee") | (a) In the waiting branch call `TravelBlocked(step)` too, so "still in the previous area" and travel-follow work while a loader holds the gate; (b) better: for a hand-over the waiting loader will also get, do not wait for that loader beyond a short cap (it will load the newer save after its current load anyway; the client already queues it). | (a) **yes**, ~3 lines + test; (b) small but a behaviour choice for the owner |
| C4 | same gate `5259`; newcomer fallback `5282` is inside the `clear` branch | P2 is loading a save (a resync or a long load). P4 joins from the main menu; no current ready save (`TrySendReadySave` false: story changed since). `RequestHandoff("P4 joined", P4)` -> Settling -> `clear` false. | P4 sits at the main menu up to the whole wait for P2 (120 s .. 1800 s), although the save would go to P4 alone (#37) and has nothing to do with P2's load. The 10 s newcomer fallback (`NewcomerWaitSeconds`) cannot fire because it is inside the `clear` branch. Meanwhile the host's load pause pauses everyone (P4 at the menu counts as "loading"). | stuck (bounded) | **proven by test** (`NewcomerHeldBySlowLoader`: no save for P4 after 40 s, host says "waiting for them to finish loading the last one"; P4 loads only after "not waiting any longer for Bo (120.0 s)") | Gate per recipient set: when the pending hand-over is only for `_handoffFor` (not `_handoffForAll`), `clear` = none of `_handoffFor` is in `_awaitingReady` (+ the gap). This is the "area/recipient-scoped gate" of F2, but the newcomer case needs no area logic at all. | **yes**: small (`HandoffTick`), + test |
| C5 | `Loadlimit.cs:41,79` (`PeerLongest` = max over all, `Scale` uses it) used by `Session.cs:5184` (ExpireAwaitingReady), `5973` (load pause), `7409` (lost while loading), `7470` (Steam silent limit) | P4's machine loads in 600 s (logs saw 28-927 s on one Mac). P2 loads in 30 s. | PR 695 keeps one number per player but every wait still uses the **slowest connected** player's: P2's own "still loading" expiry, P2's lost-while-loading limit and the Steam silence limit all become 1200 s because of P4. The design (section 7 item 3) asks that one slow loader must not hold others "longer than its own timeout"; per-player clocks without per-player limits do not give that. | degrades | read in code | `Loadlimit.ScaleFor(floor, who)` = `Of(floor, max(OwnLongest, _peers[who]))`; use it in `ExpireAwaitingReady` (per id) and in the lost check at 7409 (per `kv.Value.Id`). Keep `Scale` (max) for the load pause and the Steam transport. | **yes**: ~15 lines + a `Loadlimit`/`Nplayer` test |
| C6 | **fixed in PR 777**: floor with 2+ in game, no pause for a menu newcomer with no save (`src/Loadpause.cs`). `Session.cs:5932-5998` (LoadPauseTick) with `Loads.Scale(MaxLoadPauseSeconds)` | Any one of three joiners loading (or a newcomer sitting at the main menu, which reports `ingame=0`) pauses the host **and the other two** for up to 240 s, scaled by the slowest player's longest load (2 x 600 s = 1200 s). Staggered loads extend one episode. | With one joiner only the host waited; with four, three people sit paused behind one slow loader, in and out of combat. Anyone may unpause (and then wins for the episode), so not stuck. | degrades | read in code; the pause is visible in the C3/C4 test logs ("Paused while Dee is loading" for the whole wait) | Owner's call: with 2+ joined players in game, cap the load pause at the floor (240 s, not scaled) or only pause in combat; do not count a player at the main menu who has not been sent a save as loading. | small, but a behaviour decision |
| C7 | `Transport.cs:538-541, 576-580, 720-756` (LagTransport) | Netprofile / LifeTest flows with 3 joiners under `bad-link` (256 KB/s). | `BytesPerSecond` is per **connection**: the host gets 256 KB/s to each of three joiners = 768 KB/s of upload, and every link has the same speed. So the harness can neither show the host's shared uplink saturating on a 3-way save fan-out nor C2 (one slow downlink). N-player bandwidth results from it overstate the host by ~3x. | degrades (test realism) | read in code | Add `SharedUploadBytesPerSecond` (one `FreeAt` for all links of the transport) and an optional per-connection speed map; a profile `four-home` (host 1.2 MB/s shared, one joiner at 250 KB/s). | **yes**: game-free, test-only behaviour |
| C8 | `Session.cs:1431, 1505-1510` (`SaveLeftForAll`) | Save for P4 only; P3 (not a recipient) has unrelated bulk waiting. | "Sending ..." does not turn to "Sent ..." until P3's unrelated lane is empty (it walks every connection, not the recipients). | cosmetic | read in code | Walk only `_saveFor` recipients (same helper as C1). | yes, with C1 |
| C9 | `docs/design/N-PLAYER.md:65-85` (1.3) and `:92` (N2) vs `docs/design/efficiency.md:24` | Planning numbers. | (a) 1.3 says run C's host sent "about 65 MB" in 15 min; efficiency.md's table says run C 14 MB and run B 67 MB, so 1.3 quotes run B and its "10-35 KB/s steady" is high for a snapdelta build (run C: 14 MB / 900 s = 16 KB/s **with** saves). (b) N2 says "P2P shares `BulkBytesPerPoll` per transport, so one big save to one peer eats the poll budget of all": not so, `int sent = 0` is per peer inside `SendQueued(p)` (`P2PTransport.cs:298`), and Steam refusing one peer stops only that peer. The real one-slow-peer coupling is C1/C2 in the session. | cosmetic (doc), but it points N2 at the wrong file | read in code | Correct 1.3's source and N2's target (Session.PumpSave, not the transport). | doc-only |
| C10 | `P2PTransport.cs:76, 585-614` (`TrimOutbox`), `SteamTransport.cs` `Send` | A joiner's link is slow but alive over Steam. | The 4 MB trim / 32 MB close act only on packets Steam **refused**; the old `SendP2PPacket` reliable path accepts and queues internally, so the cap practically never fires and Steam's own per-peer queue is the real buffer. Snapshots are still held ("behind" counts Steam's queue), but relayed game messages and decisions to that peer are unbounded and invisible to the 32 MB close. With 3 joiners the host relays every order to every peer, so a slow peer's Steam queue grows 3x faster than before. | degrades | guess (Steam's refusal behaviour not observed; `PriorityBytesWaiting` code read) | Apply the trim/close thresholds to `OutboxBytes + BytesQueuedForSend` (the same figure `PriorityBytesWaiting` uses), and log it per peer. | yes, small, P2PTest has the fake Steam queue |

Checked and fine (so nobody re-checks): TCP `Transport` has one send and one receive thread per connection and no
shared lock (only the `ConcurrentQueue` of events), so one blocked socket does not block others. P2P bulk budget and
Steam refusals are per peer. Snapdelta's shared keyframe object (`_keyDecoded`, `Snapdelta.cs:466-469`) is stored in
every link's `Sent`, but `Merge(..., carry: false)` clones a unit before changing it (`Snapdelta.cs:347-348`), so one
link never changes another's base. `_awaitingSinceFor` is always set before an id enters `_awaitingReady`
(`Session.cs:3176` before `3180`), so the `_lastHandoffAt` fallback in `ExpireAwaitingReady` is never used; it is not
cleared on Ready or on a session reset, which is harmless because every send overwrites it. The P2P peer cap
(`_peers.Count >= MaxPlayers - 1`) and a same-account rejoin (new run -> old peer dropped first) are right.

### Back-of-envelope bandwidth, host upload, 3 joiners

Numbers it rests on: 4 snapshots/s per joiner (`Session`), keyframe every 10 s per link or after a missed ack window of
2 s (`Snapdelta.cs:60-62`); fake game 286 B per unit whole, 10 B per unit as delta (SnapdeltaTest, idle movement,
**[fake]**); ~100 units in an area **[guess]**; run C (one joiner, snapdelta on, 15 min) 14 MB sent with saves being
44-91% of each 5-min window **[run C, efficiency.md]**; save ~20 MB, ~100 pieces of 256 KB **[PROGRESS]**; home upload
10 Mbit/s ~ 1.2 MB/s **[assumption]**.

| | per joiner | 3 joiners | share of 1.2 MB/s up | basis |
|---|---|---|---|---|
| Steady, out of combat | 4 x ~1 KB delta + 28 KB key / 10 s + messages/keep-alives ~1 KB/s = **~8 KB/s** (run C non-save share: 1.5-9 KB/s) | **~25 KB/s** | ~2% | fake sizes + run C |
| Combat (most units change; deltas near `KeyShare` 0.9 become keyframes) | 4 x 10-28 KB + decisions/orders relayed = **40-115 KB/s** | **120-350 KB/s** | 10-30% | guess from fake sizes |
| Save hand-over, whole file, all three | 20 MB each = 60 MB | host-bound ~50 s at 1.2 MB/s; **with C2 bound by the slowest downlink**: one joiner at 250 KB/s -> ~80 s for everyone | 100% while it runs | arithmetic |
| Same with savedelta (changed zip parts) | a few MB [guess] | ~10-15 s | 100% while it runs | guess |
| Newcomer save (#37, one recipient) while the other two play | 20 MB | ~17 s at full upload; snapshots to the other two keep flowing (priority before bulk per link, but over one uplink) | ~95% | arithmetic |

Conclusion unchanged from 1.3 (steady state is cheap, saves dominate), with two corrections: the save fan-out is
bound by the **slowest recipient's downlink** (C2), not only by the host's uplink, and a **non-recipient** can stall a
newcomer's save (C1). Neither the harness (C7) nor the design table shows either.

### Architecture suggestions (performance kept reliable, small steps first)

1. **Recipient-scoped pacing and gates (C1, C4, C8)**: one helper `SaveRecipients()` used by PumpSave's budget,
   `SaveLeftForAll`, and the hand-over gate. Smallest change, removes three cross-player couplings, no behaviour change
   with one joiner.
2. **Per-recipient save cursor with a shared window (C2)**: the piece reader keeps the last W MB in memory; each
   recipient has an offset; a recipient beyond W re-reads. This is also the mechanism section 7 needs to "join a
   running transfer" from piece 0, so build the two together.
3. **Hand-over gate as a function of the hand-over** (C3, C4, F2): `CanStart(handoff)` = recipients not loading
   **or** the waiting loader is itself a recipient of the newer save (it will load it next anyway), plus the gap; in the
   waiting branch still run the travel notices and travel-follow.
4. **Per-player limits** (C5): `Loadlimit.ScaleFor(floor, who)` for anything about one player; the max only where the
   wait is for everyone (load pause, Steam silence).
5. **Load pause policy for N** (C6): an owner decision; suggested default "pause for a loader only in combat, or only
   while no other joined player is in game, capped at the floor".
6. **Harness: shared uplink and per-link speeds** (C7) before any M2 bandwidth gate; add a 4-copy Netprofile flow
   (one slow downlink) that would have caught C1-C4.
7. **Steam queue as the congestion signal** (C10): trim/close on `OutboxBytes + BytesQueuedForSend`, per peer, logged;
   and cap packets read per `Poll` on the host so three clients' bulk reports cannot make one long frame.
8. Later (N3, already listed): one encoded delta per distinct ack baseline; with 3 links on the same baseline it cuts
   encode+decode+merge to one third.

## Sweep D: conversations, the speaker rule, and other group decisions with 3-4 players

Branch `nbase` (cbedaa9 = main 6729366 + PRs 683, 695, 700). Read-only on the repo. Proof tests were run in a
throwaway worktree (`(scratch suite, not committed)`, detached at nbase): seven extra checks added to `tests/DlgspeakerTest.cs`
(`Sweep()`), run with `COOP_TEST_PORT_OFFSET=6000 tools/test-quiet.sh Dlgspeaker`: 56 ok, 0 failed. The worktree was removed afterwards; each SWEEP check is a few lines on `DialogSpeaker`/`DialogSpeakerView` and can be rewritten from the scenario text, so it can go into a fix PR as a regression test with the assertion inverted. Those checks prove
only the **rule half** (src/Dlgspeaker.cs). The game half (GameBridge.Dlgspeaker.cs) is not compiled in the suite, so
its findings are "read in code". Some game facts were read from the 2.1.7b IL (`/mnt/project-files/gamelibs/Assembly-CSharp.dll`,
disassembled with ikdasm). They are marked [IL]. Nothing here was run in the game.

Players: P1 = host, P2..P4 = joined copies. "Speaker" = the player who picks answers (switch `dlgspeaker`).

### Findings

| id | where (nbase) | scenario | effect | severity | confidence | proposed fix | small game-free PR? |
|---|---|---|---|---|---|---|---|
| D1 | `GameBridge.cs:1815-1818` (OnDialogStop calls `DlgspeakerEnd` on every copy) + `GameBridge.Dlgspeaker.cs:59-63,123-131`; `Dlgspeaker.cs` `DialogSpeakerView.End()` | P2's companion conversation A ends with an answer whose action starts B (chained), or any conversation starts within ~0.5 s of the previous one ending. On P3, `dialog.speaker`(B) is handled **at once** (`DlgspeakerMessage` is not queued), but A's last answer/`dialog.end`/`dialog.start`(B) are queued steps played 0.4 s later. When A closes locally, `OnDialogStop` → `_dlgspeakerView.End()` wipes B's speaker. The same happens when `DialogTick` stops A because B's start arrived (`StopLocalDialog`). | On P3 (and on a joined speaker) the view shows no conversation: the mod window line is gone, and a **joined speaker loses the "Hand it to" button** (`DlgspeakerHandTo` answers "no conversation is open", Dlgspeaker.cs:192). The bot's `dlgspeaker expect` is wrong. Answers are still judged right on the host. The reverse also happens: a copy that never opened the conversation (OutOfStep, another area) is never ended and keeps showing an old speaker with a live hand button (the host refuses it). | degrades | rule half proven (SWEEP D1: the view has no dialog id); the game ordering was read in code | Put `dialog` (the guid) into `SpeakerMessage`. The view keeps it, and `End(dialog)` ignores a different conversation. A joined copy ends its view on the host's `dialog.end` step, or on a `dialog.speaker` with s=-1 that the host sends from OnDialogStop, and **not** on its own local stop. | yes (rule plus 2-3 game lines) |
| D2 | `Dlgspeaker.cs:77-86` (`Begin`), `GameBridge.Dlgspeaker.cs:35-46` | P2 talks to a companion. The last cue runs a `StartDialog` action that chains into dialog B. [IL] `Actions.StartDialog.RunAction` calls `StartDialogWithUnit(dlg, owner, null)` / `StartDialogWithoutTarget(dlg, name, null)`, so B's initiator is **null** and the speaker becomes the host. The same applies to a cutscene's `CommandStartDialog` (also null). | For the players this is one conversation, but the picker silently flips from P2 to the host halfway through. A "now" line is not shown because the reason is WhyStarted. P2's clicks become suggestions. | degrades (owner's intent broken in chained story talks) | rule proven (SWEEP D2); the null initiator is [IL] | `DialogSpeaker` remembers the last speaker and when it ended. `Begin(dialog, controller, host, now)` with no party initiator within ~2 s of an end keeps the last speaker (why = "continues"). | yes |
| D3 | `GameBridge.Dlgspeaker.cs:165-173` (`DlgspeakerTick`: away = `Standin.Away(activity)`) | (a) An NPC with an approach interaction: [IL] `UnitsProximityController.TickOnUnit` walks `Player.ControllableCharacters` and calls `Interact(user)` for the first non-stealthed member in range, so the initiator is **whichever party member came near first**. If that character is P3's and P3 is still in a loading screen (the host arrived first), or P3 is in another area, P3 becomes the speaker. (b) The speaker alt-tabs: `Standin.Away` excludes `Activity.Away` on purpose. Loading has no activity code at all (`ActivityNow` returns None when not in game). | No take-over ever happens. P2, P4 and the host can only suggest. **Only the host can rescue it** (from the mod window). A joined player has no way out. Before PR 700, anyone could click. | stuck (until the host notices) | rule proven (SWEEP D3: 600 s with connected and not away never takes over); approach initiator [IL]; loading has no away code (read in code) | Host-side "present at the table" = connected && in host area (`Session.PlayerArea`) && not loading (`_connLoading`, needs a public accessor) && !Standin.Away. Use it in Tick (take over after 10 s) and in Begin (fall back to the host at once when the owner is not present). Count background (`Activity.Away`) as away after a longer time (e.g. 60 s). | mostly game part; the predicate can be a game-free Session method plus test |
| D4 **fixed in PR 776** | `Dlgspeaker.cs:156-174` | P2 opens the Esc menu (or a tutorial window pops up) for more than 10 s. The host takes over. P2 comes back 2 s later, before anyone picked. | P2 stays a suggester for the rest of the conversation. Nothing gives the role back, and no line tells P2 how to get it back (only the host can hand it back). | degrades | proven (SWEEP D4) | Remember `_takenFrom`. When that player is present again and the host has not run a real answer since the take-over, give the role back (why = "is back"). | yes |
| D5 | `Dlgspeaker.cs:139-150` (`HandTo` asks only `toConnected`), `GameBridge.Dlgspeaker.cs:153` | The speaker (or the host) hands to P4, who is loading, in another area, or rejoined (a rejoiner shows no conversation: header of `tests/scenarios/rejoin-dialogue.txt`). | P4 cannot click and is not "away", so as in D3 nothing moves until the host hands again. | stuck (recoverable by the host) | proven for the rule (SWEEP D7); the rejoin behaviour is from the scenario header, not run | Same predicate as D3. `HandTo` refuses with "X is loading / not in this conversation". | yes with D3 |
| D6 | `GameBridge.cs:1808` (`MercNoteAnswer` on every answer run) + `:1966`; `GameBridge.Mercask.cs:34,99`; `Mercask.cs:60` | P2 is the speaker and picks "I want to hire a mercenary". The next line is a plain **continue**, which anyone may run under dlgspeaker. P4 clicks it. If the `CreateCustomCompanion` action sits on the cue reached by that continue, `_mercLastChooser` = P4. | The hire window opens on P4's copy and the mercenary becomes P4's. P2 asked for it. | wrong-outcome | read in code; whether a hire sits behind a continue is a guess (blueprint data not read) | When dlgspeaker has the conversation open, the chooser is `_dlgspeaker.Speaker`, not the clicker of the last answer. This could be `Mercask.Chooser(last, speaker, host, present)` with a test. | yes (rule plus one game line) |
| D7 | `Dlgspeaker.cs:156-174` (TakeOver always goes to the host), `GameBridge.Dlgspeaker.cs:171` (the host is never away) | P2 is the speaker and drops. The host (P1) is in the Esc menu or alt-tabbed. Or it is a book event (the host is always the speaker) while the host is away. | The conversation waits for the host. P2-P4 present can only suggest. Before PR 700, any present player could answer. | degrades | read in code | Take over to the first present player, host first, else the lowest-seat joined player who is present. Same predicate as D3. | yes |
| D8 | `Dlgspeaker.cs:95-100` (`Line` is called only from `Note`), `GameBridge.Dlgspeaker.cs:106` | P3 and P4 suggest at cue 1. P2 picks, and the conversation moves to cue 2. | `_suggested` still holds the cue-1 suggestions (Summary says "2 at this line"). The window keeps showing "(P4 suggests 'Yes')" from the old line until a new suggestion arrives or the conversation ends. | cosmetic | proven (SWEEP D5) | Host: call `_dlgspeaker.Line(cue)` in `OnDialogAnswer` when an answer runs. View: clear `LastSuggestion` on the next `dialog.answer`. Send the cue in `dialog.suggested` (it is already there) and drop lines for another cue. | yes |
| D9 | `GameBridge.cs:1955-1962` + `Dlgcross.cs` reasons | P3's suggestion crosses P2's pick (it arrives after the line moved). | P3 gets a refusal **warning**: "the host had already answered this line". That is wrong: P2 answered, and it was only a suggestion. | cosmetic | read in code | When dlgspeaker is open and the ask is from a non-speaker with a real answer and a stale cue, drop it quietly with a log line (like a crossed continue), or say "X already picked". | yes (Dlgcross rule) |
| D10 | `Main.cs:1574-1583`, `NextPlayer` `Main.cs:1610` | P2 (speaker, joined) wants P4 to answer. | The single button hands to the **next** player in the list (P3). After that P2 is no longer the speaker and the button is gone, so P3 has to hand on again. The host can step through the list, but every press is a real hand-over, with a screen line on every copy. | degrades (UX, noisy) | read in code | One button per present player (or a cycling selector plus a separate "hand" button). | game-free list helper, UI in Main.cs |
| D11 | `GameBridge.Dlgspeaker.cs:69-76` (compares `Game.Instance.DialogController.Dialog`, not the controller the answer belongs to) | [IL] `HeadlessDialog.RunDialog` runs a **new** `DialogController(true)` and calls `SelectAnswer` on it (callers: `KingdomAIRunner.CheckForRulerIntervention`, cutscene `CommandResolveRankUp`). If that runs while a real conversation is open with P2 as speaker, the host's hook sees the main controller's dialog = the open one and the host is not the speaker. | The kingdom AI's answer is cancelled and broadcast as "Host suggests '...'". The headless dialog loops or stalls. | wrong-outcome (if reachable) | the mechanism is read in code and [IL]; that it is reachable during a conversation is a guess | In `DlgspeakerHostMayRun`, return true unless `IsSystemAnswer(answer) || Dialogs.Answers.Contains(answer)` (the answer belongs to the conversation on screen). | game part, one line |
| D12 | `GameBridge.Confirm.cs:222` (gate per player, `"camp.ask|"+fromPlayer`), `GameBridge.cs:4247-4290` | P2 and P3 click "camp" at different spots within a few seconds (the host is not in Rest yet: the leader is still walking). | [IL] `RestController.SpawnCampPlace` keeps a single `CampPlaceView.PlayerPlacedInstance` and **moves** it. P3's ask moves the fire and re-orders the leader. P2 was told "placed, walking". The last ask wins. | cosmetic / degrades | read in code + [IL] | A host-wide gate while a camp walk is pending: the later asker gets "X is already setting up camp". | yes (Campnote rule) |
| D13 | `Dlgspeaker.cs:122-131` (`Note` keyed by answer guid only); the book-event pick `BookEventChooseCharacter.Confirm` → `SelectAnswer(answer, unit)` [IL] | P3 suggests "climb" with Valerie, then "climb" with Linzi. | The second one counts as a repeat and is not shown. The suggestion line never names the character, so the speaker cannot see who P3 wanted to roll. | cosmetic | read in code | Key suggestions by answer plus the unit, and add the unit's name to the text. | yes |
| D14 | `Dlgspeaker.cs:126` (a cap hit returns false like a repeat), `GameBridge.Dlgspeaker.cs:101` | Over 8 suggesters on one line. | The log says "suggested again". | cosmetic, unreachable with 4 players | proven (SWEEP D6) | Return a reason (enum) from `Note`. | yes, low value |

#### Checked and found sound (so nobody re-checks)

- **Three suggesters at once**: the host serialises `dialog.ask`. Each one is `Note`d per player (newest kept) and relayed once.
  A stale cue is refused before `Ask` (only the wording is off, D9). No race.
- **Hand-over races**: P2 → P3 crossing the host → P4: the host applies them in arrival order. A hand from someone who is no longer the speaker
  is refused (`HandTo`). Every copy hears the final `dialog.speaker`. Deterministic.
- **The speaker drops at the moment they pick**: the ask and the disconnect are events on one ordered stream, so the ask is run (P2 still
  connected) or lost with the link. Then the next Tick takes over (WhyGone). No double run.
- **The 10 s timer while a pick is in flight**: the host starts the clock when the away keep-alive *arrives*. The "back" keep-alive
  (sent at once when its 0.5 s gap has passed, `Session.cs:7691`) goes out before the click's `dialog.ask`. Only a pick made within network jitter of
  the 10 s mark can become a suggestion. Not worth a fix beyond D4's give-back.
- **The UI does not lock after a cancelled click** [IL]: `AnswerVM.OnChooseAnswer`, `DialogueSystemButton.OnClick` and `TempOptionUI.OnClick`
  set no flag before `SelectAnswer`. `BookEventChooseCharacter.Confirm` hides the picker after it. So a suggester (or a host
  that suggested and then took over) can still click.
- **Script-started conversations** (area scripts, `GlobalMapRules.EnterLocation` book events, banters, cutscenes) [IL] pass a
  null initiator, so the host is the speaker, as designed. Player-started ones (`DialogOnClick`, `SpawnerInteractionDialog`,
  map-object `ShowDialog` / `InteractionComponent`) pass the acting unit.
- **Skill checks**: [IL] `DialogController.PlayCheck` rolls `RuleSkillCheck` for `ActingUnit` (the manual pick), else
  `RulePartySkillCheck` (the party's best). It rolls on the host only, and joined copies take `dialog.check`. The speaker rule changes nothing.
- **Pause crossing** (`Session.cs:2006-2045, 2372-2383, 2534-2550`): the host applies pauses in arrival order and echoes each one to everyone,
  the sender included. A copy with an echo pending skips the others' states until its echo arrives. With P2 pausing while P3 unpauses,
  all four end in the host's last state. Only the attribution line is single-slot (already F6). Fight-event auto-pause from joined
  copies is off by `autopausehost`; focus-loss auto-pause from any copy still pauses all four (as designed).
- **Cutscene skip**: none exists in the game (NOTES 2026-12-08). The camp phase skip is host-only, because joined copies do not enter `RestController`.
- **Kingdom**: view only, and every joined change is refused. There is no seat lock to race.
- **Wrong-copy checks in PR 700's hooks**: `dialog.speaker`/`dialog.suggested` act only on joined copies and `dialog.hand` only on the host.
  `DlgspeakerTick` runs only on the host (`GameBridge.cs:365`). `dialog.ask` is not in `Verbs`, so VerbGate cannot refuse a pick that names
  another player's unit (a book-event character). A joined copy's `Players` is the host's lobby list, so the window's `NextPlayer` is right on every copy.
  The one host/client mix-up is D1: the joined copy's view is ended by its **local** game event and not by the host's word.

### Architecture suggestions

1. **One "present at the table" predicate on the host** (connected, in the host's area, not loading, not Standin.Away; and
   background only after a long time). Standin, dlgspeaker (D3/D5/D7), the Mercask chooser and turn answers all ask a version of this
   today, each in its own way. Make it a game-free `Session` method with one test table, and pass it into the rules.
2. **Joined-copy views follow the host's messages, never local game events** (D1). Every `dialog.*` message the views use should
   carry `dialog` and `cue`, and a view drops messages for another conversation or line. This is the same idea that made `dialog.ask`
   carry `cue`.
3. **A generic "verb holder" rule** for decisions with one owner: the conversation speaker, the mercenary hire, camp set-up,
   and later the kingdom seat (design 5.3). Its parts are holder, hand-to, take-over to the next present player (not always the host), and
   give back on return, in one game-free class with one test. Dlgspeaker is already 90 % of it. Mercask (D6) and camp (D12) would reuse it
   instead of growing their own "last chooser" and per-player gates.
4. **A conversation-level session, not dialog-blueprint-level** (D2): treat a chain of blueprints that begin within ~2 s of the
   previous end as one conversation for the speaker, suggestions and Mercask.
5. **Fake-game coverage for the dialogue routing**: GameBridge's dialogue code (`dialog.ask` → Ask/Note → run/suggest → steps) is
   only covered by in-game scenarios. A thin game-free "DialogRouter" (inputs: who clicked, cue, answer offered/system, speaker
   state; outputs: run / suggest / refuse-with-reason / quiet) would let NplayerTest drive four copies through D1/D3/D9 races
   without the game. Most of the decisions in `GameBridge.cs:1946-1970` and `Dlgcross` would move into it.

## Sweep E: split parties across areas, and inventory/loot contention (3-4 players)

Branch `nbase` at `cbedaa9` (main + PRs 683, 695, 700). Line numbers are nbase. Read-only on the repo; proofs in a
detached worktree `(scratch suite, not committed)`, file `tests/SweepeTest.cs` (not for merging as is), run with
`COOP_TEST_PORT_OFFSET=7000 tools/test-quiet.sh Sweepe`: 4 FAIL lines on nbase = the bugs below (E1, E2, E3 x2),
control checks pass. Everything in N-PLAYER.md section 8 was left out; nothing below is listed there.

### Findings

| id | where (nbase) | scenario | effect | severity | confidence | proposed fix | small game-free PR? |
|---|---|---|---|---|---|---|---|
| E1 | `src/Session.cs:4933` (client returns early on `AreaMismatch` without touching `_prevLocal`), diff at 4958-4975 | Host travels A->B; the game refuses the travel save (fight/cutscene on arrival), so P3 stays in A for 8 s+ ("you stay here for a moment") and loots a chest and 50 gold there. P3 then follows by its own area change (`TravelFollowTick`, no save, so `_prevLocal` is never reset). First belongings tick in B: everything picked up in A is reported as `LootTake`; the host's `TakeLoot`/`TakeGold` take those blueprints and coins out of B's containers and corpses (no `stash.from` hint was sent: `StashAfterTransfer` returns on `AreaMismatch`). Same after a host's quiet return from the kingdom screens. | Items and gold vanish from containers/bodies in the host's area that nobody looted; the party gains them early (or the take finds nothing and P3's items snap back). | wrong-outcome | **proven by test** (`stale:` check fails: host chest potion 5->3, gold 100->50; log "Loot from C: 2 x potion -> found 2"). With the one-line fix the check passes and Loopback's own 166 checks still pass. | In the client branch: `if (!_welcomed \|\| AreaMismatch) { _prevLocal = null; return; }` so the first tick back takes a fresh baseline and `ApplyInventory` puts the host's figures back. | yes (one line + test) |
| E2 | `src/Session.cs:4989-5001` (`TradeHeld`: hold ends only when host gold == local gold and each traded item count matches) | P2 and P3 buy from vendors in the same second (P2 for 22, P3 for 32). The host makes both deals; its figure is 622-54 = 568. P2's copy waits for 600, P3's for 590: neither ever matches, so both hold their own figures until `TradeHold` (10 s, up to 16 s with lag). Each new deal restarts the hold, so two players trading keep wrong gold on screen for as long as they trade. | Both show wrong gold/items for 10 s+; a local deal judged on the wrong gold is then refused by the host. | degrades | **proven by test** (`buyers:` A shows the party's gold only after 10 s; control with one buyer ends at once). | Host answers the trader on success (`vendor.done` with the host's resulting gold and the traded counts, beside `VendorRefuse` in `GameBridge.Vendor.cs:385-388`); the client ends the hold on that ack (new `Session.ConfirmLocalTrade(gold, counts)`), equality stays as the fallback. | mostly: Session part + test game-free, 3 lines in the vendor part |
| E3 | `src/Standin.cs:51-56` (`Away` counts "inventory", "character", "spellbook", "levelup"), `src/Session.cs:3205` (lobby `OwnerId = OwnerOf` = control incl. grants), effects in `Session.cs:5010-5032` (`SyncEquipment`), `GameBridge.cs:2269` (level-up owner check), `GameBridge.Spellprep.cs:228,255`, `GameBridge.Copyitem.cs:109` | P2 names P3 as stand-in (P2 feature). P2 opens the inventory to re-gear her own Amiri; after 5 s the host grants Amiri to P3, every copy (P2's too) now sees P3 as Amiri's owner. P3's copy sends Amiri's old list; P2's copy puts it back each second ("Amiri is Bo's character: only they can change its equipment"). Same window rule makes P2's level-up (refused: "only the owner levels a character up"), spell preparation (not sent) and scroll copying (refused) fail for her own characters, since all those screens are "away". | A player cannot manage her own characters in the very windows meant for it once she has named a stand-in; the change is lost on the host. | wrong-outcome | **proven by test** for equipment (`standin gear:` P2's ring reverted, host never gets it); level-up / spellprep / copyitem **read in code** (same `OwnerOf`). | Short: `Standin.Away` false for the character-management codes (inventory, character, spellbook, levelup); StandinTest's "inventory is away" line changes. Longer: management checks (equipment, level-up, spellprep, copyitem, respec) use `HomeOf` (owner), only orders use control. | yes (short fix: game-free, Standin.cs + its test) |
| E4 | `src/Game/GameBridge.Zonesync.cs:135-173` (client pulls `ReadySubjects` with no `AreaMismatch` check; `_zoneFollower.Clear()` on area change), same shape `GameBridge.Healthtrig.cs:130-145` (drains even when not in a game) | Host arrives in B and the arrival zone fires (cutscene/spawn/fight start; exactly the case where the travel save is refused). P3 is still in A (no pending epoch: the follow path, or before the save is announced), so the "zone" decisions are usable: P3's follower takes them, finds no such zone, drops them after 5 s (or clears them when P3's area changes). P3's own `AddUnit` is skipped on arrival (`SkipLocal`), and the drift repair fixes only the inside set, never the actions. Health/damage triggers fired on the host while P3 loads are drained and dropped the same way. | P3 never runs the zone's enter actions (or the trigger's) in B; state differs until a later save. More likely with each extra joiner (any one slow copy). | desync | read in code (Decisions.Usable at `Decisions.cs:645` makes these usable when no load is pending) | Client: do not drain "zone"/"trigger" subjects while `Session.AreaMismatch` or `!InGame` (leave them in the store; they are taken in order once the copy is in the host's area). | small, but in `src/Game/` (2 guards) |
| E5 | `src/Game/GameBridge.Loot.cs:437` (`LootSendAll` uses `SendBulk` = every player) | Each joiner arriving in an area asks `loot.ask all=1` (up to 2 asks). With 3 joiners the host sends the whole area's container list (all parts) to all 3 for every ask: 3x the bulk bytes at the moment everyone is loading in; the others drop it (`for` mismatch). `LootwinSendAll` (Lootwin.cs:416) already uses `SendBulkTo`. | Bulk-lane load on arrival grows with N^2; delays saves and other bulk traffic. | degrades | read in code (`Session.SendGameBulk` toPlayer -1 = all, `Session.cs:4791-4803`) | `SendBulkTo(fromPlayer, "loot.all", parts[i])`. | yes in spirit (one line, game side) |
| E6 | `src/Game/GameBridge.cs:2509-2551` (`ApplyExitRequest`), `_pendingExit` 2545 | P2 clicks exit A and P3 clicks exit B within a second. The host starts both group transitions; the second replaces the first, `_pendingExit` = B. Both are answered "the host is leading the party to the exit". World-map travel has a guard (`MaptravelHostRefusal`), exits have none. | The party walks to B while P2 was told A; P2 may click again and turn it round (ping-pong with 3-4 players). | wrong-outcome (mild) | read in code | Host: while a group area transition started in the last few seconds is under way, refuse a different exit with "X already chose the exit to ..." (a `ConfirmFirst`-style key "exit", like `map.encounter`). | small, game side |
| E7 | `src/Game/GameBridge.Players.cs:480-491` (`PlayersRefuseExit` checks only the host's own mode) | P4 is in level-up (or trading with items on the buy table, or a loot window) when P2's exit request is granted; the area change and the host's save load end P4's window. | P4's unfinished level-up/deal is lost and has to be redone; nobody is told why. | degrades | read in code; effect on the level-up UI is a guess | Host knows each player's activity (`PlayerActivity`): for "levelup"/"vendor", refuse once with "P4 is levelling up; click again to leave anyway". | small, game-free rule possible (`Activity`) |
| E8 | `src/Game/GameBridge.cs:1471-1488` (`TakeGold`: any coins in the area, no container hint; `source.Remove` does not mark the container dirty) | P2 and P3 both take the 50 coins of the same body. The host takes 50 from it for the first, then 50 from another body nobody opened for the second. | Gold appears early from an unlooted body; with all bodies looted the total is right. | wrong-outcome (minor) | guess (the coin path is noted in the code as "not yet seen in a running game") | Name the container for gold too (as `stash.from` does for items) and refuse what that container no longer has. | small |
| E9 | `src/Game/GameBridge.Lootwin.cs:214-252` (hints keyed by item guid, consumed by whichever player's `LootTake` comes first) | P2 and P3 take the same kind of item from different containers; the refusal line and `LootwinRefusedInTake` can be counted against the other player's take. Totals stay right. | Wrong attribution in the bot's `loot-stats` and possibly the refusal line. | cosmetic | read in code | Key hints by (player, item); pass the player into `TakeLoot`. | yes-ish |

Checked and fine for N (so nobody re-checks): the wearer contest (#382) under 3 simultaneous claims (host order decides, relay excludes the sender, `Yield` per copy); `stash.put`/`stash.contents` with several players (contents go to all, held per player only while that player's own move waits); `lootwin.bags` answer goes to the asker only; vendor stock lists (broadcast on purpose, applied only where that vendor exists); orders from a player in another area (refused on host, not relayed) and relayed orders on a copy in another area (`AreaMismatch` drop); snapshots held "elsewhere"; `TravelFollowTick` drops a stale follow point once the host's save comes; loot windows follow control (`OwnedHere` uses `OwnerOf` = control), so a stand-in's loot window opens on the stand-in's copy.

### Architecture suggestions

1. **Separate "who orders it" from "whose it is" in the API.** `OwnerOf` returns control (grants included) and the
   lobby ships that as `OwnerId`, so every management check silently follows the stand-in (E3). Give management
   (equipment, level-up, spellprep, copyitem, respec, gear lines) one call, `ManagerOf` = `HomeOf`, and keep
   `AuthorityOf` for orders; a wiring check can grep the management call sites.
2. **Acknowledge requests instead of inferring from totals.** The belongings sync judges deals and pick-ups by
   comparing whole-party counts by blueprint. That is cheap and robust with one joiner, but with several joiners the
   counts move for reasons the asker cannot see (E2, E8, E9). Give each deal, take and put a request id and have the
   host answer it (ok + resulting figures / refused); keep the count comparison as the fallback and the repair.
3. **One area gate for every stream.** Area-bound streams are gated one by one (`AreaMismatch` in some places,
   `area` fields in others, none in zones/triggers: E1, E4). A single client helper `Session.InHostArea` (welcomed,
   in game, area equal, no load pending) used by every consumer, plus a reset hook on the "back in the host's area"
   edge (baselines like `_prevLocal`, followers), would close the class. On the host, `ToPlayersInHostArea` should be
   the default for area-bound broadcasts (stash contents, lootwin bags, loot lists).
4. **Answers to one asker go to that asker.** Messages carrying `for` that go to everyone (E5) cost N^2 on arrival.
   A suite check that flags `SendBulk(`/`SendGame(` with a `"for"` key in the same dictionary would catch new ones.
5. **Party-wide actions need one arbiter.** Exits (E6, E7), camp, map travel and the party screen each have their own
   (or no) "someone already asked" rule. A small game-free `PartyAction` book on the host (current action, who, since,
   which players are in a blocking window) answering every such request the same way would make 4-player contention
   predictable and testable without the game.

Performance note: E1, E3 short fix and E5 remove work rather than add it; E2's ack is one small message per deal; E4
leaves results in the store a few seconds longer (bounded by `MaxPending` / the store cap).

## Sweep F: the files N-PLAYER.md 8.4 lists as "not swept in depth"

Branch `nbase` at `cbedaa9` (main + PRs 683, 695, 700). Read-only on the repository; proofs in a detached worktree
`(scratch suite, not committed)` (suite `tests/UsweepTest.cs`, copy at `(scratch suite, not committed)`), run with
`COOP_TEST_PORT_OFFSET=8000 tools/test-quiet.sh Usweep`: 4 checks ok, 4 FAIL as expected (each FAIL is a finding below).
Nothing here has run in the game.

**Bottom line**: none of the 13 files has a crash-class or clear desync single-joiner assumption. Host-to-joined messages in
these features all go out with `SendGame` (every joined copy) or per player (`SendGameTo`, record links), and joined copies
never relay to each other. The findings are four smaller ones: state that a reused seat inherits, `savedelta` sending whole
files to everyone more often than needed, a late joiner losing cutscene sync, and joined copies not seeing each other's
windows. Plus one design gap (story boxes under `dlgspeaker`).

### Findings

| id | where (nbase) | scenario | effect | severity | confidence | proposed fix | small game-free PR? |
|---|---|---|---|---|---|---|---|
| U1 | `Session.cs:6717` DropPlayer, `6858` ForgetSeatState, `7694` `_playerAct`, `7652` `_playerLight`, `7650` `_catchUpAnsweredAt`, `4694` `_refusalTimes`/`_refusalSaidAt`, `1602` `_partsResend` | P2 opens the inventory, then drops. With switch `seats` on, P2 comes back on the **same** id. DropPlayer never removes `_playerAct[2]`, and ForgetSeatState (the list of what a returning seat starts without) leaves out `_playerAct`, `_playerLight`, `_catchUpAnsweredAt`, the refusal limiters and `_partsResend`. | The returning P2 is "in the inventory" to the host (stand-in timer, `owneraway` order routing, host light) until their first keep-alive, and shows their old light until their first light message. Their first catch-up within 5 s or a repeated refusal within 3 s is swallowed. A stale `_partsResend` entry would send `_partsLastPath` (an older save) to the returning P2 if they came back before the resend tick (needs `_saveQueue` busy at the drop; narrow). The fake-game run measured the stale activity at 0.01 s after the seat came back, so in practice cosmetic. Before seats this was harmless: ids were never reused. | cosmetic (stale `_partsResend`: wrong-outcome, unlikely) | proven by test (`_playerAct` leak and stale value on the reused seat); the rest read in code | DropPlayer: `_playerAct.Remove(gone.Id); _playerLight.Remove(gone.Id); _partsResend.Remove(gone.Id);`. ForgetSeatState: also `_playerAct`, `_playerLight`, `_catchUpAnsweredAt`, `_refusalTimes`, the refusal keys with that id, `_heldEpisode`. Better: one `ForgetPlayer(id)` used by both, plus a wiring test that lists every `Dictionary<int,…>`/`HashSet<int>` field keyed by player and asserts each is cleared there (same idea as the self-registering lists). | yes, ~10 lines plus the check in `NplayerTest` |
| U2 | `Session.cs:1681-1692` PartsChoose (one payload per send), `1737` | P4 joins: the join save goes to P4 only, so P4 keeps base B while P2 and P3 keep base A. Any later per-player hand-over (a resync, a story repair, a level-up refused) does the same. The next all-player hand-over (travel) finds "the players keep different earlier saves", or a recipient with none, and sends the **whole** save to all three. | `savedelta` saves almost nothing with 3-4 players. Per-player resyncs are more frequent with N copies, so bases diverge after nearly every one, and the whole-file fan-out (design 1.3: the dominant cost, ~50 s for three 20 MB saves on a 10 Mbit/s upload) comes back. This answers design 7.2's open question: no parts list is reused wrongly (correct), but one recipient without a matching base forces the whole file on all. | degrades | read in code (`PartsChoose` breaks out at the first mismatch; `_partsSentTo` is set per recipient of a send) | Either (a) the joined copy keeps its last two bases and `savedelta.have` reports both SHAs, so the host picks a base every recipient holds; or (b) the host splits one hand-over into one stream per base group (needs `_saveQueue` to hold several streams; with design 7.1 "join a running transfer"). (a) is the smaller one. | (a): medium, game-free (Session + client keep). (b): no |
| U3 | `Scenestep.cs:322, 345-350` (`Driven`, `Next`, unmatched branch) | P4 joins, or P2 rejoins after a cut link, and loads a host save that holds a running (non-locking) cutscene. The host's tracks are waiting (a conversation inside the cutscene, a long delay), so no `scene.step` arrives, and `cutscene.start` went out before P4 was there. After `MatchWaitSeconds` (10 s), counted from P4's first look after the load and not paused by an open conversation, P4 frees the cutscene for good, with the wrong reason "the host did not start the same cutscene". The host's next step, when it comes, is ignored. | P4 plays that cutscene on its own clock and randoms (the behaviour without `scenesteps`): commands, `CommandAction`s and gate picks at its own moments. Not N-specific, but late joins and rejoins mid-session are the normal case with 3-4 people. | degrades (desync of the cutscene's own actions until the host's state or save fixes it) | proven by test against the rule (`Usweep`: restored + dialog open → Free at 10.5 s; the host's step at 30 s → still Free). How often a save holds a running cutscene: guess (the game refuses saves under a control-locking cutscene) | For a restored scene (`l.Restored`) while unmatched: wait `QuietSeconds`, not `MatchWaitSeconds`, and do not count time with a conversation open (as matched scenes already do); fix the reason text. Lasting fix: the host puts running cutscenes (id, guid, per-track pass and index) in the record stream, so a newcomer's keyframe carries them (see the architecture notes). | yes for the rule change (`Scenestep.cs` + `ScenestepTest`); the record version is small too |
| U4 | `Session.cs:7723-7741` (`NoteHostActivity` / `NotePlayerActivity`), `Orderorigin.cs:163-172` | P2 opens the inventory or the Esc menu, or alt-tabs. The host learns it from P2's keep-alive; P3 never does: the host relays only its own `act`, and the joined copy's panel and light show only the host's activity. | P3 sees P2's characters stand still, or be played by the host or a stand-in (`owneraway`, `standin`), with no word why. `Orderorigin.OwnerAwayFor` documents the gap (a joined copy answers false for a third player), so it is a known blind spot and not wrong today; it matters for D1 (dialogue speaker away) and the stand-in rule, where P3 may be the stand-in. | cosmetic / degrades | read in code | The host puts each player's activity code in the record stream (type `act`, key player id or seat, payload the code), or in the Lobby message. The joined copy shows "P2 is in the inventory" in its player panel. | yes (Session + a panel line; game-free) |
| U5 | `GameBridge.Storybox.cs:81-84, 135-155`, `Storybox.cs` (switch `storybox`) | With `dlgspeaker` on, P3 is the speaker of a conversation, and one of its answers runs `ShowDialogBox` ("Are you sure?"). The box opens and is answered on the **host** only; P3 (and P2, P4) wait for the host's click. | The person who picked the answer does not confirm it; the host must click a box about a conversation they are only watching. Not a sync error (everyone runs the host's button), but the D1 rule "the speaker decides" stops at the box. | degrades (design gap) | read in code (no reference to boxes in `Dlgspeaker.cs` or its game part) | Under `dlgspeaker`, a box opened while a conversation runs belongs to its speaker: the speaker's copy shows it and sends its button as a request (`box.ask`); the host runs its own callback with that button and sends `box.answer` as today. Ask the owner first (it widens D1). | no (needs an owner decision; then a medium game-part change) |

### Checked clean (read in depth)

- `Storychoice.cs`: the bot's report, per copy; no players involved. Its game part `GameBridge.Botchoice.cs` reads local state only.
- `Scenestep.cs` + `GameBridge.Scenestep.cs`: host → all (`SendGame`), the joined side is per copy; clean apart from U3.
- `Campwire.cs` (`CampPending`, `ScriptMatch`) + `GameBridge.Campunits.cs` / `Scriptunits.cs`: host → all, a per-copy queue; no player state.
- `Zonesync.cs` + `GameBridge.Zonesync.cs`: the decision channel plus records (per link); host only when `Players.Count > 1`; clean.
- `Activity.cs` + `GameBridge.Activity.cs`: host per player (`_playerAct`), client sees the host only (U4); `MenuPause` is client-local and never relayed (a P3 "play on" does not unpause P2: checked).
- `Orderorigin.cs` + `GameBridge.Orderorigin.cs`: `OwnerAwayFor` handles the third player on purpose; routing uses `OwnerOf`, not "the client".
- `Areadecide.cs` + `GameBridge.Areadecide.cs`: decision channel; `PlayerCount > 1` gate; per-copy table.
- `Storybox.cs`: host → all; per-copy waiting list; clean apart from the design gap U5.
- `Recordstream.cs` + `Session.RecordsTick/OnRecords`: one `Link` per player, `Drop` on leave, shared encodings per (base, seq) are read-only; clean.
- `Solobackup.cs` + `GameBridge.Solobackup.cs` + `Session.SoloBackup*`: client-only; the ledger lives in each install's mod folder, so copies on one machine do not tidy each other's backups.
- `Rejoinnote.cs`: wording only; "both copies" there means this copy and the host's, which is right.
- `SaveDelta.cs`: pure zip and delta code; the Session side is per player (`_partsSentTo`, `_partsBaseOf`, `_savePartsHave`, cleared in DropPlayer), apart from U2.
- `Kingdomsteps.cs`: bot shortcuts, no players.
- Related, checked while following callers: `Decisions` epochs per save (`DecideEpochForSave` sends the new epoch only to loaders with `for`; non-loaders keep taking higher-epoch items: correct); level-up relay (`levelup.done` with a token goes to all, other copies replay it: correct); `dialog.ask` runs without `ApplyingRemote`, so the host's hook broadcasts to all (correct); toggles have a host list for third copies (run C).

### Quick grep sweep of the rest of src/

Patterns: `_hostConn` outside Session, `Players[1]`, `Players.Count == 2`, `PlayerCount == 2`/`< 2`, `"player 2"`, `.Single(`,
`First(`/`FirstOrDefault(` on player lists, fields `_client*`, `_other*`, `_peer`, and `ApplyingRemote` guards on host-side
send paths (the classic "the host applied P2's request under ApplyingRemote, so its broadcast hook stayed silent and P3 never
heard"). Results:

- `_hostConn` is used only in Session (client side): fine. No `Players[1]`, no `.Single(` on players, no `== 2` player counts.
  Every `PlayerCount < 2` means "nobody joined".
- `FirstOrDefault` on players: always by id or name (`Session.cs:1039, 3621, 8092`, `Botswitches.cs:33`): fine.
- `_client*` fields in Session are client-only (`_clientHeld*`, #381): fine. `Botsteam._clientAwayUntil` is one value for
  "the client" (bot harness, B-series territory, already in design 8.2).
- `ApplyingRemote` host-side send guards (`GameBridge.cs:1774, 1820, 1852, 2205`, `Net.cs:96`): each checked; the host never
  applies a joined player's request under `ApplyingRemote` on those paths (dialog answers through `SelectAnswer`, level-ups
  re-broadcast as `levelup.done`, rests are the host's own). No finding.
- Host light lists at most two players' problems (`said.Take(2)` + "...", `Session.cs:7949`): intended, cosmetic.

### Architecture suggestions

1. **One "forget this player" place.** Per-player state is ~40 `Dictionary<int,…>`/`HashSet<int>` fields in Session plus
   ~10 in GameBridge parts. DropPlayer, ForgetSeatState and Stop each clear their own hand-picked subset, and U1 shows they
   have drifted apart. Make a `PerPlayer<T>` holder (or register each field in a list) with `Forget(id)` and `Clear()`, and a
   suite check that fails on a player-keyed field that is not registered. It costs nothing per frame and makes seats safe to
   turn on by default.
2. **Newcomer catch-up through the record stream.** Records already keyframe per link, so whatever is put there reaches a
   late joiner or rejoiner without extra code. Good candidates found here: running cutscenes (U3), each player's activity
   (U4), the current story-box/conversation speaker, and the host's `cutscene.start`/`dialog.start` "currently open" state.
   This removes a class of "the start message went out before you joined" bugs instead of fixing them one by one.
3. **Save bases as a set, not one value per player** (U2a): with 3-4 players, per-player hand-overs make bases diverge, and
   one save stream needs a base every recipient shares. Keeping two bases per joined copy is cheap (one extra file in the
   mod folder) and keeps `savedelta` useful, which design 1.3 says is the dominant cost.
4. **Write down who owns each "decision UI"** (dialogue answer, story box, rest/camp prompts, party screen, mercenary
   window) next to D1, so `dlgspeaker`, `storybox` and `mercask` (F9) follow one rule: the speaker or seat that started the
   flow decides, the host executes. U5 and F9 are the same gap from two sides.
