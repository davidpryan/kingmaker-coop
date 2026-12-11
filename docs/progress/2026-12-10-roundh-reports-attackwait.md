## 2026-12-10 — round h: reports (area state hash) and attack-wait (own swings never held) fixed cloud-first

PC round h at main 9e3c674, chunk q940x002 (two copies; logs, state dumps, the area statehash file and both recordings
read from the PC's `local/` folder). Two real combat sync bugs from the overnight sort
(project files `sorting/2026-12-10-failure-sort.md`, open bugs 3 and 4).

### reports: "round 3 area: 58 same; 3 differ"
The three items were all left by earlier scenarios of the chunk (`logs/statehash-*-r3-area.txt` on the joined copy):
- **Kobold 121e5de4** (ray-wait, killed by the bot's cleanup): loot differs, host 7 GoldCoins, here 1 Pearl and one item
  more. A unit a joined copy makes for the host (`MakeHostUnit`: the bot's spawn, camp attackers, units from scripts)
  rolls its own random loot, and its body was matched to the host's only when a loot window opened on it or the copy
  arrived in the area. Also `GiveExperienceOnDeath` (the joined copy clears it on purpose) and `m_IsDeathRevealed` (the
  view's record of the death, [IL] set by UnitEntityView.HandleDeath/OnVisibilityChanged).
- **Kobold bd46b871** (ch7-curse-aura): taken apart on the host. [IL 2.1.7b] UnitEntityView.PlayDeathEffect, for a
  dismembering death, calls DropLootToGround(true), which moves every lootable item into a new bag, then Destroy(). The
  joined copy (damage from corrections, so never dismembering) got the host's bag but kept the whole body with the same
  items: duplicate loot ("gone on the host's copy but here on this one").
- **Bag 849d7235** (that bag): `m_SavedPosition` host 19.03,-5.83,23.22, here 0. [IL] written only by PreSave; the host
  had saved since (rolling backup), a joined copy never saves.

Fix:
- `src/StateHash.cs`: `m_SavedPosition`, `m_IsDeathRevealed`, `GiveExperienceOnDeath` are not compared (reasons in the rules).
- New thread "deathloot" (`src/Deathloot.cs`, `src/Game/GameBridge.Deathloot.cs`, under switch `lootlists`): the host sends
  each non-party body's contents once, 1 s after the death ("loot.body", to every joined copy); a joined copy matches the
  body when the unit is dead there too (waits up to 10 s). The host's bag message now says when its unit is gone on the
  host ("ud"); the joined copy then empties and destroys the dead body, as the death effect did.

### attack-wait: "3 host results came after this copy rolled its own"
All three were the joined player's own Vyleen at the 300 hp kobold (#0, #1, #2). From the recordings (client clock): each
time the joined copy logged "no host result yet: this copy rolls its own" before its next order for Vyleen; the host's
dice came 2.5, 1.6 and about 2 s after that order, well inside the 4 s wait, and #0 rolled while the game had been
unpaused for less than 4 s, so those swings were never held. [IL 2.1.7b] UnitCommand.Tick acts when the animation acted,
or it finished without acting, or the command is one-frame, or it has no animation handle and m_PretendActTime passed,
or HasAnimation is off. The hold only looked at the first ("anim == null || !anim.IsActed: not held"). Probably also the
open "Harrim rolled without being held" of 2026-12-10-attack-wait-h4. Fix: `AttackWait.ActsThisTick` (the five ways),
used by the hold (reflection on HasAnimation and m_PretendActTime, both in the hook list).

### Tests (failing first)
- Before the fix: `StateHash` 2 FAIL (run q940), `Attackwait` 1 FAIL (q940x002 wiring); `Deathloot` new (34 checks incl. wiring).
- `tools/cloud-check.sh` on main 970bd21 + this change: whole suite 9742 ok, 0 failed; preflight (no scenario changed) ok;
  savemodel on every fixture save ok; real build `coretypes: ok`. The replay corpus shows 8 CHANGED recordings, the same
  8 with the same output on plain main 970bd21 (its golden outputs predate #948's summonids switch); not from this change.
- The two round h recordings replayed with `tools/replay/corpus.sh` (session level; the fixes are in the game part, so
  the replay shows no change by design). The state dumps had no area files, so savemodel could not compare the area.
- Not run in the game. PC: rerun reports, attack-wait (both after the chunk's earlier fights, as in q940x002), plus
  ray-wait, attack-agree and area-moving-target (the swing hold changed) and a loot scenario (body-loot).
