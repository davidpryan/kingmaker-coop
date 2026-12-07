# DLC "Beneath the Stolen Lands" (Tenebrous Depths): co-op sync risks

Research date 2026-12-07. Web only; no game access. Treat as leads to verify in the game.

## Verified facts (sources)
- DLC name: "Pathfinder: Kingmaker - Beneath the Stolen Lands", released 2019-06-06 with the Enhanced Plus Edition. It needs the base game. The Steam store lists it as single-player. [Steam](https://store.steampowered.com/app/900449)
- The dungeon is called the "Tenebrous Depths": a procedurally generated, endless roguelike descent. [GameBanshee](https://gamebanshee.com/khp43), [RPG Codex](https://rpgcodex.net/article.php?id=11162), [Epic](https://store.epicgames.com/p/pathfinder-kingmaker--beneath-the-stolen-lands)
- Two entry modes: (a) from the main menu with a newly created party; (b) an in-campaign invitation from a "self-proclaimed protector of Golarion", which takes the main character and companions into a fixed (preset) version of the dungeon. [GameBanshee](https://gamebanshee.com/khp43), [RPG Codex](https://rpgcodex.net/article.php?id=11162)
- Meta-progression: dying gives benefits to the next run. Trader slot count grows with the total depth reached across all runs. [GameBanshee](https://gamebanshee.com/khp43)
- Guide details: a hub with a dragon, a human merchant, a shared chest and a rest table. Stairs are one-way. Elite groups give a rest icon. Skill-check pillars give a party buff. A miniboss guards the stairs on floor 10 and every 5th floor after. There is one story boss with 4 relics. Runs are seeded. [gameplay.tips](https://gameplay.tips/guides/10299-pathfinder-kingmaker.html)
- Not found: patch notes, difficulty options, save-slot rules, party size limits, the Fandom wiki (fetch failed). The in-campaign "fixed" version may have a different structure from the roguelike one.
- Source count: the guide above is a single community guide. The other 4 sources are store and news pages that give only the high-level description. Mechanics detail is therefore thin.

## Risk items
Severity is for 2-player sync. Confidence is confidence in the mechanic itself, not in the risk.

1. **Seeded floor generation, seed source unknown**
   - Location/trigger: each run, each new floor.
   - What happens: the guide says "runs are seeded" and that new runs from the same save give identical rooms and treasure. The seed may come from the save or run state, or from a game RNG state.
   - Why risky: if the seed is drawn from a per-copy RNG or a time-based source, the two copies get different layouts. If it comes from state, the joined copy may still generate the same floor, but only if all prior RNG consumption matches.
   - Severity: critical. Confidence: medium (seeded: yes, seed source: unverified).
   - Action: the host sends the seed, or both copies log the seed at floor entry. [gameplay.tips](https://gameplay.tips/guides/10299-pathfinder-kingmaker.html)

2. **Floor re-generation on load or re-entry**
   - Location/trigger: loading a save, or returning to the hub then to the deepest floor.
   - What happens: "the hub returns you to the deepest floor you've reached". Whether the floor is rebuilt from the seed or stored is unknown.
   - Why risky: a rebuild on one copy only (for example after the joined copy reconnects) could differ if its state has drifted.
   - Severity: high. Confidence: low (unverified).
   - Source: gameplay.tips.

3. **Enemy and trap placement**
   - Location/trigger: floor generation.
   - What happens: the page says "full of traps and combat encounters". It does not say whether placement is part of the seeded generation or rolled at spawn.
   - Why risky: if the joined copy skips its own AI and outcomes but still spawns its own encounters from different RNG, units or traps will differ.
   - Severity: high. Confidence: medium that traps exist, low on mechanics (unverified).
   - Source: [GameBanshee](https://gamebanshee.com/khp43).

4. **Trap trigger and disarm rolls**
   - Location/trigger: a party member walks into a trap or tries to disarm it.
   - What happens: the base game rolls Trickery/Perception checks. Dungeon traps are assumed to use the same rules (unverified).
   - Why risky: this is a per-copy roll unless the host decides the outcome. Damage and status effects would differ.
   - Severity: medium. Confidence: low (unverified).

5. **Skill-check pillars**
   - Location/trigger: pillars that appear periodically on floors.
   - What happens: passing a check gives XP and a party-wide buff. The check is a roll.
   - Why risky: pass or fail diverges per copy if each rolls its own. A buff given on only one copy desyncs stats.
   - Severity: medium. Confidence: medium. [gameplay.tips](https://gameplay.tips/guides/10299-pathfinder-kingmaker.html)

6. **Elite group explosion and rest icon**
   - Location/trigger: killing an "elite" group.
   - What happens: an explosion and a clickable icon grant a full 8-hour rest. The icon must be clicked before descending, or the rest is lost.
   - Why risky: it is a special-case UI action. A click on one copy applies a rest (HP, spells, time passing) that the other copy may not see. Time and day advance, which may trigger buffs expiring.
   - Severity: high. Confidence: medium. [gameplay.tips](https://gameplay.tips/guides/10299-pathfinder-kingmaker.html)

7. **Rest table limit, once per level**
   - Location/trigger: the hub rest table.
   - What happens: usable once per dungeon level. It is not reset by reloading, so the used-state is persisted outside the usual save flow.
   - Why risky: if one copy keeps its flag and the other does not, one can rest and the other cannot.
   - Severity: medium. Confidence: medium. Source: gameplay.tips.

8. **One-way stairs and item loss**
   - Location/trigger: taking the stairs down.
   - What happens: items left on the floor are lost. There is no going back up. Going up returns to the hub.
   - Why risky: a floor transition triggered by one player's click moves the whole party. If the two copies disagree on the stairs click, one may be on the floor above. Loot picked on one copy only is lost or duplicated.
   - Severity: high. Confidence: medium. Source: gameplay.tips.

9. **Hub area as a separate scene**
   - Location/trigger: leaving the dungeon upward.
   - What happens: a dedicated hub with a dragon (plot, hiring, buying), a human merchant with random goods, a shared chest, and a meta-progression table.
   - Why risky: the merchant's "random goods" and the shared chest are loot-generation points. Buying on one copy changes gold and inventory on one side only.
   - Severity: high. Confidence: medium. Source: gameplay.tips.

10. **Shop stock generation (seeded or semi-random)**
    - Location/trigger: hub merchants, restocked after minibosses.
    - What happens: the guide calls it "semi-random but seeded". Stock depends on minibosses defeated across runs and total depth.
    - Why risky: if it is not identical on both copies, purchases and prices diverge.
    - Severity: high. Confidence: medium. [GameBanshee](https://gamebanshee.com/khp43), gameplay.tips.

11. **Boons offered between runs**
    - Location/trigger: the start of a new run.
    - What happens: boons depend on the previous run and are "random but seeded". The guide mentions boons only. Curses and per-floor modifiers were not found (unverified; the task brief mentioned them).
    - Why risky: choices are decisions. They must be the same set and one chosen option, applied once.
    - Severity: medium. Confidence: medium. Source: gameplay.tips.

12. **Forced party creation and hiring**
    - Location/trigger: starting from the main menu.
    - What happens: a new party of created characters. Gold is given for 3 more members (possibly a 4th). Hiring is done at the dragon.
    - Why risky: this is a party reset that bypasses the base campaign. The co-op ownership of the characters (who controls whom) is probably undefined. Character creation is long and per-copy.
    - Severity: high. Confidence: medium. [GameBanshee](https://gamebanshee.com/khp43), gameplay.tips.

13. **Meta-progression stored outside normal saves**
    - Location/trigger: death or new run.
    - What happens: unlocks and deepest-depth values persist across runs. Whether they live in a save or in a global profile file is unknown.
    - Why risky: if a profile is global per install, the two copies can have different totals, which gives different shop slots and boons. Same issue for a joiner with a fresh install.
    - Severity: high. Confidence: low (unverified).

14. **Death resets the run**
    - Location/trigger: party wipe.
    - What happens: the run ends, benefits carry over, and a new run begins.
    - Why risky: the joined copy might handle game over differently from the host (for example by loading a save). The host must decide.
    - Severity: medium. Confidence: medium. [RPG Codex](https://rpgcodex.net/article.php?id=11162)

15. **Minibosses (floor 10, then every 5th) and story boss**
    - Location/trigger: stairs guarded on floors 10, 15, 20...; the story boss in each dungeon.
    - What happens: a unique fight. Killing a miniboss adds shop items. Killing the story boss expands the shop, and with four relics it drops a fifth.
    - Why risky: unique fights have scripted phases. Drops are conditional on the relic count, so inventory state must match.
    - Severity: high. Confidence: medium. Source: gameplay.tips.

16. **Relic placement**
    - Location/trigger: relics "can appear on any floor, including lower ones after the kill".
    - What happens: a random floor drop. Relics carry over to the next run and display on the table.
    - Why risky: relic drops are loot rolls. A miss on one copy changes progress (the DLC completes when all are collected).
    - Severity: high. Confidence: medium. Source: gameplay.tips.

17. **Defeated bosses can reappear**
    - Location/trigger: a new run.
    - What happens: killed bosses and minibosses return.
    - Why risky: the "killed" flags in the story keys do not mean the same as in the base game. A host-snapshot rule that treats kills as permanent might block spawning.
    - Severity: medium. Confidence: medium. Source: gameplay.tips.

18. **In-campaign invitation (fixed dungeon)**
    - Location/trigger: a main-story invitation from the protector of Golarion.
    - What happens: it adds a preset version of the dungeon to the campaign. The main character and companions go in.
    - Why risky: this is a forced party change and an area transition from the story. The trigger time and condition (chapter) are unknown. The fixed version removes the generation risk but keeps trap, loot and boss risks.
    - Severity: high. Confidence: medium on existence, low on details. [GameBanshee](https://gamebanshee.com/khp43), [RPG Codex](https://rpgcodex.net/article.php?id=11162)

19. **DLC ownership mismatch**
    - Location/trigger: the campaign invitation, the menu entry, the hub and its items.
    - What happens: the DLC is a separate purchase ($6.99 on Steam, $9.99 at launch) that needs the base game. Family Sharing is supported.
    - Why risky: if only the host owns it, the joined copy lacks the area, items and scenes and may crash or skip. Items that exist only in the DLC cannot be created on the other copy.
    - Severity: critical. Confidence: high. [Steam](https://store.steampowered.com/app/900449)

20. **Steam store says single-player**
    - Location/trigger: the DLC as a whole.
    - What happens: nothing in the mod is guaranteed. The DLC was not designed for co-op.
    - Why risky: its scripts may assume one local player (for example the main character as the roguelike's leader, and hub UI actions).
    - Severity: medium. Confidence: high on the listing, low on the effect. [Steam](https://store.steampowered.com/app/900449)

21. **"Nonsensical" levels, secret doors**
    - Location/trigger: floors.
    - What happens: secret doors appear in odd places. Detecting them is probably a Perception roll.
    - Why risky: discovery diverges per copy if each rolls separately, so one copy shows a door the other does not.
    - Severity: medium. Confidence: low (unverified roll type). Source: gameplay.tips.

22. **Gold and shared chest interactions**
    - Location/trigger: the shared chest in the hub, and the gold given at the start.
    - What happens: items stored across runs.
    - Why risky: an inventory change on one copy is not visible to the other unless the mod syncs the chest container.
    - Severity: medium. Confidence: low. Source: gameplay.tips.

## Recommended first checks (in game)
1. Find the seed: log it at floor creation and check whether it is stored in the save or in a profile file.
2. Check whether the DLC's generation uses `UnityEngine.Random` or its own seeded generator.
3. Confirm whether meta-progression is saved in the game save or in a global profile.
4. Decide a policy for DLC ownership mismatch: block the area, or require both copies to own it.
