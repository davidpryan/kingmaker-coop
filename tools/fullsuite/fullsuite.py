# The full in-game suite on the Windows test PC: every scenario on origin/main, in chunks on test pairs, the table
# scenarios on copies a-d. A chunk that hangs or crashes loses only the scenario it was in; the rest run again.
#
# Usage (from the PC, Windows Python):  python tools/fullsuite/fullsuite.py <dll> [--plan]
# Environment:
#   KC_ROOT     the repository checkout on the PC (default: two folders above this file)
#   KC_LOCAL    the private folder with the copies, logs and fixtures (default: <KC_ROOT>/local)
#   KC_PAIRS    pairs that take pair chunks, e.g. "1,2,3" (default "1,2"); pairs 1 and 2 also make the table a-d,
#               so the tables run first on them while pair 3 (when listed) starts on pair chunks at once
#   KC_OUT, KC_ONLY, KC_PREFIX   output folder name under KC_LOCAL, a comma list of scenarios, run-id prefix
#   KC_CHUNK    scenarios per pair chunk (default 8)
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
CHUNK = int(os.environ.get('KC_CHUNK', '8'))
REF = 'origin/main'

LAST = ('epilogue-end', 'dungeon-run-end', 'kingdom-gameover', 'party-wipe')
LONG = ('kingdom-long', 'kingdom-weeks', 'save-stress', 'crowd-100')
DEFAULT_SECONDS = 100     # a scenario with no time yet (the 2026-12-09 run: 1334 chunk-minutes for 423 scenarios)
CHUNK_OVERHEAD = 90       # boot, the 20 s pause, the first fixture load and the shutdown of one chunk (2026-12-09 logs)


# ------------------------------------------------------------------ planning (no game, no PC: --selftest runs these)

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
    return None, tag, min(size, 4)


def chunks(items, size_of=CHUNK):
    """Cut sorted (name, tag, size) items into chunks. One chunk may hold several fixtures (script() loads each where
    it changes): every chunk boots its copies, and the run of 2026-12-09 had 33 one-scenario chunks, each paying ~1.5
    min of boot and shutdown, because a new fixture used to start a new chunk. LAST and LONG scenarios run alone."""
    cur = []
    for it in items:
        alone = it[0] in LAST or it[0] in LONG
        if cur and (alone or len(cur) >= size_of or it[2] != cur[-1][2]):
            yield cur
            cur = []
        cur.append(it)
        if alone:
            yield cur
            cur = []
    if cur:
        yield cur


def script(chunk):
    lines = []
    for i, (n, tag, _) in enumerate(chunk):
        prev = chunk[i - 1][1] if i else None
        if tag and (i == 0 or tag != prev or (tag == 'ch1-olegs' and i % 4 == 0)):
            lines += ['H fixture-load ' + tag, 'wait 60']   # the bot ends this wait once every copy is in step (QuickSettle)
        lines.append('include ' + n)
    return '\n'.join(lines)


def estimate(chunk, times):
    return CHUNK_OVERHEAD + sum(times.get(n, DEFAULT_SECONDS) for n, _, _ in chunk)


def longest_first(chunk_list, times):
    """Longest-processing-time-first: the long chunks start while every pair is free, so the run does not end with one
    pair finishing a 40-minute chunk while the others sit idle."""
    return sorted(chunk_list, key=lambda c: -estimate(c, times))


def time_limit(chunk, times):
    """Minutes before the runner gives up on a chunk. The watchdog (onepair.ps1/tablerun.ps1) ends a frozen or
    abandoned chunk much sooner; this is the ceiling for a chunk that keeps logging but never finishes."""
    if chunk[0][0] in LONG:
        return 90
    known = sum(times.get(n, DEFAULT_SECONDS) for n, _, _ in chunk)
    return max(12 + 5 * len(chunk), int(known * 2 / 60) + 10)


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
    if finished:
        return steps, True, None
    if current is None:
        seen = [c[0] for c in chunk if c[0] in steps]
        current = seen[-1] if seen else chunk[0][0]
    return steps, False, current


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


