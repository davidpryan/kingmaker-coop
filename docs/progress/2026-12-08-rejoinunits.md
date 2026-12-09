## 2026-12-08 — A copy that rejoins in the host's area gets the units made while it was away ("rejoinunits")

Follow-up to "hpgap" (PR 863). In the PC's travel-into-fight rerun (table of 4, main ce3c63d3), C3 left and rejoined
while already in the host's area ("joined, already in this area: comparing state instead of sending a save") and
showed `units.oneSided host only: FirstKobold` until the end: the bot's spawn message went out while C3 was away, and
nothing live makes a unit the host announced earlier. The same holds for summons, camp attackers and units from level
scripts. The one-sided check's last resort (the host's save, twice a session) is slow and limited (lesson 5).

New switch "rejoinunits" (host, on by default; `src/Rejoinunits.cs`, `tests/RejoinunitsTest.cs`,
`src/Game/GameBridge.Rejoinunits.cs`): the host keeps the message it announced each made unit with ("summon",
"botspawn" from spawn and crowd, camp attackers and makeable script units), at most 512. `Session.JoinedInArea` (new
event) fires for a player who joins while in the host's area, at once or after the host's save is written; the game
layer then sends that player again the messages of the units still standing in the area (at most 200, today's
positions; camp and script units as one "script.units" list, via "rejoin"). Each handler on the joined copy checks the
id first, so a unit it already has is left alone. Every rejoining player gets the full list (up to four players).

Ran: the real build against the 2.1.7b libraries with coretypes ok; mutation twin for src/Rejoinunits.cs caught;
LifeTest's quick-reconnect case checks the event (both with and without a host save in progress); the whole suite
(count in the PR). Not run in the game.
