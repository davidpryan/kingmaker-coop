## 2026-12-08 — Stall watch: a frozen game now says where its main thread was

The PC's reload-state run (table of 3, main ce3c63d3) froze the host for 24 minutes after `negl-apply` on Vyleen; its
log ended at the zone lines for Tutorial_1 / Tutorial_1_1 with no exception. Read for a cause (IL with Mono.Cecil, not
run): the zone path (ScriptZone.CheckUnit -> AddUnit/RemoveUnit -> OnUnitEnter/Exit; the mod's ZoneBefore,
ZoneConditionsHold and ZoneActionsBefore), the negative-levels buff (UnitPartNegativeLevels.UpdateBuff and
NegativeLevelComponent.Apply), the host side of "scenesteps" (reports only, never holds) and combat-print: no loop that
cannot end was found in the mod's code. Not ruled out: the game itself, or a mod hook on a path not read.

New thread "stallwatch" (`src/Stallwatch.cs`, `tests/StallwatchTest.cs`, `src/Game/GameBridge.Stallwatch.cs`):
Main.OnUpdate beats once a frame and names its part ("session", "bridge"); a background thread writes one line to the
mod's own log when no frame finished for 10 s ("inside the mod's frame part X" or "outside the mod's frame part", plus
the last bot step) and flushes the log, so lines that were still in the one-second buffer reach the disk; one more line
when frames come back. The PC's own watcher (minidump, busiest threads after 60 s of silence) covers the rest.

Ran: the real build against the 2.1.7b libraries (coretypes ok); the whole suite (count in the PR). Not run in the game.
