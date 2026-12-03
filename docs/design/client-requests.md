# Design: a joined player's actions as requests, not local changes

Status: proposal for the owner. Nothing here is built. Code read at `f596366` (0.8.8). Playbook reread at
`836ec31` (unchanged). Tracking issue: see the pull request that adds this file.

## 1. The problem

Some actions on a joined copy change that copy's game first and tell the host afterwards. When the host refuses,
the local change stays. If the change shows in a state-check key that cannot be corrected in place, the joined copy
asks for the host's whole save. Only `story.chapter`, `story.flags`, `story.hours`, `story.kingdom` and
`story.quests` can be corrected in place (`src/Game/GameBridge.Repair.cs:70`). `story.party`, `story.levels`,
`story.roster` and `story.map` cannot (`src/Game/GameBridge.cs:398-410`, `src/Session.cs:2565`).

Seen in the game (2026-12-02, #425): `C party-screen go` was refused on the host ("the host has the party screen
open itself"). 5 s later the joined copy asked for a save because `story.levels` and `story.party` differed. The
host sent a whole save, and the joined copy closed while loading it. solver-425 is fixing that one case narrowly.
This document covers all the other cases.

## 2. How each action works today

Classes: **A** = blocked on the joined copy and sent to the host as a request, so nothing changes locally until
the host acts. **B** = applied locally, then confirmed or refused by the host. **C** = applied locally and never
checked. **X** = blocked on the joined copy and not sent at all (host only). The confirm part's "pattern (a)/(b)"
in `GameBridge.Confirm.cs` is a different thing.

| Action | Class | How a refusal ends | Evidence |
|---|---|---|---|
| Party screen confirm | **B** | **Whole save.** The answer is only logged on the joined copy and nothing is undone. `players.party` is not held while the host saves. When the host is not in a game the request is dropped without an answer (read from code, not seen). | `GameBridge.Players.cs:133-146` (send, local change kept), `:157-198` (host checks), `:416-418` (answer only logged), `:410` (`!InGame` drop); `Session.cs:2991` (not in `HeldGameTopics`); #425 seen |
| Party change made by the host itself | not sent | **Whole save** on every joined copy: the host only records the time | `GameBridge.Players.cs:136` (read from code, guess that every host change costs a save) |
| Level-up window (Commit) | **B** | **Whole save** when refused, partly applied, or not answered within 30 s | `GameBridge.cs:2107-2140` (send after the local commit), `:2176-2197` (`RequestResync`), `:2066-2077` (timeout); seen applied with no save on 2026-11-28 (PROGRESS) |
| Character creation / respec / mercenary / dismiss | **X** | nothing changes; a line on screen | `GameBridge.Players.cs:203-230`; #312 |
| Mercenary, with opt-in `mercask` (#312) | **A** | the window is closed the game's own way and nothing is made or paid on the asker; the host checks gold, combat and its own window, makes the unit from the plan as `Player.CreateImportedCompanion` does, pays and sends its save; a refusal is a line (`merc.answer`) | `GameBridge.Mercask.cs`, `src/Mercask.cs` |
| Drop item on the ground | **X** | line on screen | `GameBridge.Players.cs:349-357` |
| Equip, own character | **B** (owner decides) | host empties contested slots and the owner takes the item off; no save | `Session.cs:1502-1509`, `:3604-3650` (#382) |
| Equip, another player's character | **B** | put back within 1 s by the owner's list (Gearowner); no save | `Session.cs:3543-3575`; gear-owner passed in the game 2026-12-02 |
| Loot take | **B** | host takes what it has; the inventory sync removes the rest after 4 s; no save | `Session.cs:1436-1448`, `:3497-3520`; `src/Lootbook.cs` counts short takes |
| Stash / container put | **B** | `stash.answer` refusal moves the items back; no save | `GameBridge.Stash.cs:47-62`, `:190`, `:243`; stash-put passed earlier (PROGRESS) |
| Vendor buy/sell | **B** | `vendor.refused` → `DropLocalTrade`, the inventory sync restores; no save | `GameBridge.cs:2015-2039`, `GameBridge.Confirm.cs:155-176`, `GameBridge.Vendor.cs:197-204` |
| Item use from inventory | **A** | `item.use` answer, Itemuse line | `GameBridge.cs:3898-3912` (#146) |
| Copy scroll / recipe | **A** | `item.copied` to every copy | `GameBridge.Copyitem.cs:54-75` (switch on by default; copy-scroll not yet run in the game) |
| Spell preparation | **C** with `spellprepfix` off (the default): the host's next save replaces it. **B** with it on: the copy follows the host's `spellprep.result` table; no save | `GameBridge.Spellprep.cs:20-50`, `:207-236`; `Session.cs:8523`; spellprep 29/29 and metamagic 21/21 passed in the game with it on (2026-12-02) |
| Toggles (Power Attack, Rage …) | **B** | `toggles.state` puts the copy back to the host's state; no save | `GameBridge.Toggles.cs:99`, `:122` |
| Stealth button, weapon set | **B** (owner decides; the host relays and never refuses) | — | `GameBridge.Players.cs:270-339` |
| Unit orders (move, attack, Stop/Hold) | **B** | `feedback.refused` stops the local copy of the order | `Session.cs:3243-3310` |
| Camp ask (marker, fire, button) | **A** | `camp.answer` (Campnote); the camp's result reaches the copy by a **whole save** (by design) | `GameBridge.cs:3971-3996`, `GameBridge.Campnote.cs:157`; camp jobs and roles are chosen in the host's camp screen only |
| Dialog answers | **A** | `dialog.ask`; crossed clicks are kept quiet (Dlgcross); a copy that falls out of step stops the conversation and lets the state check decide | `GameBridge.cs:1699-1714`, `:1993-2005` |
| Story message box | **C** by default (each copy's own click runs its own branch); **A** with opt-in `storybox` | flags are usually corrected in place (guess) | `src/Storybox.cs:9-20`, `Session.cs:8536`; story-box passed in the game 2026-12-02 |
| World-map travel / teleport / claim | **A** | `map.answer`; the journey's result reaches the copy by a **whole save** (`story.hours`/`story.map`) | `GameBridge.cs:2443-2516`, `Main.cs:705-716` |
| Area exit click | **A** | `exit.answer`; the area change is a save by design | `GameBridge.cs:2370-2390`; seen 2026-11-28 |
| Story teleport (scripts) | **C** by default (the copy loads the area itself, then the host's save); opt-in `scripttravel` | — | #371, `Session.cs:8532` |
| Doors, levers (own character) | **B** | the host's `local.objects` state wins after the touch window | `GameBridge.Local.cs:202-231` |
| Locks, traps, skill-check objects | **A** | `local.interact`; the host rolls | `GameBridge.Local.cs:208-219` |
| Kingdom actions | **X** | refused with a line; the host's changes arrive by repair or save | `Main.cs:718-742` (#269) |
| Pause / unpause | **B** (always taken) | the host's echo decides the order | `Session.cs:1098-1105`, `:1572-1590` |
| Formation | **C** (no hook) | — | no hook found; not in the state check. Guess: harmless, because orders arrive per unit |
| Rest | host only (`rested` from the host) | — | `GameBridge.cs:1748-1770` |

**What this shows.** Only two class-B actions can end in a whole save: the **party screen** and the **level-up
window**. They are the only two whose local change lands in keys that cannot be corrected in place. Every other
class-B action already has a restore that needs no save (inventory sync, Gearowner, stash/vendor answers,
toggles.state, local.objects, the spellprep table). Two class-A actions get their result by a save on purpose
(camp, map travel). That is outside this design (see section 6).

**How often.** No counter today says why a whole save was asked for. `StoryResyncs` counts every resync together
(`Session.cs:1489`, `:2489`). The game runs saw the party-screen case once (#425). Level-up refusals have not been seen yet:
they need the host's window open, combat, or another owner. The order below is therefore partly a **guess**, and
step 0 adds the counter.

## 3. The common pattern

**3.1 Flow.** (1) The hook on the joined copy cancels the game's own call (prefix returns false). It sends
`<topic>` with `req` = request number and `ep` = intent epoch. (2) The host checks with its existing rules.
(3) The host answers the asker with `<topic>.answer` `{req, ok, why}`. If it agrees, it applies the change and
then sends `<topic>.done` with the **target state** to every copy, the asker included. Each copy applies that under
`ApplyingRemote`. (4) The host's own change of the same kind sends the same `.done`. That fixes the host-side party
case too.

**3.2 Rules for `.done`.** The payload is a target state (the whole party list), or a delta with a precondition
(level-up: "from level N"; this guard already exists in `OnLevelUpDone`). It is never a bare delta. Then a late
`.done`, or a `.done` that arrives after a save that already holds it, does nothing.

**3.3 Intent epoch (playbook, effect-capture §6).** The joined copy raises `ep` whenever its world is replaced
(a load or a rejoin) and drops every pending request. An `.answer` for an old epoch is ignored. A `.done` is still
applied, because it is the host's truth and §3.2 makes it safe.

**3.4 What the local UI shows meanwhile.** The window closes as it normally would, but nothing in the game has
changed yet. One Localrefuse line says "asked the host: …". The pending request is shown in the mod window (as
`LastRefusal` is). The same request key cannot be sent again while one is pending (one per `party`, one per
`levelup:<unit>`). The level sum already leaves out level-ups that wait for an answer (`LevelUpsAwaitingHost`). The
same idea, "pending, do not compare", is used for the key a pending request touches, so the state check does not
fire while an answer is on its way.

**3.5 Refusal.** Class A has nothing to undo. The host's `why` is shown with `LocalRefuseShow(key, …, urgent:
false)` at rank HostRefusal. For an action that stays class B, the hook stores an undo record before the local
change (for example the old party list) and restores from it on refusal. A save is the fallback only when the
restore fails, and that is logged with its cause.

**3.6 Timeouts.** Per kind, scaled by `LagAllowance` (party 10 s, level-up 30 s as now; guess). On timeout the
copy drops the pending request and shows "the host did not answer; nothing changed here". No save is asked for,
because class A changed nothing. A `.done` that arrives later is still applied (§3.2).

**3.7 Held while the host saves.** Every request topic goes into `HeldGameTopics`. If the host is not in a game,
it answers with a refusal (as #344 did for orders) and never drops the request without a word.

**3.8 Game-free part.** A new `src/Hostask.cs` holds the pending table: keys, request numbers, epoch, deadlines,
the late-answer rules and the wording. It has its own `tests/HostaskTest.cs`. Bridge parts stay thin.

## 4. What moves first, and why

1. **Party screen** (#425; switch `partyask`). Seen in the game. Both keys it touches cannot be corrected in place,
   so every refusal costs a whole save, and so does every party change the host makes itself. The host-side checks
   already exist (`ApplyPartyAsk`). New pieces: cancel `SetGroup` on the joined copy, send `players.party.done`
   from the host for both kinds of change, apply it on every copy, and hold the request while the host saves.
   solver-425's narrow fix (undo on refusal) can stay as the switch-off path.
2. **Level-up window** (`levelupask`). Refusals, partial applies and timeouts all call `RequestResync` today. The
   replay path for another player's level-up already exists (`OnLevelUpDone`, `ApplyLevelPlan`), so the asker can
   use it too. Two things need checking first. Can `Commit` be skipped without leaving the window or the
   `LevelUpController` half-done? That has to be read from the IL first (**guess**: skipping the prefix-captured
   `Commit` is safe because `CharSelectWindow` closes first, as for respec). And would a refused plan be lost? It can
   be kept for a "try again".
3. **Put the existing class-A actions on `Hostask`** (item.use, item.copy, camp.ask, exit, map.travel,
   local.interact, dialog.ask). Only the shared timeout, the "no answer" line and the epoch are new. Their behaviour
   otherwise stays the same.
4. **Owner decisions, no new code.** Turn `spellprepfix` on by default (it passed in the game). Turn `storybox` on
   by default after its own run.
5. **Later.** Mercenary creation as a request (#312, same plan replay as level-up). Selected kingdom actions as
   requests instead of class X. Map travel and camp results without a whole save (`story.map` repair) are a
   separate design.

## 5. Tests, switches, steps

**Tests.** `HostaskTest`: one pending per key, a late answer, an answer from an old epoch, a timeout, a duplicate
`.done`, ordering against the host's own change. Fake-game tests (`BotTest`/`WiringTest`): a refused party
request leaves `story.party` the same and asks for no save. A refused level-up asks for no save. A host-side party
change reaches the joined copy without a save. A new FuzzTest oracle, "a refused request changes nothing on the
asker", goes with a mutation twin that applies before the answer, and the twin must fail. Bot scenarios:
`party-change` must show no `asked for a fresh save` after `party-screen go` (the #425 test). A new
`levelup-refused` scenario (host window open) must show the same.

**Switches.** One per action, `O(...)` and "both" until a game run passes, then `F(...)`. With either copy off,
the old path runs. The switches already travel at join (`SwitchesTopic`). A host on an older build sends no
`.answer`, so the joined copy falls back to the old class-B path after the timeout, and that is logged.

**Steps, one pull request each.**
0. A counter of whole-save asks by key, plus the joined player's last request kind within 10 s. It goes in the
   log and in the bot's result file. Report only, switch default on. This step is what gives the frequency data.
1. `src/Hostask.cs` + tests, not wired in. No behaviour change.
2. Party screen as a request, plus the host's party `.done` (opt-in `partyask`). Run in the game: `party-change`,
   and a refusal case with the host's party screen open.
3. Level-up as a request (opt-in `levelupask`), after the IL check. Run in the game: a joined player's level-up,
   accepted and refused.
4. The class-A actions on `Hostask` (no behaviour change except the "no answer" line).
5. Turn on by default whatever passed (owner's decision), with an entry in `PROGRESS.md`.

## 6. Risks and limits

- **Latency.** The party and level-up change shows up one round trip later. On Steam that is short (guess:
  <300 ms), but a slow host save holds it longer. The "asked the host" line covers that.
- **UI flow.** Skipping a game call that a window expects may leave UI state behind. Each hook needs an IL check
  of what runs after the cancelled call. This is the main unknown for level-up.
- **Crossing changes.** A host change and a joined player's request can cross. The host applies in its own order
  and `.done` carries the full target, so the last `.done` wins on every copy.
- **Clock.** On the world map the host's `ChangePartyOnMap` moves the clock. The joined copy gets that through the
  clock follower and `story.hours` (which can be corrected in place).
- **Mixed builds** fall back to the old path. Test scripts that expect an immediate local change need a `retry`.
- **Out of scope.** Camp and map travel deliberately end in a save. Script travel and story boxes are covered by
  their opt-in switches. Pause stays as it is (always taken).

Observed: #425; level-up applied with no save (2026-11-28); gear-owner, spellprep, story-box passed (2026-12-02).
Everything else above is read from code, and the frequency order is a guess until step 0 has run.
