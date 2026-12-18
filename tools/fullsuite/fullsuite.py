# The full in-game suite on the Windows test PC: every scenario on origin/main, in chunks on test pairs, the table
# scenarios on copies a-d. A chunk that hangs or crashes loses only the scenario it was in; the rest run again.
#
# Usage (from the PC, Windows Python):  python tools/fullsuite/fullsuite.py <dll> [--plan] [--full]
# Fast runs are the default (owner, 2026-12-09): the stable tier below is on unless --full or KC_TIER=full is given.
# Run --full before each release and about weekly.
# Environment:
#   KC_ROOT     the repository checkout on the PC (default: two folders above this file)
#   KC_LOCAL    the private folder with the copies, logs and fixtures (default: <KC_ROOT>/local)
#   KC_MAX_COPIES  most game copies running at once (default 4, the owner's cap of 2026-12-09): two pairs, or the
#               table of up to four alone. 6 lets pair 3 run beside the table.
#   KC_PAIRS    pairs that take pair chunks, e.g. "1,2,3" (default "1,2"); pairs 1 and 2 also make the table a-d,
#               so with pair 3 beside them the tables run first on them; at a cap of 4 they run after the pairs (KC_TABLES_LAST)
#   KC_OUT, KC_ONLY, KC_PREFIX   output folder name under KC_LOCAL, a comma list of scenarios, run-id prefix
#   KC_CHUNK    scenarios per pair chunk (default 8)
#   KC_REF      the ref whose scenario files are planned (default origin/main), e.g. origin/<branch> for a job that tests
#               a PR's DLL with that branch's scenarios; such a run leaves the pass history and tested-ref.txt alone
#   KC_TABLE    3 or 4: run every selected scenario (KC_ONLY) as a table of that size; for both sizes run twice with
#               two KC_OUT folders
#   KC_PRELUDE  script lines, ";" between them, put before every chunk (e.g. "feature srwait on"); such a run leaves
#               the pass history alone
#   KC_PREFLIGHT  "on" (the default since 2026-12-10): before any copy starts, tools/preflight/run.sh --static (and the
#               full preflight when KC_MANAGED names the game's Managed folder) runs through bash and mono when the PC
#               has them; a scenario with a finding is left out with the finding as its reason (it would FAIL in any
#               save). With KC_DATA (the game data dumps) tools/datacheck runs too. "off" skips it. Without bash or mono it says so and goes on.
#   --rerun-failed [<done.tsv>]  run only what failed, hung or gave no steps in the last run (default <OUT>/done.tsv),
#               each scenario in a chunk of its own after its fixture (cascades from a neighbour do not repeat), into
#               <KC_OUT>-rerun; minutes, not hours, to check a fix
#   KC_BUILD    fixture builds (2026-12-15, pcqueue kind "fixtures"): a comma list of build-<x> recipes or fixture tags, plus any
#               other scenario names. Each build runs alone on the first pair, in the order their own fixtures need (a recipe
#               whose "# fixture: <tag>" header names a tag another recipe saves runs after it; a missing one is built first),
#               then the save the host copy wrote is audited (tools/fixtures/audit.py) and, when good, put into
#               <KC_LOCAL>/fixtures/built (the older save of that tag moves to fixtures/replaced/<run>/), where every copy's
#               fixture loader gets it at its next chunk. Then check-<tag> of each built fixture and the other names run as
#               usual. Only test copies' save folders and <KC_LOCAL>/fixtures are touched. See build_plan().
#   KC_TIER     "stable" (the default): scenarios with a clean pass history run only in turn (tier rules: stable_plan());
#               KC_STABLE_RUNS (default 1, owner 2026-12-10: a scenario that passed last round is not rerun) clean
#               passes make a scenario stable, KC_STABLE_EVERY (default 5) spreads the stable ones over that many runs,
#               KC_STABLE_DAYS (default 7) brings back one whose last result is older; one a change touches runs too.
#               History: <KC_LOCAL>/test-history.tsv (--seed-history
#               fills it from the autotest folders' result files). "full" (or --full) runs every scenario.
#   KC_PAIR_FIRST  1 (default): in a non-full run a table port (x-4, x-3) waits while its pair version x runs in the
#               same run (pair_first(); owner 2026-12-13: most real bugs show with two players). 0 runs both.
#   KC_TABLES_LAST  1 (default): when no pair can run beside the table (cap 4), the pair chunks run first and the tables
#               after them, so pair results come back first. 0: tables first (the order before 2026-12-13).
#
# Results: <KC_LOCAL>/<KC_OUT>/ (done.tsv, summary.md, times.tsv, one .out per chunk). times.tsv keeps each scenario's
# seconds (the result files' SCENARIOTIME lines) for the next run's longest-first order. Design notes and the
# measurements behind each choice: README.md beside this file.
import collections
import os
import queue
import re
import subprocess
import sys
import threading

HERE = os.path.dirname(os.path.abspath(__file__))
R = os.environ.get('KC_ROOT', os.path.normpath(os.path.join(HERE, '..', '..'))).replace('\\', '/')
L = os.environ.get('KC_LOCAL', R + '/local').replace('\\', '/')
OUT = L + '/' + os.environ.get('KC_OUT', 'fullsuite')
ONLY = [x for x in os.environ.get('KC_ONLY', '').split(',') if x]
PREFIX = os.environ.get('KC_PREFIX', 'full')
PAIRS = [int(x) for x in os.environ.get('KC_PAIRS', '1,2').split(',') if x.strip()]
MAX_COPIES = int(os.environ.get('KC_MAX_COPIES', '4'))
CHUNK = int(os.environ.get('KC_CHUNK', '8'))
REF = os.environ.get('KC_REF', 'origin/main')   # another ref (a PR's branch) for a job that tests that branch's DLL
TABLE = int(os.environ.get('KC_TABLE', '0') or 0)   # every selected scenario as a table of this size (3 or 4)
# Settings guard (owner, 2026-12-10; q886: a tb-* scenario left turn-based combat on in the copy's own settings file and every later
# fight on it ran turn-based). Every chunk starts with the guard's reset, and every scenario boundary has one: what differs from the
# copy's baseline (autotest/settings-baseline.txt, else the game's defaults) is set back, read again, and a value that does not take
# FAILs with its name. The answer "settings drift reset: ..." names what the scenario before left changed (triage reads it).
OPTION_RESET = ['H settings-guard reset', 'C* settings-guard reset']
PRELUDE = [x.strip() for x in os.environ.get('KC_PRELUDE', '').split(';') if x.strip()]   # lines put before each chunk's script
STABLE_RUNS = int(os.environ.get('KC_STABLE_RUNS', '1'))    # clean passes in a row that leave a scenario out (owner, 2026-12-10: 1)
STABLE_EVERY = int(os.environ.get('KC_STABLE_EVERY', '5'))  # a passed scenario comes back at least every this many runs
STABLE_DAYS = int(os.environ.get('KC_STABLE_DAYS', '7'))    # ... and when its last result is older than this (drift guard)
PAIR_FIRST = os.environ.get('KC_PAIR_FIRST', '1') != '0'   # a table port waits while its pair version runs (owner, 2026-12-13)
TABLES_LAST = os.environ.get('KC_TABLES_LAST', '1') != '0'   # with no pair beside the table: pair chunks first, tables after
BUILD = [x.strip() for x in os.environ.get('KC_BUILD', '').split(',') if x.strip()]
MAIN_RUN = REF == 'origin/main' and not PRELUDE     # only plain runs of main go into the pass history and tested-ref.txt

LAST = ('epilogue-end', 'dungeon-run-end', 'kingdom-gameover', 'party-wipe')
LONG = ('kingdom-long', 'kingdom-weeks', 'save-stress', 'crowd-100')
DEFAULT_SECONDS = 100     # a scenario with no time yet (the 2026-12-09 run: 1334 chunk-minutes for 423 scenarios)
CHUNK_OVERHEAD = 90       # boot, the 20 s pause, the first fixture load and the shutdown of one chunk (2026-12-09 logs)


# ------------------------------------------------------------------ planning (no game, no PC: --selftest runs these)

def soak_picks(text):
    """The soak's placeholders ($who, $unit, $a1 ...) in a scenario's steps: only the soak fills them in (src/Soak.cs)."""
    return sorted(set(re.findall(r'\$[a-z][a-z0-9]*', '\n'.join(l for l in text.splitlines() if not l.lstrip().startswith('#')))))


def classify(name, text, tags):
    """(skip reason or None, fixture tag or None, table size) of one scenario file."""
    head = '\n'.join(l for l in text.splitlines() if l.startswith('#'))
    body = '\n'.join(l for l in text.splitlines() if not l.startswith('#'))
    if name.startswith('field-'):
        return 'needs a field trip set up first', None, 2
    if name.startswith('soak-') or name.startswith('fuzz-'):
        return 'run by the soak, not the suite', None, 2
    if name.startswith('steam-'):
        return 'needs Steam with a second account', None, 2
    if re.search(r'^# *accounts: *2', head, re.M):   # PC run 2026-12-16 hollow68 host-turns: "the host and P... share one account"
        return 'needs two Steam accounts (who controls whom is kept per account; the PC copies share one)', None, 2
    m = re.search(r'^# *by-hand: *(.+)$', head, re.M)   # PC job 2026-12-16-hollow-rerun host-turns-swap: needs the other copy to host
    if m:
        return 'run by hand: ' + m.group(1).strip(), None, 2
    if re.search(r'Needs: ONE copy', head):   # scene-tour: a dump tool for one copy, hours long (q886: the host was "out" 300 s)
        return 'needs one copy and hours (a dump tool, run by hand)', None, 2
    if re.search(r'Run it ALONE', head):   # negl-freeze-*: bisect runs that may freeze the host for good (2026-12-10)
        return 'a bisect run, by hand and alone (it may freeze the host)', None, 2
    if re.search(r'fixture-load \S+', body):
        tag = None
    else:
        found = sorted((head.find(x), -len(x), x) for x in tags
                       if x != 'party' and re.search(r'(?<![a-z0-9-])' + re.escape(x) + r'(?![a-z0-9]|-[a-z])', head))
        tag = found[0][2] if found else 'ch1-olegs'
        if not found and 'ch7-house' in head:
            return 'needs fixture ch7-house, which does not build yet', None, 2
    m = re.search(r'table of (\d)', head)
    size = int(m.group(1)) if m and re.search(r'^C[23] ', body, re.M) else 2
    p = re.search(r'^# *players: *(\d)', head, re.M)   # the bot skips a scenario on a table smaller than "# players: N"
    if p:
        size = max(size, int(p.group(1)))
    return None, tag, min(size, 4)


# Scenarios that take the party to another area ('H goto-area <place>', not 'list' or 'home'): the next scenario of the chunk
# gets its fixture loaded again, even with the same tag. Nightly 2026-12-13 q70d844631013: lostlarn-illusion went to
# LostlarnKeep and left the party there; motion (fixture ch1-olegs, not reloaded) found 46 hostiles at its first step.
TRAVEL = set()


def travels(text):
    """True when a scenario's own steps move the host's party to another area (an included scenario is not followed)."""
    for line in text.splitlines():
        w = line.split()
        if w[:1] == ['always']:
            w = w[1:]
        if w[:1] == ['retry'] and len(w) > 2:
            w = w[2:]
        if len(w) > 2 and w[0] == 'H' and w[1] == 'goto-area' and w[2] not in ('list', 'home'):
            return True
    return False


LAG = {}   # scenario -> its lag.txt line (lag_of); filled by main(). Such a scenario runs alone, with lag.txt written


def lag_of(text):
    """The lag.txt line a scenario's header asks for ("BEFORE writing run.txt, put a file autotest/lag.txt on both copies
    containing:   400 150 10 256"), or None. The q886 rerun ran lag-heavy and lag-moderate in a normal chunk, without
    lag.txt, so they tested nothing under lag and were listed as "no steps" (their steps count under the included ones)."""
    m = re.search(r'^#.*lag\.txt on (?:(?:both|every) cop(?:y|ies)|the HOST copy) containing:\s+(\S.*?)\s*$', text, re.M)
    if not m:
        return None
    return m.group(1).strip().strip('"')


