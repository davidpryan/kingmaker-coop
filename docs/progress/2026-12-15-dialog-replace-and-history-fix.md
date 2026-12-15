## 2026-12-15 — A refused conversation's outcome reaches everyone at once; a differing dialog history is set to the host's

The owner answered two open questions from the bug-lessons review (docs/sync-lessons.md, class 6) with yes and yes.

**dlgreplace** (`src/Dlgreplace.cs`, `src/Game/GameBridge.Dlgreplace.cs`). The game's
`DialogController.StartScheduledDialogImmediately` [IL, 2.1.7b, monodis 2026-12-15] returns early with nothing run when nothing is
scheduled, the Dialog mode is already on, or the game is over; otherwise any failed start (its own Conditions, no first cue, the first
speaker held by a cutscene that forbids conversations) runs `BlueprintDialog.ReplaceActions` inside `ClickedUnitData(first speaker)` and
`MapObjectData(map object)`, `Clear()`s and raises the finish handlers. Only the host's game gets there (a joined copy cancels its own
starts), and the mod's postfix returned when no conversation was open, so nothing was sent. Flags already travel by the live flag copy;
everything else the replacement does (barks, objectives, items, unit changes) did not travel at all. Now a prefix notes what is
scheduled (a stack, since the replacement may start another conversation inside the call), the postfix sees that no conversation opened
and the host sends `dialog.replaced` (only when the conversation has ReplaceActions). Each joined copy plays it as one of the host's
conversation steps, in order, running the same ReplaceActions in the same two contexts, not under ApplyingRemote (a conversation the
actions start waits for the host's start, as any script's does here). A cutscene on a joined copy waiting for that conversation is let
go (`SceneTalk.HostRefused`), as the host's finish handlers let the host's go. The hook stays core (`DialogBeganPrefix` is owned by core).

**dialogfix** (`src/Dialogfix.cs`, `src/Game/GameBridge.Dialogfix.cs`). A joined copy whose `info.dialog.<part>` (switch dialoghist) is
noted in two state checks in a row, with no conversation open or waiting here, asks the host (`dialoghist.ask`); the host answers that
player only in the bulk lane with the part's full list, written as the state check hashes it (`dialoghist.list`; "busy" while the host's
own conversation is open; "toolarge" over 800,000 characters). The joined copy removes what the host lacks and adds what it has (unknown
blueprints counted, not added), then forgets the hash cache (a count can stay the same). The keys stay report-only, so a correction that
fails never loads a save. At most three asks per difference, 20 s apart; a new host value starts the count again; a load resets it.

Tests: `tests/DlgreplaceTest.cs` (rules, scene-talk release, a host and three joined copies where the replacement must reach every copy
within a second, a copy with the switch off) and `tests/DialogfixTest.cs` (rules, the host's answer, a host and three joined copies: one
missing a conversation, one with a stray cue and another check result, one in a conversation that asks only afterwards, the host busy).
Twins `dlgreplace_never`, `dialogfix_never_asks`, `dialogfix_add_only`: all caught. Whole suite and build: see the PR.

Not run in the game. On the PC: ch6-house-mirrors (the "too early" mirror is a replaced start: the joined copies should log
"ran its replacement instead; running the same here" at once), and any run that leaves an `info.dialog.*` note should now show
"dialog history set to the host's" and the note gone at the next check.
