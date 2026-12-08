## 2026-12-08 — a save's recipients are fixed when it starts (n-edge B8)

`docs/risks/n-player-edge-cases.md` B8: while a save to everyone was being sent, `_saveFor == null` meant "whoever is
connected now". A player who connected mid-transfer got every remaining `SaveChunk` and the `SaveEnd` without a
`SaveBegin` (dropped by the client, but costing the host's upload), and when all the real recipients left, the rest of
the save kept streaming to the newcomer because `AnySaveRecipient` stayed true.

Now `SendSaveFileAs` always records the explicit set (`_saveFor = new HashSet<int>(to)`, also for everyone; "everyone"
is a local flag that still clears the waiting lists as before), and every reader goes through `IsSaveRecipient(id)`
(`ToSaveRecipients`, `AnySaveRecipient`, `SaveLeftForAll`, `SaveRecipientsBulkQueued`, the snapshot hold's "saving"
test). A newcomer is never in a running transfer's set; when every recipient has gone, `PumpSave` drops the transfer
(#154 path). `_saveFor` is null only before the first save of a session (Stop resets it), when no save is queued.

Check (fails before, passes after): `NedgeTest` "B8 newcomer mid-transfer" and "B8 recipients drop" (Dee connects
while a 1.5 MB save to Ann and Bo is held by Ann's busy lane; before the fix she got 7 pieces before her own
`SaveBegin`, in both cases). Fake game only. Overlaps C2 (per-recipient save cursors, done in parallel in `PumpSave`).

Whole suite: `test-quiet: 7799 ok, 0 failed, exit 0, 648 s` (offset 5000). Never run in the game.
