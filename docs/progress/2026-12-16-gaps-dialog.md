## 2026-12-16 — Issue #1116 (part): scenarios for dlgreplace, dialogfix and itemtrig

Added three scenarios that set up each switch's own case, each with a `# features:` line, and the bot words they need.
Nothing ran in the game; the checks below are game-free or against the game's dlls.

- `tests/scenarios/dlgreplace-mirror.txt` (fixture ch7-house): MirrorOrder 1, then ThirdMirror_HATEOT_dialog, whose Conditions
  need 2, so the host's game runs ReplaceActions and opens nothing. Checks: host `dlgreplace-state` sent >= 1, joined copy played
  >= 1 within seconds (counted from a mark), flags the same before and after the state check.
- `tests/scenarios/dialogfix-drift.txt`: plays a conversation on both copies, then the joined copy takes one cue out of its own
  history (`dialoghist-drift cues`); waits for the note (`dialoghist-noted yes`), then for it to go (`no`); checks asked >= 1 and
  added >= 1 on the joined copy and the four history hashes the same.
- `tests/scenarios/itemtrig-ring.txt` (fixture ch1-thornford): the host gives SvetlanaWeddingRing, which ThornRiverCamp's
  ItemTrigger waits for (areas dump). Checks: host sent >= 1, joined copy ran >= 1 and skipped >= 1 own firing, quests and items equal.
- New bot words (src/Game/GameBridge.Dialogfix.cs, GameBridge.Itemtrig.cs; dispatch line in GameBridge.cs): `dlgreplace-state
  [mark]`, `dialogfix-state [mark]`, `dialoghist-drift cues|answers|dialogs [filter]` (joined copy only; takes the first entry by name
  out of its own history), and a `mark` argument on `itemtrig-state`. They use members the mod already uses (DialogState sets,
  DlgReplaceSent/Played, the Dialogfix counters).

Set-up risks named: the first mirror's ReplaceActions text (MirrorOrder back to 0) is from the dump and the 12-14 run, not seen
by this scenario; the ring's trigger fires without the quest started (only the Conditional decides what its list does), so the
scenario counts firings, not the objective.

Ran: scenariolint 0 findings; datacheck on each new scenario 0 findings; `tools/build-mcs.sh` against the real dlls ended with
`coretypes: ok`; suites as in the commit message. Not run in the game.
