## 2026-12-08 — Kept host saves outlive the session (thread "savecarry", late-game rejoin size)

- **Problem:** a player who dropped and reconnected, restarted the game, or came back another day to the same campaign
  got the whole save: the joined copy removed its kept saves when the session ended, and the host forgot what it had
  sent to a player who left.
- **Change:** `src/Savecarry.cs` (game-free), switch **savecarry** (on by default like the other opt-ins; needs
  savedelta). The joined copy keeps up to `Savebases.Keep` (3) host saves in the mod's session folder past the session,
  each under its hash name, and names them in the Hello (`kept=<sha>,...` in JoinFacts), so the host knows them before
  it makes the first save. The host keeps the zip directories (names, CRC-32s, sizes; no contents) of its last 8 sent
  saves in `sent-save-dirs.bin` in the mod folder, and takes a kept hash as a base only when it finds it there (or in
  this session's list): it trusts only saves it sent. Parts are checked by the rebuilt save's SHA-256 as before, so a
  wrong or damaged kept file costs one miss and the whole save. Works with savepack (packed parts).
- **Tests:** new suite `Savecarry` (disk handling, the host's store and file, a joined copy whose game restarts and
  rejoins: parts; a restarted host: parts; switch off: kept saves removed as before; saves from another host: whole, no
  miss). `SaveDelta` and `Savebases` now run with the switch off (they check the behaviour without it).
- **Bot:** scenario `save-carry` (handoff, `C rejoin 5`, handoff: `save-delta parts` on both).
- **Cost:** up to three saves' disk space on each joined player's machine between sessions.
- **Not run in the game.**
