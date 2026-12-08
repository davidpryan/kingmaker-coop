# Review: bot code and scenarios merged 2026-12-07 (PRs 580 to 637)

Scope: `src/TestBot.cs`, the bot parts added or changed that day (`src/Bot*.cs`, `src/Game/GameBridge.Bot*.cs`, the
print actions the new scenarios compare) and the 77 scenario files added or changed (68 new). Read against the code,
the game's IL (Mono.Cecil on the project's copy of `Assembly-CSharp.dll`) and `blueprint-names.tsv`. Nothing here was run
in the game. The sync core and the game hooks were reviewed separately.

Ranked by how much a wrong result would mislead a game run. "Fixed" means fixed in the pull request that adds this file.

## Fixed

1. **Chapter numbers (every fixture scenario).** `Player.Chapter` is chapter x 10 + part: the game data's `SwitchChapter`
   actions write 11, 21 ... 71, and `CurrentChapter` conditions and banter `MinChapter`/`MaxChapter` compare the same numbers.
   `Fixture.ChapterAnswer` compared the header's `chapter 2` with 21, so each of the 9 scenarios with a
   `# fixture: ... chapter N` header (ch2-camp-rest, ch2-kingdom-day, ch2-kingdom-events, ch2-map-travel, deadline-ladder,
   choice-alliance, choice-curse-branch, choice-faction, choice-exit-event) would fail its chapter check after 60 s of retries
   on a real fixture. `chapter-set 3` compared 3 with 11..71: "backwards", a SKIP, so chapter-strand never tested anything.
   Now: `Fixture.ChapterOf`, the header's N is the chapter, `chapter-set` takes a chapter (3 -> 31) or the game's value,
   `chapter-print` names both.
2. **Switches left off for good.** Every switch is on by default since 2026-12-06, and `switches.txt` is written on every
   change. 37 scenarios (13 of them from 2026-12-07) end with `always ... feature x off`, so after them the switch stayed off
   for every later scenario of the run, for later runs and after a game restart on that test copy. A later scenario that
   needs the switch then tests the old behaviour, or fails for a reason it does not name. Now each copy's bot remembers the
   value before the scenario first changed a switch and puts it back before the next scenario named in run.txt and at the
   run's end (`TestBot.RememberSwitches`/`RestoreSwitches`, BotTest check). Scenarios pulled in with `include` (all.txt)
   still share one memory: they are put back when that run.txt scenario ends.
3. **advisor-row could not fail.** `expect-same kingdom` on `kingdom-state` compares the word after "kingdom", which is
   "day" on both copies. Now `kingdom-stats` and `expect-same seats` (one token for all seats).
4. **Rations counted by name.** `rest-state` counted items whose blueprint name holds "ration": the Restoration potions,
   scrolls and wands, and no item blueprint is named so. `give ration N` (camp-meal, camp-rations, encumbrance) found
   Restoration items or none. The game counts `BlueprintRoot.RestItem` (`CampingRationsCalculator.HaveRationsCount`, IL);
   both actions use that item now.
5. **Backups made and never loaded.** advisor-row, dlc-missing-guest, forced-party-two, pet-owner and story-guest-leaves
   ran `H backup-save` but had no `always H backup-load`, so the next scenarios ran on a founded kingdom, levelled pets or a
   changed roster. Each now loads its backup last.
6. **Skips that hide a difference on the joined copy.** `calendar-print` and `wear-same` answered `skip:` when the joined
   copy lacked what the host has (a kingdom; the ring the host gave). The host's line runs first and skips the scenario
   when the save lacks it, so on a joined copy this is a sync failure: now `fail:`.
7. **energy-drain could pass on 0 = 0.** `negl-apply`/`negl-clear` answered ok whatever the count did, and
   `retry 15 C combat-print` retries nothing (combat-print always answers ok). Now the two actions fail when the count does
   not move.
8. **Leftover dead summon.** `summon-lists` took the first unit summoned by the caster, dead included. summon-death after
   summon-owner (same caster, `pick caster 0`) read summon-owner's dead summon. A living summon wins now, then the newest
   dead one.

## Not fixed (for a decision or a game run)

9. **choice-print agrees on nothing read.** A section both copies cannot read is `n/a` on both and passes; a section whose
   filter matches nothing is `0:-` on both and passes. Filter parts that match no flag, quest or kingdom event name in
   `blueprint-names.tsv`: choice-alliance `Customs`, `Restov`, `Stetven` (and `Rage` only by "Average"); choice-curse-branch
   `Taxes`; choice-faction `Renown`, `Faction`; choice-exit-event `Darkness`, `Tenebrous`, `Wildcards`; dialog-story-state and
   dialog-find-report `influence` (matches only the PitaxInfluence kingdom events). The other parts of each list do match,
   so the sections are not empty, but a check that the "after" line differs from the "before" line (or a count above 0)
   would make the scenarios able to fail when the choice never happened. Suggest: `choice-print ... expect-nonzero
   <section>` and `n/a` failing expect-same.
10. **Meals are guessed.** `Botrest.IsMealBuff` looks for food, wellfed, well_fed, feast, campfire, rested, cook: no buff
    has those in its name; meal (HeartyMeal) and stew match; hunt matches Hunter's Bond (not a camp result). camp-meal's
    `expect-same meals` can read `none` on both and pass. Read the buff names in a game run (`rest-state` logs them).
11. **Placeholder kingdom events.** kingdom-auto `kingdom-event start Plague` and kingdom-chain `kingdom-event start Bald`
    match no `BlueprintKingdomEvent` (Bald may be the project CurseBaldHill). They FAIL rather than pass falsely. Replace
    after `H kingdom-event list` in a run.
12. **Guessed reflection that skips.** `align-print` (Botstory) skips when no `Alignment` property is found, which ends
    dialog-story-state; `Botchoice` reads `Descriptor.Alignment` directly. Use the same read in both.
13. **expect-same edge cases (TestBot).** A word that is the last token gives "" on both copies and passes; one token is
    compared by default, so `expect-same events` on kingdom-state compares the count only. Not seen in a scenario yet.
14. **Loose names.** buffends `buff-left Entangle` matches 15 buffs (use `EntangleBuff`, as line 9 does); savebuff
    `ability-buffs Sleep` (the buff may be named Sleeping); rejoin-dialogue's vendor names `Hassuf`, `Zarcie` match no unit
    (the others in the list do). `Ekundayo` is fine: `recruit` matches the character's name as well as the blueprint (`Ekun...`).

## Checked and fine

expect-same targets of party-print (3 tokens), level-print, rest-state day/weary/load, calendar-print, kingdom-stats
(one token per section), dialog-state cue/with (a closed conversation has no "cue", so it fails rather than passes),
combat-print negl, buff-params CL/DC, dlc-import-state. Every new scenario that assigns or spawns ends with
`always H assign ... {x.owner}` or `always H cleanup`.
