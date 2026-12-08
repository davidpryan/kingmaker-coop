## 2026-12-08 — Chapter 5 (War of the River Kings): five sync scenarios, the real war timer, two bot actions

Scope: chapter 5 only (risks-late/ch5.md and gap-ch5-7.md section A in the project files). Other chapters and the DLCs are other
threads' work. Every scenario works on tables of 2 to 4 copies (`C*` checks every joined copy; `ch5-dream-party` needs 3 or more),
with no single "player 2" in the checks.

**Found in the game data (blueprint dump bpdump-out2, [dump], not run in the game).** The war's end is not on a fixed day.
Linzi's war-start conversation (`ktc51-Linzi_WarStart`) shows one of three cues by the flag `RushlightFinalResult`, and each
cue starts the warning events and `C51-PitaxWonAndDestroyedYourKingdom` (a GameOver action) with delays counted from that talk:
result 3 → 240 kingdom days, result 2 → 210, anything else → 150 (warnings 60, 30, 21, 14, 7 days before). The 2-months warning
also gives `DoomCounter_WarStart` (AutoFailDays 60 on kingdom time). The same cues set `PitaxWarCoreValue` 2/4/8, the step by which
the "Pitaxian Influence" events raise `PitaxWarCurrentValue`. `KTC51-WarStart` ("Linzi Brought Bad News") has an EventRecurrence
every 14 days (stat losses, `WarStartRecurrenceCount`). This settles COVERAGE R7 and the disagreement noted in
`2026-12-08-calendar-river-kings.md`: the wiki's fixed days are the default timeline only.

**Code.**
- `src/Calendar.cs`: `RiverWarDays`, `RiverWarCore`, `RiverWar(startDay, result)` (a 6-rung ladder from the cues), and
  `calendar-jump rivers ... from <day> result <n>`. The fixed "rivers" ladder stays as the wiki's default. `CalendarTest`: 12 new checks.
- `src/Game/GameBridge.Botmid.cs`: `mid-heal <n|full>` (the game's `RuleHealDamage(initiator, target, int)`, read in the IL) and
  `mid-side <enemy|neutral|player>` (`UnitDescriptor.SwitchFactions` on the unit last spawned). Both host only, bot only.

**Scenarios (all WRITTEN, NOT RUN in the game).**
- `ch5-war-clock` (fixture ch5-rushlight): Rushlight result flag, the WarStart recurrence on the host's kingdom day only, a Pitaxian
  Influence roll and its flags, the doom counter across its 60 days (questclock), the war's GameOver refused on joined copies.
- `ch5-dream-party` (players 3): Path of the Dreams party cut to two and restored; owners kept by letter on every copy.
- `ch5-dominate-owned`: Dominate Person (`DominatePersonBuff`) on a joined player's character; the host runs it, the player's
  orders do not, control comes back. Guess: the buff given without a caster takes control (header says what to do if not).
- `ch5-bard-defection`: mid-fight an enemy turns neutral, one joins the party, one leaves (Littletown, Gaetane's wardens).
- `ch5-irovetti-revive` (fixture irovetti-synth): Irovetti to 1 hp, `IrovettiRevivedOnce`, healed to full, Engelidis arrives;
  no body or loot before the real kill, loot once after.

No sync gap in the mod's own code was found by reading: kingdom days, event recurrences and quest deadlines are the host's
(`kingdomhold`, the UpdateTimeline block, `questclock`), story flags are compared with their values, and owner rows survive a
party cut (kept by unit id; only another campaign clears them). The scenarios are there to show it in the game.

Tests: whole suite in the cloud, 7806 ok, 0 failed; `tools/build-mcs.sh` against the game's dlls from the
project files built and ended `coretypes: ok`. Nothing ran in the game. Game run to queue on the PC: build-ch5-rushlight then
ch5-war-clock; build-irovetti then ch5-irovetti-revive; ch5-bard-defection, ch5-dominate-owned (2+ copies); ch5-dream-party
(table of 3 or 4).
