# Soak runs (long unattended stress tests)

For the agent driving the two test copies. A soak is a test-bot run that does random **safe** actions for a set
time and writes what happened. Code: `src/Soak.cs` (game-free, tests in `tests/SoakTest.cs`),
`src/Game/GameBridge.Soak.cs` (bot actions), the hook-in lines in `src/TestBot.cs`.

## Rules it keeps

- Nothing happens unless `Mods/KingmakerCoop/autotest/enable.txt` exists **and** `autotest/run.txt` was written less
  than 30 minutes before a copy sees it (the same rule as scenario runs). The run id is `soak-<file time>`, so
  writing run.txt again starts a new soak.
- The host starts from a safe save only (`soak-load`, then `soak-safe`): the newest save whose file name has
  `Coop_soak` (made by hand with a name starting "Coop soak") if this copy has a test save folder (`savefolder.txt`) or
  is at the main menu; otherwise it stays on a game that was loaded from a "Coop soak…" or "Coop sync…" save; otherwise
  the newest co-op save (`Coop_sync`) from the test folder or the menu. A game from any other save is refused:
  the result says why and nothing runs.
- It stops by itself, and writes why, when the game-over screen is up, a conversation stays open (4 s), the party is
  in combat for 5 minutes, the guard trips (on either copy), the client leaves for good, or the host is out of the
  game for a minute.
