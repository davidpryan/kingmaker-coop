# Robustness audit: error handling, recovery, logging (2026-12-08)

Scope: how errors are caught, logged and recovered from; message handling; disconnects; save safety; leaks.
Read-only audit of `main` at `6729366`. Nothing here has run in the game. Every claim cites `file:line` that was
read, or is tagged [guess]. I left out findings that are already in `docs/reviews/2026-12-08-*.md`,
`docs/design/N-PLAYER.md` sections 6-8 and the open PR #698 second-pass review.

Overlap with open PRs: #668 (rejoinhold) and #695 (N-player P0) both rewrite parts of `src/Session.cs`
(LeaveTick, LoseHost, the handoff waits). Items 1, 5, 7, 9 and 15 touch the same file, so rebase after those land
or keep the diffs very small. None of the items below changes what those PRs change.

Ranking: the most useful for stable 4-player play, at the least risk, comes first.
"PR now" marks a small, low-risk, clearly useful fix that could go in its own pull request today.

---

## 1. A request whose host handler threw is acknowledged as done, and the stack is logged with no rate limit — PR now

**Found.** On the host, a game-layer request from a player goes to `_game.OnGameMessage` in its own try/catch.
`AckRequest` then runs whether the handler succeeded or not (`src/Session.cs:2311-2312`; the same pattern for held
requests at `src/Session.cs:4530-4532`). `AckRequest` sends `Hostask.MakeAnswer(values, null)`
(`src/Session.cs:4553`), and a null `why` means `ok=1` (`src/Hostask.cs:144-151`). The asker closes the request
through `_requests.OnAnswer` (`src/Game/GameBridge.Requests.cs:33-37`). Result: when the host fails a joined
player's request (loot, vendor, level-up and so on), the player's copy is told it was handled, so it never shows
"nothing changed here". The action just disappears. The same catch, and the client's catch at `src/Session.cs:2519`,
log the full `ex` on every failure, with no per-topic limit. With 3 joiners the host gets 3 streams of these.
These failures also skip `NoteHandlerFailure` (`src/Session.cs:2091`), so they are not counted in `HandlerFailures`.

**Change.** Make it `AckRequest(int playerId, Dictionary<string,string> values, string why = null)` and pass
`why` into `Hostask.MakeAnswer`. In the catch at 2311 and 4531, call
`AckRequest(player.Id, m.Values, "the host could not carry that out")` and skip the unconditional call after it
(for example with `bool ok = true; try {...} catch {...; ok = false;} AckRequest(..., ok ? null : why)`). Send the
log through the per-key limiter from item 3: key it on `"game:" + m.Text`, give the full stack the first time,
then a count every 10 s. Test: in `tests/` (Hostask or Requests suite), make a fake game whose `OnGameMessage`
throws for one topic. Check that the asker receives `ok=0` with the reason, and that a second failure within 10 s
adds no new log line.

**Benefit:** the player sees a refusal instead of a silent no-op. The log stays readable. **Risk:** low (only the
failure path changes). **Effort:** S. **Timing:** safe now.

## 2. 76 hooks catch and discard errors silently, many of them on dice or outcome decisions — PR now (counter only)

**Found.** In the `Hooks` class (`src/Main.cs:2016-3339`), 76 `catch (Exception) { }` blocks drop the error with
no trace. 66 more log the full stack on every call, and 38 log `ex.Message` on every call (counted by grep). Many of
the silent ones sit in front of a host-decides choice and fail open to this copy's own logic. That is the right
default for stability, but it is also a desync that leaves nothing behind in any log. Examples:
`KillhostPrefix` (`src/Main.cs:2700-2704`), `AttackRollPrefix`/`AttackDicePrefix` (`src/Main.cs:2773-2795`),
`ZoneEnterActionsPrefix` (`src/Main.cs:3017-3020`), `PitTickPrefix` (`src/Main.cs:3132-3137`),
`SavebuffApplyPrefix`/`RemovePrefix` (`src/Main.cs:2719-2729`), `LootWindowObjectsPrefix` (`src/Main.cs:2580-2583`),
`SrCheckPrefix` (`src/Main.cs:3032-3034`), `ScriptCheckPrefix` (`src/Main.cs:3186-3188`). Only one hook records that
it failed (`_holdslowFailed`, `src/Main.cs:2875-2880`).

