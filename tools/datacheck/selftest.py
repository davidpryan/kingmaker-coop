#!/usr/bin/env python3
"""Self-test of check.py on a tiny made-up data set (runs anywhere, also in CI: needs no game data)."""
import gzip, json, os, subprocess, sys, tempfile
here = os.path.dirname(os.path.abspath(__file__))
with tempfile.TemporaryDirectory() as d:
    os.makedirs(os.path.join(d, 'bpdump-out2'))
    G = lambda c: c * 32
    names = [(G('a'), 'BlueprintBuff', 'GoodBuff'), (G('b'), 'BlueprintUnit', 'Kobold'), (G('c'), 'BlueprintAreaEnterPoint', 'Cave_Enter'),
             (G('d'), 'BlueprintBuff', 'Calm'), (G('f'), 'BlueprintDialog', 'Talk'), (G('1'), 'BlueprintUnlockableFlag', 'DoorOpen'),
             (G('2'), 'BlueprintKingdomEvent', 'ArcaneRankUpto2')]
    open(os.path.join(d, 'blueprint-names.tsv'), 'w').write(''.join('\t'.join(n) + '\n' for n in names))
    buff = {'guid': G('d'), 'type': 'BlueprintBuff', 'name': 'Calm', 'components': [{'$type': 'BuffStatusCondition', 'Condition': 'Confusion'}]}
    with gzip.open(os.path.join(d, 'bpdump-out2', 'abilities.jsonl.gz'), 'wt') as f: f.write(json.dumps(buff) + '\n')
    with gzip.open(os.path.join(d, 'areas.jsonl.gz'), 'wt') as f:
        f.write(json.dumps({'guid': G('9'), 'type': 'BlueprintArea', 'name': 'Cave', 'fields': {}}) + '\n')
        f.write(json.dumps({'guid': G('c'), 'type': 'BlueprintAreaEnterPoint', 'name': 'Cave_Enter', 'fields': {'m_Area': {'$name': 'Cave'}}}) + '\n')
    s = os.path.join(d, 'sc.txt')
    man = os.path.join(d, 'FixtureManifest.cs')   # the rule reads the fixture's area from here (KC_MANIFEST)
    open(man, 'w').write('E("in-cave", "build-in-cave", 1, "Cave", "none", "kingdom no", "x"),\nE("in-hall", "build-in-hall", 1, "Hall", "none", "kingdom no", "x"),\n')
    env = dict(os.environ, KC_MANIFEST=man)
    cases = [  # (line, expected rule or None)
        ('H buff {x} ' + G('a') + ' 10', None), ('H buff {x} ' + G('b') + ' 10', 'guid-type'), ('H buff {x} ' + G('e') + ' 10', 'guid-missing'),
        ('H spawn Kobold near {mine}', None), ('H spawn Dragon near {mine}', 'unit-missing'), ('H spawn enemy near {mine}', None),
        ('H goto-area Cave_Enter', None), ('H goto-area Nowhere|Cav first try', None), ('H goto-area Nowhere|Mine', 'area-missing'),
        ('H buff-apply {x} GoodBuff', None), ('H buff-apply {x} BadBuff', 'buff-missing'),
        ('# The buff Calm (BlueprintBuff, ' + G('d') + ') is quiet', None), ('# The buff Calm (BlueprintBuff, ' + G('a') + ') is quiet', 'claim-mismatch'),
        ('# assume: buff-condition Calm Confusion', None), ('# assume: buff-condition Calm AttackNearest', 'assume-buff'),
        ('H kingdom-event start RankUpto2', None), ('H kingdom-event start audience', 'kingdom-event-missing'), ('H kingdom-event start any', None),
        ('# assume: area-has-entry Cave', None),
        ('H start-dialog Talk Guard', None), ('H start-dialog Chat Guard', 'dialog-missing'),
        ('H fixture-set flag DoorOpen 2', None), ('H fixture-set flag DoorShut 2', 'flag-missing'),
        ('# fixture: in-cave chapter 1\nH goto-area Cave_Enter\nH goto-area home', 'goto-same-area'),   # gate-area-needs-companion, run 9e3c674a
        ('# fixture: in-hall chapter 1\nH goto-area Cave_Enter\nH goto-area home', None),
        ('H goto-area Cave_Enter\nH goto-area home', None), ('# assume: exists BlueprintUnit Dragon', 'assume-exists'),
    ]
    bad = 0
    for line, want in cases:
        open(s, 'w').write(line + '\n')
        r = subprocess.run([sys.executable, '-I', os.path.join(here, 'check.py'), d, s], capture_output=True, text=True, env=env)
        got = [l.split()[2].rstrip(':') if l.startswith('FINDING') else None for l in r.stdout.splitlines() if l.startswith('FINDING')]
        got = got[0] if got else None
        if got != want: bad += 1; print('FAIL %r: wanted %s, got %s\n%s' % (line, want, got, r.stdout))
    print('datacheck selftest: %d cases, %d failed' % (len(cases), bad))
    sys.exit(1 if bad else 0)