def selftest():
    bad = []

    def check(ok, what):
        print(('ok   ' if ok else 'FAIL ') + what)
        if not ok:
            bad.append(what)

    items = [('a', 'ch1-olegs', 2), ('b', 'ch1-olegs', 2), ('c', 'ch2-kingdom', 2), ('kingdom-long', 'ch1-olegs', 2), ('d', 'x', 2)]
    cs = list(chunks(items))
    check([[i[0] for i in c] for c in cs] == [['a', 'b', 'c'], ['kingdom-long'], ['d']], 'chunks: fixtures share a chunk, LONG runs alone')
    check(script(cs[0]).splitlines() == ['H fixture-load ch1-olegs', 'wait 60', 'include a', 'include b',
                                         'H fixture-load ch2-kingdom', 'wait 60', 'include c'], 'script: a fixture load where the tag changes')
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
    check(scenario_times('SCENARIOTIME abil: 75 s\nSCENARIOTIME pit: 12 s\n') == {'abil': 75, 'pit': 12}, 'SCENARIOTIME lines read')
    skip, tag, size = classify('n-x', '# needs: table of 3\n# fixture ch2-kingdom\nC2 ping\n', {'ch2-kingdom'})
    check(skip is None and tag == 'ch2-kingdom' and size == 3, 'classify: fixture tag and table size from the header')
    check(time_limit([('a', 't', 2)], {'a': 1200}) == 50 and time_limit([('a', 't', 2)], {}) == 17, 'time limit grows with known times')
    print('fullsuite selftest: %d failed' % len(bad))
    return 1 if bad else 0


# ------------------------------------------------------------------ the run (PC only)

def git(*a):
    return subprocess.run(['git', '-C', R] + list(a), capture_output=True, encoding='utf-8', errors='replace').stdout


