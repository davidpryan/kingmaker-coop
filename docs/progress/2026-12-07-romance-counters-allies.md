## 2026-12-07 — romance counters named in the state check, two scenarios (risks #26, #28)

From `docs/risks/walkthrough-late.md` items 26 (romance counters, exact values) and 28 (Ravaged Capital random allies).
Finding from the code: romance counters are expected to be unlockable flags, and `story.flags` already compares every
flag by exact value and repairs the joined copy to the host's (set-flag / ApplyFlags), so a one-point difference is
already a difference and already host-authoritative; nothing in the code names them, and the game's own counter type
(`BlueprintRomanceCounter`) has never been read. New switch `romancecheck` (report only): `src/Romancecheck.cs`,
`src/Game/GameBridge.Romancecheck.cs`, key `info.story.romance` ("flag=value" for flags named like romance), bot action
`romance-print`. IL read with Mono.Cecil: `BlueprintRomanceCounter` is three flags (CounterFlag = the value, MinValueFlag, MaxValueFlag; Lock sets all to -1), so the game part lists each started counter as `name=value[min,max]` (flag names need not say romance). Build with the project-files game libraries: compiled, `coretypes: ok`. New scenarios (never run in the
game): `romance-counter-sync` (`romance-bump` raises the first started counter by one on the client only; the host's value must come back; needs a started romance) and `random-ally-arrival` (host's random pick followed by the client, units and flags in step;
the real Ravaged Capital arrival needs a save there). Random allies: the existing `scriptrolls` switch already makes
RandomAction picks the host's; no new code, no fixture. Not done: reactions inside a conversation answered by player 2's
character; the dialogue thread's flags-print is not merged here (no conflict: separate files, one line in `GameBridge.cs`).
Tests: whole suite 6099 ok, 0 failed (after merging main). Game part is Mac-only to build; not built here.
