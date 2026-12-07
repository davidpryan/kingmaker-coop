# Speed: ranked findings (2026-12-07)

Source: five read-only reviews of the code (snapshot path, bridge ticks, Harmony hooks, save handoff and GC pressure,
outside techniques), by reading code, **nothing measured in the game**. The review of the receive path
(`session.messages`) did not return a report; that area is still open. Gains are estimates. "Done" means a PR is open or
merged. Run C (the next soak, with the opt-ins really on) is the test of the ranking; risky items wait for it.

Already done: host item scan and item digest by signature (#525, #533), whole snapshot encoded only for keyframes
(#544), new save hashed once (#554).

## Safe, high gain: do now

1. **Client save receive hashes a save three times** (`Session.cs` RebuildFromParts, `SaveDelta.Rebuild` hashes the kept
   copy; `KeepPartsBase` reads and hashes the stored save again). About 370 ms and two save-sized buffers per save, in
   the frame `SaveEnd` arrives. Fix: reuse the hash already verified; skip hashing the kept copy when its hash is
   remembered. Risk low.
2. **Per-frame string concat on each held AI brain tick** (`GameBridge.Tbmore.cs` ~279, `TbmoreAllowBrain`): a long
   string is built per unit per tick even when the log line is rate limited. Fix: build it only when emitted. Risk low.
3. **Reorder `ConfuseSkipTick`** so the switch is tested before `ConfuseHas(unit)` (two `HasCondition` calls per tick).
   Risk none.

## Medium gain, low risk: next

4. Snapshot `Make` rebuilds the base slot dictionary, a HashSet and a bool[] for every player (`Snapdelta.cs` 240-247);
   cache the slot map on the base frame. 8-10 KB per player per snapshot.
5. `UnitSnapshot` field initializers allocate two lists per object, including each Clone (`Protocol.cs` 117/120,
   `Snapdelta.cs` 283-293). Check callers for null assumptions first.
6. `Protocol.Encode`: presize or pool the `MemoryStream`; `SaveDelta.BuildParts`: presize its `MemoryStream` and reuse
   the directory the caller already read.
7. Turn-based setting read about five times per frame inside try/catch (`GameBridge.Turns.cs` 97/103): read once per
   frame.
8. Per-frame delegate/closure allocations: `Localrefuse` (method group each frame), `Spawnpace` (two closures per frame
   while queued), `Loot` per-frame LINQ over `_lootLate`.
9. Cache feature-switch bools per frame for hooks that run per unit per tick (`FeatureSwitches.On` is a string-keyed
   dictionary lookup; about 20-40 ns each, so small but constant).

## Larger gain, real risk: wait for run C

10. `SnapdeltaHost.For` decodes each delta back and merges it per player; `Merge`/`CarryUnit` clone every buffed unit on
    every snapshot (20-30 KB per player per snapshot). Fix: build `keep` directly from the delta with the same
    quantization, tested against the decode. Risk: host and joined copy diverge silently.
11. Spread the host's save read, hash and directory work over frames ("preparing" stage). Needs a guard on six callers
    of `SendSaveFileAs`; two tests match literal call text (`DecisionsTest` 280, `LifeTest` 1308). A design step.
12. Producer side `GameBridge.GetSnapshot` allocates a `UnitSnapshot` and lists per unit per snapshot (30 KB+ for 120
    units): reuse objects. Medium risk, game-typed.
13. Cache party/roster fingerprints in `GetDigest` under a signature (it sorts both with LINQ about once a second).
14. `GetDigest`/leave/autonomy spikes (`AutonomyWrite` scrubs on the main thread every 5 min; `Saveroom` zip read on
    leave): move to a worker. Likely the 1.27 s `bridge.autonomy` spike. Medium risk.
15. `size` line in `SendSnapshots` encodes a whole snapshot every 0.25 s when a link has a backlog: use the last
    keyframe's size. Changes the "behind" hold decision.

## Techniques from outside (limited use)

The shared playbook (`coop-anything`) says nothing on performance in its AGENTS.md. General Unity/Mono practice
(cache lookups, no LINQ/closures in hot paths, avoid boxing enumerators, reuse StringBuilder, dirty flags, throttling,
delta snapshots against an acknowledged baseline, pool buffers) matches what the items above already do. Incremental GC
is not confirmed for Pathfinder's Unity 2018 Mono; do not rely on it. A GC alloc profile of one soak would rank the
rest better than reading code.

## Receive path (read by hand after the agent failed twice)

Per 256 KB save chunk over TCP: a new slice array per slice, a `MemoryStream` that doubled up to the chunk, `ToArray`,
then `Decode`'s `ReadBytes` copy, then the file write: about four to five save-chunk-sized arrays per chunk, all in the
large-object heap, which is a plausible driver of the 300 ms-1.8 s "collector ran" frames during a save transfer.
Done in the stacked PR: the slice buffer and the bulk stream are reused (first two). Not done: the `ToArray` and
`ReadBytes` copies (a `Message.Bytes` that points into the received buffer touches Blackbox and the tests), and
`P2PTransport.Deliver`'s per-message copy.

## Not looked at

`StateHash.cs`, per-frame `GameTrackTick` allocation, Blackbox per-message cost.

## Done in the stacked PR (on top of #556)

Item 2 (text built only when the rate-limited note is written), item 4 (base slot map cached), TCP receive buffers.
Item 3 left out on purpose: `ConfuseSkipTick` passes `ConfuseHas(unit)` as an argument so that the mutation twin
`confusewire_skip_switch_off` (skip even with the switch off) is killed by a test; testing the switch first would make
that twin equivalent.

## Not looked at

`session.messages` receive path (Transport/P2PTransport reassembly, `Decode` copies, Blackbox per-message cost),
`StateHash.cs`, per-frame `GameTrackTick` allocation.
