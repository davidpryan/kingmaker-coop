# Scenario preflight

Every line of every scenario through the mod's **real** bot handlers (`GameBridge.BotAction`), compiled against the
real game dlls, with **no game running**. About 3 seconds for all 513 scenarios in a cloud session.

```
tools/preflight/run.sh /mnt/project-files/gamelibs                    all of tests/scenarios (cloud session)
tools/preflight/run.sh /mnt/project-files/gamelibs --changed          only scenarios changed since origin/main
tools/preflight/run.sh <Managed> tests/scenarios/backup-restore.txt  one file (PC: the copies' Managed folder)
tools/preflight/run.sh <Managed> --map                                also: which GameBridge method takes each verb
tools/preflight/run.sh --selftest                                     the line reader and the sorting, no game files
```

Exit 0 and `0 finding(s): ok`, or exit 1 with one line per finding:
`backup-restore:16: [usage] H clock-ahead 3600 -> fail: usage clock-ahead <1-3000 seconds>`.

## How it works

`run.sh` builds the mod with `tools/build-mcs.sh` when `bin/mcs/KingmakerCoop.dll` is older than `src/`, copies the
dlls to a temporary folder and rewrites two methods in those copies (`Stub.cs`, Mono.Cecil): `Kingmaker.Game`'s static
constructor does nothing and `Game.Instance` is null; `GameBridge.InGame` says yes. `Runner.cs` then hands each step
(`Lines.cs` reads `always`, `retry N`, `H`/`C`/`C1-3`/`C*`, `{var}`, `may-cancel` as `src/TestBot.cs` does) to
`BotAction` with a host session for `H` lines and a joined one for `C` lines:

- the handler answers before it touches the game: its answer is sorted (`PreflightLines.Finding`). A finding is an
  answer that is wrong in every save: the verb's own grammar (`usage`), a word it does not know or an unknown action
  (`words`), a step for the wrong side (`side`). State answers ("nothing was spawned", "not in a game", the
  backup-save guard) are not findings;
- the handler touches the game: it throws, and the line counted as "reached the game" (its words got past whatever
  the handler checks first). Nothing more is said about it.

So a finding is a line that would FAIL on the PC whatever the fixture; no finding does not mean a line passes.

## What it catches, measured

- Main at 2026-12-09 21:00 (9b326b9, the full suite's build), against today's handlers: `backup-restore`
  (`clock-ahead 3600`, limit 3000) and `deadline-rest` (`objective-deadline 7200`, limit 3600, two lines). Both were
  FAILs of the 8 h run, both setup faults. Main now: 0 findings. No false finding in seven earlier states of
  `tests/scenarios` (2026-12-03 to now).
- Coverage: 2203 of 8782 steps (25 %) are answered without the game; the rest reach the game before their words are
  checked. The biggest blocker is `BotUnit` (120 verbs look up a party member first); `BotLocal` (256 verbs) was the
  biggest and now reads `Game.Instance.Player` only when there is one (`src/Game/GameBridge.Local.cs`, no change in a game).
  A handler that checks its words before it looks at the game is checked here for free.

## Not covered

Names that depend on the save (a party member, an NPC in the area, a kingdom that exists, the fixture's DLC): see
`docs/fast-verification.md`, item 5 (fixture manifests). Game-file names (blueprints, cutscenes) were checked against
the blueprint dump once: no scenario names one that does not exist, so that check was not kept.
