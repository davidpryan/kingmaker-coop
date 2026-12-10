#!/usr/bin/env python3
"""Game-data assumption checks for scenarios (cloud, no game).

Reads the blueprint names list and the blueprint dumps (project files) and checks what each scenario relies on:
  1. a 32-hex guid in a step exists, and has the type its verb needs (buff -> BlueprintBuff, spawn -> BlueprintUnit);
  2. `spawn <Name>`, `goto-area <Name|Alt>`, `buff-apply <who> <Name>` name something that exists (a goto-area line passes
     if one alternative is an exact name or part of a name of an area entry point or area);
  3. a header claim "Name (BlueprintType, guid)" or "Name (guid)" in a comment is true;
  3b. `start-dialog <Name>` names a BlueprintDialog; `fixture-set flag <Name>` names a BlueprintUnlockableFlag (hollow-setups
      2026-12-10: a wrong name only shows as a skip or a fail on the PC);
  3c. `goto-same-area`: a scenario with `# fixture: <tag>` whose first `goto-area <enter point>` goes to the area the fixture
      already stands in (src/FixtureManifest.cs) starts no trip, so a later `goto-area home` skips ("no trip was made from here",
      gate-area-needs-companion, PC run 9e3c674a: the fixture stood inside the lair it was meant to enter);
  4. `# assume:` lines in a header:
       # assume: exists BlueprintBuff SongOfDiscordEnragedBuff
       # assume: buff-condition SongOfDiscordEnragedBuff AttackNearest   (a BuffStatusCondition with that Condition)
       # assume: area-has-entry OldSycamoreOutdoor
Usage: check.py <data-dir> [scenario ...]   (data dir holds blueprint-names.tsv and bpdump-out2/; default: all scenarios)
Known findings that are not fixed yet go in tools/datacheck/known.txt as "<scenario>:<line>: <rule>" and are reported
as "known"; a known entry that no longer fires is an error (so the list shrinks).
"""
import gzip, json, os, re, sys, glob

HEX = re.compile(r'\b[0-9a-f]{32}\b')
KINGDOM_EVENT_TYPES = {'BlueprintKingdomEvent', 'BlueprintKingdomProject', 'BlueprintKingdomUpgrade', 'BlueprintKingdomClaim'}   # BlueprintKingdomEventBase's kinds
KEYWORDS = {'enemy', 'vendor', 'any', 'friend', 'list', 'home', 'ally', 'party', 'near', 'mine', 'try', 'first'}


def load_names(d):
    by_guid, by_name = {}, {}
    with open(os.path.join(d, 'blueprint-names.tsv'), encoding='utf-8') as f:
        for line in f:
            p = line.rstrip('\n').split('\t')
            if len(p) < 3: continue
            by_guid[p[0]] = (p[1], p[2])
            by_name.setdefault(p[2], []).append((p[1], p[0]))
    return by_guid, by_name


def add_dump_guids(d, by_guid, by_name):
    for path in glob.glob(os.path.join(d, 'bpdump-out2', '*.jsonl.gz')):
        with gzip.open(path, 'rt', encoding='utf-8') as f:
            for line in f:
                m = re.match(r'\{"guid":"([0-9a-f]{32})","type":"(\w+)".*?"name":"([^"]*)"', line)
                if m and m.group(1) not in by_guid:
                    by_guid[m.group(1)] = (m.group(2), m.group(3))
                    by_name.setdefault(m.group(3), []).append((m.group(2), m.group(1)))


def load_dump(d, kinds):
    out = {}
    for k in kinds:
        path = os.path.join(d, 'bpdump-out2', k + '.jsonl.gz')
        if not os.path.exists(path): continue
        with gzip.open(path, 'rt', encoding='utf-8') as f:
            for line in f:
                try: o = json.loads(line)
                except ValueError: continue
                out.setdefault(o['name'], []).append(o)
    return out


def steps(path):
    for i, raw in enumerate(open(path, encoding='utf-8', errors='replace'), 1):
        s = raw.strip()
        yield i, raw.rstrip('\n'), s


def strip_side(s):
    return re.sub(r'^(always\s+)?(retry\s+\d+\s+)?([HC*]+\s+)?', '', s)


def find_cond(o, cond, depth=0):
    if isinstance(o, dict):
        if o.get('$type') == 'BuffStatusCondition' and o.get('Condition') == cond: return True
        return any(find_cond(v, cond) for v in o.values())
    if isinstance(o, list): return any(find_cond(v, cond) for v in o)
    return False


