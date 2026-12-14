## 2026-12-14 — Guards against set-up faults (cloud, no game)

Grouped the set-up faults of the 2026-12-13/14 PC run (PRs 989-1004) by cause: `docs/scenario-rules.md` has the table (cause, PR, guard) and ten standing rules; AGENTS.md and CONTEXT.md point to it.

Added:
- scenariolint `option-not-restored` now also covers `feature safe|off`, `protect`, `kingdom-enter`, `sell-put`, `ability-add`, `stealth-set`, `crowd-waves`, `mirror-give` (the C# "#323 sweep" list, plus feature; it missed a bare `kingdom-enter`: coronation-stats and day-triggered-talk now close it with `always H kingdom-leave if-open`).
- scenariolint `scene-object-unguarded`: a trap/talker/enemy-body/merchant verb with no `H need`, `# needs:`, spawn or goto before it (4 old findings in known.txt).
- triage: `RESULT SPLIT` line and a `SETUP-ERROR` list apart from sync failures; label `uncertain-event-asserted` (PR 1003).
- cloud-check step 7: static preflight and the selftests of scenariolint, datacheck, triage and the fixture audit.

Ran: scenariolint (0 findings, selftest 73 cases), triage selftest, datacheck and audit selftests, preflight --static, whole suite 10144 ok, 0 failed (--par 4).
Not done: a check of enemies/vendors/traps near the party in the fixture saves themselves (the cloud copies are older than the PC's and the area JSON does not say which units are hostile or sell; the bot's `need` words skip instead). Not run in the game.