- Actions (weights in brackets; change with `kind=weight` in the soak line, 0 = never): walks to a random point
  within `radius` m of where each character stood at the start (walk.host 20, walk.client 20), a state check (check 8),
  pause/unpause (pause.host 4, pause.client 4), put one stack of the party's cheapest loose item into the container
  nearest that character on every copy (`fill-container`, since the 2026-12-14 soak found nothing to loot in 418 steps),
  (the fixture's area has no container at all, so since 2026-12-17 the host makes a loot bag at the character, as a dropped item does, and the joined copies get it through the loot sync; they add nothing themselves),
  then open it and take all (loot.host 3, loot.client 5), one plain item (not notable, removable, not gold) into the shared stash and back (stash.host 3,
  stash.client 5), the host's ready save (save 2), a full handoff save (handoff 1), the host's instant rest (rest 2),
  the client leaving and rejoining (rejoin 1), and with `parts` a same-area move to another enter point (parts 3).
  Every fifth action is followed by a state check. The random actions never do (cycle scenarios may, see below): conversation answers, buying or selling, area changes,
  deleting saves, anything without an existing bot action.
- Chaos (optional): `lag-every <min>` switches the simulated network on both copies through `profiles`
  (latency/jitter/loss, default `0/0/0,80/20/1,150/50/5,300/100/10`), first at once; `disconnect-every <min>` closes
  the client's connection without a goodbye, and the session reconnects by itself. The same options may go in
  `autotest/lag.txt` after a `#`, e.g. `0 0 0  # soak: lag-every 20 disconnect-every 45` (the soak line wins).
  With lag-every the soak puts its own simulated network under the sessions it starts; lag.txt is not needed.
  Copies that are still in a session from an earlier run leave it when the soak starts and host or join again, so
  the simulated network is there from minute 0.
- `loadprobe` (2026-12-14): the preamble switches the feature `loadprobe` on on every copy, so the samples carry
  `heap.load_delta_mb` (the settled heap's step per load) and the report its "load probe" line. Each load then costs a
  hitch of up to a second (outside play). Use it when the joined copies' live heap grows: the 2026-12-14 soak's +13 MB/hour
  on every joined copy (30 loads each, the host none and +4.7 MB/hour) points at loads.
- `hostload=<weight>` (2026-12-17, issue #1115; 0 unless given): the host writes a plain manual save of its own
  (`own-save SoakHostLoad`) and loads it (`load-save manual name SoakHostLoad`), through the game's own load path and
  not the join path. With `loadprobe` this is the control for the joined copies' heap per load: if the host's
  `heap.load_delta_mb` also climbs about 1.9 MB per load, the game keeps it; if only the joined copies' does, the
  mod's join path does. `hostload=1` gives about as many host loads as `handoff 1` gives joined-copy loads.
  The game-free side is already measured: `tests/LoadheapTest.cs` (30 host saves of 2 MB received and loaded, about
  0.1 MB kept in all).
- `seed <n>` (default 1): the same seed, the same start save and the same build give the same sequence of picks.
  The game's answers (an empty chest, a refused rest) still differ from run to run, so the steps that follow are the
  same choices, not necessarily the same results.

## Tables of three or four, cycles and timed checks (2026-12-08)

For long runs that look for differences that only show up over hours, on a table of up to four copies
(`docs/test-tables.md`: one shared autotest folder, `table.txt` with `size 4`).

- **Tables.** The soak reads `table.txt` like a scenario run. Its preamble gives party member 0 to C1, 1 to C2 and 2 to
  C3 (the host keeps the rest), so the soak save needs at least as many party members as the table has copies. Each
  random step of a joined copy goes to one of them at random (walks, loot and the stash only to a copy that has a
  character); rejoins and `disconnect-every` drops pick a copy at random; a lag change goes to every copy (`C*`).
  The progress file's samples say `side=client` for C1 and `side=C2`/`side=C3` for the others; the report gives each
  its own lines and flags. A table of two runs exactly as before (the same seed makes the same steps).
- **`cycle a,b,c`** (scenario names, comma separated, no spaces) and **`cycle-every <min>`** (default 8): between the
  random steps the soak runs these scenario files in turn: the first about 3 minutes in, the next `cycle-every`
  minutes after the last one ended. Each run of a cycle has its own label, so a `skip:` answer skips the rest of that
  run only (its `always` lines still run) and the next run of the same file starts afresh; its steps count under
  `cycle.<name>` in the report; `H cleanup` inside it gives characters back to the owners they had when the cycle
  started. A mode check comes before it and a state check after it; switches it changed on the host go back at its
  end. While a cycle runs (and 20 s after), an open conversation or a long fight does not stop the soak.
  A scenario with `# players: 3` or `4` is skipped on a smaller table.
- **`check-every <min>`**: a state check across every copy at least this often (`expect-instep 45`), on top of the one
  after every fifth step. A check that differs is a failed step of kind `check`, with the differing keys in its
  `SOAK-FAIL` line of the progress file.

- **`guard go-on`**: a guard trip is noted (`SOAK-NOTE ... guard`, and a red flag in the report) but does not end the
  soak; the paused action stays paused on that copy. Default `guard stop`, as before. (PC soak 2026-12-08: one
  `pos.glide.stuck` trip on C3 ended a 10-hour run at minute 147.)

The cycle scenarios written for this (all never run in the game; real blueprint and area names from the game's data):

| Scenario | What it does |
|---|---|
| `soak-fight` | six test enemies; C1's character casts Summon Monster I (SummonMonsterISingle), the host's Stinking Cloud, C2's Grease (tables of 3+); summon lists, cloud buffs and living counts compared on every copy |
| `soak-travel` | to the Thorn river bandit camp (ThornRiverCamp_Enter) and back, a joined player's move there |
| `soak-camp` | to the same camp, a night's camp with jobs (as camp-jobs), back |
| `soak-saveload` | a save for everyone, the game's quicksave while C1 moves, then the host loads the newest co-op save and every copy follows |
| `soak-talk` | a table of four: C2 starts a conversation and picks, C1 and C3 suggest (`n-dialog` is the same with C1 starting) |

Existing scenarios that fit a cycle on the Oleg's Trading Post save: `n-dialog`, `n-drop`, `n-standin` (tables of 3+),
`spawn-dialog`, `summon-owner`, `crowd-aoe`, `pit`, `area-follow`, `loot-chest`, `field-camp` (a whole field trip).

The overnight line for a table of four (one line in run.txt; nothing after it is needed):

    soak: 600 seed 11 guard go-on check-every 3 cycle-every 6 cycle soak-fight,n-dialog,soak-travel,soak-saveload,n-drop,soak-talk,soak-camp,summon-owner,n-standin,crowd-aoe lag-every 45 disconnect-every 70

## Random play on the late-chapter fixtures ("fuzz", 2026-12-08)

Scripted scenarios check what someone thought of; random play looks for what nobody did. Two soak options:

- **`fuzz`** adds five kinds to the random menu, each a short scenario file run with the soak's own seeded picks
  (`$who`, `$unit`, ... in the file; `include fuzz-<kind> who=C2 unit=1 ...` in the script, noted as `SOAK-NOTE ... fuzz`):

  | Kind (weight) | File | What one step does |
  |---|---|---|
  | `fight` (3) | `fuzz-fight` | 2-6 test enemies near a random member, one copy's character attacks, 10-40 s of fighting, living counts compared |
  | `talk` (3) | `fuzz-talk` | one copy's character talks to the nearest person with a conversation (the area's real ones), three random answers, cue compared after each |
  | `travel` (2) | `fuzz-travel` | the host takes the party through a random exit of the area (never the world map, `H soak-exit <n>`), every copy follows, a walk there, back home (`goto-area home`, `trip-spot`) |
  | `levelup` (1) | `fuzz-levelup` | a random member gets the experience for its next level (the window is not opened), levels compared |
  | `kingdom` (1) | `fuzz-kingdom` | a backup save, 1-3 kingdom days on the screen, the open event rolled, stats/day/events compared; skipped without a kingdom |

  The weights change like the others (`talk=6`, `kingdom=0`). The answers are real story choices: run `fuzz` on test
  saves only. A conversation or a fight while one of these runs does not stop the soak (they count as cycles).
- **`fixtures a,b,c`** (or `fixture a`): the soak starts from the save `Coop fixture a` (src/Fixture.cs; built by the
  `build-*.txt` recipes, docs/fixtures/BUILDING.md) instead of a `Coop soak` save, and every `fixture-every <min>`
  (default: the minutes shared out) the host loads the next one, every copy follows, and the preamble runs again. A
  missing fixture at the start refuses the soak; a missing one later is a skipped step and play stays where it is.

**Desync reports.** In any soak, a step that compares the copies (`expect-instep`, `expect-same`, `expect-with-host`)
and fails writes `autotest/desync-<soak id>-<n>.txt` (at most 25 a soak): what differed, the plan, seed and fixture to
make the same picks again, and the last 40 steps with their answers. The progress file notes each one.

Lines for the PC (a table of four; nothing of this has run in the game yet):

    soak: 240 seed 21 fuzz guard go-on check-every 3 fixtures irovetti-synth,nyrissa-synth,ravaged-synth,ch3-soul-jars,epilogue,ch1-thornford,varnhold-lot,wildcards-taldor
    soak: 60 seed 22 fuzz fixtures ch3-soul-jars talk=8 fight=1        (one fixture, mostly conversations)

The nightly run (`tools/overnight/overnight.ps1`) runs one after its soak when the config has `fuzzMinutes` (and
`fuzzOptions`, the rest of the line), with its own report.

## Start an 8-hour run on the two test copies

1. Both copies built with this mod version, both at the main menu or in the test save, both with
   `autotest/enable.txt`. Optional, for repeatable nights: in one copy, load the co-op save and save it by hand
   as "Coop soak Oleg" (the file name then contains `Coop_soak`; GUESS: the game names files after the save).
2. Delete any `autotest/lag.txt` you do not want (it slows every later session too).
3. Write `autotest/run.txt` with the soak line **first** (no run id before it: the soak's id is made from the file's
   time; a soak line anywhere else fails as "cannot read script line"). One line is enough; lines after it run first,
   as a normal script:

       soak: 480 seed 1 lag-every 30 disconnect-every 60

4. Leave both copies in the foreground if possible (a background copy runs slowly; it still works, but frame times
   and round trips then measure the background, not the mod).

The copy that hosted last time hosts again. Each copy logs `BOT SOAK minute N of 480: ...` once a minute; the host
appends samples to `autotest/soak-progress-<id>.txt`. While it runs:

    python3 tools/soak-report.py --progress autotest/soak-progress-<id>.txt

To stop early: write a new run.txt (any new id), or delete enable.txt and quit the games (the next start of either
copy then writes the result from the progress file, marked recovered).

## What to read in the morning

    python3 tools/soak-report.py autotest/result-<id>.txt [earlier-result.txt]

It prints the plan, how it ended, steps ok/skipped/failed per kind (skipped = nothing to do there, e.g. no chest left),
per copy: state checks and mismatch rate per half, repairs, resyncs, saves loaded, catch-ups, refusals, glides and
glide teleports, guard trips, problem lines in the Co-op log and Unity exceptions (those from the mod apart), round
trip max/avg, memory (GC, Mono heap, Unity) first/last/max/slope per hour, frame time first/last/worst, then the
problem lines, failed steps and **RED FLAGS**. Exit code 1 when there is a flag. A kind skipped 10 times or more and never done is flagged `SETUP-ERROR <kind>`
(the save or area gives it nothing; the progress file's `first skip of <kind>` note says why). Flags: stopped early, any guard trip,
any exception from the mod, memory up more than 25 % and 100 MB after 30 minutes, mismatch rate in the second half
above 5 % and twice the first half's, frames 1.5 times slower at the end, more than 10 % of steps failed.
Frame times count only frames inside a game; seconds on loading screens are given apart (`loading_s`). With lag-every
the frame flag compares the last samples with the first ones taken under the same simulated network (`frame_ms under
...`); when the start and the end of the soak ran under different networks and too few samples share the last one,
the difference is a note, not a flag: run without lag-every to judge frame times over time.
Since #156 each copy also reports (all from the mod's frame-cost meter and the runtime; none of it has been seen in
the game yet): `mem.gc_floor_mb`, the lowest of the heap readings taken every second in a minute: the collector's
saw-tooth leaves it flat, a leak lifts it, so the slope and the growth flag for the managed heap use it (from 10
minutes of samples on; shorter soaks say "too short to tell"; flag: floor up more than 15 % and 50 MB);
`mem.live_mb` (run D finding, 2026-12-07): the floor was not enough, because a minute with no collection has no reading near
the live set (the joined copy's floor swung 555..1055 MB and its 60 MB/hour slope was the endpoints' luck; the lowest
reading of each 15 minutes rose only about 25 MB/hour, the host's none). `mem.live_mb` is the heap one second after the
latest collection, carried from minute to minute. When it is present the report judges growth on it: the median of
pairwise slopes, and a flag when the lowest reading of the last quarter is more than 15 % and 50 MB above the first
quarter's. The floor stays in the file and the report, unflagged;
`heap.load_delta_mb` / `heap.loads_probed` (switch `loadprobe`, off by default, so put it in `switches.txt` or a scenario's `# features:` for a
soak that should measure loads): a forced collection when each load starts and 8 s after it ends; the report's "load probe" line gives
how far the settled heap moved over all probed loads and per load (each costs a hitch of up to a second). A step near +4 MB at every load of
the joined copy would put the 25 MB/hour on loads; about 0 would not (the log has each load: "heap after a collection, load N");
`mod_ms`, the mod's own cost per frame with the worst frame **in play** (its largest part, and whether the collector
ran while the mod did) apart from the worst frame around loads (a loading screen now or in the last 3 s, or no game);
`collections` (the runtime's count, total and per minute first/last); `alloc_kb` (heap growth while the mod ran, in
frames without a collection); `traffic` (KB sent and received, KB of session recording, log lines); `tables` (entries
in the mod's own tables; since 2026-12-14 also `tables largest`: the four largest tables of the session and of the
bridge in every sample, `mod.table.session.<field>` / `mod.table.bridge.<field>`, with first, last and largest readings). More flags: mod average above 2 ms a frame, a worst in-play mod frame above 100 ms,
collections per minute at the end more than twice the start, tables more than doubled after minute 10.
Since the 2026-12-14 PC soak (24.5 s in "session.messages" on the host, 6-7.6 s on the joined copies, each in another
part, no log back): the worst in-play frame of each minute also carries the part inside its largest part
(`mod.worst_play_sub.<name>`, e.g. `session.messages.game`, `session.digest.read`), when it ended on the wall clock
(`mod.worst_play_utc`), the minute's slowest single message (`mod.msg_slowest_ms`, `mod.msg_slowest.<type_topic>`), the
largest batch of one frame and the frames the message budget cut short, and `mod.play_frames_over_1s`. The report lists
every in-play mod frame of a second or more as `SOAK stall <side> <ms> (<part> > <inside>, slowest message ..., at <min>,
<time>Z)`, and a note when two or more copies stalled within 30 s of each other (copies on one machine: the machine is then
the likelier cause; the flag stays). A PC-queue soak job now brings back the progress file
(`soak-progress-<id>.txt`) and `soak-bring-back.txt`: the copies' slow-message, budget, table-trim and exception lines
(needs `logGlobs` in the runner's config; the file says when it is not set).
A soak the bot refused to start (for example a soak line it could not read) shows its `run <id> refused: <why>`
line and one red flag with the reason, exit code 1. Exit code 2 means the file is not a soak result at all.
Then look at both copies' logs around the times the flags name (`BOT SOAK minute` lines give the clock).

## First check in the game (10 minutes, before any long run)

A. The new bot actions, as a normal script (run.txt):

    soak-check-1
    H soak-safe
    H soak-begin
    C soak-begin
    H assign 0 C
    wait 3
    expect-instep 30
    C soak-walk 0 3 0
    wait 5
    expect-instep 30
    H soak-walk 1 -3 2
    wait 5
    expect-instep 30
    C soak-stash-put
    wait 3
    expect-instep 30
    C soak-stash-take
    wait 3
    expect-instep 30
    H soak-stash-put
    wait 3
    H soak-stash-take
    wait 3
    expect-instep 30
    H soak-end
    C soak-end

   Pass: every step passes. `H soak-safe` names the save the game came from (if it fails with "no load seen", the
   load hook did not catch the load: report it). `H soak-walk 1` needs a second party member.

B. Then the soak itself, 10 minutes with both kinds of chaos:

       soak: 10 seed 1 lag-every 3 disconnect-every 6

   Pass: `result-soak-<time>.txt` says `SOAK end time is up (10 minutes)`, `chaos.lag` and `chaos.drop` have ok > 0
   and failed 0, both copies have samples (host about 11, client about 9), `RED FLAGS (0)` from soak-report.py,
   and `mem.mono_mb` / `mem.unity_mb` lines are there (if `mem.unity_mb` is missing or 0, the game's build does
   not report it; GC and Mono still do).
