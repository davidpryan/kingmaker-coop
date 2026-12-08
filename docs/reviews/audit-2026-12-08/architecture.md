# Audit: architecture and layering (2026-12-08, read-only)

Scope: `src/Session.cs`, the `GameBridge` partials and `src/Main.cs`, the message layer (`src/Net/`), the feature-switch
system, static state, threads and the order things start in. Line numbers are from branch `claude/project-thread-1e26c3`
as read on 2026-12-08. **[read]** means I saw it in the code, **[ran]** means I ran a repository tool (only
`tools/gen-docs.py` and greps), and **[guess]** means an inference. Nothing here has been run in the game.

Not repeated here (already written down elsewhere): the record stream, verb registry and entity table (S1-S4 in
`docs/research/players-architecture.md` §6 and §10); the Cadence planner, shared views, saves off the main thread, binary
message records and the diagnostics profile (`docs/design/efficiency.md` §4 C-G); the per-player follow-ups F1-F12
(`docs/design/N-PLAYER.md` §12); and the hook parameter-binding check (`docs/reviews/2026-12-08-game-hooks.md`, "Follow-up
worth having"). Where an item below builds on one of these, it says so.

Some numbers for context [read/ran]: `Session.cs` has 12,344 lines. The `Session` class itself (lines 234-9075) has about
434 fields and properties and about 592 methods. There are 153 switches: 87 `F`, 64 `O`, 2 `D`. 20 are marked
`.MustMatch()`, 59 say "never run in the game yet" and 16 are report-only. Of the 924 commits since 2026-11-20,
`Session.cs` was touched by 477, `GameBridge.cs` by 363 and `Main.cs` by 233 (`git log --since=2026-11-20 -- <file>`).

---

## Ranked findings

### 1. Switches that "must match" are only a warning. With four copies, one stray switches.txt breaks that copy

- **Found [read]:** `.MustMatch()` switches (`Session.cs:10845`) are compared at join and whenever one changes, and a
  difference is only reported: "Report only: nothing is switched for the player" (`Session.cs:3181-3184`). The join check
  lists switch differences under "what to change" (`Joincheck.cs:116-119`), but the host refuses a join only for the game
  release or the mod version (`Session.cs:2140-2158`). For a host-rolled switch, a difference means one copy waits for
  dice or answers the other never sends. Example [read]: `storybox` is sent by the host only when the host has it on
  (`GameBridge.Storybox.cs:143`), and a joined copy with it on drops the box after 120 s without running either branch
  (`Storybox.cs:14-17,31`). The generated `features.md` also claims "join is refused when they differ"
  (`tools/gen-docs.py:266`). The code does not do that.
- **Why it matters more for 4 players [guess]:** every extra copy brings its own switches.txt and its own way into safe mode
  (`SetAll(false)`, `Session.cs:10930-10941`). So the chance that some copy differs grows with each player. Each
  difference is a silent desync on one copy that looks like a game bug.
- **Suggestion:** make the host's values win for this session. With each Welcome and each change, the host sends its full
  `BothCopies` state. A joined copy sets an override (in memory only, never written to switches.txt) so that
  `FeatureSwitches.On(name)` returns the host's value. The override is lifted on leave. The mod window shows "(set by the
  host)". `Blocked` still wins, and a copy whose hook is blocked reports that back, so the host can switch the part off for
  everyone, or the warning shows as it does today.
- **Benefit:** removes a whole set of configuration mismatches before the four-player test runs.
- **Risk:** medium. It changes switch behaviour on the joined copy, and it has to be tested with three joined copies.
- **Effort:** M.
- **Timing:** before M1 (three players). It is game-free in Session plus a one-line check in `On`.

### 2. The switch list is cut off silently at 400 characters (half that is already used)

