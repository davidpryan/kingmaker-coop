#!/usr/bin/env python3
"""PC environment check before a run (owner, 2026-12-10: "avoid basic setup issues, double check settings").

  python3 tools/fullsuite/envcheck.py <local folder> [--pairs 1,2] [--table 4]    problems, one per line; exit 1 when any
  python3 tools/fullsuite/envcheck.py --selftest

<local folder> holds kc-test-a, kc-test-b, ... (docs/test-pairs.md). For every copy the run will use (pair 1 = a/b, 2 = c/d,
3 = e/f; a table = a..d) it checks: the copy and its mod are there (Kingmaker.exe, Mods/KingmakerCoop/KingmakerCoop.dll,
autotest/enable.txt); the same build on every copy (dll hash) and the same Info.json version; pair.txt and port.txt agree inside
a pair and differ between pairs; savefolder.txt (when there) stays inside its own copy; no leftover file that changes what a run
does (autotest/lag.txt, slow.txt, table.txt) and no settings-baseline.txt that differs between copies.
Builds and versions are compared only with --builds (the runner installs the build per chunk, so before the first chunk the
copies may still hold older ones; the join's own check, "Check before playing", compares them at every session).
fullsuite.py calls it before any copy starts and stops on a problem (KC_ENVCHECK=off skips it). Fixtures against the manifest
and scenarios against the preflight are the other gates (fullsuite.py).
"""
import hashlib, os, re, sys, tempfile

PAIR_COPIES = {1: 'ab', 2: 'cd', 3: 'ef'}
STRAY = ('lag.txt', 'slow.txt', 'table.txt')   # in Mods/KingmakerCoop/autotest: a leftover changes what the next run does


def sha(path):
    h = hashlib.sha256()
    with open(path, 'rb') as f:
        for block in iter(lambda: f.read(1 << 20), b''):
            h.update(block)
    return h.hexdigest()[:12]


def read(path):
    try:
        return open(path, encoding='utf-8', errors='replace').read().strip()
    except OSError:
        return None


def copies_for(pairs, table):
    letters = [(p, c) for p in pairs for c in PAIR_COPIES.get(p, '')]
    for c in 'abcd'[:table]:
        if all(c != x for _, x in letters):
            letters.append((0, c))
    return letters


def check(local, pairs=(1, 2), table=4, allow_stray=(), builds_must_match=True):
    problems = []
    used = copies_for(pairs, table)
    builds, versions, baselines, ports, pairids = {}, {}, {}, {}, {}
    for pair, c in used:
        base = os.path.join(local, 'kc-test-' + c)
        mod = os.path.join(base, 'Mods', 'KingmakerCoop')
        name = 'copy ' + c
        if not os.path.isdir(base):
            problems.append('%s: %s is missing' % (name, base)); continue
        if not os.path.exists(os.path.join(base, 'Kingmaker.exe')):
            problems.append('%s: Kingmaker.exe is missing' % name)
        dll = os.path.join(mod, 'KingmakerCoop.dll')
        if not os.path.exists(dll):
            problems.append('%s: the mod is not installed (%s)' % (name, dll))
        else:
            builds[c] = sha(dll)
        if not os.path.exists(os.path.join(mod, 'autotest', 'enable.txt')):
            problems.append('%s: autotest/enable.txt is missing (the bot would not start)' % name)
        info = read(os.path.join(mod, 'Info.json'))
        m = re.search(r'"Version"\s*:\s*"([^"]*)"', info or '')
        versions[c] = m.group(1) if m else '?'
        for f in STRAY:
            if f not in allow_stray and os.path.exists(os.path.join(mod, 'autotest', f)):
                problems.append('%s: leftover autotest/%s (it changes what the next run does; delete it)' % (name, f))
        sf = read(os.path.join(mod, 'savefolder.txt'))
        if sf and (os.path.isabs(sf) or re.match(r'^[A-Za-z]:', sf)):
            inside = os.path.normpath(sf.replace('\\', '/')).lower().startswith(os.path.normpath(base.replace('\\', '/')).lower())
            if not inside:
                problems.append('%s: savefolder.txt points outside its own copy (%s): copies would share saves' % (name, sf))
        baselines[c] = read(os.path.join(mod, 'autotest', 'settings-baseline.txt'))
        if pair:
            pairids.setdefault(pair, {})[c] = read(os.path.join(mod, 'pair.txt'))
            ports.setdefault(pair, {})[c] = read(os.path.join(mod, 'autotest', 'port.txt'))
    if builds_must_match and len(set(builds.values())) > 1:
        problems.append('different builds on the copies: ' + ', '.join('%s %s' % (c, h) for c, h in sorted(builds.items())))
    if builds_must_match and len(set(versions.values())) > 1:
        problems.append('different mod versions in Info.json: ' + ', '.join('%s %s' % (c, v) for c, v in sorted(versions.items())))
    for kind, table_ in (('pair.txt', pairids), ('port.txt', ports)):
        seen = {}
        for pair, d in sorted(table_.items()):
            vals = set(d.values())
            if len(vals) != 1 or None in vals:
                problems.append('pair %d: %s differs or is missing between its copies (%s)' % (pair, kind, ', '.join('%s=%s' % (c, v) for c, v in sorted(d.items()))))
                continue
            v = next(iter(vals))
            if v in seen:
                problems.append('pairs %d and %d have the same %s (%s)' % (seen[v], pair, kind, v))
            seen[v] = pair
    if len(set(baselines.values())) > 1:
        problems.append('settings-baseline.txt differs between the copies (settings-guard would hold them to different values): ' + ', '.join('%s %s' % (c, 'none' if b is None else 'x%d' % len(b.splitlines())) for c, b in sorted(baselines.items())))
    return problems


