# Mutation twins for the game-free code

A **twin** is a deliberately broken copy of one rule, for example "the host runs an order for a character the sender
does not own". The suite must fail when the twin is switched on. A twin that no check notices shows a rule the
tests do not guard: either a test is added that catches it, or the reason it is not a real gap is written down.
(The idea and its rules come from the co-op playbook, `playbook/fake-world-testing.md`, section "Mutation twins".)

## Writing a twin

Twins live in the code they break, inside `#if COOP_MUT` blocks. `COOP_MUT` is defined only by the runner below,
so the game build, the stub build and the normal test command compile none of it: the shipped DLL holds neither
the broken variants nor their names, costs nothing, and the coretypes check never sees them. `Mut.On("name")` is
true only in the run where the environment variable `COOP_MUT` is exactly that name (`tools/mutants/Mut.cs`, which
only the twin build compiles).

Three shapes cover almost everything:

```csharp
// A. Leave out one statement (a guard, a call, an assignment). The "if" takes the next statement as its body.
#if COOP_MUT
            if (!Mut.On("held_replay_twice"))
#endif
            _heldWhileSaving.Clear();

// A, with a condition: leave out a guard only where the twin applies (here the owner test, not the null test).
#if COOP_MUT
                    if (!(Mut.On("host_order_owner") && m.Command != null && !m.Command.HostDecided))
#endif
                    if (m.Command == null || m.Command.HostDecided || OwnerOf(m.Command.UnitId) != player.Id)
                    { ... refuse ... }

// B. Change a value.
            bool mine = OwnerOf(unitId) == player.Id;
#if COOP_MUT
            if (Mut.On("host_order_owner")) mine = true;
#endif

// C. Swap a whole block for a broken one.
#if COOP_MUT
            if (Mut.On("pause_owner_ignored")) { ApplyPause(m.Paused); return; }
#endif
```

Rules:

- Leave the original lines as they are and put the twin in lines of its own (merges stay simple, and the line a
  reader sees is the line that ships).
- Shape A on an `if` that has an `else` changes which `if` the `else` belongs to: use shape B or C there.
- Names: lower case with underscores, about the rule and not the line (`refusal_not_sent`, not `session_2904`).
  One name per twin, used once. A twin breaks one rule, and the rule must be one that matters to players.
- The twin must compile with every other twin (they are all in one build). Breakage that cannot sit behind an `if`
  (another type, a removed member) goes in an `#if MUT_<name>` block instead; the runner builds those one at a time
  and reports `broke-the-build` when they do not compile.
- Never call `Mut.On` outside `#if COOP_MUT`: the normal build would not compile (the runner checks this first).
- Twins go in the game-free files only (`src/*.cs` and `src/Net/` that the test command builds), never in
  `src/Game/` or `src/Main.cs`.

## Running

```
COOP_TEST_PORT_OFFSET=<your offset> tools/mutants/run.sh                      # every twin, whole suite
COOP_TEST_PORT_OFFSET=<your offset> tools/mutants/run.sh --scan "src/Session.cs src/Net/*.cs" --report /tmp/t.md
tools/mutants/run.sh --list                                                   # the twins it finds
COOP_TEST_PORT_OFFSET=<your offset> tools/mutants/run.sh --suites FeedbackTest host_order_owner   # a quick try
```

What it does, in order:

1. Reads the test build's file list from `tools/test-files.sh` (so the twin build always matches the real suite) and checks
   that the normal build, without `COOP_MUT`, still compiles.
2. Builds the suite once with `-d:COOP_MUT` plus `tools/mutants/Mut.cs` and `tools/mutants/Suites.cs` (an entry point
   that runs the whole suite exactly as `test.exe` does, or with `--suites` only the named suite classes).
3. Runs it with no twin. Every check must pass (0 failed), or nothing else is judged.
4. Runs it once per twin with `COOP_MUT=<name>`, each in its own temp folder, and reports:

| Result | Meaning |
|---|---|
| `caught` | some check printed `FAIL` (the run is stopped there unless `--full`), or the run crashed, or it hung past the time limit (3 x the run with no twin, `--timeout` to change). The first failing check is shown. |
| `MISSED` | every check passed with the twin on. Add or strengthen a test (tests only) until it is caught, or explain why it is not a real gap. |
| `broke-the-build` | an `#if MUT_<name>` twin did not compile. |

The last line says `ALL CAUGHT` only when no twin was missed; the exit code is 0 then, 1 when a twin was missed or the
run with no twin failed, 2 when the setup is broken (no test command, a build that fails).

Options: `--scan "<files>"` (where to look for twins; default every `src/` file of the test command), `--suites A,B`
(only these suite classes, the run with no twin included: for quick tries; take the final table from a whole-suite
run), `--full` (do not stop at the first FAIL), `--timeout <s>`, `--offsets a,b` (several twins at once, one per port
offset: only offsets nobody else on the machine uses; the run with no twin is made on every one of them and must pass
on each, because a port some other program already listens on fails a few checks on that offset only and would make
every twin there look caught), `--report <file>` (the table as Markdown), `--keep` (keep the
builds and one log per twin). A whole-suite run takes as long as the suite for the run with no twin and for every
MISSED twin; a caught twin usually stops within seconds or minutes, depending on where its check sits.
