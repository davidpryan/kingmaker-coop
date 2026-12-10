# Sync review for N players, 2026-12-10

Four independent readers (Session.cs first half; Session.cs second half with Decisions, Hostask, Partyask, Verbs,
Snapdelta, Recordstream; the game-free rule files N-PLAYER.md section 8.4 had only grepped; the host-side game-message
handlers in `src/Game/`). Every finding below was checked again against the code before it was fixed or kept open.
Known items (N-PLAYER.md F3, F6, F7, F9) were not re-reported.

## Fixed (pull request of this review)

| # | Where | What went wrong | Fix | Test |
|---|---|---|---|---|
| S1 | `Session.HandoffRecipients`, `DropPlayer` | A newcomer who left while the host was writing the save made for them: the recipient list came out empty, and empty meant "everyone", so every player in step loaded a save made for nobody | Ids that left are no recipients; a save asked for named players that all left goes to nobody (empty set, never null) | `NhandoffTest` gone while saving; twin `handoff_gone_to_all` |
| S2 | `HandoffTick` (Saving), `PartsResendTick` | A whole-save resend (parts miss) started while the hand-over save was written; at its end `SendLatestSave` refused ("still sending") and the fresh save was never sent: a newcomer stayed at the menu | The end of a hand-over save waits for a save still being sent; the parts resend waits while a save is written | `NhandoffTest` busy at save end; twin `handoff_drop_when_busy` |
| S3 | `HandoffTick` newcomer fallback | During a conversation, a newcomer's existing-save fallback put the hand-over back to Idle and forgot another player's own (non-urgent) resync ask | The hand-over stays due for asked-for players the fallback did not reach | `NhandoffTest` fallback keeps ask; twin `fallback_drops_askers` |
| S4 | `PartsResendTick` | A failed rebuild whose file was gone asked a fresh save for everyone | Asked per player (resyncaskers) | by reading |
| S5 | `HostReceive` Ready | A copy's own area change (a follow) sent Ready while the host's save was still on its way; the host stopped waiting and resumed snapshots mid-transfer | Ready is not taken while the save to that player is still going and not had whole | `NhandoffTest` ready too early; twin `ready_before_save` |
| S6 | `DecisionStore.Announce` | A first join in the host's area (no save) counted host decisions from 0 while the host's results came numbered from its own count: zone, health-trigger and pit results never paired on that copy until it loaded a save | A fresh store takes the host's Welcome table when no save follows | `NhandoffTest` fresh join counts; twin `decide_first_join_from_zero` |
| S7 | `GameBridge.Castwait` | Only the owner's copy counted a caster's casts; after a hand-over (reassign, stand-in, drop) the new owner's casts took the old owner's stale verdicts (a spell the host lost could land, or the reverse) | Other joined copies pass each answered cast (`CastWait.JoinedPasses`) | `CastwaitTest` four players hand-over; twin `castwait_others_not_counted` |
| S8 | `GameBridge.DialogTick`, `dialog.ask` | A copy still on the world map (host entered a location that opens with a conversation; the start overtakes the save) or left behind by travel opened the host's conversation where it stood; the start was used up and later answers went out of step; its clicks could move everyone's conversation | Steps wait while `AreaMismatch` (`DialogScope.HoldForArea`); the host refuses answers from another area | `DlgscopeTest` other area; twin `dialog_plays_in_other_area` |
| S9 | `GameBridge.ApplyCampAsk` | A camp ask from a player still in another area placed a fire at that area's coordinates in the host's area | Refused with `CampNotes.OtherAreaRefusal` | by reading (game side) |

## Open (not fixed here)

| # | Where | What | Why open |
|---|---|---|---|
| O1 | `Storybox` / `Dlgspeaker` end message | A story box raised by the answer that ends a conversation: the speaker's copy applies the end (not a step) before it plays the answer, so the box goes to the host after 45 s | Whether such boxes exist in the game's content is a guess; fix shape: queue the end as a step |
| O2 | `Clickhost` walk-up fallback | Two players' characters walk up to the same object with no state change: the second watch falls back after ~6 s and the host uses the object again (A4's one use per lever undone) | Needs the game's object states; fix: note the refused arrival in the ledger |
| O3 | `Precheck` (`Session.cs` PrecheckExchange) | A player who joins during a check is waited for but never asked: a misleading "no answer" line | Cosmetic and slower only |
| O4 | `Decisions` | A reconnect that keeps the store while the host restarted hosting (its counts back at 0) | Rare; drop/rejoin thread |

Checked and found right by the readers (so nobody re-checks): order relay (sender excluded, host first, host's area
only), pause echo and auto-pause/hold relays, held-while-saving replay, snapshot holds per connection, records and
entity-table acks per player, Hostask/Partyask answers by `for`, VerbGate, every client-to-host topic with an owner
check, dialogue speaker routing (D1), exit/party/vendor/loot/stash per player, client-only topics checked by mode,
Snapdelta links per connection, Areadecide/Srwait/Attackwait counts on every copy, Zonesync, Campwire, Scenestep,
Activity, Orderorigin, Standin, SaveDelta base choice.
