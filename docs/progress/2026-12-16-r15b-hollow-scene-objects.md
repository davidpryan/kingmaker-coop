## 2026-12-16 — hollow rerun: three scenarios that looked for a scene object the default save's area does not have

PC jobs 2026-12-16-hollow68 and 2026-12-16-hollow-rerun (main 02433f0c): key-chest, walkup-lever and perception-trigger passed
hollow on every run since they were written; each first pick skipped and every later step was not run. Label: **TEST-FAULT**
(set-up), plus a bot pick that could never match. No sync bug, no change to what the mod sends.

| Scenario | Skip | Cause | Fix |
|---|---|---|---|
| walkup-lever | `walkup pick device 30 -> no usable Approach object (not loot) that does not roll` | Jamandi's throne room (the default save) has none | `# fixture: prologue-hall`: three unrestricted Approach doors 7-17 m from JamandisMansion_Enter (scene tour) |
| perception-trigger | `spot-hidden 60 -> no hidden map object` | the throne room has none | `# fixture: prologue-hall` and `spot-hidden 80`: Buton_secret (StandardButton, Perception DC 1, radius 5) is 68 m from the enter point |
| key-chest | `keychest pick 30 -> no Direct loot container behind a key` | no Direct key-locked chest exists anywhere in the scene tour; all five are Approach chests with a Disable Device lock too | the pick takes Approach containers and a device lock behind the key (`Clickhost.KeyChecksFirst`, test in ClickhostTest); `keychest open` walks the member there (UnitInteractWithObject, as walkup go); the scenario travels to TrollLair_Exterior (EnterPoint_JasonTrip; the only chest with its key first, 37 m away), clears enemies, checks lock and key count on both copies |

Check: scenariolint `object-unfixtured` (walkup pick, keychest pick or spot-hidden with no `# fixture:` and no travel before; it
flags the three old files and nothing else).

Verified [IL 2.1.7b]: InteractionComponent.Start fills m_Restrictions with GetComponents<InteractionRestriction>(); CheckRestrictions
unlocks at the first restriction whose CheckRestriction passes; KeyRestriction.CheckRestriction is Inventory.Contains(Key) and its
OnDidInteract removes the key from the main character's bag unless DontRemoveKey. Scene tour: positions, component lists, enter
point names (areas dump). Guessed: that the scene tour lists components in GetComponents order (so TrollLair_Exterior's key is
checked first); the prologue-hall doors' state after the arrival fight; that the troll lair's exterior is reachable from the
default save by goto-area and its enemies are within clear-enemies' 80 m.
Not run in the game. PC rerun: walkup-lever perception-trigger key-chest (prologue-hall fixture needed on the PC).
Bring back for key-chest: the `keychest pick` line (it names the restriction order) and the two `keychest state` lines.