**Change (no change to behaviour).** Add `static class HookFaults` with
`Note(string hook, Exception ex)`. It increments a counter per hook name and, the first time a hook fails, logs the
full stack through `Main.Bridge` (with a null check). Replace `catch (Exception) { }` with
`catch (Exception ex) { HookFaults.Note("KillhostPrefix", ex); }`, keeping the same return value. Add a total of the
counts since the last line to the existing "Last 5s" stats line (`src/Game/GameBridge.cs:376-382`), and add the
whole table to the sync panel or the "Save my logs" bundle. Cost on the hot path: one dictionary lookup, and only
when a hook throws. `HookFaults` may stay in `Main.cs`, which already names game types. If it is made game-free in
`src/`, it needs a test.

**Benefit:** a desync from a failing hook shows up in the log the first time it happens. **Risk:** low (logging
only; the hooks return the same values). **Effort:** S-M (many sites, mechanical). **Timing:** safe now.

## 3. Errors that repeat every frame or every call log a full stack each time

**Found.**
- `Main.OnUpdate`: `catch (Exception ex) { _bridge.Log("Update failed: " + ex); }` (`src/Main.cs:1132`). If
  something in `Session.Update` throws repeatedly, a full stack is logged each time (item 4 describes one way this
  happens at 4 Hz).
- The client's "Bad network event from connection N: " + full stack (`src/Session.cs:1033`), on every message that
  fails to decode.
- `"Gap watchers failed: " + ex.Message` on every frame (`src/Game/GameBridge.cs:338`).
- `"Order hook failed: " + ex` on every order (`src/Main.cs:1179`). On the host, AI orders in a fight are frequent
  [guess at the rate].
- `"Diagnostics failed: " + ex.Message` goes only to the mod manager's log, not to the mod's own log
  (`src/Main.cs:1135`). An exception that escapes `GameBridge.Tick` therefore never reaches
  `logs/coop-*.log`, which is the file "Save my logs" collects.

The repository already has a good pattern for this: `NoteHandlerFailure` (`src/Session.cs:2091-2110`) shows the
full stack once per key, then rate-limited short lines with a count. `GameBridge.Once` (`src/Game/GameBridge.cs:92`)
is the other extreme: one line per process, and after that nothing, not even a count.

**Change.** Add one limiter in the game-free part, `FailureLog` in a new `src/Faillog.cs` with a test:
`bool Due(string key, double now, out int suppressed)`. Use it at the sites above, the 66 full-stack hook catches
and item 1's sites. Send "Diagnostics failed" to `_bridge.Log` as well. The log `Logfile` writes is capped at 20 MB
per part, and only the first part and the two newest are kept (`src/Game/GameBridge.Logfile.cs:8-10`). A stack
storm therefore pushes out exactly the middle of the session you need for a desync.

**Benefit:** logs keep their content under a fault, less CPU spent on string building and scrubbing
(`GameBridge.Log` cleans every line, `src/Game/GameBridge.cs:77-86`). **Risk:** low. **Effort:** S.
**Timing:** safe now.

## 4. One unit that throws stops the whole snapshot on the host, or the rest of the corrections on a joined copy — PR now

**Found.**
- Host: `GameBridge.Snapshot()` (`src/Game/GameBridge.cs:796-836`) loops over every unit with no try per unit. It
  reads `unit.Blueprint.AssetGuid`, `unit.Descriptor.State`, and `buff.Blueprint.AssetGuid` for each buff. One unit
  with a missing blueprint or buff blueprint (DLC or removed content) [guess at the cause] throws out of
  `SendSnapshots` (`src/Session.cs:5669`). Then no joined copy gets any snapshot, all three of them, for as long as
  that unit exists. The exception leaves `Session.Update` at `src/Session.cs:1132`, so `PhaseFrameEnd`
  (`src/Session.cs:1137`) is skipped on those frames.
- Joined copy: `ApplySnapshot` (`src/Game/GameBridge.cs:852-975+`) has a try only around revive and
  `MatchCombat`. Calls such as `KillUnit`, `unit.Position = ...`, `MotionApply` and `FacingApply` run bare. One throw
  leaves every later unit in the list uncorrected, and `_pendingBuffChanges` is not advanced. It also leaves
  `Session.Update` at `src/Session.cs:1056`, which skips the rest of that frame: `TravelFollowTick`, `SyncPause`
  (`:1065`), `_now += dt` (`:1068`), `LeaveTick` (`:1069`), `DecideTick`, `RecoverTick`, the belongings and digest
  lane, and `PhaseFrameEnd` (which holds the stuck-load timeout, `src/Session.cs:9006-9011`). Snapshots come at
  4 Hz (`src/Session.cs:238`), so at 60 fps this skips 4 frames a second. On a slow machine or after a stall it can
  skip nearly every frame.

