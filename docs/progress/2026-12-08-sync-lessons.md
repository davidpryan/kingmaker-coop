## 2026-12-08 — Sync lessons: bug-trend survey, topic drift guard rail, three backstops

- Surveyed about 60 bug fixes and reports in PRs 640-794 and issues 744-745 and sorted them into eight root-cause
  classes. The lessons and a checklist for sync pull requests are in `docs/sync-lessons.md`, which `CONTEXT.md` and
  `docs/agent-briefing.md` now point to.
- Guard rail `src/Topicdrift.cs` with `tests/TopicdriftTest.cs`: every game-message topic in the source (137 when this
  was written) is declared with its kind. A state or event topic also says how drift is caught: a state-check key,
  a resend, a reason, or a known `Gap`. An undeclared topic, a stale declaration, or a check key the source never
  builds fails the suite. Features may declare their own topics in a `TopicPart` beside their rule.
- `src/Backstop.cs`: a level-triggered resend for values sent on change. It fires on the first look, when the
  host's arrivals change, and every N seconds. It is used for:
  - toggles (`Togglesync.ResendAll`): every 30 s and when a player arrives, the whole listing, on and off. Before,
    a third or fourth player who joined after a toggle was switched never got it.
  - the weapon set in hand (`GameBridge.Players.cs`): the owner sends it again every 30 s. Before, it was sent on
    change only.
  - map objects (`GameBridge.Local.cs`): the joined copy applies the host's whole list again every 15 s, so a door
    or lock its own game changed after the host's last word is put back.
- Four known gaps remain, listed by the suite: `trigger.fired`, `local.hostlist`, `lootwin.gone` and `cast.fizzle`.
- Tests: see the PR (whole suite, `tools/build-mcs.sh` against the 2.1.7b libraries ending in `coretypes: ok`,
  twin `backstop_never` caught). None of this has run in the game.
