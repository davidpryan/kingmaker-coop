## 2026-12-08 — Calendar: War of the River Kings ladder added

`src/Calendar.cs` now has a "rivers" ladder from the wiki's Throne room page [web]: war begins day 1085 ("Linzi Brought Bad News"),
warning day 1189, game over day 1249 ("Pitax Emerged Victorious", "X+60 after unknown trigger"). The quest page says the limit is 150,
210 or 240 days after the war starts by Rushlight Tournament result, and the two pages do not agree, so the days are the wiki's
default timeline and a scenario must read the host's own deadline before it trusts them (comment in the file). Tests: `CalendarTest`
(ladder, lookup, word, verdict, jump). Whole suite ran once (6793 ok, 1 failure in my first draft of the new check, fixed);
`Calendar` suite re-run after the fix: 52 ok. Nothing ran in the game.
