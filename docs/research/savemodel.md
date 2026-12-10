# The game's own code in the cloud: go/no-go (2026-12-10)

Question (fast-verification plan item D, owner's "investigate 5 as an option"): can the game's own C# run under Mono
in a cloud container, load a fixture save with its own types, and run the mod's state checks on it? **Go.** It works
now, for the player and party sections, on every save tried. Tool: `tools/savemodel/` (README there).

## Measured (cloud container, Mono 6.8, game 2.1.7b dlls from the project files)

| Step | Result |
|---|---|
| Engine stubbing (`Prep.cs`) | 9,918 native methods emptied in all dlls, about 9 s, once per game version |
| Load player.json, party.json | 5 of 5 fixtures (sync_sycamore, ch2_kingdom, ch3_capital, ch4_battlefield, epilogue): all load, 3-340 ms each |
| Load every area file | 49 of 49 area and scene files of those saves load (largest 7 MB JSON, 1.1 s); whole run 23 s |
| Round trip (load, write again, normalize) | player.json: identical in 5 of 5. party and area: one class of difference only (below) |
| Mod's statehash on a loaded save | `ShItems`, `ShQuick`, `ShCanonical` run unchanged: 8-9 player items, 7 party units, no failures, about 0.6 s |
| Determinism | the same save loaded twice: every section in step |
| Detects a change | one companion's experience edited by 1: quick sums name exactly that unit |
| Blueprints not in the names list | AchievementData, Gate, Cutscene: resolved to the expected type, no failure |

The one round-trip difference: `PersistentModifierList` is `[]` in the file and `null` after loading, and the stats
in the normalizer's shared list come out in another order. Reason (IL): the list is made from `m_ModifierList`, which
the game fills when it activates facts and buffs after loading; that step does not run here. Derived state is
therefore missing, stored state is complete.

## Found on the way, and fixed (2026-12-10, owner: "fix those two gaps")

1. **Deep party hashes were not per unit.** Each party unit's deep JSON was about 525 KB and held all six party units
   (descriptor -> the shared party inventory -> items -> their wielders); one unit's 1-point experience change made 6 of
   7 deep hashes differ. Fixed: each item is now serialized with a reference resolver (`ShRefs`,
   `src/Game/GameBridge.StateHash.cs`) that writes the section's other entities, their descriptors and the party
   inventory as `$ref`s labelled `ext:<kind>:<id>`; the normalizer (`src/StateHash.cs`) keeps the kind and maps the
   id. Measured on the Sycamore fixture: the same edit now makes exactly that unit differ; party JSON 3.2 MB -> 0.6 MB,
   the player's inventory item 530 KB -> 110 KB, area 6.7 MB -> 6.4 MB, party round 616 ms -> 160 ms here.
2. **Gold was not in the player section.** New player item `core`: Money, Chapter, RespecsUsed,
   ExperienceRatePercent and the party lists (host ids, sorted). A save edited from 0 to 5 gold: `core` differs, and the
   difference line reads `Money: host="0" here="5"`.

Both are checked in the cloud only (savemodel and the suite). The live statehash on two game copies is the next run's
job: run C-type scenarios with `statehash` on (`tests/scenarios/reports.txt`) and expect the party section in step.

## What it gives, and what not

- Gives: the mod's own report code run on real saves in seconds, in any cloud session, no PC. Use: compare the saves
  both copies write at the end of a failing scenario (`own-save` on H and C), with the real statehash code, before
  anyone reads logs; regression-check statehash and normalizer changes against real saves (14 fixtures, all chapters).
- Does not give: a sum to compare with a running game's (post-load step missing); anything needing blueprint content
  (rules, attack rolls, buff effects): weeks and uncertain, not recommended; anything about timing or windows.

## Cost to finish

| Step | Estimate |
|---|---|
| Prototype (this page; stubbing, loading, round trip, statehash on player and party) | done |
| Area section hashed (set `LoadedAreaState`, mark scenes loaded) | done: 509 entities of the Sycamore area, under 1 s |
| Two copies' end-of-scenario state: `state-dump` on every copy at a failing scenario's end, `digest` compares | done; first real pair comes from the next failing PC chunk |
| `check` over all 42 fixtures, in `tools/cloud-check.sh` | done, about 2.5 min |
| Running the game's post-load step (activate facts) so derived state matches a live game | one to three days, uncertain (touches more engine calls) |

The game dlls and saves stay in the project files and the PC's `local/`; nothing from the game is committed.