- **Found [read]:** the joined copy ignores a `session.switches` message whose list is longer than 400 characters, with no
  log line (`Session.cs:3225`). `JoinCheck.Decode` drops any Hello join-fact value over 400 characters
  (`Joincheck.cs:53`). The names of the 20 `.MustMatch()` switches already come to 203 characters [ran: concatenated from
  the constants]. Open PRs add more must-match switches (#698 "scenesets MustMatch", and others such as `dispelhost`,
  `dungeonkeep` and `attackwait` [guess: from their titles]). Past 400, the check turns into "no difference" without a
  word.
- **Suggestion (small PR, safe now):**
  - `src/Session.cs:3225`: change `theirs.Length > 400` to `theirs.Length > 4000`.
  - `src/Joincheck.cs:53`: change `v.Length > 400` to `v.Length > 4000`.
  - Add a check in `tests/LoopbackTest.cs` `RunBothSwitches()` (near line 2650):
    `Check(string.Join(",", FeatureSwitches.BothCopies).Length < 2000, "bothsw: the list stays well under the 4000 cap")`.
  - Optionally log once when the 4000 cap is hit (in `OnBothSwitches`, before the `return`).

  The Hello's other limits are larger (the message is capped at 1 MB, `Protocol.cs:250`), so nothing else changes.
- **Benefit:** the comparison in item 1 keeps working as switches are added. **Risk:** low. **Effort:** S. **Safe now.**

### 3. Two features use the same message name, `turns.end`, and nothing checks for that