**Change.** Wrap the body of each per-unit loop in `try { ... } catch (Exception ex) { Once("snap-unit-" + id,
"Co-op: unit " + id + " skipped in the snapshot: " + ex.Message); }`. `continue` on the host, so the snapshot goes
out without that unit. `continue` on the joined copy, after adding the unit's pending keys to `stillPending` so
its retries are not lost. The `Once` keys carry unit ids, so add the prefixes to `ModTables.UnitOnceKeyPrefixes`
so they are trimmed (`src/Game/GameBridge.Tables.cs:54`). Wrap `_game.ApplySnapshot(...)` and `SendSnapshots()` in
`Session.Update` too (item 5).

**Benefit:** a single bad unit costs one unit's sync, not the whole session's. **Risk:** low (only the failure path
changes). **Effort:** S. **Timing:** safe now.

## 5. `Session.Update` and `StopFor` let one failing step take down every step after it

**Found.** In `Session.Update` (`src/Session.cs:994-1138`), some steps have their own try (solo backup, rescue,
decisions, recover, belongings, handoff) and others do not: `RefreshPhase`, `LoadQuietTick`, `GameTrackTick`,
`_net.Poll()`, `_game.ApplySnapshot`, `PauseWhileOutTick`, `LoadPauseTick`, `MenuPauseTick`, `SyncPause`,
`LeaveTick`, `BothSwitchesTick`, `PumpSave`, `RefreshParty`, `BroadcastLobby`, `SendSnapshots` and `PhaseFrameEnd`
(`src/Session.cs:1010-1137`). `LeaveTick` holds the keep-alives and the silence timeouts (`src/Session.cs:7217-7265`).
If anything earlier in the frame throws, it does not run that frame.

`StopFor` (`src/Session.cs:599-660`) is one long reset with no protection. `_net.Dispose()` (`:610`) runs before
`_net = null` (`:620`) and `Mode = SessionMode.Offline` (`:622`). `P2PTransport.Dispose` sets `_disposed = true`
and then calls Steam for every peer (`src/Net/P2PTransport.cs:686-694`). If any Steam call throws (Steam shutting
down at quit, for example [guess]), the lobby is not left and `StopFor` stops half-way: the session is still in Client
or Host mode on a disposed transport until something else ends it.

**Change.** Wrap each bare step in `Session.Update` in its own `try { } catch (Exception ex) { FailureLog(...) }`
in the same order, following the file's existing pattern for steps that touch the game. In `StopFor`, put the
transport part in `try { SayBye(); _net.Dispose(); } catch (Exception ex) { log } finally { _game.KeepRunningInBackground(false); }`,
and make the same `try/finally` the rule for anything that touches the game in that method. In
`P2PTransport.Dispose`, wrap each peer's `Raw`/`Close` and the `LeaveLobby` in their own try.

