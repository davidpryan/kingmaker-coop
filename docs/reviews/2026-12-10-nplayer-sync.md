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

## Fixed in the follow-up pull request (the four open rows)

| # | Where | What went wrong | Fix | Test |
|---|---|---|---|---|
| O1 | `GameBridge.Dlgspeaker` end message | The host's "conversation over" was applied at once, before the answer step it follows: a story box raised by the last answer found no speaker on the speaker's copy and went to the host after 45 s | The end waits behind the steps still to play (`DialogSpeakerView.EndWaitsForSteps`); a load, a guard pause or an out-of-step drop still applies a queued end | `DlgspeakerTest` end after the last answer; twin `dlgspeaker_end_overtakes` |
| O2 | `GameBridge.RecentuseArrival` | A joined player's walk-up refused by the one-use rule was neither counted nor announced; with no state change the joined copy fell back after ~6 s and the host used the object again | The refused arrival is counted in the ledger and announced (`Clickhost.RefusedArrivalCounts`) | `ClickhostTest` statue; twin `clickhost_refused_arrival_silent` |
| O3 | `PrecheckExchange` | A player who joined during a check was waited for but never asked: the run took its full 8 s and ended with "no answer from" them | The run's peers are fixed when it begins (those still here) | `PrecheckautoTest` mid-check joiner; twin `precheck_waits_newcomer` |
| O4 | `DecisionStore.Announce` | A reconnect kept the store while the host had stopped and hosted again (its numbering started over): every new result was "late" and dropped | A Welcome whose seq went back drops the kept counts and takes the new host's table | `DecisionsTest` host restart; twin `decide_host_restart_kept` |

Not fixed (low, no wrong outcome found): `Clickhost.ArrivalWatch` early arrivals kept on copies that do not own the
unit; after a stand-in the first walk-up of the new controller can count as arrived at once and gets no fallback.

Checked and found right by the readers (so nobody re-checks): order relay (sender excluded, host first, host's area
only), pause echo and auto-pause/hold relays, held-while-saving replay, snapshot holds per connection, records and
entity-table acks per player, Hostask/Partyask answers by `for`, VerbGate, every client-to-host topic with an owner
check, dialogue speaker routing (D1), exit/party/vendor/loot/stash per player, client-only topics checked by mode,
Snapdelta links per connection, Areadecide/Srwait/Attackwait counts on every copy, Zonesync, Campwire, Scenestep,
Activity, Orderorigin, Standin, SaveDelta base choice.