def load_manifest(here):
    """tag -> area name from src/FixtureManifest.cs (E("tag", "build", chapter, "Area", ...)); KC_MANIFEST overrides the path (selftest)."""
    path = os.environ.get('KC_MANIFEST') or os.path.join(here, '..', '..', 'src', 'FixtureManifest.cs')
    out = {}
    if os.path.exists(path):
        for m in re.finditer(r'\bE\("([^"]+)",\s*"[^"]*",\s*\d+,\s*"([^"]*)"', open(path, encoding='utf-8').read()):
            out[m.group(1)] = m.group(2)
    return out


def enter_area(name, areas):
    """The area an enter point or area name stands for (exact names only), else None."""
    if name in areas and areas[name]: return name   # an area with entry points
    for a, points in areas.items():
        if name in points: return a
    return None


def check_file(path, by_guid, by_name, buffs, areas, report, manifest=None):
    scen = os.path.basename(path)[:-4]
    def err(i, rule, msg): report.append((scen, i, rule, msg))
    fixture_area, trips, left = None, 0, False
    for i, raw, s in steps(path):
        if not s: continue
        if s.startswith('#'):
            for m in re.finditer(r'(\w+) \((Blueprint\w+), ([0-9a-f]{32})', s):
                n, t, g = m.groups()
                if g not in by_guid: err(i, 'claim-guid', '%s: guid %s not in the names list' % (n, g))
                elif by_guid[g] != (t, n): err(i, 'claim-mismatch', '%s says (%s, %s) but the game has %s' % (n, t, g, by_guid[g]))
            for m in re.finditer(r'(\w+) \(([0-9a-f]{32})\)', s):
                n, g = m.groups()
                if g in by_guid and n.lower() not in by_guid[g][1].lower(): err(i, 'claim-mismatch', '%s says %s but the game names it %s' % (n, g, by_guid[g][1]))
                elif g not in by_guid: err(i, 'claim-guid', '%s: guid %s not in the names list' % (n, g))
            m = re.match(r'#\s*fixture:\s*(\S+)', s)
            if m and manifest: fixture_area = manifest.get(m.group(1))
            m = re.match(r'#\s*assume:\s*(\S+)\s*(.*)', s)
            if m: check_assume(m.group(1), m.group(2).split(), by_name, buffs, areas, err, i)
            continue
        body = strip_side(s)
        parts = body.split()
        if not parts: continue
        verb, args = parts[0], parts[1:]
        want = {'buff': 'BlueprintBuff', 'buff-give': 'BlueprintBuff', 'buff-apply': 'BlueprintBuff', 'spawn': 'BlueprintUnit',
                'area-spawn': 'BlueprintAbilityAreaEffect'}.get(verb)
        for g in HEX.findall(body):
            if g not in by_guid: err(i, 'guid-missing', '%s: %s is not in the names list' % (verb, g))
            elif want and by_guid[g][0] != want: err(i, 'guid-type', '%s wants %s, %s is %s %s' % (verb, want, g, by_guid[g][0], by_guid[g][1]))
        if verb in ('spawn', 'spawn-fight') and args and not HEX.fullmatch(args[0]) and args[0] not in KEYWORDS and not args[0].startswith('{'):
            n = args[0]
            if re.fullmatch(r'[A-Za-z0-9_]+', n) and not any(t == 'BlueprintUnit' for t, _ in by_name.get(n, [])):
                err(i, 'unit-missing', 'spawn %s: no BlueprintUnit with that name' % n)
        if verb == 'buff-apply' and len(args) >= 2 and re.fullmatch(r'[A-Za-z0-9_]+', args[1]) and not HEX.fullmatch(args[1]):
            if not any(t == 'BlueprintBuff' for t, _ in by_name.get(args[1], [])):
                err(i, 'buff-missing', 'buff-apply %s: no BlueprintBuff with that name' % args[1])
        if verb == 'goto-area' and args and args[0] not in ('home', 'list'):
            alts = args[0].split('|')
            ok = any(a in areas for a in alts) or any(a and any(a in n for n in areas) for a in alts)
            if not ok: err(i, 'area-missing', 'goto-area %s: no area entry point or area matches' % args[0])
        if verb == 'goto-area' and args and args[0] not in ('home', 'list') and fixture_area and fixture_area != '*':
            target = enter_area(args[0].split('|')[0], areas)
            if target: trips += 1
            if target and target != fixture_area: left = True
            if target == fixture_area and not left and trips == 1:
                err(i, 'goto-same-area', 'goto-area %s: the fixture already stands in %s, so no trip starts here and a later goto-area home skips' % (args[0], fixture_area))
        if verb == 'start-dialog' and args and re.fullmatch(r'[A-Za-z0-9_]+', args[0]) and not HEX.fullmatch(args[0]):
            if not any(t == 'BlueprintDialog' for t, _ in by_name.get(args[0], [])):
                err(i, 'dialog-missing', 'start-dialog %s: no BlueprintDialog with that name' % args[0])
        if verb == 'fixture-set' and len(args) >= 2 and args[0] == 'flag' and re.fullmatch(r'[A-Za-z0-9_]+', args[1]):
            if not any(t == 'BlueprintUnlockableFlag' for t, _ in by_name.get(args[1], [])):
                err(i, 'flag-missing', 'fixture-set flag %s: no BlueprintUnlockableFlag with that name' % args[1])
        if verb == 'goto-area' and args and args[0] == 'list' and len(args) > 1:
            alts = args[1].split('|')
            if not any(a and any(a in n for n in areas) for a in alts): err(i, 'area-missing', 'goto-area list %s: nothing matches' % args[1])
        if verb == 'kingdom-event' and len(args) >= 2 and args[0] == 'start' and args[1] not in KEYWORDS and re.fullmatch(r'[A-Za-z0-9_-]+', args[1]):
            part = args[1].lower()   # the bot picks by blueprint name part (Botpick.First); display titles do not count (ch2-audience-stuck, 2026-12-10)
            if not any(part in n.lower() for n, v in by_name.items() if any(t in KINGDOM_EVENT_TYPES for t, _ in v)):
                err(i, 'kingdom-event-missing', 'kingdom-event start %s: no kingdom event blueprint name contains it' % args[1])
        if verb in ('buff-list', 'buffs') and len(args) >= 2 and re.fullmatch(r'[A-Za-z0-9_]+', args[1]) and len(args[1]) > 3:
            if not any(args[1].lower() in n.lower() for n, v in by_name.items() if any(t == 'BlueprintBuff' for t, _ in v)):
                err(i, 'buff-filter-empty', '%s %s: no buff name contains it' % (verb, args[1]))


