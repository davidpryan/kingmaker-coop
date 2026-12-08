## 2026-12-08 — Stand-in found by tag, never by a same-name stranger (risk B3 residue)

- **What**: the lobby now lists a tag for each joined player (`PlayerInfo.Tag`, 16 hex digits of an FNV-1a hash of
  their party-memory key; empty for the host and for a key-less name two players held). A client keeps the tag of the
  player it named and finds them again by tag only (`Standin.Find`), so another player of the same name who joins while
  the named one is absent is never taken. A choice of a player with no tag still goes by base name, as before. The
  stand-in ask carries the tag; the host names whoever has it now, or refuses when nobody here has it, never the player
  on a stale id (`OnStandinAsk`).
- **Wire**: the Lobby message changed, so `Protocol.Version` is 18; an older build is refused at join by the protocol
  check, as before. No new topic (the "standin" ask gained an optional "tag" value).
- **Tests**: `StandinTest` NextSessionOtherSameName (fails on main: 2 FAIL, the other Bo was named), StaleIdTag, tag and
  find checks; NextSessionSameName now also checks the named Bo is found as "Bo 2". `ProtocolTest` round-trips the tag.
- **Not run in the game.** Game check: n-standin on a table of 3 (queued with the PC thread).
