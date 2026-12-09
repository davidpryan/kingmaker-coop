# 2026-12-09 scenetalk: a joined copy's cutscene no longer waits for a conversation the host already ended

Cause, from the PC run of build-ch5-rushlight (PR 870's note) and the joined copy's log: "Conversation over on the host"
(line 626) came before "Conversation 'Dialogue_Rushlight_Irovetti_Welcome' wanted to start here; waiting for the host"
(634), and no "started by the host; starting it here" followed. In the 2.1.7b IL, `CommandStartDialog` waits on a
`Finisher` that only a conversation ending (`DialogController.Stop`) finishes; the joined copy cancels its own start, so
with the host's conversation already over nothing ever finished it (game mode Cutscene to the end of the run).
A second way to the same hang, in today's 216 joined-copy logs twice (build-varnhold-lot: Dialogue_DLC2_Velcome_Quartermaster;
build-wildcards-taldor: Kalikke_TT_enter_dialog): the host's start arrived while a cutscene locking the controls was on
screen; DialogTick waited for "something else" (the very cutscene waiting on that conversation) and dropped it as out
of step after 25 s.

Fix, switch `scenetalk` (client, on by default): rule `src/Scenetalk.cs`, game part `src/Game/GameBridge.Scenetalk.cs`.
Each joined copy notes the conversations its game asked for and the host's conversations that are over (from dialog.start
/ dialog.end as they arrive; a new start also ends the previous one). The host's start may run while a cutscene is on
screen when this copy's cutscene asked for it. An ask whose conversation the host ended within 300 s, with no start for it
still queued here and not open here, is released: the waiting `Finisher` gets `HandleDialogFinished(true)` (found in
`CutscenePlayerData.m_CommandData`; the event is not raised on the bus, so `GlobalMapRules` is not touched). That covers
the end arriving before the ask and after it. Per copy, so it holds for each joined player of a 3- or 4-player table.
Bot: `scene-talk [released|settled|reset]`.

Tests: whole suite 9129 ok, 0 failed (tools/test-quiet.sh, 2026-12-09). `ScenetalkTest` (ended before / after, start still queued, normal order, open here, stale end, chained
conversations, forgetting, three joined copies, bot answers, switch). `tools/build-mcs.sh` against
the game dlls of the project files: built, `coretypes: ok`; hooks file regenerated (two dynamic lookups).
Scenario `scenetalk-late` (3 copies, early save): the host plays AfterFightDialogue and ends its conversation, then the
joined copies play the same cutscene; round 1 keeps the switch off on C2 as the control. Not run in the game yet.
