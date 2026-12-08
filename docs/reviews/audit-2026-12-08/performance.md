# Audit: performance and network volume, 2 to 4 players (2026-12-08)

Read-only audit of `main` (commit 6729366) plus the open PR 695 (four players, P0).
Nothing here has run in the game. Tags: **[read]** = seen in the code at the cited line; **[estimate]** = arithmetic
from the code or from a logged run, shown; **[guess]** = not checked; **[run X]** = a five-minute "mod frame cost"
line in the log excerpts on branch `runs/runX` (fetched read-only with `gh api`).

Not repeated here (cited where an item builds on them): `docs/design/efficiency.md` (stages A-H, sections 6-12 as
built), `docs/research/speed.md` (items 1-15), `docs/design/N-PLAYER.md` sections 1 and 3, and
`docs/research/players-architecture.md` (record stream). Status of their "do now" items is in section 3.

## 1. What changes from 2 to 4 players (the shape of the cost)

Most of the host's work is done once and shared; a few paths are done once per joined player. Checked:

| Path | Once, or per joined player | Where |
|---|---|---|
| Game snapshot capture (`GameBridge.Snapshot`) | once per snapshot, only if someone gets it | `Session.cs:5662-5668` [read] |
| Keyframe encode and its decode-back | once per frame seq (`whole()`, `_keyDecoded`) | `Session.cs:5648-5657`, `Snapdelta.cs:463-468` [read] |
| **Delta: `Make` + `Encode` + `Decode` + `Merge`** | **per link, every snapshot** | `Snapdelta.cs:439-478` [read] |
| Broadcasts (`ToPlayers`, `SendGame`, digest, decisions, relayed orders) | encoded once, sent N times | `Session.cs:5737-5741, 4177-4183, 1108, 2255` [read] |
| TCP send queues | share the payload array | `Transport.cs:684-686` [read] |
| **Steam P2P send queues** | **a framed copy per peer per message** | `P2PTransport.cs:545-552, 562-575, 634-644` [read] |
| Save pieces (read from file) | read once, sent to each recipient | `Session.cs:1840-1850, 2929-2936` [read] |
| **Save parts plan** | **one plan for all; any recipient without the same base makes it a whole save for all** | `Session.cs:1567-1578, 1621-1625` [read] |
| Keep-alive | per peer (carries a per-peer echo; correct) | `Session.cs:7323-7331` [read] |
| Records (`recstream`) | dictionary shared per base; encoded per player | `Recordstream.cs:115-131`, `Session.cs:824-830, 4591-4600` [read] |
| Blackbox recording of sends | per peer; identical consecutive payloads stored once (`FlagRepeat`) | `Blackbox.cs:559` [read] |

Traffic at four players (host + three joined), steady play [estimate]:

- Snapshot rate: `SnapshotInterval` 0.25 s, timer resets to 0 after firing (`Session.cs:238`, efficiency.md section 4 H),
  so ~3.8/s at 40 fps. Run F host, one joiner, 12:48 window: 1256.9 KB/min sent, 89% Snapshot = ~1119 KB/min =
  **~18.6 KB/s, ~4.9 KB per snapshot** to one player **[run F]**. Three joiners: 3 x 18.6 = **~56 KB/s** of snapshots
  upload (~3.3 MB/min) [estimate].
- Messages the host sends per second: snapshots 3 x 3.8 = 11.4, keep-alives 3 x 0.5 = 1.5, transport pings 3 x 1 = 3,
  digest 3 x 0.2 = 0.6, plus broadcasts x3. Received: acks 3 x 3.8 = 11.4, keep-alives 1.5, plus orders [estimate].
- Keyframe size from the encoder (`Protocol.cs:403-437`), assuming 36-character unit ids [guess on id format] and
  32-hex guids: an idle non-party unit ~59 B (id 37 + pos 12 + damage 4 + flags/empty strings ~6), an in-combat unit
  with 3 buffs ~236 B (adds blueprint 33, faction 33, buffs 2 + 3 x 37). 150 idle + 10 fighting/party ≈ 9 + 2.4 ≈
  **12-15 KB per keyframe** with the trailing blocks [estimate]. At one keyframe per 10 s that is ~1.5 KB/s per link,
  so run F's 18.6 KB/s means deltas averaged ~4.5 KB (~100 changed units per delta at ~40 B each) - more than the
  design expects; item 6 is how to find out why.
