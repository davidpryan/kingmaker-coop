## 2026-12-10 — datacheck: scenarios checked against the game data (names, flags, dialogs, abilities)

Owner's ask (via the coordinator): many PC failures were test mistakes (wrong event names, missing story flags in saved
positions, waits that can never succeed); check every name, flag, area, unit, dialog and cue a scenario uses against the real
data in the cloud. `tools/datacheck/check.py` already covered guids, `spawn`, `goto-area`, `buff-apply`, `start-dialog`,
`fixture-set flag` and `kingdom-event start`. Added (all use the project's blueprint dumps; no game needed):

- `set-flag`/`get-flag`/`unflag` flag names (`flag-missing`); `fixture-set objective` as `Fixtureedit.ResolveObjective` reads it
  (`objective-missing`, `objective-state`); `fixture-check quest/objective` (`quest-missing`); `dialog-open` (`dialog-missing`);
  `answer Answer_NNNN` exists and is reachable from the conversation the scenario opened by name (`answer-missing`,
  `answer-unreachable`); `play-cutscene` name/guid (`cutscene-missing`); `ability-use`/`ability-add` names as `BotgiveLib.Spell`
  resolves them (`ability-missing`, `ability-ambiguous`) and guid types (also `give` -> item, `play-cutscene` -> Cutscene);
  `npc-fate` part (`unit-part-missing`); empty filters of `flags-print`, `quest-print`, `list-dialogs` (`filter-empty`);
  `kingdom-assign/roll/resolve` event part (`kingdom-event-missing`).
- `dialog-closed`: the first conversation a `# fixture:` scenario opens by name is evaluated against the newest fixture save's
  flags (read from `/mnt/project-files/fixtures`) plus flags the scenario set before; if no first cue can play, the conversation
  ends at once. This is the "missing story flag in a saved position" mistake, found without the PC.
- Result on all 539 scenarios: one failure, `dlc2-centaur-check` (both first cues of `CentaursvsSettlers_DLC2_end_dialog` need
  `CentaurIntroAttacked` 1 or 2; the new-game fixture has neither). Fixed with `set-flag CentaurIntroAttacked 2` before the
  `dialog-open`. Every other new rule: 0 findings.
- `tools/cloud-check.sh` now runs datacheck and scenariolint (step 6). Selftest 27 -> 61 cases.

Ran: whole suite (tools/test-quiet.sh), datacheck 539 scenarios 0 findings, datacheck selftest 61/61, scenariolint 0 findings.
Not run in the game. Whether the flag fix makes the centaur scenario pass on the PC is untested.
Next: other conditions (chapter, quest status, companions) could join the dialog-closed evaluation; today they count as "can't tell".
