## 2026-12-08 — Audit P4: Steam receive copies a save piece fewer times

On the receiving side `P2PTransport` reassembled each split message in a new `MemoryStream` (no capacity, so a 256 KB
save piece grew it 32 → 64 → 128 → 256 → 512 KB), then `ToArray()`, then `Deliver` copied it once more. Now each peer
keeps its two reassembly streams (priority, bulk) between messages; the bulk one starts at `ReceiveKeepBytes`
(eight bulk pieces + 1 KB, a save piece fits), the message is handed to `Deliver` straight from `GetBuffer()` (its
copy is the one the session keeps), and a stream that grew past `ReceiveKeepBytes` is let go after its message. The
run number in each packet header is written and read as four bytes instead of a `BitConverter` array per packet
(little endian, the same bytes as before on the platforms the game runs). Test: `LanesTest` `SteamReassembly`
(bulk messages of four sizes, one past the keep size, a split priority message and the one after it: each arrives
exactly as sent, as its own array). The garbage saved (~100 MB per 20 MB save on each joined copy) is the audit's
estimate, not measured. Nothing here has run in the game.