- Saves: a 20 MB whole save to three players = 60 MB upload; at 1.2 MB/s (10 Mbit/s) ~50 s (N-PLAYER.md 1.3). Runs D-F
  show `SaveChunk` at 59-93% of the host's bytes with one joiner **[run D, E, F]** (bot runs load often, so this
  overstates normal play).

## 2. Findings, ranked (gain at 4 players over risk x effort)

### 1. Share one delta among links on the same base, and give all links the periodic keyframe on the same seq

- **Found.** `SnapdeltaHost.For` runs `Snapdelta.Make`, `Protocol.Encode`, `Protocol.Decode` and `Snapdelta.Merge`
  for every link on every snapshot (`Snapdelta.cs:452-459`) [read]. ChurnTest measured 37 KB allocated per player per
  snapshot on the host after stage 3 (efficiency.md section 8) [read]. The periodic keyframe is per link:
  `now - l.LastKeyAt >= KeyEverySeconds` with `LastKeyAt` set per link (`Snapdelta.cs:402, 444-445, 469`) [read], so
  links that joined at different times take their keyframes on different seqs. After a link takes a keyframe its
  base is the shared `_keyDecoded` object; the other links' bases are their own merged frames. So **even links that
  acknowledge the same seq never hold the same base object**, and efficiency.md H / N-PLAYER N3 ("one delta per
  distinct ack baseline") cannot find groups without this change.
- **Change.** (a) One host-wide periodic keyframe clock in `SnapdeltaHost`: when it is due, every capable link gets the
  keyframe at that seq (forced keys for one link - join, load, ask, missed ack - stay per link). (b) A per-seq memo in
  `For`: if `f.Seq` equals the memo's seq and `ReferenceEquals(b, memoBase)`, reuse `data` and `keep`; otherwise
  compute and store. Because the links then share `keep` objects, they keep sharing until one link's ack lags or it is
  forced a key, and they re-converge at the next periodic keyframe (at most 10 s). `Make`'s only write to the base is
  its slot cache (`Snapdelta.cs:268-275`), and `Merge(carry: false)` copies before changing a unit (`Stamp`,
  `Snapdelta.cs:377-384`) [read], so a shared base is not mutated per link.
- **Benefit.** Host snapshot work with three links in step ≈ one link's: 3 x 37 KB x 3.8/s = 422 KB/s → ~141 KB/s,
  about **250 MB less allocation per 15 minutes** on the host [estimate], and the per-link CPU part of
  `session.snapshot` (the part most often named with "collector ran" in run F's worst frames: 393, 447 ms
  **[run F]**) divided by ~3. Side effect: the same `data` array sent to consecutive links is stored once by the
  recorder (`FlagRepeat`, `Blackbox.cs:559`), which also fixes most of item 9. Bandwidth is unchanged; the periodic
  keyframes arrive as one burst of ~3 x 15 KB every 10 s [estimate], which the existing "behind" hold covers
  (`Session.cs:5628`).
- **Test.** Game-free: drive three links with jittered acks for 300 snapshots through a shared host and through one
  fresh `SnapdeltaHost` per link, and require byte-identical messages per link per seq; raise ChurnTest to three players
  with a ceiling near one player's.
- Risk: **low-medium** (identical inputs give identical outputs; the test above catches a shared object being
  changed). Effort: **M** (one class, game-free). Timing: **safe now** as its own PR; it is the prerequisite of
  efficiency.md stage 7 and the M2 gate in N-PLAYER.md section 10.

### 2. Steam: every message waits up to one frame before it is handed to Steam - flush at the end of the frame

- **Found.** `P2PTransport.Send` only enqueues (`P2PTransport.cs:562-575`); the queue is handed to Steam in `Poll`
  (`SendQueued`, `P2PTransport.cs:288, 292-295`), and `Poll` runs once per frame at the **start** of
  `Session.Update` (`Session.cs:1012`, the only call; `Main.cs:1131-1136`) [read]. Snapshots are made at the end of
  `Session.Update` (`Session.cs:1128-1134`) and the bridge's sends come after it (`Main.cs:1134`), so they all leave
  in the next frame. TCP sends on its own thread at once, so the bot's one-Mac runs never show this.
- **Change.** `P2PTransport.FlushPriority()`: the priority half of `SendQueued` (its first line,
  `P2PTransport.cs:294`) for every peer; refactor that line into `SendPriority(Peer p)` used by both. A small
  interface in `src/Net/Transport.cs` (`public interface IFlushSends { void FlushPriority(); }`), implemented by
  `P2PTransport`. `Session.FlushSends()`: `var f = Blackbox.Inner(_net) as IFlushSends; if (f != null) try {
  f.FlushPriority(); } catch (Exception) { }` (Blackbox records at `Send` time, so bypassing it is fine). In
  `Main.OnUpdate`, after `_bridge.Tick` (`Main.cs:1134-1136`): `try { _session.FlushSends(); } catch (Exception) { }`.
  Bulk stays paced in `Poll` only, so the save rate does not change.
- **Benefit.** Up to one frame less on each send side: an order from player 2 to player 3 crosses two send sides (the
  joiner, then the host's relay), so up to 2 frames less - ~66 ms at 30 fps, ~250 ms at 8 fps [estimate]. Snapshots
  reach joined copies a frame fresher. Grows in value with 4 players because watching another joiner's character
  always goes through the host relay.
- **Test.** `P2PTest`: a message sent after `Poll` is handed to the fake backend by `FlushPriority` with no second
  `Poll`, in order behind earlier priority packets; `NetprofileTest` unchanged.
- Risk: **low** (same queue, same order, bulk untouched). Effort: **S**. Timing: **safe now - small PR candidate**
  (touches `src/Net/P2PTransport.cs`, `src/Net/Transport.cs`, `src/Session.cs`, three lines in `src/Main.cs`).

### 3. Save hand-over: one recipient without the right base turns the parts save into a whole save for everyone

- **Found.** `PartsChoose` walks the recipients and sets `Why` (→ whole) as soon as one has no known base or a
  different one (`Session.cs:1571-1577`); `PartsApply` then sends the whole file to all of `to` and counts
  `size * to.Count` (`Session.cs:1621-1625, 1634-1638`) [read]. With two players the recipient is usually one person;
  with four, a rejoin or a newcomer (no confirmed base, `NotePartsHave`, `Session.cs:1641-1654`) happens next to two
  players who hold the last save. N-PLAYER.md section 7 item 2 left this "unverified"; it is confirmed here.
  Resync-ask coalescing (N-PLAYER.md 3.2) is not built: no code collects save asks into one save [read: no match for
  any such window in `Session.cs`].
- **Change.** Split `to` into the largest group with one common base and the rest; send the parts to that group and
  the same save whole to the rest as a follow-on transfer (`only` = rest) started when the first one's `SaveEnd` is
  queued. Today `SendSaveFileAs` replaces a running save (`Session.cs:3005-3012`), so this needs a "next transfer" slot
  in the hand-over, one decision epoch for both (`DecideEpochForSave`, `Session.cs:3049`), and `_awaitingReady` holding
  both groups.
- **Benefit.** 20 MB save, two players with a base and one rejoiner, parts ~2 MB [guess]: 60 MB → 20 + 2 x 2 = 24 MB
  upload, ~50 s → ~20 s at 10 Mbit/s [estimate]; save bytes are 59-93% of what the host sent in runs D-F.
- Risk: **medium** (hand-over states, load pause). Effort: **M**. Timing: **after 4-player basics (M1)**, together
  with the resync coalescing from N-PLAYER.md 3.2.

### 4. Steam receive: a 256 KB save piece is copied about six times on the joined copy

- **Found.** Bulk pieces of one message go into `peer.BulkPartial = new MemoryStream()` (no capacity), then
  `ToArray()`, then `Deliver` copies again into `body` (`P2PTransport.cs:503-512, 519-525`); the backend's `TryRead`
  allocates a new array per packet (`SteamTransport.cs:238`) [read]. A SaveChunk message is 256 KB + 5
  (`Protocol.cs:251, 257`), sent in 32 KB pieces (`P2PTransport.cs:64`). `MemoryStream` grows 32 → 64 → 128 → 256 →
  512 KB for it, so per piece: ~992 KB of stream buffers + 256 KB `ToArray` + 256 KB `body` + 8 x 32 KB packets ≈
  **1.75 MB allocated per 256 KB received, ~7x** [estimate]; a 20 MB save ≈ 140 MB of garbage on each joined copy
  while it receives. speed.md fixed this for TCP only ("Receive path") and lists `Deliver`'s copy as not done.
- **Change.** Keep one `MemoryStream` per peer for `BulkPartial` and one for `Partial`, created with capacity
  `BulkPieceBytes * 8 + 1024`, reset with `SetLength(0)` after each message; on the last piece call
  `Deliver(peer, stream.GetBuffer(), 0, (int)stream.Length)` (Deliver already makes the exact-size copy the session
  keeps); let go of a stream whose `Capacity` grew past 1 MB (as `Protocol.Encode` does with `PooledMax`,
  `Protocol.cs:286, 306`). Also replace `BitConverter.GetBytes(run)` in `Frame` (`P2PTransport.cs:549`, a 4-byte
  array per packet) with four byte writes.
- **Benefit.** ~1.75 MB → ~0.5 MB per piece (the 8 packets + the body), ~100 MB less garbage per 20 MB save on every
  joined copy [estimate], in the window where runs D-F logged their worst "collector ran" frames around loads
  (`session.messages` 0.6-3.4 s) **[run D, E, F]**.
- **Test.** `P2PTest` (split and rejoin of priority and bulk messages, oversize drop), `COOP_TEST_NET=full
  tools/test-quiet.sh Netprofile`.
- Risk: **low**. Effort: **S**. Timing: **safe now - small PR candidate** (`src/Net/P2PTransport.cs` only).

### 5. Steam send: each message is copied once per peer, a save three times

- **Found.** The framed packet carries the peer's run number, so `Send` and `SendBulk` build a new array per peer
  (`P2PTransport.cs:566, 572, 642` via `Frame`, 545-552) [read]; TCP shares one array (`Transport.cs:684-686`). A
  whole 20 MB save to three peers: 60 MB of framed copies on the host, on top of the 20 MB of pieces read once
  [estimate]. Steam's `SendP2PPacket` takes an array and a length (`SteamTransport.cs:222`) [read]; that it copies the
  data before returning is from Steamworks' documentation [guess, not checked here].
- **Change.** Queue `(payload, offset, count, kind)` entries instead of framed arrays; frame into one scratch buffer
  (`PieceBytes + 5`, allocated once) at hand-over time; add `Send(ulong to, byte[] data, int length)` to
  `IP2PBackend` (the fake backend copies). Keep `OutboxBytes`, `BulkBytes`, `BulkInSteam`, `HandedSinceBulk` counting
  the same lengths (#258, #332).
- **Benefit.** Host save fan-out garbage 80 → 20 MB per 20 MB whole save at 3 recipients; every broadcast N → 0 extra
  copies [estimate].
- Risk: **medium** (transport accounting, needs a Steam run). Effort: **M**. Timing: **after 4-player is stable**
  (item 4 first).

### 6. Measure what 4 players will cost: per-player snapshot bytes, keyframes vs deltas, changed fields

- **Found.** The five-minute line gives total bytes by message type only (`Framecost.cs:333-341`, written from
  `GameBridge.Framecost.cs:124-127`) [read]. `SnapdeltaHost.Stats()` (keyframes, deltas, bytes, acks, keys after a
  missed ack, `Snapdelta.cs:480-484`) is printed only by the bot's crowd report (`Crowd.cs:194`) [read]. Run F's
  ~4.5 KB average delta (section 1) cannot be explained from the logs: too many keyframes (missed acks), or fields that
  change every snapshot (motion, velocity, facing).
- **Change.** Game-free: `SnapdeltaHost` counts, per window, keyframes and deltas with their bytes and a histogram of
  `DeltaUnit.Mask` bits for sent deltas (in `For`, after `Make`, `Snapdelta.cs:452-455`); `Session.SnapshotWindowLine()`
  returns "snapshots: player 2 n KB/min (keys k, deltas d, avg b B; fields pos x, motion y, buffs z ...)" from
  `SnapshotBytesTo`/`SnapshotsSentTo` (`Session.cs:5555-5556`) and the window counts, then resets them. Append it in
  `GameBridge.Framecost.cs:127` when non-empty. Test in `SnapdeltaTest`.
- **Benefit.** The next soak says whether 3 x 18.6 KB/s is real and which field to quantize harder; it is also the
  measured gate N-PLAYER.md section 10 asks for (host cost with three links).
- Risk: **low** (report only). Effort: **S**. Timing: **safe now - small PR candidate**.

### 7. `AreaId` allocates a new string on every call

- **Found.** `public string AreaId { get { return Game.Instance.CurrentlyLoadedArea.name; } }` (`GameBridge.cs:115`)
  [read]. `UnityEngine.Object.name` is a native call that returns a new managed string each time [guess: Unity
  behaviour, not measured here]. Callers: 30 in `Session.cs`, ~110 in `src/Game/` [read: grep], several per frame
  (`GameTrackTick`, `Session.cs:6081`; `DeriveOwnPhase` on a joined copy after **every** message and at frame end,
  `Session.cs:8940, 1037, 9014`; `SnapshotHold` twice per player per snapshot, `Session.cs:5612` - so it grows with
  players).
- **Change.** Cache by area object: `object _areaObj; string _areaName;` and in the getter `var a =
  Game.Instance.CurrentlyLoadedArea; if (a == null) return a.name; /* throws as before; callers expect that at the
  menu */ if (!ReferenceEquals(a, _areaObj)) { _areaObj = a; _areaName = a.name; } return _areaName;`. Field typed
  `object` so the coretypes rule is not touched.
- **Benefit.** Removes dozens of small native calls and string allocations per frame on both copies [estimate:
  ~50-100 B each].
- Risk: **low** (blueprint names do not change at run time). Effort: **S**. Timing: **safe now - small PR candidate**,
  but it is game-side: needs `tools/build-mcs.sh` and `tools/coretypes/run.sh` on the Mac.

### 8. Answers to "asks" are recomputed per asker: cache them for a moment

- **Found.** State hash recheck: `ShAnswerWant` serializes each asked item again for every asker and rebuilds the whole
  section's item map with `ToDictionary` each time (`GameBridge.StateHash.cs:470-495`) [read]; with three joined
  copies that all differ on the same item (the host is the odd one), the host serializes it three times (single items
  took up to 1.5 s in run C, efficiency.md section 1). Story repair: `AnswerRepair` calls `GetStoryDetail` per key per
  asker (`Session.cs:3743-3771`) [read]; one story event the joined copies all missed makes N identical answers.
  Records: the delta dictionary is shared per base (`Recordstream.cs:125-130`) but `SendGameTo` encodes it per player
  (`Session.cs:4597`) [read].
- **Change.** Keep the canonical text per (round, section, key) until the round ends and answer later askers from it;
  keep the repair answer per key for ~1 s (or until the next digest sample) and send the same bytes; keep the encoded
  bytes next to `_encoded` in the record stream.
- **Benefit.** Host cost of a shared drift stays one serialization instead of N; worst-frame relief exactly when
  several copies drift together.
- Risk: **low** (statehash is report-only and off by default; repair answers are the same data a second later).
  Effort: **S** each. Timing: statehash and records **safe now**; repair **after 4-player is stable** (live path).

### 9. Recording: the 50 MB ring holds a third of the history with three joiners

- **Found.** `Blackbox.SessionBytes` = 50 MB, `SegmentBytes` = 10 MB; past the cap the oldest segment after the first
  is deleted in `NextSegment`, on the main thread (`Blackbox.cs:69-70, 527-534`) [read]. Snapshot sends are stored
  whole per peer; only consecutive identical arrays are stored once (`Blackbox.cs:559`) and per-peer deltas differ.
  Three joiners at run F's rate: ~56 KB/s recorded → the ring covers **~15 min** instead of ~45 [estimate], with a
  10 MB segment created and one deleted every ~3 minutes.
- **Change.** Item 1 makes shared deltas repeats (stored once). Independently: scale the cap with joined players
  (`50 MB x max(1, joiners)`, set where the session starts recording), and do the `File.Delete` of an old segment off
  the main thread (the recorder already takes a lock).
- Risk: **low**. Effort: **S**. Timing: **safe now** (cap); delete-on-worker with item 1 or later.

### 10. Save pacing: the slowest recipient sets everyone's pace (and N-PLAYER.md N2's premise is off)

- **Found.** `PumpSave` puts a piece on every recipient's lane only while `BulkQueued()` - the **largest** backlog
  among recipients - is under `MaxBulkQueuedBytes` 512 KB (`Session.cs:1302-1308, 384, 4695-4704`) [read]. So one slow
  link paces all. The P2P bulk budget is per peer, not per transport: `sent` is a local of `SendQueued(Peer p)`
  (`P2PTransport.cs:292-317`) [read], so N-PLAYER.md N2 and 7.6 ("one big save to one peer eats the poll budget of
  all") do not match the code. What does bound one peer is the refill rule: bulk is handed to Steam only while
  Steam's queue for the peer is under `BulkInSteamBytes` 64 KB, checked once per `Poll` = once per frame
  (`P2PTransport.cs:66, 302-304`), so throughput per peer ≈ 64 KB x frame rate when the link is faster: ~0.5 MB/s at
  8 fps, ~1.9 MB/s at 30 fps [estimate].
- **Change.** Correct N2 and 7.6 in N-PLAYER.md. Keep the lockstep for now: the host's load pause lasts while any
  player loads (`Session.cs:5798-5845`), so a fast player gains little by having the save early, and memory stays
  bounded. Measure first: the "save sent to player N: ... KB/s" line exists (`Session.cs:1369`); add the host's frame
  rate during the transfer. If the frame-rate bound shows, make the refill target scale with frame time
  (`BulkInSteamBytes = max(64 KB, rate x 2 frames)`), or let item 2's end-of-frame flush also top up bulk once.
- Risk: **low** (doc) / **medium** (pacing). Effort: **S** / **M**. Timing: doc **now**; pacing **after measuring**.

### 11. Sync panel: text measured on every GUI event, per player row

- **Found.** `SyncLightView.DrawRows` calls `_style.CalcSize(new GUIContent(...))` for each player row and the advice
  line on every `OnGUI` call (`Main.cs:1857-1879`); `OnGUI` runs at least twice per frame (layout and repaint
  events) and the view uses no `GUILayout` [read: `Main.cs:1884-1903`]. Four players = 4 rows + advice = 10+ text
  measurements and GUIContent allocations per frame while the light shows. `Update` also makes a new `_rowText` array
  every 0.25 s (`Main.cs:1843-1851`).
- **Change.** In `SyncLightView`: `void Awake() { useGUILayout = false; }` (skips the layout event; safe because only
  `GUI.*` calls are used); keep `string[] _sizedText` and `Vector2[] _rowSize` and call `CalcSize` only when
  `_rowText[i]` changed (same for `_advice`); reuse `_rowText` when the row count is unchanged.
- **Benefit.** Removes per-frame GUI allocations that grow with players [estimate: small, ~0.05-0.2 ms/frame; IMGUI
  text measurement cost is a guess].
- Risk: **low**. Effort: **S**. Timing: **safe now - small PR candidate** (`src/Main.cs` only; Mac build).

### 12. Small per-frame allocations still on every frame

- **Found.** (a) `GameTrackTick` (recording on by default) makes a `GameState`, reads `AreaId`, and builds the
  `Key` string by concatenation every frame on both copies (`Session.cs:6079-6086`, `Blackbox.cs:1057`) [read]:
  ~250 B/frame [estimate]. (b) `LoadMeasureTick` runs every frame and ends in `Loads.Scale` → `Longest` →
  `_own.Max()` (LINQ over a `List<double>`, boxes the enumerator) (`Session.cs:7297-7298`, `Loadlimit.cs:39, 43`);
  PR 695 adds `_peers.Values.Max()` beside it [read: PR 695 diff].
- **Change.** (a) Keep the last `InGame/Area/Saving/Story/Paused` as fields and build the `GameState` and its key only
  when one changed. (b) Keep `_ownLongest` and the peers' maximum up to date in `NoteOwn`/`NotePeer`/`ForgetPeer`
  instead of `Max()` (do it on top of PR 695, same file).
- Risk: **low**. Effort: **S**. Timing: **safe now - small PR candidate** (game-free: `src/Session.cs`,
  `src/Loadlimit.cs`; tests `LoadlimitTest`, the Blackbox game-track tests).

### 13. Re-rank efficiency.md stage F for four players: acks are not the allocation problem

- **Found.** Every `Message` creates eight collections in its field initializers (`Protocol.cs:161-216`) [read]; a
  `snap.ack` is a `Game` message with a one-entry dictionary (`Session.cs:5588-5593`). At four players the host decodes
  ~13 small messages a second; at ~0.6 KB each that is ~8 KB/s [estimate], against ~420 KB/s for the per-link snapshot
  work (item 1).
- **Change.** Do item 1 before F. If F is done, start with lazy collections for the rarely used fields of `Message`
  (`Mods`, `Dlcs`, `Players`, `Party`, `Slots`, `Ages`) - each use must be checked for a null first.
- Risk: **medium** (null references across ~all message code). Effort: **M**. Timing: **after 4-player is stable**.

### 14. A slow Steam peer's queue is trimmed of keyframes only, not of deltas

- **Found.** `TrimOutbox` drops queued snapshot packets when a peer's outbox passes 4 MB, but `IsSnapshotPacket`
  matches only `MsgType.Snapshot` (`P2PTransport.cs:615`), and with `snapdelta` most snapshot packets are `SnapDelta`
  [read]. The session's "behind" hold (`Session.cs:5628`) usually stops sending first.
- **Change.** Treat `SnapDelta` as droppable too (all but the newest). Safe by construction: the joined copy acks only
  frames it got and the host's base moves only on an ack (`Snapdelta.cs:425-437`).
- Risk: **low**. Effort: **S**. Timing: **after 4-player is stable** (matters only on a bad link; add a P2PTest case).

### 15. Phase refresh after every message, per player (no action now)

- **Found.** `RefreshPhase` runs after every handled message (`Session.cs:1037`) and walks every player
  (`Session.cs:8903-8909`); during a hand-over each `DerivePlayerPhase` can ask Steam's session state
  (`BulkUnsent` → `BytesQueuedForSend`, `Session.cs:8976`, `P2PTransport.cs:662-670`) [read]. At four players that is
  messages x 3 native calls during a hand-over [estimate: tens per second].
- **Change.** None unless item 6's meter shows `session.messages` growing with players; then refresh player phases
  once per frame and only the own phase per message.
- Risk: low. Effort: S. Timing: after measuring.

## 3. Status of earlier "do now" items (checked in the code)

| Item | Status | Where |
|---|---|---|
| speed 1: save hashed three times on receive | **done** (hash reused; and on the save worker) | `Session.cs:2593-2596`, efficiency.md 12 |
| speed 2: string built per held brain tick | **done** | `GameBridge.Tbmore.cs:278-279` |
| speed 3: `ConfuseSkipTick` order | **left out on purpose** (mutation twin) | speed.md, "Done in the stacked PR" |
| speed 4: slot map per player | **done** (cached on the base frame) | `Snapdelta.cs:268-275` |
| speed 5: two lists per `UnitSnapshot` | **done** (stage 3) | efficiency.md 8 |
| speed 6: `Protocol.Encode` stream | **done** (thread-static stream) | `Protocol.cs:283-310`; `SaveDelta.BuildParts` still `new MemoryStream()` (`SaveDelta.cs:323`), now on the worker, low value |
| speed 7: turn-based setting read several times a frame | **not done** (cheap property, low value) | `GameBridge.Tbhost.cs:53-58`, `GameBridge.Turns.cs:150` |
| speed 8: per-frame delegates / LINQ | **done** for Localrefuse (`const bool`, `GameBridge.Localrefuse.cs:25`) and Loot; Spawnpace closures only while queued (`GameBridge.Spawnpace.cs:46-52`), acceptable | |
| speed 9: cache switch bools | **not done**; `On()` is an `OrdinalIgnoreCase` dictionary lookup | `Session.cs:10828, 10883` |
| speed 10/12 (efficiency H): host round trip per player, capture reuse | **not done** | item 1 here |
| speed 11 (efficiency E): save work off the main thread | **done** (`saveworker`) | efficiency.md 11-12 |
| speed 15: whole snapshot encoded for the backlog size | **not done** (only when a link has a backlog) | `Session.cs:5667` |
| efficiency stage 1 (Cadence) | **done** for the session's two lanes; bridge ticks not moved | `Session.cs:1076-1080` |
| efficiency stage 2 (statehash tiers) | **done**; switch off by default | `src/Statetier.cs`, `Session.cs:10755` |
| efficiency stage 4 step 1 (tick sampler, deep step off snapshot frames) | **done**; the sampler's line shows in runs E/F | run E/F excerpts |
| efficiency F, G | **not done** | |
| N-PLAYER N1 (cap of four) | in **open PR 695** (`P2PTransport.MaxPlayers` 4, `Session.MaxPlayers` 3) | PR 695 |
| N-PLAYER N2 (P2P bulk budget per transport) | **premise does not match the code** | item 10 here |
| N-PLAYER N3 (shared delta per baseline) | **not done**; needs aligned keyframes first | item 1 here |
| N-PLAYER 3.2 `_checkAnsweredAt` per player | in **open PR 695** | `Session.cs:7924` on main |
| N-PLAYER 3.2 resync storm coalescing | **not built** | item 3 here |

## 4. Checked and fine (no change proposed)

- Broadcasts are encoded once and the same array goes to every connection (`ToPlayers`, `SendGame`, digest, decisions
  batched per frame: `Session.cs:4134-4140`), and relayed orders are encoded once (`Session.cs:2255, 2352`).
- The keyframe is encoded and decoded back once per seq for all links (`Session.cs:5648-5657`,
  `Snapdelta.cs:463-468`); the game snapshot is captured once and only when someone gets it.
- The digest is sampled once and broadcast every 5 s (`Session.cs:1100-1112`); its size does not grow with players.
- The record stream already shares its dictionary between players on the same base (`Recordstream.cs:125-130`).
- Log lines: `LogScrub.Clean` scans each learned name per line (`Blackbox.cs:1960-1975`), which grows by a few names
  at four players; the own log uses one kept-open writer (`GameBridge.Logfile.cs:22-45`). No change.
- Per-player loops in the bridge are few and not per frame (`Buffparams`, `Campnote`, `Mercask`, `Partywatch`).

## 5. Small PRs that could go in now (each on its own)

1. **Item 2 - flush Steam priority sends at the end of the frame.** Files: `src/Net/P2PTransport.cs` (split
   `SendQueued`'s first line, 294, into `SendPriority(Peer)`; add `public void FlushPriority()` looping `_peers.Values`;
   return at once when `_disposed`), `src/Net/Transport.cs` (`public interface IFlushSends { void FlushPriority(); }`),
   `src/Session.cs` (`public void FlushSends()` via `Blackbox.Inner(_net) as IFlushSends`), `src/Main.cs` after line
   1136 (`try { _session.FlushSends(); } catch (Exception) { }`). Test in `tests/P2PTest.cs`.
2. **Item 4 - Steam receive buffers.** File: `src/Net/P2PTransport.cs` lines 491-512 (reused per-peer streams,
   `GetBuffer()` into `Deliver`), line 549 (no `BitConverter`). Tests: `P2PTest`, Netprofile network tier.
3. **Item 6 - snapshot line per player in the five-minute log.** Files: `src/Snapdelta.cs` (window counters and mask
   histogram in `SnapdeltaHost.For`), `src/Session.cs` (`SnapshotWindowLine()`), `src/Game/GameBridge.Framecost.cs:127`
   (append). Test in `tests/SnapdeltaTest.cs`.
4. **Item 12 - per-frame allocations** in `GameTrackTick` (`src/Session.cs:6079-6086`) and `Loadlimit`
   (`src/Loadlimit.cs:39-43`, after PR 695 merges).
5. **Item 7 - cached `AreaId`** (`src/Game/GameBridge.cs:115`) and **item 11 - sync panel** (`src/Main.cs:1831-1903`):
   game-side, each needs a Mac build and coretypes.
6. **Item 10 (doc only)** - correct N-PLAYER.md N2 and section 7.6 on the P2P bulk budget.

Item 1 is the most valuable change for four players and is game-free, but it is medium size; give it its own PR with
the equality test described there.
