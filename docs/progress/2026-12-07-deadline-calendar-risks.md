## 2026-12-07 — risk items G and H: game-over calendar and quests stranded by a chapter advance

New game-free rules `src/Calendar.cs` (the story's game-over ladders as a table, jump day, report word, verdict on two
copies) and `src/Strand.cs` (quest report word, stranded/revived comparison, chapter-set rule), with `tests/CalendarTest.cs`.
Bot words `calendar-print`, `calendar-jump`, `quest-print`, `chapter-print`, `chapter-set` in
`src/Game/GameBridge.BotCalendar.cs` (NOT built against the game's dlls: no Mac here; first Mac build must compile it).
Scenarios `deadline-ladder` and `chapter-strand` (never run in the game). Write-up: `docs/risks/deadline-calendar.md`.
Compile-checked 2026-12-07 against the game's libraries (tools/build-mcs.sh: Compilation succeeded, coretypes: ok); still not run in the game.
No behaviour change and no new switch: the joined copy already runs no kingdom day and repairs quests towards the host.
Open: the DLC enable days (risk #25) have no day table yet. Ran: Calendar suite (all ok) and the whole suite, see the
commit message.
