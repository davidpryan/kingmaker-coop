## 2026-12-08 — Audit P2: Steam sends leave at the end of the frame, not the next one

`P2PTransport.Send` only queues; the queue was handed to Steam in `Poll`, which runs at the start of
`Session.Update`. Snapshots (made at the end of `Session.Update`) and everything the bridge sent afterwards therefore
waited a whole frame, and a player-to-player relay crosses two such waits. New optional `IFlushSends`
(`src/Net/Transport.cs`), implemented by `P2PTransport.FlushPriority()` (the priority half of `SendQueued`, now
`SendPriority`, for every peer; nothing while closed or still looking for the lobby), called through
`Session.FlushSends()` (past the recorder, which notes messages at `Send`) at the end of `Main.OnUpdate`. Bulk pieces
are still paced by `Poll` only, so the save rate does not change; TCP already sent on its own thread. Test:
`LanesTest` `SteamFlush` (seven checks: handed over with no `Poll`, in order behind a refused packet, bulk left to
`Poll`, no sends when closed or lobby-less). Compiled with `tools/build-mcs.sh` against the 2.1.7b libraries,
`coretypes: ok`. The latency gain (up to two frames on a relay) is an estimate; nothing here has run in the game.