def selftest():
    bad = 0
    def ok(cond, what):
        nonlocal bad
        print(('ok   ' if cond else 'FAIL ') + what)
        bad += 0 if cond else 1
    def mk(root, c, dll=b'dll', pair=None, port=None, version='0.9.6', extra=()):
        base = os.path.join(root, 'kc-test-' + c); mod = os.path.join(base, 'Mods', 'KingmakerCoop')
        os.makedirs(os.path.join(mod, 'autotest'))
        open(os.path.join(base, 'Kingmaker.exe'), 'w').close()
        open(os.path.join(mod, 'KingmakerCoop.dll'), 'wb').write(dll)
        open(os.path.join(mod, 'Info.json'), 'w').write('{"Version": "%s"}' % version)
        open(os.path.join(mod, 'autotest', 'enable.txt'), 'w').close()
        if pair: open(os.path.join(mod, 'pair.txt'), 'w').write(pair)
        if port: open(os.path.join(mod, 'autotest', 'port.txt'), 'w').write(port)
        for f in extra: open(os.path.join(mod, 'autotest', f), 'w').write('x')
    with tempfile.TemporaryDirectory() as t:
        for c, p, port in (('a', '1', '7777'), ('b', '1', '7777'), ('c', '2', '7778'), ('d', '2', '7778')): mk(t, c, pair=p, port=port)
        ok(check(t, (1, 2), 4) == [], 'four consistent copies: no problem')
    with tempfile.TemporaryDirectory() as t:
        for c, p, port in (('a', '1', '7777'), ('b', '1', '7777'), ('c', '2', '7777'), ('d', '2', '7777')): mk(t, c, pair=p, port=port)
        ok(any('same port.txt' in x for x in check(t)), 'two pairs on one port are named')
    with tempfile.TemporaryDirectory() as t:
        for c, p, port in (('a', '1', '7777'), ('b', '1', '7777')): mk(t, c, pair=p, port=port, dll=b'old' if c == 'b' else b'new', version='0.9.5' if c == 'b' else '0.9.6')
        r = check(t, (1,), 2)
        r = check(t, (1,), 2, builds_must_match=True)
        ok(any('different builds' in x for x in r) and any('different mod versions' in x for x in r), 'different builds and versions are named (%d problems)' % len(r))
    with tempfile.TemporaryDirectory() as t:
        mk(t, 'a', pair='1', port='7777', extra=('lag.txt',)); mk(t, 'b', pair='1', port='7777')
        r = check(t, (1,), 2)
        ok(len(r) == 1 and 'leftover autotest/lag.txt' in r[0], 'a leftover lag.txt is named: %s' % r)
        ok(check(t, (1,), 2, allow_stray=('lag.txt',)) == [], 'unless the run asked for it')
    with tempfile.TemporaryDirectory() as t:
        mk(t, 'a', pair='1', port='7777')
        r = check(t, (1,), 2)
        ok(any('kc-test-b' in x and 'missing' in x for x in r), 'a missing copy is named')
    print('envcheck selftest: %d failed' % bad)
    return 1 if bad else 0


if __name__ == '__main__':
    a = sys.argv[1:]
    if '--selftest' in a:
        sys.exit(selftest())
    if not a:
        print(__doc__); sys.exit(2)
    pairs = tuple(int(x) for x in a[a.index('--pairs') + 1].split(',')) if '--pairs' in a else (1, 2)
    table = int(a[a.index('--table') + 1]) if '--table' in a else 4
    probs = check(a[0], pairs, table, builds_must_match='--builds' in a)
    print('\n'.join(probs) if probs else 'environment: ok')
    sys.exit(1 if probs else 0)