def main():
    os.makedirs(OUT, exist_ok=True)
    dll = sys.argv[1]
    names = [os.path.basename(f)[:-4] for f in git('ls-tree', '--name-only', REF, 'tests/scenarios/').split() if f.endswith('.txt')]
    tags = {re.sub(r'^Manual_\d+_Coop_fixture_|\.zks$', '', f).replace('_', '-') for f in os.listdir(L + '/fixtures/built')}
    times = read_times(OUT + '/times.tsv')
    skipped, pairs, tables = {}, [], []
    for n in names:
        if n == 'all' or n.startswith('build-') or (ONLY and n not in ONLY):
            continue
        why, tag, size = classify(n, git('show', '%s:tests/scenarios/%s.txt' % (REF, n)), tags)
        if why:
            skipped[n] = why
            continue
        (tables if size > 2 else pairs).append((n, tag, size))

    order = lambda s: (s[0] in LAST, s[1] != 'ch1-olegs', s[1] or '', s[0])
    pairs.sort(key=order)
    tables.sort(key=order)
    pair_chunks = longest_first(list(chunks(pairs)), times)
    table_chunks = longest_first(list(chunks(tables, 5)), times)

    if '--plan' in sys.argv:
        est = sum(estimate(c, times) for c in pair_chunks) / 60
        print('%d pair scenarios in %d chunks (~%.0f chunk-min, ~%.0f min on %d pair(s)); %d table scenarios in %d chunks; %d left out'
              % (len(pairs), len(pair_chunks), est, est / max(1, len(PAIRS)), len(PAIRS), len(tables), len(table_chunks), len(skipped)))
        for c in pair_chunks[:5]:
            print('  longest: ~%.0f min %s' % (estimate(c, times) / 60, ' '.join(x[0] for x in c)))
        print('tables: ' + ' '.join(x[0] for x in tables))
        return 0

    lock = threading.Lock()
    results = {}
    counter = [0]

    def record(name, state, run, detail=''):
        with lock:
            results[name] = (state, run, detail)
            with open(OUT + '/done.tsv', 'a', encoding='utf-8') as f:
                f.write('\t'.join((name, state, run, detail)) + '\n')

    def next_id():
        with lock:
            counter[0] += 1
            return PREFIX + '%03d' % counter[0]

    def host_log(run):
        for f in sorted(os.listdir(L + '/logs')):
            if f.endswith('-%s.log' % run):
                t = open(L + '/logs/' + f, encoding='utf-8', errors='replace').read()
                if re.search(r'BOT run %s started as Host' % re.escape(run), t):
                    return t
        return ''

    def run_chunk(chunk, run, pair=None):
        sf = OUT + '/%s.script' % run
        with open(sf, 'w', encoding='utf-8', newline='\n') as f:
            f.write(script(chunk))
        limit = time_limit(chunk, times)
        if pair:
            cmd = "& '%s/onepair.ps1' -Local '%s' -Pair %d -Id %s -Dll '%s' -Scenarios (Get-Content -Raw '%s') -TimeoutMin %d" % (HERE, L, pair, run, dll, sf, limit)
            res = L + ('/autotest' if pair == 1 else '/autotest%d' % pair) + '/result-%s.txt' % run
        else:
            cmd = "& '%s/tablerun.ps1' -Local '%s' -Id %s -Size %d -Fixtures -Dll '%s' -Scenarios (Get-Content -Raw '%s') -TimeoutMin %d" % (HERE, L, run, chunk[0][2], dll, sf, limit)
            res = L + '/autotest/result-%s.txt' % run
        with open(OUT + '/%s.out' % run, 'w', encoding='utf-8') as f:
            subprocess.run(['pwsh', '-NoProfile', '-Command', cmd], stdout=f, stderr=subprocess.STDOUT)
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
        rest = []
        past = False
        for n, tag, size in chunk:
            s = steps.get(n)
            counts = '%d/%d/%d' % (s['PASS'], s['FAIL'], s['SKIP']) if s else '0/0/0'
            if not finished and n == stuck:
                record(n, 'HUNG-OR-CRASHED', run, counts)
                past = True
            elif not finished and past:
                rest.append((n, tag, size))
            elif not s:
                record(n, 'NO-STEPS', run, counts)
            elif s['FAIL']:
                record(n, 'FAIL', run, counts + ' ' + first.get((n, 'FAIL'), ''))
            elif not s['PASS']:
                record(n, 'SKIPPED', run, counts + ' ' + first.get((n, 'SKIP'), ''))
            else:
                record(n, 'PASS', run, counts + ((' ' + first[(n, 'SKIP')]) if (n, 'SKIP') in first else ''))
        return rest

    def summary():
        with lock:
            by = collections.defaultdict(list)
            for n, v in results.items():
                by[v[0]].append((n, v))
            total = len(pairs) + len(tables)
            lines = ['# Full suite', git('log', '--oneline', '-1', REF).strip(),
                     '%d of %d scenarios run so far; %d left out; pairs %s' % (len(results), total, len(skipped), ','.join(map(str, PAIRS))),
                     ', '.join('%s %d' % (k, len(v)) for k, v in sorted(by.items()))]
            for k in ('HUNG-OR-CRASHED', 'FAIL', 'NO-STEPS', 'SKIPPED'):
                lines += ['', '## ' + k] + ['- %s [%s] %s' % (n, v[1], v[2]) for n, v in sorted(by.get(k, []))]
            reasons = collections.Counter(re.sub(r'^.*?-> skip: ', '', v[2])[:90] for v in results.values() if '-> skip: ' in v[2])
            lines += ['', '## Skip reasons (first per scenario)'] + ['- %d x %s' % (c, r) for r, c in reasons.most_common()]
            lines += ['', '## Left out'] + ['- %s: %s' % kv for kv in sorted(skipped.items())]
            open(OUT + '/summary.md', 'w', encoding='utf-8').write('\n'.join(lines) + '\n')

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
        # The table uses copies a-d (pairs 1 and 2). It runs first, so pair 3 is never idle while it does; then
        # pairs 1 and 2 join the pair queue.
        for c in table_chunks:
            while c:
                c = run_chunk(c, next_id())
            summary()
        inner = [threading.Thread(target=pair_worker, args=(p,)) for p in PAIRS if p in (1, 2)]
        for t in inner:
            t.start()
        for t in inner:
            t.join()

    threads = [threading.Thread(target=tables_then_pairs)] + [threading.Thread(target=pair_worker, args=(p,)) for p in PAIRS if p not in (1, 2)]
    for t in threads:
        t.start()
    for t in threads:
        t.join()
    summary()
    open(OUT + '/finished.txt', 'w').write('done\n')
    return 0


if __name__ == '__main__':
    sys.exit(selftest() if '--selftest' in sys.argv else main())