def chunks(items, size_of=CHUNK):
    """Cut sorted (name, tag, size) items into chunks. One chunk may hold several fixtures (script() loads each where
    it changes): every chunk boots its copies, and the run of 2026-12-09 had 33 one-scenario chunks, each paying ~1.5
    min of boot and shutdown, because a new fixture used to start a new chunk. LAST and LONG scenarios run alone."""
    cur = []
    for it in items:
        alone = it[0] in LAST or it[0] in LONG or it[0] in LAG
        if cur and (alone or len(cur) >= size_of or it[2] != cur[-1][2]):
            yield cur
            cur = []
        cur.append(it)
        if alone:
            yield cur
            cur = []
    if cur:
        yield cur


LIST_SHAPE = re.compile(r'^\s*[a-z0-9-]+(\s*,\s*[a-z0-9-]+)*\s*$')


def script_problem(text):
    """Why a chunk's script would be misread by onepair.ps1/tablerun.ps1 and the bot, or None. The ps1 files take a
    script without a line break as a scenario list ("scenarios: <text>"): q886x030's script was the one line
    "include dungeon-run-end" (its fixture comes from its own header, so no fixture-load line), and the bot looked for a
    scenario named "include". script() now always ends with a line break, the ps1 files take only a bare name list as a
    list, and this check runs on every script before it is written and in --plan."""
    if '\n' not in text and not LIST_SHAPE.match(text):
        return 'one line that is not a name list: the runner would send it as "scenarios: %s"' % text.strip()[:60]
    for line in text.splitlines():
        m = re.match(r'^\s*include\s+(\S+)\s*(\S.*)?$', line)
        if m and m.group(2):
            return 'include takes one scenario name: %r' % line.strip()
    return None


def script(chunk, prelude=(), guard=False):
    lines = list(prelude)
    for i, (n, tag, _) in enumerate(chunk):
        prev = chunk[i - 1][1] if i else None
        if i:
            if guard: lines += OPTION_RESET   # what the scenario before changed in the options (see OPTION_RESET)
            lines.append('H unpause')   # a scenario that ends paused (sr-wait) must not stall the next; harmless when not paused
        if tag and (i == 0 or tag != prev or (tag == 'ch1-olegs' and i % 4 == 0) or chunk[i - 1][0] in TRAVEL):
            lines += ['H fixture-load ' + tag, 'wait 60']   # the bot ends this wait once every copy is in step (QuickSettle)
            # q886: the fixture against src/FixtureManifest.cs; when it is wrong the scenarios of this chunk fail at once, naming it
            lines.append('retry 30 H fixture-verify ' + tag)
        lines.append('include ' + n)
    return '\n'.join(lines) + '\n'   # never one line: the ps1 files would read it as a scenario list (q886x030)


PAIR_COPIES = {1: 'ab', 2: 'cd', 3: 'ef'}


def win(path):
    """A path as Windows writes it (backslashes, no trailing one): the ps1 files compare it with Process.Path."""
    return path.replace('/', '\\').rstrip('\\')


def chunk_exes(local, pair=None, size=4):
    """The game exes one chunk starts: its pair's two copies, or copies a.. of a table of `size`."""
    names = PAIR_COPIES[pair] if pair else 'abcd'[:size]
    return [win(local) + '\\kc-test-%s\\Kingmaker.exe' % n for n in names]


def save_recordings(exes, dest, since):
    """Copies each copy's session recordings (Mods/KingmakerCoop/logs/recordings/rec-*.bbx, thread "blackbox") written
    since `since` (epoch seconds) into dest/<copy>/, so that a failing chunk keeps what the copies sent and received:
    tools/replay replays them against changed session code in the cloud, without the game (docs/fast-verification.md).
    The copies keep only their newest few recordings, so a later chunk would push these out. Returns the count."""
    import shutil
    n = 0
    for exe in exes:
        game = os.path.dirname(exe.replace('\\', '/'))
        folder = game + '/Mods/KingmakerCoop/logs/recordings'
        if not os.path.isdir(folder):
            continue
        for f in sorted(os.listdir(folder)):
            path = folder + '/' + f
            if f.startswith('rec-') and f.endswith('.bbx') and os.path.getmtime(path) >= since:
                to = dest + '/' + os.path.basename(game)
                os.makedirs(to, exist_ok=True)
                shutil.copy2(path, to + '/' + f)
                n += 1
    return n


def stop_cmd(exes):
    """PowerShell that stops every game process started from one of `exes` (a chunk's leftovers), path compared in full."""
    return ("$want = @(%s) | ForEach-Object { [IO.Path]::GetFullPath($_) }; "
            "Get-Process Kingmaker -ErrorAction SilentlyContinue | Where-Object { $_.Path -and ($want -contains [IO.Path]::GetFullPath($_.Path)) } | "
            "ForEach-Object { 'stopped leftover ' + $_.Path; Stop-Process -Id $_.Id -Force }") % ', '.join("'%s'" % e for e in exes)