**Benefit:** a fault in one feature no longer stops the keep-alives, the pause sync and the timeouts. **Risk:** low
to medium: the order of steps is unchanged, but #668 and #695 edit nearby lines. **Effort:** S. **Timing:** safe now
(rebase on #668/#695).

## 6. Any error while accepting a Steam invite turns Steam off until the game restarts — PR now

**Found.** `Main.OnUpdate` calls `SteamGlue.JoinIfInvited` inside a catch that calls `SteamFailed(...)`
(`src/Main.cs:1125-1126`). `SteamFailed` sets `_steam = SteamState.Unavailable` (`src/Main.cs:1092-1097`), and
nothing sets it back to Ready (`TrySteam` runs only while it is `Waiting`, `src/Main.cs:1117-1121`).
`JoinIfInvited` → `Join` → `session.Join(...)` (`src/Main.cs:1952-1958, 1976-1980`) runs session code that is not
Steam (a `StopFor` of the old session, `BeginJoin`). An exception there, or a transient lobby error, disables hosting,
invites and joining through Steam for the rest of the run. Only the direct connection is left, which most players
cannot use. The pending lobby has already been taken (`TakePendingLobby`), so there is no loop that would make
switching Steam off necessary.

**Change.** In that catch, log the exception (with the rate limit), set `_steamProblem` for the window, and leave
`_steam` as `Ready`. Mark Steam unavailable only for `DllNotFoundException`, `EntryPointNotFoundException` or
`TypeLoadException`.

**Benefit:** a one-off error no longer forces a game restart before players can join. **Risk:** low. **Effort:** S.
**Timing:** safe now.

## 7. If a reload fails part-way, the old build's hooks stay installed — PR now

**Found.** `OnUnload` (`src/Main.cs:918-932`) runs `_session.Stop()`, `RecoverUnload()` and
`_harmony.UnpatchAll(...)` in one try. If `Stop` throws (see item 5), `UnpatchAll` is skipped, and the next build
patches the same methods again on top of the old ones. The test bot uses Reload (`src/Main.cs:801-806`).

**Change.** Give each of the three calls its own try, or put `UnpatchAll` in a `finally`.

**Benefit:** a reload can never leave two copies of the hooks. **Risk:** low. **Effort:** S. **Timing:** safe now.

## 8. Handler failures: the host disconnects a friend after 50 in a minute, and the log line does not name the topic

**Found.** `NoteHandlerFailure` (`src/Session.cs:2082-2124`) disconnects a connection after 50 failed messages in
60 s (`:2117-2123`). The joined copy then reconnects by itself (`RejoinEverySeconds = 10`, `src/Session.cs:5920`).
If a host-side bug fails on a frequent message (for example `snap.ack` at 4 Hz, `src/Session.cs:2304, 5588-5593`,
or the 2 s `alive`), the result is a disconnect and reconnect every few seconds, and the cause is easy to read as a
network problem. The log is keyed by `MsgType` only (`_handlerFailureLoggedAt`, `_handlerFailureStackShown`,
`:2087-2089, 2101-2107`). Every `Game` topic shares one entry and the line does not include `m.Text`, so a second
failing game topic never gets its stack logged and is not named.

**Change.** Key both dictionaries by `m.Type + ":" + (m.Type == MsgType.Game ? m.Text : "")` and add the topic to
the line. For a welcomed player (in `_connToPlayer` with a known identity), raise the limit or stop disconnecting.
Instead, say once in the window and the sync light that the host keeps failing that player's messages. Keep the
disconnect for strangers.

**Benefit:** no kick loop caused by a host bug. A failure that the log names can be found. **Risk:** low (logging),
medium (the policy). **Effort:** S. **Timing:** the log key now; the kick policy after 4-player is stable.

## 9. When the host fails to process a Hello, the newcomer is disconnected and retries over and over

**Found.** A Hello is handled outside the inner try (`src/Session.cs:2060`), so an exception anywhere in the Hello
path (`src/Session.cs:2125-2216`: party memory, `GiveBackCharacters`, `RequestHandoff`, `TrySendReadySave`, which
reads files) reaches `Update`'s catch, which disconnects the connection (`src/Session.cs:1031-1035`). The joiner
sees "the host closed the connection" (`src/Session.cs:2040-2046`), and a reconnecting copy tries again every 10 s,
hitting the same exception each time. The joiner is never told why.

**Change.** Wrap the Hello branch in its own try. On failure, send
`Reject { Text = "The host could not let you in (an error on the host; its log has the details)" }` so the
joiner's reconnect stops (`Final`, as `src/Session.cs:1997-2008` does for refusals). Undo what was half-added
(`DropPlayer(conn, ...)` cleans up the player tables, `src/Session.cs:6582+`), and log the stack once.

**Benefit:** one clear failure instead of an endless retry loop that leaves no clue on the joiner's side.
**Risk:** low-medium. **Effort:** S-M. **Timing:** safe now.

## 10. A part that throws every frame stays on: no breaker at run time

**Found.** Each part of `GameBridge.Tick` is wrapped and reported with `Once(...)` (`src/Game/GameBridge.cs:241-330`),
so a tick that throws every frame is reported once and then keeps throwing, paying the cost of the exception
every frame, half-applying its change each time [guess at how often a part leaves things half-done], with no count
anywhere. The means to switch a part off for one run already exists, `FeatureSwitches.Block`
(`src/Session.cs:10890-10898`), but only the install-time check uses it (`src/Game/GameBridge.Hookcheck.cs:148-158`).

**Change.** Count failures per part in `Tick` (and per hook through item 2). After, say, 20 failures in 10 s, call
`FeatureSwitches.Block(owner, "failed N times in 10 s: <message>")`, but only for switches that are not
`.MustMatch()`. For a both-copies switch, blocking on one copy would itself cause a desync, so for those only light
the sync light and add a line to the window. Map parts to switches with the existing `OwnerPart` and `HookOwners`
tables (`src/Hookcheck.cs`).

**Benefit:** a broken feature turns itself off instead of costing frame time for the rest of the session.
**Risk:** medium: a feature switching itself off in the middle of a session changes behaviour, so it needs a
fake-game test per kind. **Effort:** M. **Timing:** after 4-player is stable.

## 11. The encoder does not enforce the decoder's limits on value counts

**Found.** The decoder rejects a `Game` or `Digest` message with more than 5000 values (`src/Net/Protocol.cs:538,
551, 557`) and a `Flags` message with more than 20000 (`:544`). The encoder writes `m.Values.Count` with no check
(`src/Net/Protocol.cs:358-367`). `FitsOnWire` checks bytes only (`src/Session.cs:5715-5729`). On the host, a message
from a joined copy that fails to decode is a disconnect (`src/Session.cs:1031-1035`). Some senders already stay under
the limit by hand (`MaxRepairValues = 4500`, `src/Session.cs:309`; `BulkPartValues = 4000`, `:7408`; the one-key
comment at `:3755`). Whether any sender can exceed it today is a [guess]: a 4-player state with more units and flags
makes it more likely.

**Change.** Put the limits in named constants in `Protocol` (`MaxGameValues`, `MaxFlagValues`), use them in the
decoder, and in `FitsOnWire` refuse a message whose count is over the limit, with the same named log line as for a
message that is too large. Test: build a game message with 5001 values; it must not be sent, and the log line must
name its topic.

**Benefit:** a hidden way to get disconnected becomes a named log line. **Risk:** low. **Effort:** S. **Timing:**
safe now.

## 12. Storing the host's save can block the game for 120 s, and after a timeout an older save can load late

**Found.** `StoreFlush` and `StoreDrop` call `_saveWorker.WaitIdle(120000)` on the main thread and ignore its result
(`src/Session.cs:2724-2739`; `WaitIdle` spins with `Thread.Sleep(1)`, `src/Saveworker.cs:91-96`). `StoreFlush`
runs on every `SaveBegin` while a store is still in progress (`src/Session.cs:2527`). If the worker takes longer,
`StoreFinish` returns early and `_storePrep` stays set. The older save is then finished and loaded later
(`StoreFinish`, `src/Session.cs:2706-2719` → `SaveStored` → `LoadHostSaveNow`) while the newer one is already
arriving. `StoreDrop` deletes the job's file after a timeout while the worker may still be writing it. This needs a
slow disk or a very large save [guess at how likely].

**Change.** Use a shorter wait (for example 15 s). If `WaitIdle` returns false, mark the job abandoned (a
`volatile bool Abandoned` on `StoreJob`). `StoreFinish` then deletes the file and does not call `SaveStored`.

**Benefit:** no long freeze and no stale load. **Risk:** low. **Effort:** S. **Timing:** safe now.

## 13. `_lootwinDropUnit` can stay set after a throw (no frame guard) — PR now

**Found.** The host sets `_lootwinDropUnit` in the prefix (`src/Game/GameBridge.Lootwin.cs:262`) and clears it in
the postfix (`:269`). The postfix does not run when the original throws; the repository notes this elsewhere ("a
click that threw left no postfix", `src/Game/GameBridge.Clickhost.cs:88`; also `:67`; `GameBridge.Rewardhost.cs:51`;
`GameBridge.Storybox.cs:79`), and those places stamp the frame. Lootwin does not. After one throw, every later
`DroppedLoot` view spawned on the host is recorded as that unit's bag (`:277-281`).

**Change.** Add `static int _lootwinDropFrame` and set it in the prefix. In `LootwinBeforeSpawnView`, accept
`_lootwinDropUnit` only when `_lootwinDropFrame == Time.frameCount`.

**Benefit:** bags are no longer given to the wrong unit after an error. **Risk:** low. **Effort:** S. **Timing:**
safe now.

## 14. The TCP transport has no outbox cap and leaks one wait handle per connection

**Found.** `Transport.Send` and `SendBulk` queue without limit (`src/Net/Transport.cs:178-201`). The Steam transport
trims snapshots above 4 MB and drops a peer above 32 MB (`src/Net/P2PTransport.cs:70-75`). A LAN peer that stops
reading (a half-open socket) makes the host's queue grow until the session drops that peer: 45 s, or 300 s while
loading (`src/Session.cs:5918`). Snapshots are held back when there is a backlog (`SnapshotHold`), but other topics
still queue. The `AutoResetEvent` (`src/Net/Transport.cs:106`) is never disposed in `Close`
(`src/Net/Transport.cs:393-408`).

**Change.** Mirror the P2P rule: when `PriorityBytes` passes a limit, post a Note and close the connection. Dispose
`Wake` in `Close`, after `Set`.

**Benefit:** bounded memory on direct and LAN games. **Risk:** low. **Effort:** S. **Timing:** after 4-player is
stable (Steam is the main path).

## 15. Every log line is written twice

**Found.** `GameBridge` is built with `text => modEntry.Logger.Log(text)` (`src/Main.cs:790`), so every line that goes
to the mod's own log file (`WriteOwnLog`, `src/Game/GameBridge.cs:82`) also goes to Unity Mod Manager's logger.
How big that log grows and what it costs is not known from the repository [guess].

**Change.** After the first N lines (or in play), send only problem lines (`Logfile.Urgent`, `src/Logfile.cs:105`, already used at
`src/Logfile.cs:153`) to the mod manager's logger. Keep a switch to send everything back for support.

**Benefit:** less CPU and disk in long 4-player sessions. **Risk:** low (diagnostics). **Effort:** S. **Timing:**
after 4-player is stable.

---

## Checked and found sound (so nobody checks them again)

- **Save deletions:** only saves this mod made are removed. The name and the file pattern must both match, and the
  path must be in the mod's ledger and in the right folder (`CoopSaveRules`, `src/Session.cs:9305-9330`; tidy
  calls `src/Game/GameBridge.Autobackup.cs:113-128`, `GameBridge.Solobackup.cs:55-82`, `GameBridge.Leave.cs:141-147`).
  The campaign-mixing risk is fixed in #698 (H2).
