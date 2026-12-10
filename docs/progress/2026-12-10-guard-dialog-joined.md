## 2026-12-10 — Verify round 1 H6: the guard's conversation on joined copies, and guard-detect leaving the host in Dialog

Logs: verify round 1 (triage2), run q930005, guard-detect 00:08-00:10 and host-stall (skipped).

What the logs show (both causes are real):
- **Sync bug.** The joined copy played the host's `Dialogue_IrovettiGuards` start ("started by the host; starting it
  here", 08:36.548) 29 ms after scenetalk let its own welcome cutscene go on; the conversation never began there (mode
  Default, "no conversation" at 08:41) and nothing looked again, so the host sat in Dialog alone. The same start, played
  67 s later, began at once. `DialogController.StartDialog` only schedules a conversation and the game can refuse it
  silently (2.1.7b IL, StartScheduledDialogImmediately). Which refusal it was is not known from the log.
- **Scenario fault.** `expect-instep` ran while the host's conversation was open (no state check is made then), and the
  cleanup ran `end-dialog` with the party still 2 m from the guard: the guard detects each party member separately and
  opened the conversation again for Vyleen, then Amiri, so the host stayed in Dialog and host-stall could not start.

Changes:
- `src/Dlgbegin.cs` (switch "scenetalk", client): after a host start is played here, look 1.5 s later; not open and the
  host still in it: play the start again, 3 tries in all, then out of step (state check / host's save as before). The
  host's end or next start stops the watch. Per joined copy, so the same for each of up to 4 players.
  `dialog-state` with no conversation now also says "starts replayed N, given up M".
- `tests/scenarios/guard-detect.txt`: `retry 20 C* dialog-state open` (every joined copy opens it), then the party leaves
  the guard's range, `end-dialog`, both copies back in Default (`mode-check`), then `expect-instep`; cleanup moves the
  party away before `end-dialog`. scenariolint counts `guard-near` as a step that may open a conversation.

Checked: `DlgbeginTest` (new, fails without the rule), the whole suite (tools/test-quiet.sh), scenariolint selftest
and all scenarios, real build with the game's dlls (tools/build-mcs.sh: coretypes ok). Not run in the game.
Rerun on the PC: guard-detect, then host-stall (same run, after it).