def workers(pairs, max_copies, table=4):
    """(pairs that run beside the table, pairs that run after it) within max_copies game copies at once. The table
    uses copies a-d (pairs 1 and 2); another pair may run beside it only when the cap leaves room for it."""
    usable = pairs[:max(1, max_copies // 2)]
    extras = [p for p in usable if p not in (1, 2)]
    beside = extras if table + 2 * len(extras) <= max_copies else []
    return beside, [p for p in usable if p not in beside]


def estimate(chunk, times):
    return CHUNK_OVERHEAD + sum(times.get(n, DEFAULT_SECONDS) for n, _, _ in chunk)


def longest_first(chunk_list, times):
    """Longest-processing-time-first: the long chunks start while every pair is free, so the run does not end with one
    pair finishing a 40-minute chunk while the others sit idle."""
    return sorted(chunk_list, key=lambda c: -estimate(c, times))


WORST = {}   # scenario -> its worst-case seconds (worst_seconds); filled by main(), read by time_limit()


def worst_seconds(text, read=lambda name: '', _seen=()):
    """Seconds a scenario takes when every wait runs out: its waits, each retry's whole window, each expect-instep
    limit, half a second per other step, and the same for every scenario it includes (read(name) gives that text).
    A FAILing scenario usually spends its retries in full, so a chunk limit below this kills a chunk that is only
    failing slowly, and the runner then blames a hang (budget check, 2026-12-10, after the hangs thread's PR 899)."""
    def num(x, d=0.0):
        try:
            return float(x)
        except ValueError:
            return d
    t = 0.0
    for line in text.splitlines():
        w = line.split()
        if w and w[0] == 'always':
            w = w[1:]
        if not w or w[0].startswith('#'):
            continue
        if w[0] == 'wait' and len(w) > 1:
            t += num(w[1])
        elif w[0] == 'retry' and len(w) > 1:
            t += num(w[1])
        elif w[0] == 'expect-instep':
            t += num(w[1], 20) if len(w) > 1 else 20
        elif w[0] == 'include' and len(w) > 1 and w[1] not in _seen:
            t += worst_seconds(read(w[1]) or '', read, _seen + (w[1],))
        else:
            t += 0.5
    return t


def time_limit(chunk, times):
    """Minutes before the runner gives up on a chunk. The watchdog (onepair.ps1/tablerun.ps1) ends a frozen or
    abandoned chunk much sooner; this is the ceiling for a chunk that keeps logging but never finishes. It covers at
    least the chunk's slowest scenario failing in full (WORST) beside the others' known times (at most 90 min)."""
    if chunk[0][0] in LONG:
        return 90
    if chunk[0][0] in LAG:
        return 40   # several scenarios under a slow link
    known = sum(times.get(n, DEFAULT_SECONDS) for n, _, _ in chunk)
    limit = max(12 + 5 * len(chunk), int(known * 2 / 60) + 10)
    worst = [(WORST[n], n) for n, _, _ in chunk if n in WORST]
    if worst:
        w, slow = max(worst)
        need = int((w + known - times.get(slow, DEFAULT_SECONDS)) / 60) + 5
        limit = max(limit, min(90, need))
    return limit


def budget(names, read, times):
    """Scenarios whose worst case is longer than the limit they would get alone without WORST (the old rule): the ones
    whose failing run could be cut off and blamed as a hang. [(minutes worst, minutes limit, name)], longest first."""
    out = []
    for n in names:
        w = worst_seconds(read(n) or '', read)
        old = max(17, int(times.get(n, DEFAULT_SECONDS) * 2 / 60) + 10)
        if w / 60 > old:
            out.append((w / 60, old, n))
    return sorted(out, reverse=True)


STEP = re.compile(r'(?:BOT )?(PASS|FAIL|SKIP) step \d+ \[([a-z0-9-]+):\d+\]')


def blame(chunk, result_text, host_log_text):
    """What a chunk's run says about each scenario: {name: Counter of PASS/FAIL/SKIP}, whether the run finished, and
    the scenario it stopped in (None when finished). Without a result file (the host's game froze or was killed) the
    host's own log has the steps and the 'BOT scenario <name>' lines: on 2026-12-09 reload-state froze the host five
    times and each time the chunk's first scenario was blamed instead, because only the result file was read."""
    steps = collections.defaultdict(collections.Counter)
    finished = bool(re.match(r'\S*run \S+ finished', result_text.lstrip('﻿')))
    text = result_text if result_text.strip() else host_log_text
    current = None
    names = {c[0] for c in chunk}
    for line in text.splitlines():
        m = STEP.search(line)
        if m:
            steps[m.group(2)][m.group(1)] += 1
            continue
        m = re.search(r'BOT scenario ([a-z0-9-]+)\s*$', line)
        if m and m.group(1) in names:
            current = m.group(1)
    if len(chunk) == 1:
        own = chunk[0][0]
        for n in [k for k in steps if k not in (own, 'main')]:
            steps[own].update(steps.pop(n))
    if finished:
        return steps, True, None
    if current is None:
        seen = [c[0] for c in chunk if c[0] in steps]
        current = seen[-1] if seen else chunk[0][0]
    return steps, False, current


def stuck_state(result_text, scenario):
    """The state of the scenario a run stopped in. HUNG-OR-CRASHED when nothing says why (no result file, or the stall
    watch wrote it for a frozen game). FAIL when the host's bot ended the run itself with a failure in that scenario
    ("run x stopped early" and a FAIL step of it, e.g. "the client left before step 62"): q940g001's host-stall was
    listed as a hang and sorted as a host freeze, though the host's game ran on and its bot gave the reason."""
    text = (result_text or '').lstrip('\ufeff')
    if not re.match(r'\S*run \S+ stopped early', text):
        return 'HUNG-OR-CRASHED'
    fails = [l for l in text.splitlines() if (lambda m: m and m.group(1) == 'FAIL' and m.group(2) == scenario)(STEP.search(l))]
    if not fails or any("the host's game froze" in l for l in fails):
        return 'HUNG-OR-CRASHED'
    return 'FAIL'


def read_times(path):
    times = {}
    if os.path.exists(path):
        for line in open(path, encoding='utf-8'):
            p = line.rstrip('\n').split('\t')
            if len(p) == 2 and p[1].isdigit():
                times[p[0]] = int(p[1])
    return times


def scenario_times(result_text):
    return {m.group(1): int(m.group(2)) for m in re.finditer(r'^SCENARIOTIME ([a-z0-9-]+): (\d+) s', result_text, re.M)}


# ------------------------------------------------------------------ selective runs (test impact analysis)

# A change to one of these can touch any scenario: the selection runs everything.
CORE = ('src/Session.cs', 'src/TestBot.cs', 'src/Main.cs', 'src/Game/GameBridge.cs', 'src/Protocol.cs', 'Info.json',
        'tools/build-mcs.sh', 'src/Net/', 'src/Hookcheck.cs')
# Never changes what a scenario does in the game.
INERT = ('docs/', 'hooks/', 'tests/', 'tools/', '.github/', 'README', 'CONTEXT.md', 'AGENTS.md', 'CLAUDE.md', 'NOTES.md',
         'PROGRESS.md', 'HANDOFF.md', 'local/')
# Always run with a selection: joining, the hook check, a save carried across, a table of three.
SMOKE = ('precheck', 'hookcheck', 'save-load-cross', 'n-join')


def scenario_keys(text):
    """Feature switches and threads a scenario names (# features: a, b), and the bot verbs it uses."""
    feats = set()
    for m in re.finditer(r'^#\s*features:\s*(.*)$', text, re.M | re.I):
        feats |= {x.strip().split()[0].lower() for x in re.split(r'[,;]', m.group(1)) if x.strip()}
    verbs = set()
    for line in text.splitlines():
        w = line.split()
        if w and w[0] == 'always':
            w = w[1:]
        if w and w[0] == 'retry' and len(w) > 2:
            w = w[2:]
        if len(w) > 1 and re.match(r'^(H|C\d?|C\*)$', w[0]):
            verbs.add(w[1])
    includes = set(re.findall(r'^\s*include\s+([a-z0-9-]+)', text, re.M))
    return feats, verbs, includes


def file_keys(path, text, switch_names):
    """What a changed source file stands for: the switches and threads it names, its own name, the bot verbs it
    handles (w[0] == "verb")."""
    stem = os.path.basename(path)[:-3]
    if stem.startswith('GameBridge.'):
        stem = stem[len('GameBridge.'):]
    keys = {stem.lower()}
    keys |= {x for x in re.findall(r'switch(?:es)?\s+"([a-z0-9]+)"', text) if x in switch_names}
    keys |= {x.lower() for x in re.findall(r'[Tt]hread "([a-z0-9-]+)"', text)}
    verbs = set(re.findall(r'w\[0\] == "([a-z0-9-]+)"', text))
    return keys, verbs


def affected(changed, scenarios, read, switch_names):
    """Scenarios to run for files changed since the last full run: (names or None for all, reasons).
    changed: repository paths; scenarios: {name: text}; read(path) -> text of a changed source file."""
    keys = {n: scenario_keys(t) for n, t in scenarios.items()}
    chosen, why = set(), []
    for path in changed:
        if path.startswith('tests/scenarios/') and path.endswith('.txt'):
            n = os.path.basename(path)[:-4]
            hit = {n} | {m for m, k in keys.items() if n in k[2]}
            chosen |= hit & set(scenarios)
            why.append('%s: the scenario itself%s' % (path, ' and %d that include it' % (len(hit) - 1) if len(hit) > 1 else ''))
            continue
        if any(path == c or (c.endswith('/') and path.startswith(c)) for c in CORE):
            return None, ['%s is core: every scenario' % path]
        if any(path.startswith(i) for i in INERT) or not path.endswith('.cs'):
            continue
        fk, fv = file_keys(path, read(path), switch_names)
        hit = {n for n, (feats, verbs, _) in keys.items()
               if feats & fk or n in fk or any(n.startswith(k + '-') for k in fk) or verbs & fv}
        if not hit:
            return None, ['%s maps to no scenario (keys %s): every scenario' % (path, ', '.join(sorted(fk)))]
        chosen |= hit
        why.append('%s: %d scenario(s) by %s' % (path, len(hit), ', '.join(sorted(fk))))
    return sorted(chosen | (set(SMOKE) & set(scenarios))), why


# ------------------------------------------------------------------ stable tier (owner's ask, 2026-12-09)

HISTORY = L + '/test-history.tsv'   # when, ref, scenario, state, run id; one line per scenario per run


def read_history(path=HISTORY):
    hist = collections.defaultdict(list)
    if os.path.exists(path):
        for line in open(path, encoding='utf-8'):
            p = line.rstrip('\n').split('\t')
            if len(p) >= 4:
                hist[p[2]].append((p[0], p[3]))
    for v in hist.values():
        v.sort()
    return hist


# A skip that says the scenario never got to start (owner, 2026-12-10: the 80-scenario rerun counted timed-buff-clock, turns, twins-switch and
# ch1-fort-checks as passed with 2-5 passed steps and 19-44 skipped ones: "the client's copy was not in the mode this scenario starts in").
# A fixture save that is not in the copy's save folder (PC job 2026-12-16-hollow68 ch1-envoy-choice: "no save named 'Coop fixture ch1-envoy'",
# 3 passed and 55 skipped steps, counted as a hollow PASS): the scenario never got to its own steps either.
NOT_STARTED = re.compile(r"was not in the mode this scenario starts in|cannot start: the|not in the host.s mode|scenario .* cannot start|no save named 'Coop fixture ")


def scenario_state(s, first_skip=''):
    """The state of one scenario from its step counts s = {'PASS','FAIL','SKIP'} (None: no step at all) and its first SKIP line:
    PASS only when it started and ran its steps; NOT-RUN when it never got to start (the mode skip) though a step or two passed."""
    if not s:
        return 'NO-STEPS'
    if s['FAIL']:
        return 'FAIL'
    if NOT_STARTED.search(first_skip or ''):
        return 'NOT-RUN'
    return 'PASS' if s['PASS'] else 'SKIPPED'


def clean_state(state, counts):
    """PASS only for a pass with no skipped step: a scenario that skips steps has not shown what it checks."""
    if state != 'PASS':
        return state
    m = re.match(r'(\d+)/(\d+)/(\d+)', counts or '')
    return 'PASS' if m and m.group(3) == '0' else 'PASS-SKIPS'


def pair_first(pairs, tables):
    """{table scenario: reason} for the table ports (`x-4`, `x-3`) whose pair version `x` runs in the same run
    (owner's ask, 2026-12-13: most real bugs show up with two players, and a table holds all four copies). The table waits
    until the pair passes; it keeps its failing history, so the next run after that picks it up. --full or KC_TIER=full
    (a job's --force) runs both; KC_PAIR_FIRST=0 turns the rule off."""
    names = {p[0] for p in pairs}
    out = {}
    for t in tables:
        twin = re.sub(r'-[34]$', '', t[0])
        if twin != t[0] and twin in names:
            out[t[0]] = 'pair first: %s runs in this run; the table follows once it passes (KC_PAIR_FIRST=0 or --full runs both)' % twin
    return out


def stable_plan(names, hist, runs=1, every=5, touched=None, max_days=None, now=None):
    """(scenarios to leave out of this run, the stable set). A scenario is stable when its last `runs` results are all
    a clean PASS (owner, 2026-12-10: one is enough, "don't rerun ones that pass in the previous round"). A failure, skip,
    hang or no-steps result makes it unstable at once, so it runs every time again until it passes. Each run still takes
    the 1/every of the stable ones that ran longest ago (so each runs at least every `every` runs, 5 by default). Drift
    guards: every stable scenario that `touched` names (the change selection since the last full run; a core-file change
    selects no extra ones, the rotation covers it) runs, and so does one whose last result is older than `max_days`.
    New scenarios have no history and always run."""
    import datetime
    stable = [n for n in names if len(hist.get(n, [])) >= runs and all(s == 'PASS' for _, s in hist[n][-runs:])]
    if not stable:
        return set(), set()
    oldest = sorted(stable, key=lambda n: (hist[n][-1][0], n))
    take = set(oldest[:-(-len(oldest) // max(1, every))])
    take |= set(touched or ()) & set(stable)
    if max_days:
        cut = ((now or datetime.datetime.now()) - datetime.timedelta(days=max_days)).strftime('%Y-%m-%dT%H:%M:%S')
        take |= {n for n in stable if hist[n][-1][0] < cut}
    return set(stable) - take, set(stable)


def seed_history(local=L, path=HISTORY):
    """Fill test-history.tsv from the result files already in <local>/autotest*/ (SCENARIO lines, file times)."""
    import datetime
    rows = []
    for d in sorted(os.listdir(local)):
        if not d.startswith('autotest') or not os.path.isdir(os.path.join(local, d)):
            continue
        for f in sorted(os.listdir(os.path.join(local, d))):
            if not (f.startswith('result-') and f.endswith('.txt')) or f.startswith(('result-soak-', 'result-fx')):
                continue
            full = os.path.join(local, d, f)
            when = datetime.datetime.fromtimestamp(os.path.getmtime(full)).strftime('%Y-%m-%dT%H:%M:%S')
            text = open(full, encoding='utf-8', errors='replace').read()
            for m in re.finditer(r'^SCENARIO ([a-z0-9-]+): (\d+) passed, (\d+) failed(?:, (\d+) skipped)?', text, re.M):
                n, p, fl, sk = m.group(1), int(m.group(2)), int(m.group(3)), int(m.group(4) or 0)
                if n == 'main':
                    continue
                state = 'FAIL' if fl else ('PASS' if p and not sk else ('PASS-SKIPS' if p else 'SKIPPED'))
                rows.append((when, '?', n, state, f[len('result-'):-4]))
    with open(path, 'w', encoding='utf-8') as out:
        out.write(''.join('\t'.join(r) + '\n' for r in sorted(rows)))
    return len(rows)


# ------------------------------------------------------------------ fixture builds (KC_BUILD, pcqueue kind "fixtures")
# PC job 2026-12-15-build-fixtures ran 0 scenarios: "--kind scenarios --scenarios build-dungeon-stage,..." was cut by the
# "build-" filter of main(), which keeps recipes out of normal runs. docs/fixtures/BUILDING.md: run build-<tag> once on the
# host test copy, then check-<tag> with all copies joined; build-ch4-rage starts from build-ch4's ch4-synth.
BY_HAND = {'ch1-olegs': 'it saves the early save as the base of every other build: by hand', 'prologue': 'it needs the NEW GAME save loaded by hand first'}


def fixture_file_tag(filename):
    """The tag of a fixture save file name ("Manual_12_Coop_fixture_ch4_rage.zks" -> "ch4-rage"), or None."""
    m = re.match(r'^Manual_\d+_Coop_fixture_(.+)\.zks$', filename)
    return m.group(1).replace('_', '-') if m else None


def build_saves(text):
    """The tags a recipe writes ('H fixture-save <tag>' steps, comments left out)."""
    return sorted({m.group(1) for m in re.finditer(r'^(?:always\s+)?(?:retry\s+\d+\s+)?H\s+fixture-save\s+([a-z0-9-]+)\s*$', text, re.M)})


def build_base(text):
    """The fixture a recipe starts from: its '# fixture: <tag>' header line, else ch1-olegs (the early save, as classify())."""
    m = re.search(r'^#\s*fixture:\s*([a-z0-9-]+)', text, re.M)
    return m.group(1) if m else 'ch1-olegs'


def build_plan(wanted, names, read, have):
    """(builds in order as [(recipe, base tag, saved tag)], other scenario names, {name: why left out}).
    wanted: build-<x> names, fixture tags or other scenario names; names: every scenario; read(name) its text; have: the tags
    in fixtures/built. A recipe runs after the recipe that saves its base when that one runs too, and a missing base is built
    first (once). check-<tag> of each build is added to the others."""
    makers, base, saves = {}, {}, {}
    for n in names:
        if n.startswith('build-'):
            t = read(n)
            sv = build_saves(t)
            if sv:
                saves[n], base[n] = sv[0], build_base(t)
                for tag in sv:
                    makers.setdefault(tag, n)
    order, others, why = [], [], {}

    def add(n, chain):
        if n in order or n in why:
            return n in order
        if n in chain:
            why[n] = 'build loop: ' + ' -> '.join(chain + [n]); return False
        if saves[n] in BY_HAND:
            why[n] = 'not built unattended: ' + BY_HAND[saves[n]]; return False
        b = base[n]
        if b not in have or any(makers.get(b) == x for x in wanted_builds):
            if b in makers and makers[b] != n:
                if not add(makers[b], chain + [n]):
                    if b not in have:
                        why[n] = 'its base fixture %s cannot be built (%s)' % (b, why.get(makers[b], '?')); return False
            elif b not in have:
                why[n] = 'its base fixture %s is not in fixtures/built and no recipe saves it' % b; return False
        order.append(n)
        return True

    wanted_builds = []
    for w in wanted:
        if w in saves:
            wanted_builds.append(w)
        elif w in makers:
            wanted_builds.append(makers[w])
        elif w.startswith('build-'):
            why[w] = 'no such recipe, or it saves no fixture' if w not in names else 'it saves no fixture (no H fixture-save step)'
        elif w in names:
            others.append(w)
        else:
            why[w] = 'no scenario or fixture tag of that name'
    for w in wanted_builds:
        add(w, [])
    for n in order:
        c = 'check-' + saves[n]
        if c in names and c not in others:
            others.append(c)
    return [(n, base[n], saves[n]) for n in order], others, why


def new_fixture_save(folders, tag, since):
    """The newest save of `tag` written at or after `since` (epoch seconds) in the given save folders, or None."""
    best = None
    for d in folders:
        if not os.path.isdir(d):
            continue
        for f in os.listdir(d):
            p = os.path.join(d, f)
            if fixture_file_tag(f) == tag and os.path.getmtime(p) >= since and (best is None or os.path.getmtime(p) > os.path.getmtime(best)):
                best = p
    return best


def install_fixture(path, tag, local, run, audit=None):
    """Audits a freshly built save on its own, then puts it into <local>/fixtures/built; an older save of the same tag moves to
    <local>/fixtures/replaced/<run>/ (never deleted). Returns (ok, text). A bad save is kept in fixtures/incoming/<run>/ only."""
    import shutil
    inc = os.path.join(local, 'fixtures', 'incoming', run)
    os.makedirs(inc, exist_ok=True)
    staged = os.path.join(inc, os.path.basename(path))
    shutil.copy2(path, staged)
    bad = (audit or fixture_gate)(inc)
    if tag in bad:
        return False, bad[tag] + ' (kept in %s; fixtures/built not changed)' % inc
    built = os.path.join(local, 'fixtures', 'built')
    os.makedirs(built, exist_ok=True)
    moved = []
    for f in os.listdir(built):
        if fixture_file_tag(f) == tag:
            rep = os.path.join(local, 'fixtures', 'replaced', run)
            os.makedirs(rep, exist_ok=True)
            shutil.move(os.path.join(built, f), os.path.join(rep, f))
            moved.append(f)
    shutil.move(staged, os.path.join(built, os.path.basename(path)))
    return True, 'fixture %s installed: %s%s' % (tag, os.path.basename(path), ('; replaced ' + ', '.join(moved)) if moved else '')


def selftest():
    bad = []

    def check(ok, what):
        print(('ok   ' if ok else 'FAIL ') + what)
        if not ok:
            bad.append(what)

    items = [('a', 'ch1-olegs', 2), ('b', 'ch1-olegs', 2), ('c', 'ch2-kingdom', 2), ('kingdom-long', 'ch1-olegs', 2), ('d', 'x', 2)]
    cs = list(chunks(items))
    check([[i[0] for i in c] for c in cs] == [['a', 'b', 'c'], ['kingdom-long'], ['d']], 'chunks: fixtures share a chunk, LONG runs alone')
    check(script(cs[0]).splitlines() == ['H fixture-load ch1-olegs', 'wait 60', 'retry 30 H fixture-verify ch1-olegs', 'include a', 'H unpause', 'include b',
                                         'H unpause', 'H fixture-load ch2-kingdom', 'wait 60', 'retry 30 H fixture-verify ch2-kingdom', 'include c'], 'script: a fixture load where the tag changes, verified against the manifest')
    order = longest_first([[('s', 't', 2)], [('l', 't', 2), ('m', 't', 2)]], {'s': 900, 'l': 60, 'm': 60})
    check(order[0][0][0] == 's', 'longest first by known times')
    host = 'BOT scenario rejoin-dialogue\nBOT PASS step 3 [rejoin-dialogue:1]: x\nBOT scenario reload-state\nBOT PASS step 9 [reload-state:4]: H negl-apply\n'
    chunk = [('rejoin-dialogue', 't', 2), ('reload-state', 't', 2), ('reload-toggle', 't', 2)]
    steps, fin, stuck = blame(chunk, '', host)
    check(not fin and stuck == 'reload-state' and steps['rejoin-dialogue']['PASS'] == 1, 'blame: no result file, the host log names the scenario that hung')
    steps, fin, stuck = blame(chunk, 'run x finished: 2 passed\nPASS step 1 [rejoin-dialogue:0]: y\n', host)
    check(fin and stuck is None and steps['rejoin-dialogue']['PASS'] == 1, 'blame: a finished result file wins')
    steps, fin, stuck = blame(chunk, '', '')
    check(not fin and stuck == 'rejoin-dialogue', 'blame: nothing at all blames the first scenario')
    stopped = 'run q940g001 stopped early: 43 passed, 1 failed\nPASS step 61 [host-stall:11]: H stall 40 -> ok\nFAIL step 62 [host-stall:12]: the client left before step 62\n'
    check(stuck_state(stopped, 'host-stall') == 'FAIL', 'stuck: a run the host\'s bot stopped with a failure in that scenario is a FAIL, not a hang (q940g001)')
    check(stuck_state('', 'host-stall') == 'HUNG-OR-CRASHED' and stuck_state(stopped, 'guard-detect') == 'HUNG-OR-CRASHED',
          'stuck: no result file, or no failure of that scenario, stays a hang')
    check(stuck_state('run fz1 stopped early: 1 passed, 1 failed\nFAIL step 2 [reload-state:-1]: the host\'s game froze: no frame for 301 s\n', 'reload-state') == 'HUNG-OR-CRASHED',
          'stuck: a frozen game written by the stall watch stays a hang')
    check(scenario_times('SCENARIOTIME abil: 75 s\nSCENARIOTIME pit: 12 s\n') == {'abil': 75, 'pit': 12}, 'SCENARIOTIME lines read')
    skip, _, _ = classify('host-turns', '# accounts: 2\nH turn-end\n', set())
    check(skip is not None and 'two Steam accounts' in skip, 'a scenario that needs two accounts is left out, not run hollow (PC run 2026-12-16 host-turns)')
    skip, tag, size = classify('n-x', '# needs: table of 3\n# fixture ch2-kingdom\nC2 ping\n', {'ch2-kingdom'})
    check(skip is None and tag == 'ch2-kingdom' and size == 3, 'classify: fixture tag and table size from the header')
    check(win('D:/kc/local/') == 'D:\\kc\\local' and win('D:\\kc\\local') == 'D:\\kc\\local', 'paths go to the ps1 files with backslashes')
    check(chunk_exes('D:/kc/local', 2) == ['D:\\kc\\local\\kc-test-c\\Kingmaker.exe', 'D:\\kc\\local\\kc-test-d\\Kingmaker.exe']
          and [e[-15] for e in chunk_exes('D:/kc/local', None, 3)] == ['a', 'b', 'c'], 'a chunk stops only its own copies: pair 2 is c/d, a table of 3 is a-c')
    check('/' not in stop_cmd(chunk_exes('D:/kc/local', 1)) and 'Stop-Process' in stop_cmd(['x']), 'leftover stop command uses Windows paths')
    for ps1 in ('onepair.ps1', 'tablerun.ps1'):
        t = open(os.path.join(HERE, ps1), encoding='utf-8').read()
        # PC job 2026-12-16-hollow-rerun (coronation-stats, spellcast-variant 0/0/0): 'Select-String -Path <game log>' before the game
        # had made its log ended the chunk at boot (a missing path is a terminating error inside try{}, -ErrorAction or not)
        bad = [l.strip()[:80] for l in t.splitlines() if 'Select-String' in l and '\\logs\\' in l and 'Test-Path -LiteralPath' not in l]
        check(not bad, ps1 + ': every Select-String on a game log tests the path first (%s)' % bad)
    for ps1 in ('onepair.ps1', 'tablerun.ps1'):
        t = open(os.path.join(HERE, ps1), encoding='utf-8').read()
        check("$l = ($Local -replace '/', '\\')" in t and 'GetFullPath($x)' in t, ps1 + ': -Local is turned into backslashes and copies are matched by full path')
    check(script([('a', None, 2), ('b', None, 2)]).splitlines() == ['include a', 'H unpause', 'include b'], 'the host is unpaused between scenarios')
    one = script([('dungeon-run-end', None, 2)])
    check(one == 'include dungeon-run-end\n' and script_problem(one) is None, 'q886x030: a one-scenario chunk without a fixture line still ends with a line break')
    check(script_problem('include dungeon-run-end') is not None and script_problem('n-join,n-drop') is None and script_problem('n-join') is None
          and script_problem('include a b\n') is not None, 'script shape: a one-line script that is not a name list is refused; include takes one name')
    for ps1 in ('onepair.ps1', 'tablerun.ps1'):
        t = open(os.path.join(HERE, ps1), encoding='utf-8').read()
        check("-match '^\\s*[a-z0-9-]+(\\s*,\\s*[a-z0-9-]+)*\\s*$'" in t and '-match "`n"' not in t, ps1 + ': only a bare name list becomes "scenarios: ..." (q886x030)')
    check(script(cs[0], OPTION_RESET, True).splitlines()[:3] == OPTION_RESET + ['H fixture-load ch1-olegs'] and script(cs[0], OPTION_RESET, True).count('H settings-guard reset') == len(cs) , 'script: the settings guard resets before the first scenario and at every boundary')
    check(script([('a', None, 2)], ['feature srwait on'])[:2] == 'fe' and script([('a', None, 2)], ['feature srwait on']).splitlines() == ['feature srwait on', 'include a'], 'prelude lines come first in a chunk')
    skip, _, _ = classify('host-turns-swap', '# by-hand: the other copy hosts\n# players: 3\nH turn-check\n', set())
    check(skip == 'run by hand: the other copy hosts', 'a "# by-hand:" scenario is left out with its reason, not run to a sure FAIL (PC job 2026-12-16-hollow-rerun host-turns-swap)')
    check(classify('box-x', '# players: 3\nH ping\n', set())[2] == 3 and classify('d-x', '# players: 4\n', set())[2] == 4, 'classify: "# players: N" makes a table of N (else the bot skips it on a pair)')
    check(time_limit([('a', 't', 2)], {'a': 1200}) == 50 and time_limit([('a', 't', 2)], {}) == 17, 'time limit grows with known times')
    sc = {'pit': '# features: pithost\nH pit-cast 0\n', 'abil': '# features: abil\nH abil-damage 0\n', 'precheck': 'H precheck\n',
          'combo': 'include pit\n', 'fx': 'H fixture-load ch1\nC fixture-check x\n'}
    srcs = {'src/Pitwire.cs': 'switch "pithost"', 'src/Game/GameBridge.BotFixture.cs': 'if (w[0] == "fixture-check") x();',
            'src/Odd.cs': 'nothing'}
    names, why = affected(['src/Pitwire.cs', 'docs/x.md'], sc, srcs.get, {'pithost'})
    check(names == ['pit', 'precheck'], 'affected: a rule file selects the scenarios naming its switch, plus the smoke set (%s)' % names)
    names, why = affected(['src/Game/GameBridge.BotFixture.cs'], sc, srcs.get, set())
    check(names == ['fx', 'precheck'], 'affected: a bot file selects the scenarios using its verbs (%s)' % names)
    names, why = affected(['tests/scenarios/pit.txt'], sc, srcs.get, set())
    check(names == ['combo', 'pit', 'precheck'], 'affected: a changed scenario and those including it (%s)' % names)
    check(affected(['src/Session.cs'], sc, srcs.get, set())[0] is None, 'affected: a core file runs everything')
    check(affected(['src/Odd.cs'], sc, srcs.get, set())[0] is None, 'affected: a file that maps to nothing runs everything')
    check(affected(['docs/a.md', 'tools/x.sh'], sc, srcs.get, set())[0] == ['precheck'], 'affected: docs and tools alone run the smoke set only')
    check(workers([1, 2, 3], 4) == ([], [1, 2]), 'cap 4: two pairs, the table alone, no third pair')
    pf = pair_first([('castwait', None, 2), ('fizzle', None, 2)], [('castwait-4', None, 4), ('turns-4', None, 4), ('n-join', None, 4), ('fizzle-3', None, 3)])
    check(sorted(pf) == ['castwait-4', 'fizzle-3'], 'pair first: a table port waits while its pair version runs; one without a pair in the run, or with no pair version, runs (%s)' % sorted(pf))
    check(workers([1, 2, 3], 6) == ([3], [1, 2]), 'cap 6: pair 3 beside the table')
    check(workers([1, 2], 4) == ([], [1, 2]) and workers([1, 3], 4) == ([], [1, 3]), 'cap 4 with two pairs named')
    check(workers([1, 2, 3], 2) == ([], [1]), 'cap 2: one pair')
    h = {'a': [('1', 'PASS'), ('2', 'PASS'), ('3', 'PASS')], 'b': [('1', 'PASS'), ('2', 'FAIL'), ('4', 'PASS')],
         'c': [('1', 'PASS'), ('2', 'PASS'), ('5', 'PASS')], 'd': [('0', 'PASS'), ('1', 'PASS'), ('2', 'PASS')],
         'e': [('1', 'PASS'), ('2', 'PASS'), ('3', 'PASS-SKIPS')]}
    left, st = stable_plan(['a', 'b', 'c', 'd', 'e', 'new'], h, runs=3, every=3)
    check(st == {'a', 'c', 'd'}, 'stable: three clean passes in a row; a failure or skips in the last three is not (%s)' % sorted(st))
    check(left == {'a', 'c'}, 'stable: the one that ran longest ago runs this time, the rest wait their turn (%s)' % sorted(left))
    left, st = stable_plan(['a', 'c', 'd'], h, runs=3, every=3, touched=['c'])
    check(left == {'a'}, 'stable: a stable scenario the change touches runs (%s)' % sorted(left))
    import datetime
    h1 = {'p1': [('2026-12-09T10:00:00', 'PASS')], 'p2': [('2026-12-09T11:00:00', 'PASS')], 'p3': [('2026-12-09T12:00:00', 'PASS')],
          'p4': [('2026-12-09T13:00:00', 'PASS')], 'p5': [('2026-12-09T14:00:00', 'PASS')], 'old': [('2026-11-20T10:00:00', 'FAIL'), ('2026-11-30T10:00:00', 'PASS')],
          'f': [('2026-12-09T10:00:00', 'PASS'), ('2026-12-09T15:00:00', 'FAIL')], 'ps': [('2026-12-09T10:00:00', 'PASS-SKIPS')]}
    left, st = stable_plan(sorted(h1) + ['new'], h1, touched=['p5'], max_days=7, now=datetime.datetime(2026, 12, 10))
    check(st == {'p1', 'p2', 'p3', 'p4', 'p5', 'old'} and left == {'p2', 'p3', 'p4'},
          'stable (owner 2026-12-10): one pass leaves it out; 1 in 5 rotates back (oldest), touched and older than 7 days run; failed, skipped and new run (%s)' % sorted(left))
    check(stable_plan(['a'], {}, 3, 3) == (set(), set()) and stable_plan(['a', 'c', 'd'], h, 3, 1)[0] == set(), 'stable: no history, or every=1, leaves nothing out')
    saved, argv = os.environ.pop('KC_TIER', None), list(sys.argv)
    sys.argv[:] = ['fullsuite.py', 'x.dll']
    fast = tier()
    os.environ['KC_TIER'] = 'full'
    full_env = tier()
    del os.environ['KC_TIER']
    sys.argv.append('--full')
    full_flag = tier()
    sys.argv[:] = argv
    if saved is not None:
        os.environ['KC_TIER'] = saved
    check((fast, full_env, full_flag) == ('stable', 'full', 'full'), 'tier: fast by default, full with KC_TIER=full or --full (%s %s %s)' % (fast, full_env, full_flag))
    import tempfile
    import time
    with tempfile.TemporaryDirectory() as tmp:
        rec = tmp + '/kc-test-a/Mods/KingmakerCoop/logs/recordings'
        os.makedirs(rec)
        for name, age in (('rec-old-host-1.s000.bbx', 600), ('rec-new-host-2.s000.bbx', 0), ('rec-new-host-2.s001.bbx', 0), ('notes.txt', 0)):
            open(rec + '/' + name, 'w').close()
            os.utime(rec + '/' + name, (time.time() - age, time.time() - age))
        got = save_recordings([win(tmp) + '\\kc-test-a\\Kingmaker.exe', win(tmp) + '\\kc-test-b\\Kingmaker.exe'], tmp + '/out', time.time() - 60)
        kept = sorted(os.listdir(tmp + '/out/kc-test-a')) if os.path.isdir(tmp + '/out/kc-test-a') else []
        check(got == 2 and kept == ['rec-new-host-2.s000.bbx', 'rec-new-host-2.s001.bbx'], 'recordings: the chunk\'s own segments are kept, older ones and other files not (%d %s)' % (got, kept))
    check(scenario_state({'PASS': 2, 'FAIL': 0, 'SKIP': 25}, "SKIP step 51 [timed-buff-clock:0]: H feature buffparams on -> not run: the client's copy was not in the mode this scenario starts in") == 'NOT-RUN'
          and scenario_state({'PASS': 30, 'FAIL': 0, 'SKIP': 3}, 'SKIP step 9 [x:3]: H spawn -> skip: no vendor') == 'PASS'
          and scenario_state({'PASS': 0, 'FAIL': 0, 'SKIP': 5}, 'SKIP: needs a vendor') == 'SKIPPED' and scenario_state({'PASS': 3, 'FAIL': 1, 'SKIP': 9}, 'was not in the mode this scenario starts in') == 'FAIL'
          and scenario_state(None) == 'NO-STEPS', 'state: a scenario that never started is NOT-RUN, not PASS (80-rerun: timed-buff-clock, turns, twins-switch, ch1-fort-checks)')
    check(scenario_state({'PASS': 3, 'FAIL': 0, 'SKIP': 55}, "SKIP step 213 [ch1-envoy-choice:0]: H backup-save envoychoice -> not run: no save named 'Coop fixture ch1-envoy' in this copy's save folder") == 'NOT-RUN',
          'state: a scenario whose fixture save is missing is NOT-RUN, not a hollow PASS (PC job 2026-12-16-hollow68 ch1-envoy-choice)')
    check(clean_state('PASS', '4/0/0') == 'PASS' and clean_state('PASS', '4/0/2') == 'PASS-SKIPS' and clean_state('FAIL', '1/1/0') == 'FAIL', 'history keeps a pass with skips apart')
    here = os.path.normpath(os.path.join(HERE, '..', '..', 'tests', 'scenarios'))
    rd = lambda n: open(os.path.join(here, n + '.txt'), encoding='utf-8').read()
    check(lag_of(rd('lag-heavy')) == '400 150 10 256' and lag_of(rd('lag-moderate')) == '150 50 5' and lag_of(rd('gaze-random-pick')) == 'bad-link'
          and lag_of(rd('fight')) is None, 'lag: the lag.txt line comes from the header (q886: lag-heavy ran without it)')
    check(lag_of(rd('lag-four-home-4')) == 'four-home', 'lag: a table scenario that names the HOST copy gets its line too (lag-four-home-4 ran without lag)')
    check(classify('scene-tour', rd('scene-tour'), set())[0] is not None, 'classify: scene-tour (one copy, hours) is left out of the suite (q886: hung a chunk)')
    check(soak_picks(rd('fuzz-talk')) == ['$a1', '$a2', '$a3', '$unit', '$who'] and soak_picks('# $x in a comment\nH ping\n') == [] and soak_picks(rd('soak-fight')) == [],
          'soak_picks: the soak placeholders of fuzz-talk; none in a comment or in soak-fight (PC rerun round 4: fuzz-talk ran with "$unit")')
    check(all(classify(n, rd(n), set())[0] is not None for n in ('negl-freeze-paused', 'negl-freeze-noprotect', 'negl-freeze-temporary', 'negl-freeze-incombat'))
          and classify('reload-state', rd('reload-state'), set())[0] is None, 'classify: the negl-freeze bisect runs ("Run it ALONE") are left out of the suite; reload-state is not')
    check(travels(rd('lostlarn-illusion')) and not travels('H goto-area list X\nH goto-area home\nC goto-area y') and travels('retry 30 H goto-area Foo try'),
          'travel: a scenario whose host goes to another area is known (nightly 2026-12-13 motion after lostlarn-illusion)')
    TRAVEL.add('a')
    check(script([('a', 'ch1-olegs', 2), ('b', 'ch1-olegs', 2)]).count('H fixture-load ch1-olegs') == 2, 'script: the fixture is loaded again after a scenario that travelled')
    TRAVEL.discard('a')
    check(script([('a', 'ch1-olegs', 2), ('b', 'ch1-olegs', 2)]).count('H fixture-load ch1-olegs') == 1, 'script: no reload between two scenarios that stay')
    LAG['lag-x'] = '150 50 5'
    cs = list(chunks([('a', 't', 2), ('lag-x', 't', 2), ('b', 't', 2)]))
    check([[i[0] for i in c] for c in cs] == [['a'], ['lag-x'], ['b']], 'chunks: a lag scenario runs alone (lag.txt is for the whole session)')
    check(time_limit([('lag-x', 't', 2)], {}) == 40, 'time limit: a lag chunk gets 40 min')
    texts = {'a': 'wait 60\nretry 120 C x\nalways H y\ninclude b\n# wait 999', 'b': 'expect-instep 90\nexpect-instep', 'c': 'wait $stay\nretry 30 H z', 'd': 'wait 1\ninclude d'}
    check(worst_seconds(texts['a'], texts.get) == 60 + 120 + 0.5 + 90 + 20 and worst_seconds(texts['c'], texts.get) == 30 and worst_seconds(texts['d'], texts.get) == 2.5,
          'worst case: waits, retry windows, expect-instep, includes, a scenario that includes itself counted twice at most, comments and $templates skipped (%s)' % worst_seconds(texts['a'], texts.get))
    WORST['slowfail'] = 40 * 60
    check(time_limit([('slowfail', 't', 2)], {}) == 45 and time_limit([('slowfail', 't', 2), ('b2', 't', 2)], {'b2': 600}) == 55,
          'time limit covers the slowest scenario failing in full beside the others (%d %d)' % (time_limit([('slowfail', 't', 2)], {}), time_limit([('slowfail', 't', 2), ('b2', 't', 2)], {'b2': 600})))
    WORST['huge'] = 500 * 60
    check(time_limit([('huge', 't', 2)], {}) == 90, 'time limit: at most 90 min from the worst case')
    WORST.clear()
    check(budget(['a', 'c'], {'a': 'retry 1500 H x', 'c': 'wait 5'}.get, {}) == [(25.0, 17, 'a')], 'budget lists only the scenario whose worst case passes its old limit')
    del LAG['lag-x']
    res = 'run x finished: 9 passed\nPASS step 0 [main:0]: H fixture-load\nPASS step 7 [join-handoff-rejoin:0]: a\nFAIL step 9 [fight:3]: b\n'
    steps, fin, _ = blame([('lag-heavy', 't', 2)], res, '')
    check(fin and steps['lag-heavy']['PASS'] == 1 and steps['lag-heavy']['FAIL'] == 1 and steps['main']['PASS'] == 1,
          'blame: a wrapper alone in its chunk gets its included scenarios\' steps (q886: listed as no steps)')
    import tempfile
    with tempfile.TemporaryDirectory() as d:
        dp = os.path.join(d, 'done.tsv')
        open(dp, 'w', encoding='utf-8').write('a\tFAIL\tfull001\tx\nb\tPASS\tfull001\t\nc\tHUNG-OR-CRASHED\tfull002\t\nd\tRERUN\tfull002\t\n'
                                              'a\tPASS\tfull005\t\ne\tNO-STEPS\tfull003\t\nf\tSKIPPED\tfull003\t\n')
        check(failed_in(dp) == ['c', 'e'] and failed_in(os.path.join(d, 'none.tsv')) == [], 'rerun-failed: the last state of each scenario; a later PASS clears an earlier FAIL')
    f = preflight_findings('static: 2 scenario(s)\nbackup-restore:16: [usage] H clock-ahead 3600 -> fail: usage\nx-y:3: [log-line] log-seen \'a\': no log call\nx-y:9: [fixture] later\n')
    check(sorted(f) == ['backup-restore', 'x-y'] and f['x-y'].startswith('preflight: line 3 [log-line]'), 'preflight gate: findings by scenario, the first one kept')
    f = preflight_findings('FINDING goto-x:12: area-name no area Foo in the dump\nknown  y:1: rule z\n')
    check(list(f) == ['goto-x'] and 'area-name' in f['goto-x'], 'preflight gate: datacheck FINDING lines, known entries not')
    import tempfile, zipfile, json as _json
    fd = tempfile.mkdtemp()
    with zipfile.ZipFile(fd + '/Manual_80_Coop_fixture_ch1_olegs.zks', 'w') as z:   # q886: the prologue, chapter 0 is fine for ch1 but not Varnhold
        z.writestr('header.json', _json.dumps({'Area': 'x', 'CampaignDLC': 'Varnhold'}))
        z.writestr('player.json', _json.dumps({'Chapter': 0, 'Kingdom': None, 'PartyCharacters': [1]}))
    g = fixture_gate(fd)
    check(list(g) == ['ch1-olegs'] and 'dlc Varnhold (should be none)' in g['ch1-olegs'] and 'build-ch1-olegs' in g['ch1-olegs'], 'fixture gate: a fixture that is not its manifest entry is named with the reason (%s)' % g)
    # fixture builds (KC_BUILD; PC job 2026-12-15-build-fixtures ran 0 scenarios: builds were filtered out)
    rec = {'build-ch4': 'H backup-save x\nH fixture-set chapter 4\nretry 30 H fixture-save ch4-synth\n',
           'build-ch4-rage': '# fixture: ch4-synth chapter 4\n# writes "Coop fixture ch4-rage"; fixture-save refuses in a fight\nretry 30 H fixture-save ch4-rage\n',
           'build-dungeon-stage': '# Needs: the early save\nretry 30 H fixture-save dungeon-stage\n', 'build-check': 'H fixture-list\n',
           'build-ch1-olegs': 'H fixture-save ch1-olegs\n', 'build-prologue-hall': '# fixture: prologue\nH fixture-save prologue-hall\n',
           'build-prologue': 'H fixture-save prologue\n', 'check-ch4-rage': '# fixture: ch4-rage\n', 'check-dungeon-stage': '# fixture: dungeon-stage\n', 'dungeon-deeper': ''}
    nm = sorted(rec) + ['check-ch4-synth']
    rd = lambda n: rec.get(n, '')
    check(build_saves(rec['build-ch4-rage']) == ['ch4-rage'] and build_base(rec['build-ch4-rage']) == 'ch4-synth' and build_base(rec['build-dungeon-stage']) == 'ch1-olegs',
          'builds: the saved tag from the fixture-save step (not the comments), the base from the "# fixture:" header, else ch1-olegs')
    b, o, w = build_plan(['build-ch4-rage', 'dungeon-stage', 'dungeon-deeper'], nm, rd, {'ch1-olegs', 'prologue-hall'})
    check([x[0] for x in b] == ['build-ch4', 'build-ch4-rage', 'build-dungeon-stage'] and o == ['dungeon-deeper', 'check-ch4-synth', 'check-ch4-rage', 'check-dungeon-stage'] and not w,
          'builds: a missing base (ch4-synth) is built first, a tag names its recipe, check-<tag> of each build follows (%s %s %s)' % (b, o, w))
    b, o, w = build_plan(['build-ch4-rage', 'build-ch4'], nm, rd, {'ch1-olegs', 'ch4-synth'})
    check([x[0] for x in b] == ['build-ch4', 'build-ch4-rage'], 'builds: a base that is here but rebuilt in the same job runs first (%s)' % b)
    b, o, w = build_plan(['build-ch4-rage'], nm, rd, {'ch1-olegs', 'ch4-synth'})
    check([x[0] for x in b] == ['build-ch4-rage'], 'builds: a base that is here and not asked for is used as it is')
    b, o, w = build_plan(['build-ch4', 'build-check', 'build-ch1-olegs', 'build-nope', 'nope'], nm, rd, set())
    check(b == [] and 'by hand' in w['build-ch1-olegs'] and 'cannot be built' in w['build-ch4'] and 'no H fixture-save' in w['build-check'] and 'build-nope' in w and 'nope' in w,
          'builds: no early save and no unattended recipe for it, a recipe that saves nothing, unknown names are left out with the reason (%s)' % w)
    b, o, w = build_plan(['prologue-hall'], nm, rd, {'ch1-olegs'})
    check(b == [] and 'NEW GAME' in w['build-prologue'] and 'prologue' in w['build-prologue-hall'], 'builds: a base that needs a hand step leaves its dependants out (%s)' % w)
    check(fixture_file_tag('Manual_12_Coop_fixture_ch4_rage.zks') == 'ch4-rage' and fixture_file_tag('Manual_11_Coop_sync_party.zks') is None, 'builds: tag of a save file name')
    import time as _time
    with tempfile.TemporaryDirectory() as d:
        sa, sb = os.path.join(d, 'kc-test-a', 'KcSaves-1'), os.path.join(d, 'kc-test-b', 'KcSaves-1')
        for x in (sa, sb, os.path.join(d, 'fixtures', 'built')):
            os.makedirs(x)
        old = os.path.join(sa, 'Manual_3_Coop_fixture_ch4_rage.zks'); open(old, 'w').write('old')
        os.utime(old, (_time.time() - 3600, _time.time() - 3600))   # copied in from fixtures/built at the chunk's start, mtime kept
        t0 = _time.time() - 1
        check(new_fixture_save([sa, sb], 'ch4-rage', t0) is None, 'builds: a save of the tag from before the build is not taken')
        new = os.path.join(sb, 'Manual_40_Coop_fixture_ch4_rage.zks'); open(new, 'w').write('new')
        open(os.path.join(sb, 'Manual_41_Coop_fixture_ch4_synth.zks'), 'w').write('other')
        check(new_fixture_save([sa, sb], 'ch4-rage', t0) == new, 'builds: the save the recipe wrote, on whichever copy hosted')
        prev = os.path.join(d, 'fixtures', 'built', 'Manual_3_Coop_fixture_ch4_rage.zks'); open(prev, 'w').write('old')
        ok, txt = install_fixture(new, 'ch4-rage', d, 'fx001', audit=lambda f: {'ch4-rage': 'fixture ch4-rage is wrong: area X'})
        check(not ok and os.path.exists(prev) and 'not changed' in txt, 'builds: a save the audit refuses leaves fixtures/built as it was (%s)' % txt)
        ok, txt = install_fixture(new, 'ch4-rage', d, 'fx002', audit=lambda f: {})
        check(ok and os.listdir(os.path.join(d, 'fixtures', 'built')) == ['Manual_40_Coop_fixture_ch4_rage.zks'] and os.path.exists(os.path.join(d, 'fixtures', 'replaced', 'fx002', 'Manual_3_Coop_fixture_ch4_rage.zks'))
              and os.path.exists(new), 'builds: a good save goes into fixtures/built; the older one of that tag moves to replaced/<run>; the copy\'s own save stays (%s)' % txt)
    print('fullsuite selftest: %d failed' % len(bad))
    return 1 if bad else 0


# ------------------------------------------------------------------ the run (PC only)

def failed_in(done_path):
    """The scenarios whose last line in a done.tsv is not PASS/SKIPPED (FAIL, HUNG-OR-CRASHED, NO-STEPS), in order."""
    last = collections.OrderedDict()
    if os.path.exists(done_path):
        for line in open(done_path, encoding='utf-8', errors='replace'):
            p = line.rstrip('\n').split('\t')
            if len(p) >= 2 and p[1] != 'RERUN':
                last[p[0]] = p[1]
    return [n for n, st in last.items() if st in ('FAIL', 'HUNG-OR-CRASHED', 'NO-STEPS', 'NOT-RUN')]


PREFLIGHT_LINE = re.compile(r'^(?:FINDING )?([a-z0-9][a-z0-9-]*):(\d+): \[?([a-z0-9-]+)\]? (.*)$')


def preflight_findings(text):
    """{scenario: first finding} from preflight output lines "name:line: [kind] text"."""
    out = {}
    for line in text.splitlines():
        m = PREFLIGHT_LINE.match(line.strip())
        if m:
            out.setdefault(m.group(1), 'preflight: line %s [%s] %s' % (m.group(2), m.group(3), m.group(4)[:160]))
    return out


def preflight_gate():
    """Runs the static preflight (and the full one with KC_MANAGED) before any copy starts; {scenario: reason}."""
    if os.environ.get('KC_PREFLIGHT', 'on').strip().lower() in ('off', '0', 'no'):
        print('preflight: off (KC_PREFLIGHT)')
        return {}
    import shutil
    bash, mono = shutil.which('bash'), shutil.which('mono')
    found = {}
    runs = [['--static']]
    if os.environ.get('KC_MANAGED'):
        runs.append([os.environ['KC_MANAGED']])
    data = os.environ.get('KC_DATA')   # the game data dumps (blueprint-names.tsv, bpdump-out2/): tools/datacheck
    if data:
        r = subprocess.run([sys.executable, '-I', R + '/tools/datacheck/check.py', data], cwd=R, capture_output=True, encoding='utf-8', errors='replace')
        f = preflight_findings('\n'.join(l for l in r.stdout.splitlines() if l.startswith('FINDING ')))
        print('datacheck: %d finding(s)%s' % (len(f), '' if r.returncode in (0, 1) else ' (exit %d)' % r.returncode))
        found.update(f)
    if not bash or not mono:
        print('preflight: not run: %s not found on this machine (KC_PREFLIGHT=off hides this)' % ' and '.join(x for x, y in (('bash', bash), ('mono', mono)) if not y))
        return found
    for extra in runs:
        r = subprocess.run([bash, R + '/tools/preflight/run.sh'] + extra, cwd=R, capture_output=True, encoding='utf-8', errors='replace')
        f = preflight_findings(r.stdout)
        print('preflight %s: %d finding(s)%s' % (extra[0] if extra[0].startswith('--') else 'full', len(f), '' if r.returncode in (0, 1) else ' (exit %d: %s)' % (r.returncode, (r.stderr or r.stdout).strip()[-200:])))
        for n, why in f.items():
            found.setdefault(n, why)
    return found


def env_gate():
    """tools/fullsuite/envcheck.py: the copies are there, pair ids and ports agree, no leftover lag/slow/table file (a leftover
    changes what the run does: owner 2026-12-10). [] when fine, or off with KC_ENVCHECK=off."""
    if os.environ.get('KC_ENVCHECK', 'on').strip().lower() in ('off', '0', 'no'):
        print('environment check: off (KC_ENVCHECK)')
        return []
    sys.path.insert(0, R + '/tools/fullsuite')
    try:
        import envcheck
    except Exception as ex:
        print('environment check: not run (%s)' % ex)
        return []
    finally:
        sys.path.pop(0)
    return envcheck.check(L, tuple(PAIRS), TABLE or 4, allow_stray=tuple(x for x in os.environ.get('KC_ALLOW_STRAY', '').split(',') if x),
                          builds_must_match=False)   # the copies get this run's build before each chunk (2026-12-11, PC queue: stale copies stopped every job)


def fixture_gate(folder=None):
    """q886 (2026-12-10): every save in <KC_LOCAL>/fixtures/built against src/FixtureManifest.cs (tools/fixtures/audit.py,
    the save files only) before any copy starts. {tag: reason} for each fixture that is not the point it names; the
    scenarios on it are left out with that reason instead of failing one by one in the wrong place (21 loads of a
    ch1-olegs that held the prologue throne room). Blueprint names: KC_DATA/blueprint-names.tsv or
    <KC_LOCAL>/blueprint-names.tsv; without them the area is not checked (chapter, campaign, kingdom and party are)."""
    if os.environ.get('KC_PREFLIGHT', 'on').strip().lower() in ('off', '0', 'no'):
        return {}
    folder = folder or L + '/fixtures/built'
    sys.path.insert(0, R + '/tools/fixtures')
    try:
        import audit
    except Exception as ex:
        print('fixture audit: not run (%s)' % ex)
        return {}
    finally:
        sys.path.pop(0)
    names = next((p for p in [os.path.join(os.environ.get('KC_DATA', ''), 'blueprint-names.tsv') if os.environ.get('KC_DATA') else '',
                              L + '/blueprint-names.tsv', L + '/blueprint-names.tsv.gz'] if p and os.path.exists(p)), '')
    code, rep = audit.audit([folder], names, quiet=True)
    return {tag: 'fixture %s is wrong: %s' % (tag, text[:300]) for kind, tag, text in rep if kind == 'BAD'}


def git(*a):
    return subprocess.run(['git', '-C', R] + list(a), capture_output=True, encoding='utf-8', errors='replace').stdout


def affected_since(base, ref=REF):
    changed = [f for f in git('diff', '--name-only', base, ref).split() if f]
    scen = {}
    for f in git('ls-tree', '--name-only', ref, 'tests/scenarios/').split():
        if f.endswith('.txt'):
            scen[os.path.basename(f)[:-4]] = git('show', '%s:%s' % (ref, f))
    session = git('show', '%s:src/Session.cs' % ref)
    body = session[session.find('public static class FeatureSwitches'):]
    switch_names = set(re.findall(r'\w+\s*=\s*"([a-z0-9]+)"', body))
    return affected(changed, scen, lambda p: git('show', '%s:%s' % (ref, p)), switch_names)


def tier():
    """'stable' (fast run, the default since 2026-12-09) or 'full' (--full or KC_TIER=full: every scenario)."""
    if '--full' in sys.argv or BUILD:   # a fixture job runs what it names, passed before or not
        return 'full'
    return 'full' if os.environ.get('KC_TIER', 'stable').strip().lower() in ('full', 'all', 'off', '') else 'stable'


def main():
    global OUT
    if '--budget' in sys.argv:
        # no game, no PC: python3 tools/fullsuite/fullsuite.py --budget [<ref>]
        ref = next((a for a in sys.argv[1:] if not a.startswith('--')), REF)
        names = [os.path.basename(f)[:-4] for f in git('ls-tree', '--name-only', ref, 'tests/scenarios/').split() if f.endswith('.txt')]
        read = lambda m: git('show', '%s:tests/scenarios/%s.txt' % (ref, m))
        over = budget([n for n in names if n not in LONG and n != 'all' and not n.startswith('build-') and n != 'scene-tour'], read, read_times(OUT + '/times.tsv'))
        for w, old, n in over:
            print('%5.0f min worst case, %3d min limit alone before 2026-12-10: %s' % (w, old, n))
        print('budget: %d scenario(s) could fail slower than their old chunk limit; time_limit() now covers them (up to 90 min)' % len(over))
        # --strict (CI, every pull request): a scenario whose worst case is longer than the 90 min cap can never be given
        # time to fail on its own; it would be cut off and blamed as a hang. Split it or shorten its retries.
        capped = [(w, n) for w, old, n in over if w > 90]
        for w, n in capped:
            print('BUDGET: %s: worst case %.0f min is over the 90 min a chunk can get; split it or shorten its retry/wait steps' % (n, w))
        return 1 if capped and '--strict' in sys.argv else 0
    rerun = '--rerun-failed' in sys.argv
    if rerun:
        i = sys.argv.index('--rerun-failed')
        src = sys.argv[i + 1] if len(sys.argv) > i + 1 and not sys.argv[i + 1].startswith('--') else OUT + '/done.tsv'
        again = failed_in(src)
        if not again:
            print('rerun-failed: nothing failed in %s' % src)
            return 0
        ONLY[:] = again
        OUT = OUT + '-rerun'
        print('rerun-failed: %d scenario(s) from %s, each alone after its fixture: %s' % (len(again), src, ' '.join(again)))
    os.makedirs(OUT, exist_ok=True)
    dll = sys.argv[1]
    names = [os.path.basename(f)[:-4] for f in git('ls-tree', '--name-only', REF, 'tests/scenarios/').split() if f.endswith('.txt')]
    tags = {re.sub(r'^Manual_\d+_Coop_fixture_|\.zks$', '', f).replace('_', '-') for f in os.listdir(L + '/fixtures/built')}
    times = read_times(OUT + '/times.tsv')
    select = os.environ.get('KC_SELECT', '')   # "changed" or "changed:<ref>": only the scenarios a change affects
    if select.startswith('changed') and not ONLY:
        base = select.split(':', 1)[1] if ':' in select else (open(OUT + '/tested-ref.txt').read().strip() if os.path.exists(OUT + '/tested-ref.txt') else REF + '~1')
        picked, why = affected_since(base)
        print('\n'.join(why))
        if picked is not None:
            ONLY.extend(picked)
            print('selective run since %s: %d scenario(s)' % (base, len(picked)))
    skipped, pairs, tables = {}, [], []
    bad_fixtures = {}
    if '--plan' not in sys.argv:
        for n, why in preflight_gate().items():
            if n in names:
                skipped[n] = why
        env = env_gate()
        if env:
            print('ENVIRONMENT: %d problem(s); no copy was started (KC_ENVCHECK=off skips this check):\n  %s' % (len(env), '\n  '.join(env)))
            return 2
        bad_fixtures = fixture_gate()
        for t, why in sorted(bad_fixtures.items()):
            print('FIXTURE ' + why)
    hist = read_history()
    if tier() == 'stable' and not ONLY:
        touched = None
        if os.path.exists(OUT + '/tested-ref.txt'):
            touched, why = affected_since(open(OUT + '/tested-ref.txt').read().strip())
        left, stable = stable_plan(names, hist, STABLE_RUNS, STABLE_EVERY, touched, STABLE_DAYS)
        for n in left:
            skipped[n] = 'stable tier: passed last time (%s); back every %d runs, when a change touches it, or after %d days' % (hist[n][-1][0], STABLE_EVERY, STABLE_DAYS)
        print('stable tier: %d stable, %d left out this run, %d of them run in turn or as touched' % (len(stable), len(left), len(stable) - len(left)))
    builds, after_builds = [], []
    if BUILD:   # fixture builds first (build_plan); everything else is planned once they are done
        builds, after_builds, why_not = build_plan(BUILD, names, lambda m: git('show', '%s:tests/scenarios/%s.txt' % (REF, m)), tags)
        for n, why in why_not.items():
            skipped[n] = why
        for n, b, t in builds:
            if n in skipped:   # a preflight finding: no build
                builds = [x for x in builds if x[0] != n]
        print('fixture builds: %s; then %s' % (' '.join('%s (from %s, saves %s)' % x for x in builds) or 'none', ' '.join(after_builds) or 'nothing'))
    print('run: %s' % ('full (every scenario)' if tier() == 'full' or ONLY else 'fast (stable tier on; --full for every scenario)'))
    for n in names:
        if BUILD:
            break
        if n in skipped:
            continue
        if n == 'all' or n.startswith('build-') or (ONLY and n not in ONLY):
            continue
        text = git('show', '%s:tests/scenarios/%s.txt' % (REF, n))
        WORST[n] = worst_seconds(text, lambda m: git('show', '%s:tests/scenarios/%s.txt' % (REF, m)))
        why, tag, size = classify(n, text, tags)
        if not why and tag in bad_fixtures:
            why = bad_fixtures[tag]   # q886: recorded as FAIL below, so --rerun-failed runs them once the fixture is rebuilt
        if lag_of(text) and not why:
            LAG[n] = lag_of(text)
        if travels(text):
            TRAVEL.add(n)
        # named in KC_ONLY: run it, unless its steps hold the soak's placeholders, which only the soak fills in (PC rerun round 4:
        # fuzz-talk, picked by KC_SELECT=changed after PR 1029 touched it, failed at "H need talker $unit")
        if why == 'run by the soak, not the suite' and soak_picks(text):
            why = 'run by the soak only: its steps use the soak\'s picks (%s), which nothing else fills in' % ' '.join(soak_picks(text))
        if why and not (ONLY and n in ONLY and why == 'run by the soak, not the suite'):
            skipped[n] = why
            continue
        if TABLE > 2:
            size = min(TABLE, 4)
        (tables if size > 2 else pairs).append((n, tag, size))

    if tier() == 'stable' and PAIR_FIRST and TABLE <= 2:
        for n, why in pair_first(pairs, tables).items():
            skipped[n] = why
        tables = [t for t in tables if t[0] not in skipped]
        print('pair first: %d table scenario(s) wait for their pair version in this run' % sum(1 for w in skipped.values() if w.startswith('pair first')))

    order = lambda s: (s[0] in LAST, s[1] != 'ch1-olegs', s[1] or '', s[0])
    pairs.sort(key=order)
    tables.sort(key=order)
    pair_chunks = longest_first(list(chunks(pairs, 1 if rerun else CHUNK)), times)
    table_chunks = longest_first(list(chunks(tables, 5)), times)

    if '--plan' in sys.argv:
        for n, b, t in builds:
            p = script_problem(script([(n, b, 2)], OPTION_RESET + PRELUDE, True))
            print('build %s: from %s, saves %s%s' % (n, b, t, ('; SCRIPT: ' + p) if p else ''))
        probs = [(c[0][0], script_problem(script(c, OPTION_RESET + PRELUDE, True))) for c in pair_chunks + table_chunks]
        probs = [p for p in probs if p[1]]
        for first, why in probs:
            print('SCRIPT: chunk starting with %s: %s' % (first, why))
        print('chunk scripts: %d checked, %d misread' % (len(pair_chunks) + len(table_chunks), len(probs)))
        est = sum(estimate(c, times) for c in pair_chunks) / 60
        print('%d pair scenarios in %d chunks (~%.0f chunk-min, ~%.0f min on %d pair(s)); %d table scenarios in %d chunks; %d left out'
              % (len(pairs), len(pair_chunks), est, est / max(1, len(workers(PAIRS, MAX_COPIES)[1])), len(workers(PAIRS, MAX_COPIES)[1]), len(tables), len(table_chunks), len(skipped)))
        for c in pair_chunks[:5]:
            print('  longest: ~%.0f min %s' % (estimate(c, times) / 60, ' '.join(x[0] for x in c)))
        print('tables: ' + ' '.join(x[0] for x in tables))
        return 0

    lock = threading.Lock()
    ref_now = git('rev-parse', '--short', REF).strip()
    results = {}
    counter = [0]

    def record(name, state, run, detail=''):
        with lock:
            results[name] = (state, run, detail)
            with open(OUT + '/done.tsv', 'a', encoding='utf-8') as f:
                f.write('\t'.join((name, state, run, detail)) + '\n')
            if state != 'RERUN' and MAIN_RUN:
                import datetime
                with open(HISTORY, 'a', encoding='utf-8') as f:
                    f.write('\t'.join((datetime.datetime.now().strftime('%Y-%m-%dT%H:%M:%S'), ref_now, name,
                                       clean_state(state, detail.split(' ')[0]), run)) + '\n')

    def next_id():
        with lock:
            counter[0] += 1
            return PREFIX + '%03d' % counter[0]

    # q886: scenarios left out for a wrong fixture count as FAIL in done.tsv, so --rerun-failed runs them once it is rebuilt
    for n, why in sorted(skipped.items()):
        if why.startswith('fixture ') and ' is wrong: ' in why:
            record(n, 'FAIL', '-', why)

    def host_log(run):
        for f in sorted(os.listdir(L + '/logs')):
            if f.endswith('-%s.log' % run):
                t = open(L + '/logs/' + f, encoding='utf-8', errors='replace').read()
                if re.search(r'BOT run %s started as Host' % re.escape(run), t):
                    return t
        return ''

    def run_chunk(chunk, run, pair=None):
        import time
        started = time.time()
        sf = OUT + '/%s.script' % run
        text = script(chunk, OPTION_RESET + PRELUDE, True)
        bad = script_problem(text)
        if bad:   # never sent: the bot would run something else than the chunk
            for n, tag, size in chunk:
                record(n, 'NO-STEPS', run, '0/0/0 runner: chunk script refused: ' + bad)
            return []
        with open(sf, 'w', encoding='utf-8', newline='\n') as f:
            f.write(text)
        limit = time_limit(chunk, times)
        if pair:
            cmd = "& '%s/onepair.ps1' -Local '%s' -Pair %d -Id %s -Dll '%s' -Scenarios (Get-Content -Raw '%s') -TimeoutMin %d" % (HERE, win(L), pair, run, dll, sf, limit)
            if len(chunk) == 1 and chunk[0][0] in LAG:
                cmd += " -Lag '%s'" % LAG[chunk[0][0]].replace("'", "''")
            res = L + ('/autotest' if pair == 1 else '/autotest%d' % pair) + '/result-%s.txt' % run
        else:
            cmd = "& '%s/tablerun.ps1' -Local '%s' -Id %s -Size %d -Fixtures -Dll '%s' -Scenarios (Get-Content -Raw '%s') -TimeoutMin %d" % (HERE, win(L), run, chunk[0][2], dll, sf, limit)
            if len(chunk) == 1 and chunk[0][0] in LAG:   # lag-four-home-4 (2026-12-18): a table's lag.txt was never written, the run was not slowed
                cmd += " -Lag '%s'" % LAG[chunk[0][0]].replace("'", "''")
            res = L + '/autotest/result-%s.txt' % run
        with open(OUT + '/%s.out' % run, 'w', encoding='utf-8') as f:
            subprocess.run(['pwsh', '-NoProfile', '-Command', cmd], stdout=f, stderr=subprocess.STDOUT)
            # The ps1 stops its copies itself; this catches any it missed, so a chunk never leaves copies running
            # past the copy cap (a path mismatch on 2026-12-09 left six running).
            f.flush()
            subprocess.run(['pwsh', '-NoProfile', '-Command', stop_cmd(chunk_exes(L, pair, chunk[0][2]))], stdout=f, stderr=subprocess.STDOUT)
        text = open(res, encoding='utf-8', errors='replace').read() if os.path.exists(res) else ''
        new_times = scenario_times(text)
        if new_times:
            with lock:
                times.update(new_times)
                with open(OUT + '/times.tsv', 'w', encoding='utf-8') as f:
                    f.write(''.join('%s\t%d\n' % kv for kv in sorted(times.items())))
        steps, finished, stuck = blame(chunk, text, '' if text.strip() else host_log(run))
        first = {}
        for line in (text or host_log(run)).splitlines():
            m = STEP.search(line)
            if m and m.group(1) != 'PASS':
                first.setdefault((m.group(2), m.group(1)), line[line.find(m.group(1)):][:400])
        if not finished or any(not s or s['FAIL'] for s in (steps.get(n) for n, tag, size in chunk)):
            got = save_recordings(chunk_exes(L, pair, chunk[0][2]), OUT + '/rec/' + run, started)
            if got:
                with open(OUT + '/%s.out' % run, 'a', encoding='utf-8') as f:
                    f.write('kept %d recording segment(s) in %s/rec/%s\n' % (got, OUT, run))
        rest = []
        past = False
        for n, tag, size in chunk:
            s = steps.get(n)
            counts = '%d/%d/%d' % (s['PASS'], s['FAIL'], s['SKIP']) if s else '0/0/0'
            if not finished and n == stuck:
                st = stuck_state(text, n)
                extra = first.get((n, 'FAIL'), '') if st == 'FAIL' else ''
                record(n, st, run, counts + (' ' + extra if extra else ''))
                past = True
            elif not finished and past:
                rest.append((n, tag, size))
            else:
                st = scenario_state(s, first.get((n, 'SKIP'), ''))
                extra = first.get((n, 'FAIL' if st == 'FAIL' else 'SKIP'), '')
                record(n, st, run, counts + (' ' + extra if extra else ''))
        return rest

    def summary():
        with lock:
            by = collections.defaultdict(list)
            for n, v in results.items():
                by[v[0]].append((n, v))
            total = len(pairs) + len(tables)
            lines = ['# Full suite', git('log', '--oneline', '-1', REF).strip(),
                     '%d of %d scenarios run so far; %d left out; pairs %s, at most %d copies' % (len(results), total, len(skipped), ','.join(map(str, PAIRS)), MAX_COPIES),
                     ', '.join('%s %d' % (k, len(v)) for k, v in sorted(by.items()))]
            for k in ('HUNG-OR-CRASHED', 'FAIL', 'NOT-RUN', 'NO-STEPS', 'SKIPPED'):
                lines += ['', '## ' + k] + ['- %s [%s] %s' % (n, v[1], v[2]) for n, v in sorted(by.get(k, []))]
            # Hollow (2026-12-10): a PASS with skipped steps did not show what it was written for; history keeps it as
            # PASS-SKIPS (not stable, runs again) and the scorecard counts it against the area until it passes cleanly.
            hollow = [(n, v) for n, v in sorted(by.get('PASS', [])) if clean_state('PASS', v[2].split(' ')[0]) == 'PASS-SKIPS']
            lines += ['', '## HOLLOW (passed with skipped steps: not proof, fix the set-up)'] + ['- %s [%s] %s' % (n, v[1], v[2]) for n, v in hollow]
            reasons = collections.Counter(re.sub(r'^.*?-> skip: ', '', v[2])[:90] for v in results.values() if '-> skip: ' in v[2])
            lines += ['', '## Skip reasons (first per scenario)'] + ['- %d x %s' % (c, r) for r, c in reasons.most_common()]
            lines += ['', '## Left out'] + ['- %s: %s' % kv for kv in sorted(skipped.items())]
            open(OUT + '/summary.md', 'w', encoding='utf-8').write('\n'.join(lines) + '\n')

    if builds:
        import time
        pair = PAIRS[0]
        made, failed = set(), set()
        for n, b, t in builds:
            if b in failed:
                skipped[n] = 'its base fixture %s was not built in this run' % b
                record(n, 'FAIL', '-', '0/0/0 ' + skipped[n])
                failed.add(t)
                continue
            run, since = next_id(), time.time() - 2
            run_chunk([(n, b, 2)], run, pair)
            state = results.get(n, ('NO-STEPS', run, ''))
            if state[0] != 'PASS':
                failed.add(t)
                summary()
                continue
            folders = [L + '/kc-test-%s/KcSaves-%d' % (c, pair) for c in PAIR_COPIES[pair]]
            got = new_fixture_save(folders, t, since)
            ok, text = install_fixture(got, t, L, run) if got else (False, 'the recipe passed but no save "Coop fixture %s" was written in %s' % (t, ' or '.join(folders)))
            print(('BUILT ' if ok else 'BUILD FAILED ') + n + ': ' + text)
            if ok:
                made.add(t)
            else:
                failed.add(t)
                record(n, 'FAIL', run, '%s %s' % (state[2].split(' ')[0], text))
            summary()
        tags = {fixture_file_tag(f) for f in os.listdir(L + '/fixtures/built')} - {None}
        bad_fixtures = fixture_gate()
        for n in after_builds:
            if n in skipped:
                continue
            if n.startswith('check-') and n[6:] in failed:
                skipped[n] = 'its fixture %s was not built in this run' % n[6:]
                continue
            text = git('show', '%s:tests/scenarios/%s.txt' % (REF, n))
            WORST[n] = worst_seconds(text, lambda m: git('show', '%s:tests/scenarios/%s.txt' % (REF, m)))
            why, tag, size = classify(n, text, tags)
            if not why and tag in bad_fixtures:
                why = bad_fixtures[tag]
            if why:
                skipped[n] = why
                continue
            if travels(text):
                TRAVEL.add(n)
            (tables if size > 2 else pairs).append((n, tag, size))
            if size > 2:
                table_chunks.append([(n, tag, size)])
            else:
                pair_chunks.append([(n, tag, size)])
        summary()

    work = queue.Queue()
    for c in pair_chunks:
        work.put(c)

    def pair_worker(pair):
        while True:
            try:
                c = work.get_nowait()
            except queue.Empty:
                return
            while c:
                c = run_chunk(c, next_id(), pair)
            summary()

    def tables_then_pairs():
        # The table uses copies a-d (pairs 1 and 2). It runs first, alone under a cap of 4 copies, or with pair 3
        # beside it when the cap allows; then the other pairs join the pair queue.
        for c in table_chunks:
            while c:
                c = run_chunk(c, next_id())
            summary()
        inner = [threading.Thread(target=pair_worker, args=(p,)) for p in after]
        for t in inner:
            t.start()
        for t in inner:
            t.join()

    def pairs_then_tables():
        # 2026-12-13 (pair first): with no pair beside the table, the pairs go first, so the results that check most fixes
        # come back hours earlier and work on them can start while the tables run. Same total time.
        inner = [threading.Thread(target=pair_worker, args=(p,)) for p in after]
        for t in inner:
            t.start()
        for t in inner:
            t.join()
        for c in table_chunks:
            while c:
                c = run_chunk(c, next_id())
            summary()

    beside, after = workers(PAIRS, MAX_COPIES)
    first = pairs_then_tables if TABLES_LAST and not beside else tables_then_pairs
    threads = [threading.Thread(target=first)] + [threading.Thread(target=pair_worker, args=(p,)) for p in beside]
    for t in threads:
        t.start()
    for t in threads:
        t.join()
    summary()
    open(OUT + '/finished.txt', 'w').write('done\n')
    if not ONLY and MAIN_RUN:
        open(OUT + '/tested-ref.txt', 'w').write(git('rev-parse', REF).strip() + '\n')   # the base of the next selective run
    return 0


if __name__ == '__main__':
    if '--seed-history' in sys.argv:
        print('test-history.tsv: %d scenario results from the result files' % seed_history())
        sys.exit(0)
    if '--stable' in sys.argv:
        hist = read_history()
        left, stable = stable_plan(sorted(hist), hist, STABLE_RUNS, STABLE_EVERY, None, STABLE_DAYS)
        print('%d stable (of %d with history); the next run would leave out %d:' % (len(stable), len(hist), len(left)))
        print(' '.join(sorted(stable)))
        sys.exit(0)
    if '--affected' in sys.argv:
        # python tools/fullsuite/fullsuite.py --affected <base> [<ref>]: the scenarios a change needs (works in the cloud)
        i = sys.argv.index('--affected')
        picked, why = affected_since(sys.argv[i + 1], sys.argv[i + 2] if len(sys.argv) > i + 2 else 'HEAD')
        print('\n'.join(why))
        print('ALL' if picked is None else '%d: %s' % (len(picked), ','.join(picked)))
        sys.exit(0)
    sys.exit(selftest() if '--selftest' in sys.argv else main())