- **The mod's small files:** written to a temporary file and swapped in, with a backup kept (`src/SafeFile.cs:24-53`).
- **Receiving the host's save:** it is written to `.part`. The size is checked before (`src/Session.cs:2533`,
  `Saveroom`, `:2534-2542`), per piece (`:2559`) and at the end (`:2571, 2578`). It is moved into place only once
  complete (`:2614-2615`). The joined copy's own autosaves can be skipped (`GameBridge.Ownsave.cs`).
- **Frame bounds:** TCP (`src/Net/Transport.cs:309-326`) and P2P (`src/Net/P2PTransport.cs:493-521`) close the
  connection on a frame over 1 MB. Senders refuse an oversized message by name (`src/Session.cs:5715-5729`).
- **Strangers:** must say Hello first, within a deadline and under a size limit (`src/Session.cs:6330-6354`).
  Refusals are logged at a limited rate (`:6357-6362`).
- **Timeouts:** the host's save (`HandoffSaveTimeout = 60`, `src/Session.cs:409, 5182`), the joined copy's
  stuck load (`:9006-9011`, but see item 4), rejoin backoff in two stages (`:7335-7355`, `:5920-5923`), the Steam
  silent-peer limit scaled with load times (`:7298`), and the "take turns" answers count a player who left as
  answered (`:6792`).
- **When a player leaves:** `DropPlayer` clears every per-player table that section 8.3 of the design lists, plus
  the save, parts and phase state (`src/Session.cs:6582-6650`).
- **Rate-limit tables:** trimmed on a timer (`src/Game/GameBridge.Tables.cs:38-57`).
- **Blackbox:** 10 MB segments, 50 MB per session, 5 sessions kept per role (`src/Blackbox.cs:68-71`). With three
  joiners the host fills its 50 MB about three times faster, so the middle of a long session is cut sooner.
  Consider 100 MB for the host role (cosmetic, not ranked).
- **Logs across machines:** a UTC clock exchange already gives the offset between logs (`src/Session.cs:3978-3986`).
