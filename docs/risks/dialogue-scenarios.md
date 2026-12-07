# Dialogue and story-choice risks turned into scenarios (2026-12-07)

Scope: skill checks and random picks in conversations, alignment-gated answers, romance and influence counters, name-demand and
duel scenes, conversations started by day counts. Source items: `walkthrough-early.md` 1, 2; `walkthrough-middle.md` 7, 10, 12,
15, 18, 20, 33; `wiki-systems.md` 8 and F. The risk docs themselves are not edited (another project is adding to them).
Nothing here ran in the game; the scenarios are written against the fake game and need the owner's Mac for a first run.
Bot rule: new game-typed actions need a Mac build; the two added here are reflection-based so a wrong guess answers `skip:`.

## Written now (new game or Prologue save is enough)

| Scenario | Risk item | What it compares | Actions |
|---|---|---|---|
| `dialog-check-twice` | middle 15 (auto-check-memory), early 2 | cue after a skill check the first and the second time the same talk runs | existing |
| `dialog-check-chain` | middle 15 (check-chain) | cue after each of 4 answers, host and joined player alternating | existing |
| `dialog-story-state` | middle 10, 33; wiki 8, F; early 1 | alignment and story flags (incl. romance/influence/cutoff/counter names) before and after a played conversation | `align-print`, `flags-print` (new, `GameBridge.Botstory.cs`) |
| `dialog-gated-answer` | middle 18, 12 | number of answers offered with and without a companion in the party | existing |
| `dialog-find-report` | all below | report only: names of conversations that lead to a check, fight, trade, book event; alignment and counters now | existing + new |

`dialog-find-report` is the first thing to run: its output names the real conversations behind the items that cannot be written
blind (the Prologue accusation scene, Agai, the raven, Hilla), so they can be started with `start-dialog <name>`.

## Not written: needs a later save or a name only a game run gives

| Item | Why not now | What it needs |
|---|---|---|
| early 1 `prologue-join-by-dialog` (Tartuccio accusation, who joins) | the scene is at the end of the Prologue; no blueprint name known | `dialog-find-report` output, then `start-dialog <name> Tartuccio`, `recruit`/`party-print` compare; a Prologue-end save |
| early 2 hallway traps, Akiros (Diplomacy 23), Lost Child | areas of Chapter 1 | Chapter 1 saves (`fixture-save` tags) |
| middle 7 `random-pick-name` (raven, Horagnamon) | needs the random-pick conversation; bot has no action that forces a pick | Chapter 3 save; a bot action reading which party member was named (not built) |
| middle 7 `duel-lock` | Vordakai's Tomb fight, restricted targeting | Chapter 3 save; targeting probe (not built) |
| middle 10 `align-shift` by named answers (Agai, Willas, Dallirun) | the named conversations are Chapter 3 and 4 | Chapter 3-4 saves; `dialog-story-state` is the generic form |
| middle 20 `dialog-pay` (a conversation that takes gold) | needs a payment answer; `rewardhost` covers gains only | a named payment conversation (Kellid camp) or a spawned talker with a pay answer (not built); compare `Money` both copies |
| wiki 8 `romance-split` / `romance-counter` | counters move only at witnessed scenes with the romanceable companion present | a save in Tuskdale or later with the companion recruited; use `flags-print romance` before and after |
| middle 12 / late `day-triggered-talk` | conversation started by a kingdom day tick | belongs to the kingdom-management thread; needs a throne-room fixture |

## First reads of a run

- `align-print` "skip:" means the main character's Descriptor has no property called `Alignment`; read `UnitDescriptor` in the
  decompiled code (the member list in `docs/game/README.md` does not name it) and fix `GameBridge.Botstory.cs`.
- `flags-print` uses the same call as `influencecheck` (`Player.UnlockableFlags.UnlockedFlags`); if the counters are not flags it
  prints `count 0`, which says where they do not live.
