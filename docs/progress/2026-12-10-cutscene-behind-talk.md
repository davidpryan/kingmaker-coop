## 2026-12-10 — scene talk: a host's conversation waits for a cutscene that is behind

Found in the q886 rerun (PC 2026-12-09, load-varnhold-save; see 2026-12-10-q886-dialog.md). The joined copy was 19 s
behind the host in VarnholdDLC2's start cutscene. The host's start for Dialogue_DLC2_Velcome_Quartermaster arrived while
that cutscene played and before it reached the command that asks for the conversation, so switch "scenetalk" did not let
it start inside the cutscene; after the usual 25 s it was dropped as out of step. Seven seconds later the cutscene asked,
was cancelled ("waiting for the host to start it"), and the conversation never began there: host in Dialog, joined copy
in Default for ~75 s.

Change (switch "scenetalk", joined copies, game-free rule in `src/Scenetalk.cs`): `SceneTalk.KeepWaitingInCutscene`. Past
the usual patience, a host's start keeps waiting while a cutscene is on screen here, as long as the host's conversation is
still open there, for up to 120 s (`CutsceneStartPatience`). When the cutscene asks, the existing rule starts the host's
conversation inside it; when the host ends it first, the start is dropped and the ask released as before. Each joined
copy keeps its own state, so it holds for every player of a table of up to four. Logged once per playing:
"scene talk: the host's '<name>' waits for the cutscene here". `scene-talk` bot answer counts "long waits".

Tests: ScenetalkTest `CutsceneBehind`; whole suite with COOP_TEST_PORT_OFFSET=2000 : 9308 ok, 0 failed; build-mcs with
the game libs: `coretypes: ok`. Not run in the game: rerun load-varnhold-save (or build-varnhold-lot) with two copies and
look for that log line and both copies in the Quartermaster conversation.
