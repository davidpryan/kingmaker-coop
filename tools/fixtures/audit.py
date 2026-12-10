#!/usr/bin/env python3
"""Fixture audit: every "Coop fixture <tag>" save against the fixture manifest (src/FixtureManifest.cs), from the save
files alone (no game, no mono). q886 (2026-12-10): "ch1-olegs" held the prologue throne room and "varnhold-lot" the main
campaign; nothing compared a fixture with what it was meant to be until 21 scenarios had failed on it.

  python3 tools/fixtures/audit.py [<folder or .zks> ...] [--names <blueprint-names.tsv[.gz]>] [--quiet] [--json <out>]
  python3 tools/fixtures/audit.py --selftest

Default folder: /mnt/project-files/fixtures (cloud). On the PC: the host test copy's save folder, or local/fixtures/built.
Reads header.json (Area, CampaignDLC) and player.json (Chapter, Kingdom, PartyCharacters, m_UnlockableFlags, m_QuestBook)
of each .zks. Checks chapter (1 also takes 0: the game writes 11 only when the party walks into Oleg's), area (the whole
blueprint name), dlc, and the entry's "more" pairs: kingdom, kingdom-day, party, flag, quest, objective. companion is not
readable from the save without unit blueprints and is listed as "not checked here". Blueprint names come from
blueprint-names.tsv (guid, type, name; the bpdump tool, /mnt/project-files/blueprint-names.tsv); without it area, flag,
quest and objective checks say "not checked here". The newest save of each tag is the one the bot loads; older ones are
listed as "older, not loaded".

Exit 0 when every fixture found agrees with its entry (missing fixtures and "not checked here" are listed, not failures),
1 when one disagrees or a save does not read, 2 on usage.
"""
import gzip, io, json, os, re, sys, zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
MANIFEST = os.path.join(REPO, 'src', 'FixtureManifest.cs')
ENTRY = re.compile(r'^\s*E\("([^"]*)", "([^"]*)", (-?\d+), "([^"]*)", "([^"]*)", "([^"]*)", "((?:[^"\\]|\\.)*)"\),\s*$')
PREFIX = 'Coop_fixture_'


def read_manifest(path=MANIFEST):
    entries = {}
    with open(path, encoding='utf-8') as f:
        for line in f:
            m = ENTRY.match(line)
            if m:
                tag, build, ch, area, dlc, more, what = m.groups()
                entries[tag] = dict(tag=tag, build=build, chapter=int(ch), area=area, dlc=dlc, more=more, what=what)
    return entries


def file_tag(name):
    """src/Fixture.cs FileTag: the tag of a save file name, '_' back to '-'."""
    i = name.find(PREFIX)
    if i < 0:
        return None
    j = i + len(PREFIX)
    k = j
    while k < len(name) and (name[k].isalnum() or name[k] in '-_'):
        k += 1
    tag = name[j:k].replace('_', '-')
    return tag if tag and len(tag) <= 32 and re.fullmatch(r'[A-Za-z0-9-]+', tag) else None


def read_names(path):
    by_guid, by_name = {}, {}
    if not path or not os.path.exists(path):
        return by_guid, by_name
    op = gzip.open if path.endswith('.gz') else open
    with op(path, 'rt', encoding='utf-8') as f:
        for line in f:
            p = line.rstrip('\n').split('\t')
            if len(p) >= 3:
                by_guid[p[0]] = p[2]
                by_name.setdefault(p[2], []).append((p[0], p[1]))
    return by_guid, by_name


def terms(more):
    """The "more" pairs as (what, args) the way src/Fixturecheck.cs reads them."""
    w = more.split()
    out, i = [], 0
    while i < len(w):
        k = w[i]
        n = 3 if k in ('quest', 'objective', 'flag') else 2
        out.append((k, w[i + 1:i + n]))
        i += n
    return out


def num_holds(have, want):
    return have >= int(want[:-1]) if want.endswith('+') else have == int(want)


def load_json(z, name):
    return json.loads(z.read(name).decode('utf-8-sig'))


