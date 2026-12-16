## 2026-12-16 — hollow passes from a missing set-up step: six scenarios, four scenariolint rules

PC job 2026-12-16-hollow68 (main d968183c, pairs) passed these with skipped steps; the first skip ended each scenario, so every
step after it was "not run". Label: **SETUP-ERROR** (scenario). Fixes are in the scenarios; each kind got a lint rule.

| Scenario | Skip seen | Fix | Check |
|---|---|---|---|
| ch5-war-clock | `kingdom-roll PitaxInfluence -> PitaxInfluenceI has not started` | `H kingdom-day 1` between assign and roll (the bot's own hint) | lint `kingdom-roll-unstarted` |
| item-enchant | `itemstate-enchants Dagger -> no item named like 'Dagger'` | host gives StandardDagger and DuelingSwordFlamingPlus1 by guid; lines name them | (datacheck already checks guids) |
| item-use-answers | `pick mine any owned C -> no party member ... controlled by a joined player` | `H assign all H`, hand member 1 (not main) to C, give back with `always` | lint `pick-owned-unassigned` |
| quest-deadline | `C objective-deadline 10 -> no started objective with a deadline` (Obj4_Heal had failed on the host) | start Obj3_MorgalanSearching (PoachersAndLizardfolk, 120 days) for the second part | lint `deadline-reused` |
| epilogue-end | `dlgspeaker hand host -> no conversation is open to hand on` (the book closes at once, every run) | the joined player gets member 1 (not main), so no hand-over is needed; the end-of-game checks now run | lint `hand-after-note` |
| loot-trigger-p2 | `expect-min closes-sent 1 C or-skip -> skip` | OldSycamoreDungeon_SecondLevel's chest has a take list only (scene tour); a second leg in BigNarlmarches (Backpack_TaldarMemento_Food2, close list only) checks the close strictly | (scene tour, by hand) |

Cloud: whole suite (offset 9000, --par 4) 10597 ok, 0 failed; scenariolint selftest 169/0 wrong and 0 findings over all scenarios; preflight with the game dlls on the six: 172 game steps,
0 findings; preflight --static ok; datacheck 0 findings. Not run in the game.
