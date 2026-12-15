## 2026-12-15 — always give-back on a member the scenario took out: ok, not a FAIL (choice-unrecruit, quest-party-gate, gate-area-needs-companion, n-twins-switch)

PC nightly 2026-12-15 (job nightly2, main 96349634): four scenarios failed on their last lines, `H assign Valerie H -> fail: no
party member 'Valerie'` (choice-unrecruit, quest-party-gate), `Amiri` (gate-area-needs-companion), `Kalikke` (n-twins-switch).
Triage called them `fixture-missing-member`; they are not. The step numbers (choice-unrecruit:43 = the 44th step) are each
scenario's `always H assign {x} {x.owner}`, after a step of the scenario took {x} out on purpose (dismiss lost, recruit-undo,
dismiss, the twins' switch to Kanerah). Every tested step before had passed (21/1, 47/1, 30/1, 33/1).

Cause (bot, TEST-FAULT, not a sync bug): PR 1055 made `{x}` of a member out of the party its name instead of the stale index.
Before, the give-back assigned whichever member stood at the old index (wrong but silent); now it names the member who is gone.

- `Pickfollow.GiveBackGone`: on an `always` line, "no party member 'X'" for a picked member this line named while out of the
  party answers `ok: X is out of the party ...`. A plain step still fails. PickfollowTest +4 checks, one of them a bot run on the
  fake game (pick, dismiss, always assign) that fails without the fix with the run's own line.
- Check: triage label `giveback-member-gone` (setup) before `fixture-missing-member` (an `H assign <name> <H|Cn>` that fails on
  a missing member: a name there comes only from a pick out of the party), selftest cases and testdata `qd00376551012-giveback.out`.
- Hollow parts of the same runs: choice-unrecruit gets `H kingdom-capital` after `kingdom-found` (18 skips: the game passes no
  kingdom day without it, the bot's own skip said so); quest-party-gate's re-pick drops `owned H` (8 skips: the member comes back
  still player 2's, as owners are kept by player).

Ran: Pickfollow suite; scenariolint 560 files 0 findings; preflight --static and full preflight on the 2 changed scenarios
(0 findings); triage selftest 0 wrong; whole suite (line in the PR). Not run in the game.
PC rerun: choice-unrecruit, quest-party-gate, gate-area-needs-companion, n-twins-switch (table of 3).