def facts_of(path):
    with zipfile.ZipFile(path) as z:
        h = load_json(z, 'header.json')
        p = load_json(z, 'player.json')
    flags = {}
    uf = p.get('m_UnlockableFlags') or {}
    for kv in uf.get('m_UnlockedFlags') or []:
        if isinstance(kv, dict) and 'Key' in kv:
            flags[kv['Key']] = kv.get('Value')
    quests, objectives = {}, {}
    for q in (p.get('m_QuestBook') or {}).get('PersistentQuests') or []:
        if not isinstance(q, dict):
            continue
        qg = q.get('Blueprint')
        quests[qg] = (q.get('m_State') or 'None').lower()
        for o in q.get('PersistentObjectives') or []:
            if isinstance(o, dict):
                objectives[(qg, o.get('Blueprint'))] = (o.get('m_State') or 'None').lower()
    k = p.get('Kingdom')
    return dict(area_guid=h.get('Area'), dlc=h.get('CampaignDLC') or 'None', chapter=int(p.get('Chapter') or 0),
                kingdom=bool(k), kingdom_day=(k or {}).get('CurrentDay') if isinstance(k, dict) else None,
                party=len(p.get('PartyCharacters') or []), flags=flags, quests=quests, objectives=objectives,
                name=h.get('Name'), saved=h.get('SystemSaveTime'))


def chapter_holds(code, wanted):
    if wanted < 0:
        return True
    if wanted == 1 and code == 0:
        return True  # src/Fixture.cs Chapter1Zero
    return code == wanted if wanted == 0 else code // 10 == wanted


def check(entry, f, names):
    """(problems, not_checked, summary) for one save's facts against one entry."""
    by_guid, by_name = names
    bad, unchecked = [], []
    area = by_guid.get(f['area_guid'])
    if not chapter_holds(f['chapter'], entry['chapter']):
        bad.append('chapter %d (should be chapter %d)' % (f['chapter'], entry['chapter']))
    if entry['area'] != '*':
        if area is None:
            unchecked.append('area (guid %s, no blueprint names)' % f['area_guid'])
        elif area.lower() != entry['area'].lower():
            bad.append('area %s (should be %s)' % (area, entry['area']))
    if entry['dlc'] != '*' and f['dlc'].lower() != entry['dlc'].lower():
        bad.append('dlc %s (should be %s)' % (f['dlc'], entry['dlc']))

    def guids(name, kinds):
        return [g for g, t in by_name.get(name, []) if t in kinds]

    for what, a in terms(entry['more']):
        if what == 'kingdom':
            if f['kingdom'] != (a[0] == 'yes'):
                bad.append('kingdom %s (should be %s)' % ('yes' if f['kingdom'] else 'no', a[0]))
        elif what == 'kingdom-day':
            if not f['kingdom'] or f['kingdom_day'] is None or not num_holds(int(f['kingdom_day']), a[0]):
                bad.append('kingdom-day %s (should be %s)' % (f['kingdom_day'], a[0]))
        elif what == 'party':
            if not num_holds(f['party'], a[0]):
                bad.append('party %d (should be %s)' % (f['party'], a[0]))
        elif what == 'flag':
            gs = guids(a[0], ('BlueprintUnlockableFlag',))
            if len(gs) != 1:
                unchecked.append('flag %s (%s)' % (a[0], 'no such name' if not gs else '%d names' % len(gs)))
                continue
            v = f['flags'].get(gs[0], None) if gs[0] in f['flags'] else None
            have = 'unset' if gs[0] not in f['flags'] else str(v)
            ok = (a[1] == 'set' and gs[0] in f['flags']) or (a[1] == 'unset' and gs[0] not in f['flags']) or \
                 (a[1] not in ('set', 'unset') and gs[0] in f['flags'] and str(v) == a[1])
            if not ok:
                bad.append('flag %s %s (should be %s)' % (a[0], have, a[1]))
        elif what == 'quest':
            gs = guids(a[0], ('BlueprintQuest',))
            if len(gs) != 1:
                unchecked.append('quest %s (%s)' % (a[0], 'no such name' if not gs else '%d names' % len(gs)))
                continue
            have = f['quests'].get(gs[0], 'none')
            if have != a[1]:
                bad.append('quest %s %s (should be %s)' % (a[0], have, a[1]))
        elif what == 'objective':
            qn, on = a[0].split('/', 1) if '/' in a[0] else (None, a[0])
            ogs = set(guids(on, ('BlueprintQuestObjective',)))
            qgs = set(guids(qn, ('BlueprintQuest',))) if qn else None
            hits = [(k, s) for k, s in f['objectives'].items() if k[1] in ogs and (qgs is None or k[0] in qgs)]
            if not ogs:
                unchecked.append('objective %s (no such name)' % a[0])
                continue
            if len(ogs) > 1 and qgs is None and len(hits) > 1:
                unchecked.append('objective %s (%d names)' % (a[0], len(ogs)))
                continue
            have = hits[0][1] if hits else 'none'
            if have != a[1]:
                bad.append('objective %s %s (should be %s)' % (a[0], have, a[1]))
        else:
            unchecked.append('%s %s' % (what, ' '.join(a)))
    summary = 'chapter %d, area %s, dlc %s, kingdom %s, party %d' % (
        f['chapter'], area or f['area_guid'], f['dlc'], 'yes' if f['kingdom'] else 'no', f['party'])
    return bad, unchecked, summary