def check_assume(kind, a, by_name, buffs, areas, err, i):
    if kind == 'exists' and len(a) == 2:
        if not any(t == a[0] for t, _ in by_name.get(a[1], [])): err(i, 'assume-exists', 'no %s named %s' % (a[0], a[1]))
    elif kind == 'buff-condition' and len(a) == 2:
        bs = buffs.get(a[0], [])
        if not bs: err(i, 'assume-buff', 'buff %s is not in the dump' % a[0])
        elif not any(find_cond(b, a[1]) for b in bs): err(i, 'assume-buff', 'buff %s has no BuffStatusCondition %s' % (a[0], a[1]))
    elif kind == 'area-has-entry' and len(a) == 1:
        if a[0] not in areas or not areas[a[0]]: err(i, 'assume-area', 'area %s has no entry point' % a[0])
    else:
        err(i, 'assume-syntax', 'unknown assume: %s %s' % (kind, ' '.join(a)))


def main(argv):
    if len(argv) < 2: print(__doc__); return 2
    d = argv[1]
    here = os.path.dirname(os.path.abspath(__file__))
    files = argv[2:] or sorted(glob.glob(os.path.join(here, '..', '..', 'tests', 'scenarios', '*.txt')))
    by_guid, by_name = load_names(d)
    add_dump_guids(d, by_guid, by_name)
    buffs = {k: v for k, v in load_dump(d, ['abilities', 'random', 'misc', 'dialog']).items() if any(o['type'] == 'BlueprintBuff' for o in v)}
    areas = {}
    ap = os.path.join(d, 'areas.jsonl.gz')
    if os.path.exists(ap):
        with gzip.open(ap, 'rt', encoding='utf-8') as f:
            for line in f:
                try: o = json.loads(line)
                except ValueError: continue
                if o['type'] == 'BlueprintArea': areas.setdefault(o['name'], [])
                elif o['type'] == 'BlueprintAreaEnterPoint':
                    areas.setdefault(o['name'], [])
                    ref = (o.get('fields') or {}).get('m_Area') or {}
                    if isinstance(ref, dict) and ref.get('$name'): areas.setdefault(ref['$name'], []).append(o['name'])
    report = []
    manifest = load_manifest(here)
    for p in files: check_file(p, by_guid, by_name, buffs, areas, report, manifest)
    known = set()
    kp = os.path.join(here, 'known.txt')
    if os.path.exists(kp):
        known = {l.strip() for l in open(kp) if l.strip() and not l.startswith('#')}
    bad, used = 0, set()
    for scen, i, rule, msg in report:
        key = '%s:%d: %s' % (scen, i, rule)
        if key in known: used.add(key); print('known  ' + key + ' ' + msg)
        else: bad += 1; print('FINDING ' + key + ' ' + msg)
    if not argv[2:]:
        for k in sorted(known - used): bad += 1; print('STALE known entry (no longer fires): ' + k)
    print('datacheck: %d scenarios, %d findings, %d known' % (len(files), bad, len(used)))
    return 1 if bad else 0

if __name__ == '__main__': sys.exit(main(sys.argv))
