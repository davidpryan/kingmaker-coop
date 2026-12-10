## 2026-12-10 — Catch failures earlier, without Claude: fail-fast in the bot, failure triage script

Owner's ask: catch test failures and faults earlier, without ballooning usage. Everything here is scripted.

- **Bot fail-fast** (`TestBot.RetryNever`, `TestBot.DeadEnd`; tests in `BotTest` "FailFast"): a `retry` whose answer can
  never turn ok ends at once with "gave up early: <reason>" (game over; a `camp-note expect` after "Camp is over"; the same
  answer in a stuck mode EscMode/GameOver/BugReport six tries in a row). A failed step that leaves nothing to run on (the
  save is not the fixture, a named party member is missing, game over) skips the rest of its scenario, `always` steps still
  run: one set-up fault is one FAIL, not a cascade. q886 cases: camp-watch/rest-encounter/rng-gens (300 s each), dlc2-hire-4
  (11 FAILs after a wrong fixture), twins-switch, party-wipe. Not game-run yet: needs a PC run to confirm the real answers
  match the signatures (the fake-game test uses the q886 texts).
- **Triage** (`tools/triage/triage.py`, selftest on the 31 q886 chunks in CI): counts known failure kinds by label and lists
  only the unknown ones with the chunk's log facts (tutorial flag, EscMode, prologue area). On q886: 53 of 82 labelled.
- **Scenario dry run** (`tools/scenariolint`, CI shard 0): five order rules (dialog-order, dialog-left-open, camp-order,
  var-unpicked, expect-same-side); 0 findings on main's 513 scenarios, selftest per rule. It would not have caught most
  q886 faults (they were fixture/game-state facts, see fast-verification items 5-6); it is the place new order rules go.
- **Habit**: "Every mistake becomes a check" in `CONTEXT.md` and the `docs/sync-lessons.md` checklist, plus "run triage first
  after a PC run".
- Ran: BotTest (211 checks) with the new FailFast cases; triage/scenariolint selftests; whole suite below.
- Whole suite: 9407 ok, 0 failed (684 s).