def saves_in(paths):
    out = []
    for p in paths:
        if os.path.isdir(p):
            out += [os.path.join(p, n) for n in sorted(os.listdir(p)) if n.endswith('.zks')]
        elif p.endswith('.zks'):
            out.append(p)
    return out


def audit(paths, names_path, quiet=False, out=sys.stdout):
    manifest = read_manifest()
    names = read_names(names_path)
    if not names[0]:
        print('audit: no blueprint names (%s): area, flag, quest and objective are not checked' % names_path, file=out)
    newest = {}
    for s in saves_in(paths):
        tag = file_tag(os.path.basename(s))
        if tag is None:
            continue
        if tag not in newest or os.path.getmtime(s) > os.path.getmtime(newest[tag]):
            newest[tag] = s
    failed, report = 0, []
    for tag in sorted(newest):
        s = newest[tag]
        e = manifest.get(tag)
        if e is None:
            report.append(('NOENTRY', tag, '%s: no entry in src/FixtureManifest.cs' % os.path.basename(s)))
            failed += 1
            continue
        try:
            f = facts_of(s)
        except Exception as ex:  # a save that does not read is a bad fixture
            report.append(('BAD', tag, '%s does not read: %s' % (os.path.basename(s), ex)))
            failed += 1
            continue
        bad, unchecked, summary = check(e, f, names)
        note = ('; not checked here: ' + ', '.join(unchecked)) if unchecked else ''
        if bad:
            failed += 1
            hint = ('rebuild with tests/scenarios/%s.txt' % e['build']) if e['build'] != '-' else 'no build script: make it by hand'
            report.append(('BAD', tag, '%s: %s [has %s; for %s; %s]%s' % (os.path.basename(s), '; '.join(bad), summary, e['what'], hint, note)))
        else:
            report.append(('ok', tag, '%s (%s)%s' % (os.path.basename(s), summary, note)))
    for tag in sorted(set(manifest) - set(newest)):
        report.append(('missing', tag, 'no save here (build: %s)' % manifest[tag]['build']))
    for kind, tag, text in report:
        if quiet and kind in ('ok', 'missing'):
            continue
        print('%-8s %-20s %s' % (kind, tag, text), file=out)
    n_ok = sum(1 for r in report if r[0] == 'ok')
    n_missing = sum(1 for r in report if r[0] == 'missing')
    print('fixture audit: %d fixture(s) found, %d ok, %d wrong, %d in the manifest but not here' % (len(newest), n_ok, failed, n_missing), file=out)
    return (0 if failed == 0 else 1), report


