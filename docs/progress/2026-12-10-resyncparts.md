## 2026-12-10 — resyncparts: recover from a desync by resending only what drifted (owner's list, item 2)

- Before: a non-story value that kept differing for 3 state checks made the joined copy ask for the host's whole
  current state (every unit, inventory, every party member's equipment, every story flag, plus a full map-object list
  that went to **every** joined copy). So with 4 players one copy's drift cost everyone traffic, it ran at most every
  2 minutes, and never in a fight. Story keys (kingdom, flags, quests, ...) already had "repair in place" and are not changed.
- New switch "resyncparts" (client side, plain, on by default; `src/Resyncparts.cs`, Session `AutoResend`, game part
  `GameBridge.CatchUpPackage` in `src/Game/GameBridge.Recover.cs`): the differing keys are mapped to the parts that mend
  them (units, inv, eq, xp, flags, story); the ask carries `parts=...` (an older host ignores it and sends everything),
  the host collects only those parts and sends them to that player only, no map-object fan-out. Targeted resends wait
  30 s between them (guard `catchup.part`); parts other than the units also run during a fight. A key no part is known
  for gets the whole state; keys a targeted resend did not mend get the whole state next time (ladder). Two players
  asking for the same parts within a second share one collected package (host).
- Logged so the tests still flag the bug: `Co-op: DESYNC (a sync bug the live sync missed): ... host=... here=...;
  asking the host to resend only <parts>`, then `DESYNC recovered` or `DESYNC not mended`; a blackbox note "desync";
  counters `Session.AutoResyncs`, `TargetedResyncs`, `TargetedResyncsFixed` (bot metrics `resync.*`). The joined bot adds
  `RESYNCED:` to a state-check answer when a resend happened since its last answer, and the host's bot **fails** that
  check unless the scenario drifts on purpose (`Resyncparts.DeliberateDrift`: drift-resource, drift-gold, spawn-hide,
  recover-*, sync-button, restdrift-break, or a line `resync-expected`). Before, an automatic catch-up that mended a
  drift let the check pass silently.
- Test first: `tests/ResyncpartsTest.cs` (host and three joined players on the in-memory hub): gold drift on one copy
  gets the inventory only and only that copy is touched; inventory resent in a fight, units only after; failed targeted
  resend escalates to everything; unknown key gets everything; two players at once; switch off = old behaviour.
- PC scenario `resync-gold` (bot actions `drift-gold <n>` on a joined copy, `resync-stats [targeted <n>]`).

Ran: tools/test-quiet.sh whole suite (9730 ok, 0 failed; the first run caught a dropped "in step again" log line, fixed); replay corpus: no recover or desync line changed; real build with the game libraries, coretypes ok; preflight --static
and with the game dlls on the changed scenarios (0 findings); scenariolint 0 findings. Not run in the game yet:
`resync-gold` on 2 and 4 copies.