- **Found [read]:** `Hostturns.EndTopic = "turns.end"` (`Hostturns.cs:19`, host to joined copy, "the session ends, the
  next save is the hand-over") and `TurnsEndTopic = "turns.end"` (`GameBridge.Turns.cs:64`, joined copy to host, "my
  character ended its turn", sent at `:319`). Today they do not clash, for three reasons:
  - Session consumes the host-to-client one before the game layer sees it (`Session.cs:2510`).
  - The client-to-host one goes past Session's host chain (`Session.cs:2290-2313`).
  - `OnTurnsMessage` swallows every `turns.*` topic, including ones it does not know (`GameBridge.Turns.cs:483` ...
    final `return true` at about `:529`).

  It is still a trap. If the host ever sends the turn-based `turns.end` to joined copies (for example to relay a player's
  end of turn to the others, which four players make likely), each of them would run `OnTurnEnd` and announce "the host
  is ending the session" (`Session.cs:6884-6891`). Wiring check 4 makes sure every topic that is sent has a handler
  (`tests/WiringTest.cs:283-400`), but not that a topic is declared only once.
- **Suggestion (small PR, safe now):**
  - In `src/Hostturns.cs:19,21`, rename the topics to `"hostturns.end"` and `"hostturns.kept"`. The host refuses a
    different mod version unless the owner allows it (`Session.cs:3093-3126`), so the rename needs no protocol bump.
    `HostturnsTest` and the scenarios refer to the constants. Grep `tests/scenarios` for the literal before changing it.
  - In `tests/WiringTest.cs`, add a check 4b: build `Consts(all)` (`:295`) with the file of each const, and fail when two
    const names in different files whose names end in `Topic` have the same value. Name both places, the way check 4
    reports.
  - Optionally, in `GameBridge.Turns.cs:483`, have `OnTurnsMessage` return `false` for a `turns.*` topic it does not know,
    so that `Session.NoteUnknownTopic` logs it (`GameBridge.cs:1938`).
- **Benefit:** no cross-feature misrouting when topics are added for 3-4 players. **Risk:** low. **Effort:** S.
  **Safe now.**

### 4. `storybox` is not marked "must match" although it needs both copies

- **Found [read]:** in the switch descriptions, several `O` switches say they need both copies but have no `.MustMatch()`:
  `HostLists` (`Session.cs:10768`), `ScriptRolls` (`:10769`), `ScriptUnits` (`:10775`), `StoryBox` (`:10788`), `HoldSlow`
  (`:10789`) and `DialogDecide` (`:10793`). For `StoryBox`, item 1 shows the joined copy loses the branch. `ScriptRolls`
  and `DialogDecide` fall back to their own roll (the descriptions say so), so a difference there degrades but does not
  hang. Two `F` switches say "the same on every copy" (`OwnerAway`, `:10688`) or depend on another switch on both copies
  (`MenuPause`, `:10697`), but `RunBothSwitches` requires every must-match switch to be an opt-in
  (`tests/LoopbackTest.cs:2644`), so they cannot be marked without a test change.
- **Suggestion (small PR, safe now):**
  - In `src/Session.cs:10788`, append `.MustMatch()` to the `O(StoryBox, ...)` entry, before the `,` that ends it.
  - Add `"storybox"` to `bothKnown` in `tests/LoopbackTest.cs:2643`.
  - Check `HostLists` and `ScriptUnits` the same way (does the joined copy wait for the host, `GameBridge.Hostlist.cs:30`
    and `GameBridge.Scriptunits.cs:58,127`?) before marking them. Leave `ScriptRolls` and `DialogDecide`, which fall back.

  The mark only adds a warning, so nothing in play changes until item 1 exists.
- **Overlap:** #698 marks `scenesets` the same way. It does not touch these entries.
- **Benefit:** the comparison covers a switch whose mismatch loses a story branch. **Risk:** low. **Effort:** S.
  **Safe now.**

### 5. If one `Install*Hooks` method fails as a whole, its feature stays on with no hooks

- **Found [read]:** `Safely` (`Main.cs:1019-1028`) catches an exception from a whole install method. That happens when
  the method cannot be compiled because a game type it names is missing; `Hook()` already catches everything inside
  itself (`Main.cs:1031-1060`). `Safely` logs and counts the failure but blocks no switch. In contrast, a single hook
  failing inside `Hook()` blocks its owner (`GameBridge.Hookcheck.cs:148-159`). So the switch stays on, the feature's
  message handlers and ticks still run, and for a must-match switch the copy tells the others it is on
  (`BothCopiesState` only checks `On`, `Session.cs:10848-10852`). The hook-list check usually blocks the owner first
  (`GameBridge.Hookcheck.cs:98`). It cannot when the list failed to load or has the wrong format (`:81-86`), and then every
  owner is unblocked [read: `HookcheckRules.Failed` reports no `FeaturesOff`, guess from its use].
- **Suggestion:** when `Safely` catches, block the owner of that install. The cheapest mapping needs no edits to the 60
  `Safely` lines: take the part name from `"Install<Part>Hooks"`, look up `HookOwners.FileDefaults` for
  `"GameBridge.<Part>.cs"` (`Hookcheck.cs:670-682`) or an `OwnerPart` whose `From` names that file, and call
  `FeatureSwitches.Block(owner, "install failed: " + ex.Message)` unless the owner is `core`.
- **Benefit:** a feature is never half on after a game update. **Risk:** low (it only switches off what lost its hooks).
  **Effort:** S. **Safe now.** It touches `Main.cs` in one place, away from the lines feature PRs edit.

### 6. A tick that throws keeps throwing every frame, with no brake

- **Found [read]:** about 60 feature ticks in `GameBridge.Tick` are each wrapped as
  `try { XTick(...) } catch (Exception ex) { Once(key, ...) }` (`GameBridge.cs:233-330`). `Once` logs only the first time
  (`GameBridge.cs:94`). A tick that throws on every frame (a null after a game update, a bad state after a load) keeps
  throwing, about 60 times a second, for the rest of the session. It never blocks its switch, and it costs an exception
  throw each frame [guess: exceptions are expensive on Mono]. A brake already exists for loops of automatic actions
  (`GuardBook`, `Session.cs:12056-12342`) but not for exceptions.
- **Suggestion:** count failures per tick key (the `TsX` index already names each one, `GameBridge.Framecost.cs:75`).
  After N failures in a window (for example 30 in 10 s), block the tick's owner switch for the run with
  `FeatureSwitches.Block` (the same path as hookcheck), log once, and stop calling it. A tick with no owner switch (core)
  only gets its rate limited. This fits naturally into the Cadence lanes (`docs/design/efficiency.md` §4 C). Do it there,
  or as a 20-line helper `RunTick(int ts, string owner, Action a)` used by new ticks first.
- **Benefit:** stability. One broken feature turns itself off instead of costing frame time for the rest of the session.
- **Risk:** low to medium (it must never block a core tick). **Effort:** M. **Timing:** safe now as a helper. Do the full
  migration with efficiency stage 4.

### 7. `Session.cs` at 12k lines: the cheapest safe split is to move the other classes out of the file

- **Found [read]:**
  - `Session` is already `partial` (`Session.cs:234`, `Autobackupsession.cs:16`).
  - The file is already split into seven `namespace KingmakerCoop { }` blocks (`Session.cs:7, 9076, 9214, 9907, 10016,
    11058, 12042`). Everything from line 9076 to the end (about 3,270 lines: `HeldParts`, `RttMeter`, the clock classes,
    `DlcRules`, `CoopSaveWait`, `CoopSaveRules`, `StoredZip`, `LogBundle`, `PortraitRules`, `Bulk`, `SessionPhase` with
    `PhaseRules` and `PhaseMachine`, `FeatureInfo`, `HoldSlow`, `AutoPauseNotes`, `FeatureSwitches`, the Precheck
    classes and `GuardBook`/`Guard`) is separate classes that do not need to live in this file.
  - Session.cs is the file most often changed together with others (477 of 924 commits), and the `FeatureSwitches` list
    (`:10658-10821`) is the line range every feature PR edits.
- **Cheapest safe step (one PR, pure move, no code change):**
  1. Move `Session.cs:10408-11056` (`FeatureSwitches`) to `src/FeatureSwitches.cs`, and `:10016-10407` (phases,
     `FeatureInfo`, `HoldSlow`, `AutoPauseNotes`) to `src/Phases.cs`. Copy the five `using` lines from `Session.cs:1-5`
     into each new file.
  2. Move `:11058-12041` to `src/Precheck.cs` and `:12042-end` to `src/Guard.cs`. Optionally move `:9076-10015` to
     `src/SessionHelpers.cs`.
  3. Change `tools/gen-docs.py:244` to read `src/FeatureSwitches.cs`. Add `src/FeatureSwitches.cs` to the full-run list
     in `tools/test-quiet.sh:24`. Fix `CONTEXT.md:32-33,45` (the line range 9546-10130 is already out of date).
  4. Grep `tests/` for `"src/Session.cs"`. Seven suites and `WiringTest.cs:703` read the file's text, but they look for
     text inside the `Session` class (`DecisionsTest.cs:293`, `HostaskTest.cs:137,151`, `MercaskTest.cs:195`,
     `PartyxpTest.cs:82`, `SaveasksTest.cs:63`, `StoryfixTest.cs:223`, `SyncbuttonTest.cs:61`), so they should be
     unaffected. Run the whole suite to confirm.

  New game-free `src/*.cs` files are built without editing any list (`tools/test-files.sh:25-29`). None needs its own
  test file.
- **Next step (after 4-player is stable):** split the `Session` class by its existing `// ----` sections into
  `Session.<Part>.cs` partials, the way GameBridge is split. Good candidates by size: save handoff and parts
  (`:1322-2073`), the join and lobby rules (`:3068-3332`, `:6307-6720`), host turns (`:6721-7000`), recovery and catch-up
  (`:7366-8475`). Those source-reading tests then have to read every `Session*.cs` file.
- **Benefit:** fewer conflicts between parallel PRs, and faster orientation (CONTEXT.md already tells sessions to use the
  outline tool because of the size).
- **Risk:** low for behaviour. The real cost is conflicts with the ~35 open PRs: almost all of them edit the switch list,
  so do the move right after a merge wave, when few PRs are open.
- **Effort:** S (step 1), M (next step). **Timing:** step 1 is safe now, between merge waves. The class split comes after
  4-player is stable.

### 8. Three central lists every feature edits: the message chain, the tick chain and the hook installs

- **Found [read]:**
  - `GameBridge.OnGameMessage` is a chain of about 60 `if (topic == ...)` and `if (XMessage(...)) return;` lines
    (`GameBridge.cs:1856-1940`).
  - `Session.HostReceive` and `ClientReceive` hold chains of about 20 topic tests each (`Session.cs:2290-2313`,
    `:2497-2520`).
  - `GameBridge.Tick` calls about 60 ticks by hand (`GameBridge.cs:233-330`).
  - `Main.Load` lists about 60 `Safely("InstallXHooks", ...)` lines (`Main.cs:835-899`).
  - The patch methods all live in one non-partial `static class Hooks` in `Main.cs` (`:2016` to the end).

  A new feature therefore edits the same lines in four central places. The hook-owner registry already solved this for
  ownership (`OwnerPart`, `Hookcheck.cs:557-593`). The prefix handlers also depend on order, because an earlier prefix
  family swallows its whole namespace (item 3).
- **Suggestion:** use the same pattern as `OwnerPart`. Each feature declares a part in its own file:
  `static readonly BridgePart PitPart = new BridgePart(FeatureSwitches.PitHost).Topics("pit.").Tick(b => b.PitTick).Install(InstallPitHooks);`.
  Then:
  - A static constructor collects the parts in name order, as `HookOwners` does.
  - The dispatcher looks the topic up in one table, by exact name first and then the longest prefix. It refuses duplicates
    (item 3), skips a handler whose switch is blocked, and logs topics nobody handles.
  - `Tick` and `Load` loop over the parts in a fixed order.

  Make `Hooks` partial so patch methods can sit beside their part. That is a rule change for `src/Main.cs`, so it needs
  the owner's OK (AGENTS.md "Rules specific to this repository").

  Watch the coretypes rule: no field or uncaptured lambda of GameBridge, Main or Hooks may name a feature-only game type
  (`tools/coretypes/CoreTypes.cs`). Delegates that take `GameBridge` and touch only its methods are fine. Check with the
  coretypes tool.
- **Overlap:** S3's verb registry (`src/Verbs.cs`) covers request topics only. Efficiency §4 C covers ticks but not the
  message chain. This item would host both.
- **Benefit:** parallel PRs stop conflicting on four central lists, order bugs between handlers go away, and every
  feature gets one switch gate. **Risk:** medium: tick order and message order can matter today. Keep the current order
  as the registration order in the first PR. **Effort:** L.
- **Timing:** after 4-player is stable. Its main payoff is for many parallel PRs, not for play.

### 9. What each message name means is kept in five separate lists

- **Found [read]:** details about one topic live in different places:
  - `Verbs._all`: who the request is about (`Verbs.cs:31-43`).
  - `HeldGameTopics` and `HeldLatest`: held while the host saves (`Session.cs:4282-4294`).
  - Session's topic constants (`Session.cs:3186, 3109, 7379` and others).
  - `WiringChecks.RuntimeTopics` (`tests/WiringTest.cs:286-291`).
  - The send direction lives nowhere. Each handler checks `Session.Mode` itself
    (`GameBridge.cs:1858-1914`: `if (Session.Mode == SessionMode.Host) ...`).
- **Suggestion:** one game-free table, `src/Topics.cs`, with one entry per topic: name, direction (host to joined, joined
  to host, both), owner switch, verb field, held/area-bound, and request-wait. Verbs, HeldGameTopics and the wiring check
  read from it. Session drops a message that arrives in the wrong direction before it reaches the game layer. With up to
  three joined copies, a buggy or old copy cannot then make the host run a handler meant for its joined copies [guess:
  handlers check the mode today, so this is defence in depth]. The table is also the place to put the duplicate check
  from item 3.
- **Benefit:** one place to review the protocol, plus checks for direction and duplicates. **Risk:** low (game-free and
  tested). **Effort:** M. **Timing:** safe now, as a table plus tests. Move the existing lists onto it one at a time.

### 10. Switches are global to the process, so tests never run a host and a joined copy with different switches

- **Found [read]:** `FeatureSwitches` is a static class (`Session.cs:10408`), and `On()` reads a single
  `_byName` (`:10825, 10883`). The test sessions run in one process. The only thing per session is the reported state
  (`Session.BothSwitchesState`, "tests give each session its own", `Session.cs:3187-3188`). Behaviour for "host on,
  joined off" therefore cannot be tested without the game, and every suite runs at the defaults. The fuzzer does not vary
  switches (`docs/fuzz.md`, no mention). With 153 switches, all 59 "never run in the game yet" switches on by default
  (owner's call, `Session.cs:10832`), and safe mode as the only other preset, the combinations that ship are mostly
  unseen.
- **Suggestion:**
  - (a) Give `Session` an `ISwitches` it reads through, defaulting to the static facade. The game layer keeps the static
    class. Tests can then give host and joined copies different sets, and the cases in item 1 become testable.
  - (b) Add a fuzzer or soak mode that draws a random subset of the non-must-match switches per seed (must-match ones
    the same on all copies) and records the subset in the seed line.
  - (c) Add a "switch smoke" tier that runs the Loopback flows once with each switch off in turn (153 runs, seconds each
    [guess]).
- **Benefit:** finds interactions between switches before game runs do. **Risk:** low (tests only, plus a seam).
  **Effort:** M. **Timing:** (b) and (c) are safe now. (a) goes with item 1.

### 11. Suites leave switches and static state behind for later suites

- **Found [read]:** `Suites.RunAll` runs every suite in one process, one after another, with no reset between them
  (`tests/LoopbackTest.cs:910-918`). Switches are put back to their defaults only in one place (`:3013`) and in about 3
  suites (`grep -rn 'ResetToDefaults()' tests` gives 3). About 40 test files call `FeatureSwitches.Set` or `SetAll`. Other
  shared static state is not reset either: `Guard.Book` (`Session.cs:12338`), `PhaseMachine.FirstProblems` and
  `SeenChanges` (`:10191-10193`), `FeatureSwitches.Changed` subscribers (`Blackbox.cs:155`), and blocks
  (`FeatureSwitches.Block`). A suite that switches something off and then fails or forgets changes the results of later
  suites, and a run of a few suites (`COOP_TEST_ONLY`) can differ from the whole run.
- **Suggestion (small PR, safe now):** in `tests/LoopbackTest.cs` `RunAll()`, before
  `bad += (int)RunOf(t).Invoke(null, null);` (`:917`), add:
  `FeatureSwitches.FilePath = null; FeatureSwitches.ClearBlocks(); FeatureSwitches.ResetToDefaults();`. After the call,
  print an `info [suites] <name> left switches changed: ...` line when `FeatureSwitches.Summary()` differs from what it was
  before. The first PR should only report this (info, not FAIL), so a suite that currently depends on its neighbour shows
  up without breaking the whole run. Run the whole suite. The count of checks must not change.
- **Benefit:** a partial run means the same as the whole run, and hidden coupling between suites shows up. **Risk:** low.
  **Effort:** S. **Safe now.**

### 12. The generated switch list leaves out the two `D` switches and wrongly says joins are refused

- **Found [ran + read]:** the regular expression in `tools/gen-docs.py` matches only `F(` and `O(` entries:
  `r"^\s+([FO])\(..."`. So `D(StateHash, ...)` (`Session.cs:10755`) and `D(LoadProbe, ...)` (`:10800`) are missing from
  `docs/generated/features.md`. I ran `python3 tools/gen-docs.py`: the file has 151 switch rows, the code has 153, and
  there is no `statehash` or `loadprobe` row. The same header says "join is refused when they differ" (`gen-docs.py:266`),
  which is wrong (item 1). Also, `Session.cs:10999-11000` has two `<summary>` blocks on `ResetToDefaults`; the first
  belongs to `Load` at `:11007`. And `CONTEXT.md:32` gives an old line range for the switches.
- **Suggestion (small PR, safe now, docs and tooling only):**
  - `tools/gen-docs.py`: change the entry regex to `([FOD])`. Set `optin = kind in "OD"` and add a "default" column
    (`"off"` for `D`, `"on"` otherwise). Replace "(join is refused when they differ)" with "(compared at join and while
    playing; a difference is warned about, not refused)".
  - `src/Session.cs:10999`: move the `Load` summary line down to above `public static string Load` (`:11007`).
  - `CONTEXT.md:32`: say "the `FeatureSwitches` class in `src/Session.cs` (`python3 tools/outline.py src/Session.cs
    FeatureSwitches`)" instead of a line range.
- **Benefit:** the switch list the owner reads is complete and correct. **Risk:** none for the mod. **Effort:** S.
  **Safe now.**

### 13. Dependencies between switches are written only in the descriptions

- **Found [read]:** some switches only work when another one is on, and the code does not know this:
  - `OwnerAway` needs "Show the other copies' windows" (`Session.cs:10688`).
  - `MenuPause` needs it too (`:10697`).
  - `ClogQuiet` needs the host's combat log.
  - `MapPawn` needs world-map notices.
  - `SaveWorkerSwitch` only acts with `SaveParts` on (`:10798`).

  The mod window, `features.md` and the must-match comparison cannot tell the player that a switch is on but has no
  effect.
- **Suggestion:** add `.Needs(FeatureSwitches.X)` on each entry. Add a test that every dependency names a known switch
  and that there are no cycles. Show "(no effect: needs X)" in the mod window and in `Summary()`. Do not change `On()` at
  first: it only reports. Changing `On()` comes later, if wanted.
- **Benefit:** fewer "switched on but nothing happens" reports from playtests. **Risk:** low. **Effort:** S.
  **Timing:** safe now.

### 14. Switch count: retire the "off" paths that are proven, and group the report-only switches

- **Found [read]:** there are 153 switches. 16 are report-only diagnostics:
  - `OrderOrigin`, `Autonomy`, `FrameCost`, `WhoPaused`, `CastCheck`, `CombatCheck`, `SaveAsks`, `Recording`
  - `StateHash`, `InfluenceCheck`, `RomanceCheck`, `NpcCheck`, `ZoneCheck`, `DialogHist`, `SyncPanel`, `Rng`

  I found no switch without a call site [ran: grep of each constant outside the list; the least used, for example
  `CatchUp` `Session.cs:8048`, `PauseLoad` `:5814`, `QuietSample` `:8685` and `LoadScale` `:7281`, each have one]. Every
  switch keeps an "off: as before" code path alive. Few of those are exercised (item 10), and each one is a branch that
  can rot.
- **Suggestion:**
  - (a) Set a retirement rule. When a switch's feature has passed a named in-game scenario on two separate runs and has
    been on for one release, delete its off path. The switch becomes a constant `true` and is then removed, with its
    `KeyOff` entry (`Session.cs:11044-11055`).
  - (b) Put the 16 report-only switches under one "diagnostics" profile, as `docs/design/efficiency.md` §4 G proposes.
    Keep the individual switches for the bot but hide them from players.

  Both shrink the combinations in item 10. Retiring a path must not happen before game runs, so (a) is after 4-player.
  (b) is safe now.
- **Benefit:** fewer combinations, less dead code, a shorter mod window. **Risk:** low for (b), medium for (a).
  **Effort:** S (b), M ongoing (a).

### 15. Threads and global state: sound as built; two things to keep that way

- **Found [read]:**
  - Network threads only fill `ConcurrentQueue`s that the main thread drains (`Transport.cs:104-124`, `P2PTransport.cs:105,
    211`).
  - The save worker's rule says jobs take their inputs when they start and touch neither the session nor the game
    (`Saveworker.cs:7-9`). It is one thread with ordered jobs and a lock (`:56-111`).
  - The encode buffers are `[ThreadStatic]` (`Protocol.cs:283-285`), and so is the decode string pool (`:741`).
  - Log bundles and log pruning run on the ThreadPool through `LogScrub`, which takes a lock (`GameBridge.Leave.cs:235`,
    `Blackbox.cs:1904-1934`).
  - Startup order is deliberate: switches are read before the hook check, which runs before any hook (`Main.cs:800,
    804, 833-899`).
  - `FeatureSwitches.Changed` subscriptions are guarded against being added twice (`Blackbox.cs:155`,
    `GameBridge.Switches.cs:70`).

  The log-bundle fields that a worker writes are `volatile` (`GameBridge.Leave.cs:153-154`).

  One weak spot: on the joined copy, a new `SaveBegin` while the previous save is still being stored waits for it on the
  main thread with `WaitIdle(120000)` (`Session.cs:2527`, `StoreFlush` `:2733-2738`; `StoreDrop` `:2723-2730`). That is a
  freeze of up to two minutes in the worst case instead of a queue.
- **Suggestion:**
  - Drop the older store instead of waiting. Mark its job `Dropped` (`Saveworker.cs:31-32`) and let the newer save
    replace it, which is what `DropIncomingSave` already does for a transfer. Note that the code comment says the older
    save is "stored (and loaded) first" on purpose, so this is a design question for the owner, not a bug fix.
  - Keep the worker rule enforceable by reviewers: add a `// worker:` comment to each method that runs on a worker.
- **Risk:** low to medium (it changes behaviour when saves arrive close together; test it with `SaveworkerTest`).
  **Effort:** S. **Timing:** after 4-player is stable, unless a game run shows the freeze.

---

## Small PRs that could go in now (summary of the instructions above)

| # | PR | Files | Risk |
|---|---|---|---|
| 2 | Raise the 400-character caps on the switch list to 4000, plus a test that keeps the list well under | `src/Session.cs:3225`, `src/Joincheck.cs:53`, `tests/LoopbackTest.cs` `RunBothSwitches` | low |
| 3 | Rename the host-turns topics to `hostturns.*`, and add a wiring check for duplicate topic values | `src/Hostturns.cs:19,21`, `tests/WiringTest.cs` (new check 4b) | low |
| 4 | Mark `storybox` `.MustMatch()` | `src/Session.cs:10788`, `tests/LoopbackTest.cs:2643` | low |
| 5 | `Safely` blocks the owner of an install that failed | `src/Main.cs:1019-1028` (and a lookup through `HookOwners.FileDefaults`) | low |
| 11 | Reset switches and blocks before each suite, and report leaks | `tests/LoopbackTest.cs:910-918` | low |
| 12 | gen-docs includes the `D` switches; fix the "refused" text, the stray summary and the CONTEXT line range | `tools/gen-docs.py`, `src/Session.cs:10999`, `CONTEXT.md:32` | none |

Items 2, 3, 4 and 12 touch the switch list or nearby lines that most open PRs also edit. Each of them is a one-line
change, so conflicts are trivial, but merge them in one small batch. Every PR needs the whole suite run before it is
committed (AGENTS.md). Item 5 also needs a `tools/build-mcs.sh` and coretypes run on the Mac.

## Overlap with open pull requests (titles only, from the GitHub API)

- #698 marks `scenesets` must-match (same pattern as item 4; no conflict in logic).
- #695 "Four players, P0" and #683 "tables of three or four copies" are where item 1's host-wins switches would get their
  three-copy tests.
- #700 "Group rules for 3-4 players" may add topics. Item 3's duplicate check would then guard it.
- Almost every open feature PR adds to the switch list and the dispatch chains. That is why items 7 and 8 are timed for
  quiet windows.