def selftest():
    import tempfile
    bad = 0

    def ok(c, what):
        nonlocal bad
        print(('ok   ' if c else 'FAIL ') + '[fixture-audit] ' + what)
        bad += 0 if c else 1

    man = read_manifest()
    ok(len(man) >= 45 and man['ch1-olegs']['area'] == 'OlegsTradingPost' and man['ch1-olegs']['chapter'] == 1, 'the manifest reads (%d entries)' % len(man))
    with open(MANIFEST, encoding='utf-8') as fh:
        n_e = sum(1 for l in fh if l.strip().startswith('E("'))
    ok(n_e == len(man), 'every E(...) line of src/FixtureManifest.cs is read (%d of %d): keep one entry per line' % (len(man), n_e))
    ok(file_tag('Manual_80_Coop_fixture_ch1_olegs.zks') == 'ch1-olegs' and file_tag('Manual_1_x.zks') is None, 'file names to tags')
    d = tempfile.mkdtemp()
    names_path = os.path.join(d, 'names.tsv')
    with open(names_path, 'w') as fh:
        fh.write('a1\tBlueprintArea\tJamandisMansionThroneroom\na2\tBlueprintArea\tOlegsTradingPost\n'
                 'f1\tBlueprintUnlockableFlag\tStoneCapital\nq1\tBlueprintQuest\tCursedKing\no1\tBlueprintQuestObjective\t01_LeaveCapital\n'
                 'a3\tBlueprintArea\tCapitalSquare\n')

    def save(name, area, chapter, dlc='None', kingdom=False, flags=(), quests=()):
        path = os.path.join(d, name)
        with zipfile.ZipFile(path, 'w') as z:
            z.writestr('header.json', json.dumps({'Area': area, 'CampaignDLC': dlc, 'Name': name}))
            z.writestr('player.json', json.dumps({'Chapter': chapter, 'Kingdom': {'CurrentDay': 900} if kingdom else None,
                                                  'PartyCharacters': [1, 2, 3, 4, 5, 6],
                                                  'm_UnlockableFlags': {'m_UnlockedFlags': [{'Key': g, 'Value': v} for g, v in flags]},
                                                  'm_QuestBook': {'PersistentQuests': [{'Blueprint': q, 'm_State': s, 'PersistentObjectives': [{'Blueprint': o, 'm_State': os_} for o, os_ in objs]} for q, s, objs in quests]}}))
        return path

    save('Manual_80_Coop_fixture_ch1_olegs.zks', 'a1', 0)                       # q886: the throne room
    save('Manual_81_Coop_fixture_ch1_oleg_defence.zks', 'a2', 11)              # right
    save('Manual_82_Coop_fixture_varnhold_lot.zks', 'a1', 0)                   # main campaign
    save('Manual_83_Coop_fixture_ch3_capital.zks', 'a3', 31, kingdom=True, flags=[('f1', 1)])
    save('Manual_84_Coop_fixture_ch6_cursed_king.zks', 'a3', 61, kingdom=True, quests=[('q1', 'Started', [('o1', 'Completed')])])
    save('Manual_85_Coop_fixture_nosuch_tag.zks', 'a3', 61)
    buf = io.StringIO()
    code, rep = audit([d], names_path, out=buf)
    by = {t: (k, x) for k, t, x in rep}
    text = buf.getvalue()
    ok(code == 1, 'a wrong fixture fails the audit')
    ok(by['ch1-olegs'][0] == 'BAD' and 'area JamandisMansionThroneroom (should be OlegsTradingPost)' in by['ch1-olegs'][1] and 'build-ch1-olegs' in by['ch1-olegs'][1],
       'q886: ch1-olegs in the throne room is named, with the build to rerun (%s)' % by['ch1-olegs'][1])
    ok(by['ch1-oleg-defence'][0] == 'ok', 'Oleg\'s at chapter 11 is ok')
    ok(by['varnhold-lot'][0] == 'BAD' and 'dlc None (should be Varnhold)' in by['varnhold-lot'][1], 'varnhold-lot in the main campaign is wrong')
    ok(by['ch3-capital'][0] == 'ok', 'flag StoneCapital 1 and kingdom yes hold')
    ok(by['ch6-cursed-king'][0] == 'BAD' and 'objective 01_LeaveCapital completed (should be started)' in by['ch6-cursed-king'][1], 'an objective in the wrong state is named')
    ok(by['nosuch-tag'][0] == 'NOENTRY', 'a fixture with no manifest entry is a finding')
    ok(by.get('ch2-kingdom', ('',))[0] == 'missing' and 'in the manifest but not here' in text, 'manifest entries with no save are listed')
    print('FIXTURE AUDIT SELFTEST ' + ('PASSED' if bad == 0 else '%d FAILED' % bad))
    return 0 if bad == 0 else 1


def main(argv):
    if '--selftest' in argv:
        return selftest()
    names = os.environ.get('KC_BP_NAMES') or '/mnt/project-files/blueprint-names.tsv'
    quiet, js, paths, i = False, None, [], 0
    while i < len(argv):
        a = argv[i]
        if a == '--names' and i + 1 < len(argv):
            names = argv[i + 1]; i += 2; continue
        if a == '--json' and i + 1 < len(argv):
            js = argv[i + 1]; i += 2; continue
        if a == '--quiet':
            quiet = True
        elif a.startswith('-'):
            print(__doc__); return 2
        else:
            paths.append(a)
        i += 1
    if not os.path.exists(names) and os.path.exists(names + '.gz'):
        names += '.gz'
    code, rep = audit(paths or ['/mnt/project-files/fixtures'], names, quiet)
    if js:
        with open(js, 'w') as fh:
            json.dump([{'kind': k, 'tag': t, 'text': x} for k, t, x in rep], fh, indent=1)
    return code


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
