#!/usr/bin/env python3
"""Co-op readiness scorecard: one page per day, by game area, plus a summary of progress over time.

Game-free and PC-free: it reads only what other tools already wrote.

  python3 -I tools/scorecard/scorecard.py --data <dir> --out <dir> [--day YYYY-MM-DD | --all] [--repo .]

<data> holds (each optional; a missing one leaves its columns empty and says so on the page):
  test-history.tsv   the PC's result history (local\\test-history.tsv): time<TAB>commit<TAB>scenario<TAB>result<TAB>run
  triage.tsv         failure triage: scenario<TAB>class<TAB>PR<TAB>merged(yes/no/open)<TAB>cause[<TAB>date]
                     class a = test/set-up fault, b = real co-op bug, c = cascade from an earlier scenario, d/? = unknown
  prs.tsv            merged pull requests: number<TAB>merged_at (UTC ISO)<TAB>title  (tools/scorecard/fetch-prs.sh)
Days are Pacific time (the PC's clock and the owner's). Scenario files are read from git as they stood at the end of
each day, so a past day's page counts only the scenarios that existed then.

What is measured and what is a formula is written on every page (section "How to read this").
"""
import argparse, collections, datetime, html, os, re, subprocess, sys

PT = datetime.timedelta(hours=-8)   # PST; the project runs in December (no DST handling needed for a date label)
PASSING = ('PASS',)   # PASS-SKIPS is 'hollow' (2026-12-10): it skipped steps, so it did not show what it was written for

STORY = ['Prologue', 'Chapter 1', 'Chapter 2', 'Chapter 3', 'Chapter 4', 'Chapter 5', 'Chapter 6', 'Chapter 7',
         'Epilogue', "DLC: Varnhold's Lot", 'DLC: Beneath the Stolen Lands', 'DLC: Wildcards', 'DLC: general']
SYSTEMS = ['Combat and spells', 'Dialog, cutscenes and choices', 'Camp, rest and time', 'Kingdom', 'World map and travel',
           'Saves and reload', 'Party and companions', 'Loot, items and trade', 'Multiplayer session (join, lag, N players)',
           'Other']
TOOLING = 'Tooling (not scored)'

SYSTEM_WORDS = [  # (area, name prefixes/words); first match wins, after story areas
    ('Saves and reload', 'save load reload backup roundsave savedie savebuff skipautosave hostsave solo-backup diskroom '
                         'repair blackbox'),
    ('Kingdom', 'kingdom advisor artisan coronation throne alliance'),
    ('Camp, rest and time', 'camp rest sleep hour clock time-weather weather rng-gens timeskip deadline day-triggered'),
    ('World map and travel', 'map travel area-follow area-parts zone edge portal gate arena-teleport skip-catchup '
                             'proximity formation motion facing climb link'),
    ('Dialog, cutscenes and choices', 'dialog choice scene cutscene book interchapter story romance influence quest '
                                      'journal decide script dynscene box-speaker scenetalk random-pick siding align '
                                      'candle key- walkup lantern raven jaethal shrewish curse'),
    ('Party and companions', 'party companion pet mercenary forced-party gear owner detach wearer encumbrance levelup '
                             'respec raise onesided portraits'),
    ('Loot, items and trade', 'loot sell vendor stash item dlcitems trap spawn-trade'),
    ('Combat and spells', 'attack tb- spawn fight combat crowd summon spellcast cast confusion berserk boss sr- abil buff '
                          'dispel energy fizzle gaze holdslow poison prone ray polymorph pit timed-buff turns auto-check '
                          'autopause duel npc-brawl area-moving-target healthtrig size-change stealth perception guard '
                          'ambush pool-wave disease deaths-door mirror spellprep negl faction'),
    ('Multiplayer session (join, lag, N players)', 'n- join rejoin drop lag host- client sync pause who-paused refusal '
                                                   'requestwait held stophold menu toggles layout switches rules copy '
                                                   'achievements playreport reports exit p2- click inspect objects-same '
                                                   're- precheck'),
]


def area_of(name, head):
    """The game area one scenario tests, from its name and its "# fixture:" header."""
    if re.match(r'(build|check)-|bp-dump|scene-tour|hookcheck|soak-|fuzz-|steam-|field-', name):
        return TOOLING
    fx = re.search(r'^# *fixture: *(\S+)(?: chapter (\d))?', head, re.M)
    tag = fx.group(1) if fx else ''
    for key in (name, tag):
        if re.match(r'(varnhold|dlc2-|lostlarn)', key):
            return "DLC: Varnhold's Lot"
        if re.match(r'(dlc3-|dungeon-)', key):
            return 'DLC: Beneath the Stolen Lands'
        if re.match(r'(wildcards|twins)', key):
            return 'DLC: Wildcards'
        if re.match(r'prologue', key):
            return 'Prologue'
        if re.match(r'epilogue', key):
            return 'Epilogue'
        if re.match(r'(nyrissa)', key):
            return 'Chapter 7'
        if re.match(r'(irovetti|late-synth)', key):
            return 'Chapter 6'
        m = re.match(r'ch(\d)', key)
        if m:
            return 'Chapter ' + m.group(1)
    if name.startswith('dlc-'):
        return 'DLC: general'
    for area, words in SYSTEM_WORDS:
        for w in words.split():
            if name == w or name.startswith(w if w.endswith('-') else w + '-') or name.startswith(w) and len(w) > 3:
                return area
    return 'Other'


def players_of(head, body):
    """Copies the scenario needs: 2, or the table size (same rule as tools/fullsuite/fullsuite.py classify)."""
    size = 2
    m = re.search(r'table of (\d)', head)
    if m and re.search(r'^C[23] ', body, re.M):
        size = int(m.group(1))
    p = re.search(r'^# *players: *(\d)', head, re.M)
    if p:
        size = max(size, int(p.group(1)))
    return min(size, 4)


# ------------------------------------------------------------------ inputs

def git(repo, *args):
    return subprocess.run(['git', '-C', repo] + list(args), capture_output=True, text=True, check=True).stdout


def day_end_commit(repo, day):
    """The last commit on the checked-out history at the end of `day` (Pacific)."""
    until = (datetime.datetime.combine(day, datetime.time(23, 59, 59)) - PT).strftime('%Y-%m-%dT%H:%M:%SZ')
    return git(repo, 'rev-list', '-1', '--before=' + until, 'HEAD').strip()


def scenarios_at(repo, commit):
    """{name: (area, players)} of tests/scenarios/*.txt at `commit`."""
    names = [l for l in git(repo, 'ls-tree', '--name-only', commit, 'tests/scenarios/').split('\n')
             if l.endswith('.txt')]
    if not names:
        return {}
    req = ''.join('%s:%s\n' % (commit, n) for n in names)
    out = subprocess.run(['git', '-C', repo, 'cat-file', '--batch'], input=req.encode(), capture_output=True,
                         check=True).stdout
    res, pos = {}, 0
    for n in names:
        nl = out.index(b'\n', pos)
        size = int(out[pos:nl].split()[2])
        text = out[nl + 1:nl + 1 + size].decode('utf-8', 'replace')
        pos = nl + 1 + size + 1
        head = '\n'.join(l for l in text.splitlines() if l.startswith('#'))
        body = '\n'.join(l for l in text.splitlines() if not l.startswith('#'))
        name = os.path.basename(n)[:-4]
        res[name] = (area_of(name, head), players_of(head, body))
    return res


def read_tsv(path):
    if not path or not os.path.exists(path):
        return None
    with open(path, encoding='utf-8') as f:
        return [l.rstrip('\n').split('\t') for l in f if l.strip() and not l.startswith('#')]


def pt_day_of_utc(iso):
    t = datetime.datetime.strptime(iso[:19], '%Y-%m-%dT%H:%M:%S')
    return (t + PT).date()


# ------------------------------------------------------------------ the numbers of one day

def compute(day, scen, history, triage, prs, hindsight=False):
    """Every number of one day's page. history rows are (time PT, commit, scenario, result, run)."""
    hist = [r for r in (history or []) if r[0][:10] <= day.isoformat()]
    latest, runs_on, ever_pass, first_seen = {}, collections.Counter(), set(), {}
    for r in sorted(hist, key=lambda r: r[0]):
        latest[r[2]] = (r[3], r[0][:10], r[4])
        runs_on[r[0][:10]] += 1
        if r[3] in PASSING:
            if r[2] not in ever_pass:
                first_seen[r[2]] = r[0][:10]
            ever_pass.add(r[2])
    pr_day = {}
    for p in prs or []:
        pr_day[p[0]] = pt_day_of_utc(p[1])
    tri = {}
    for t in sorted(triage or [], key=lambda t: int(t[2]) if t[2].isdigit() else 0):
        when = t[5] if len(t) > 5 and t[5] else None
        if when is None and t[2] in pr_day:
            when = pr_day[t[2]].isoformat()
        if hindsight or when is None or when <= day.isoformat():
            tri[t[0]] = t
    areas = collections.OrderedDict((a, collections.Counter()) for a in STORY + SYSTEMS)
    rows = {}
    for name, (area, players) in scen.items():
        if area == TOOLING:
            continue
        c = areas[area]
        c['n'] += 1
        c['n4'] += players >= 3
        res = latest.get(name)
        cls = tri[name][1] if name in tri else None
        st = 'not run'
        if res:
            c['run'] += 1
            c['run4'] += players >= 3
            if res[0] == 'PASS-SKIPS':
                st = 'hollow'
                c['hollow'] += 1
                if players >= 3:
                    c['fail4_hollow'] += 1
            elif res[0] in PASSING:
                st = 'pass'
                c['pass'] += 1
                c['clean'] += res[0] == 'PASS'
                c['pass4'] += players >= 3
            elif res[0] == 'SKIPPED':
                st = 'skipped'
                c['skipped'] += 1
            else:
                st = {'a': 'test fault', 'c': 'test fault', 'b': 'real bug'}.get(cls, 'not triaged')
                c[st] += 1
                if players >= 3:
                    c['fail4_' + st] += 1
        rows[name] = (area, players, st, res, cls)
    # Index formulas (see "How to read this"): test faults and skips are neither passes nor failures.
    def share(c, four=False):
        if four:
            judged = c['pass4'] + c['fail4_real bug'] + c['fail4_not triaged'] + c['fail4_hollow']
            return c['pass4'] / judged if judged else None
        judged = c['pass'] + c['real bug'] + c['not triaged'] + c['hollow']
        return c['pass'] / judged if judged else None
    idx = {}
    vals = [share(c) for c in areas.values() if c['n']]
    idx['play2'] = sum(v for v in vals if v is not None) / len(vals) if vals else 0.0   # unrun area counts 0
    if not hist:   # no PC result yet: no in-game number at all (not 0)
        idx['play2'] = None
    tot = collections.Counter()
    for c in areas.values():
        tot.update(c)
    t4 = share(tot, four=True)
    areas4 = sum(1 for c in areas.values() if c['run4'])
    idx['play4'] = None if idx['play2'] is None else (
        idx['play2'] * (t4 if t4 is not None else 0) * (0.5 + 0.5 * areas4 / max(1, len(vals))))
    done = [c['clean'] / c['n'] for c in areas.values() if c['n']]
    idx['done'] = (sum(done) / len(done) if done else 0.0) if hist else None
    idx['t4'] = t4
    idx['areas4'] = areas4
    idx['areas'] = len(vals)
    day_s = day.isoformat()
    today = {
        'results': runs_on.get(day_s, 0),
        'first_pass': sorted(n for n, d in first_seen.items() if d == day_s and n in scen and scen[n][0] != TOOLING),
        'prs': sorted((p for p in prs or [] if pt_day_of_utc(p[1]) == day), key=lambda p: int(p[0])),
        'realfix': sorted({t[2] for t in triage or [] if t[1] == 'b' and t[2] in pr_day and pr_day[t[2]] == day}),
    }
    fixes = {}
    for t in triage or []:
        if t[1] == 'b':
            fixes[t[0]] = '#%s %s' % (t[2], 'merged' if t[2] in pr_day and pr_day[t[2]] <= day else 'not merged')
    return dict(day=day, areas=areas, tot=tot, idx=idx, rows=rows, today=today, fixes=fixes, have_hist=history is not None,
                have_tri=triage is not None, have_prs=prs is not None, scen_n=sum(1 for v in scen.values()
                                                                                  if v[0] != TOOLING))


# ------------------------------------------------------------------ pages

def pct(x):
    return '–' if x is None else '%d%%' % round(100 * x)


def page(d, prev):
    a, i, t = d['areas'], d['idx'], d['today']
    def delta(k):
        if not prev or prev['idx'][k] is None or i[k] is None:
            return ''
        v = round(100 * i[k]) - round(100 * prev['idx'][k])
        return ' (%+d)' % v
    L = ['# Co-op readiness scorecard, %s' % d['day'].isoformat(), '',
         'Made by `tools/scorecard/scorecard.py` from the PC result history, the failure triage and the merged pull '
         'requests, as they stood at the end of this day (Pacific time). Numbers marked *formula* combine measured '
         'counts with fixed weights (see the end of the page); everything else is a count.', '',
         '## Headline', '',
         '| | Value | Change from the day before |', '|---|---|---|',
         '| Playable, 2 players (*formula*) | %s | %s |' % (pct(i['play2']), delta('play2').strip(' ()') or '–'),
         '| Playable, 4 players (*formula*) | %s | %s |' % (pct(i['play4']), delta('play4').strip(' ()') or '–'),
         '| Playable 2 / 4 players, with the newest triage applied to this day\'s results (*formula*) | %s / %s | |'
         % (pct(i.get('play2h')), pct(i.get('play4h'))),
         '| Done (*formula*: clean passes over all scenarios) | %s | %s |' % (pct(i['done']),
                                                                           delta('done').strip(' ()') or '–'),
         '| Scenarios (scored / run on the PC / latest pass) | %d / %d / %d | |' % (d['scen_n'], d['tot']['run'],
                                                                                d['tot']['pass']),
         '| Latest failures: real bug / test fault / not triaged | %d / %d / %d | |' % (
             d['tot']['real bug'], d['tot']['test fault'], d['tot']['not triaged']),
         '| Hollow passes (passed with skipped steps; count as not passing) | %d | |' % d['tot']['hollow'],
         '| 3-4 player table scenarios (scored / run / pass) | %d / %d / %d | |' % (d['tot']['n4'], d['tot']['run4'],
                                                                                 d['tot']['pass4']),
         '| Areas with a 3-4 player run | %d of %d | |' % (i['areas4'], i['areas']), '']
    if not d['have_hist']:
        L += ['_No PC result history was available for this day: the in-game columns are empty._', '']
    L += ['## By game area', '',
          '| Area | Scenarios | Run on PC | Latest pass | Pass rate (run) | Real bug | Test fault | Not triaged | '
          'Hollow | Skipped | 3-4p scenarios (run/pass) |',
          '|---|---|---|---|---|---|---|---|---|---|---|']
    for group, names in (('Story', STORY), ('Systems', SYSTEMS)):
        L.append('| **%s** | | | | | | | | | | |' % group)
        for n in names:
            c = a[n]
            if not c['n']:
                L.append('| %s | 0 | | | | | | | | | |' % n)
                continue
            L.append('| %s | %d | %d | %d | %s | %d | %d | %d | %d | %d | %d (%d/%d) |' % (
                n, c['n'], c['run'], c['pass'], pct(c['pass'] / c['run'] if c['run'] else None), c['real bug'],
                c['test fault'], c['not triaged'], c['hollow'], c['skipped'], c['n4'], c['run4'], c['pass4']))
    L += ['', '## This day', '',
          '- PC results recorded: %d' % t['results'],
          '- Scenarios passing on the PC for the first time: %d%s' % (
              len(t['first_pass']), (' (' + ', '.join(t['first_pass'][:25]) + (', ...' if len(t['first_pass']) > 25
                                                                               else '') + ')') if t['first_pass'] else ''),
          '- Pull requests merged: %d' % len(t['prs']),
          '- Pull requests fixing a real co-op bug (triage class b): %s' % (', '.join('#' + p for p in t['realfix'])
                                                                         or 'none'), '']
    bugs = sorted((n, r) for n, r in d['rows'].items() if r[2] in ('real bug', 'not triaged', 'hollow'))
    if bugs:
        L += ['## Failing now: real bugs, untriaged failures and hollow passes', '',
              '| Scenario | Area | Copies | Latest result | Class | Fix |', '|---|---|---|---|---|---|']
        for n, r in bugs:
            L.append('| %s | %s | %d | %s %s | %s | %s |' % (n, r[0], r[1], r[3][0], r[3][1], r[2],
                                                          d['fixes'].get(n, '') if r[2] == 'real bug' else ''))
        L.append('')
    L += ['## How to read this', '',
          '- **Measured**: every count in the tables (scenario files in git at the end of the day; the PC history\'s '
          'latest result per scenario up to that day; the triage class of the newest fixer pull request that existed '
          'that day; merged pull requests by Pacific date).',
          '- **Pass rate (run)**: latest results that passed with no skipped step over scenarios with any PC result.',
          '- **Hollow**: the latest result passed but skipped steps (PASS-SKIPS), so it did not show what the scenario '
          'was written for (since 2026-12-10). It counts as not passing in every formula until the set-up is fixed.',
          '- **Playable, 2 players** (*formula*): the mean over the %d story and system areas that have scenarios of '
          'passes / (passes + real bugs + untriaged failures + hollow passes). Test faults, cascades and skips count neither way; an '
          'area with no PC result counts 0. Equal weight per area is a choice, not a measurement.' % i['areas'],
          '- **Playable, 4 players** (*formula*): the 2-player value x the same share over 3-4 player table scenarios '
          '(%s now) x (0.5 + 0.5 x areas with a table run / areas), so thin 4-player evidence pulls it down.'
          % pct(i['t4']),
          '- **With the newest triage applied**: the same formulas, but every failure is classed by the newest triage '
          'even if that triage came later. Use it to compare days: the plain value of a day before the triage counts '
          'test faults found later as failures.',
          '- **Done** (*formula*): the mean over areas of clean passes (no skipped step) / all scenarios of the area, '
          'run or not. It reaches 100%% only when every scenario of every area passes cleanly in the game.',
          '- Scenarios are not equal in size, and an area with few scenarios is thinly tested even at 100%. A pass '
          'means the bot\'s checks held on two (or 3-4) copies on one PC, not that a human session went well.',
          '- Tooling scenarios (fixture builders and checks, soak, fuzz, Steam two-account, field trips, dumps) are '
          'left out of every number.', '']
    return '\n'.join(L)


def summary(days):
    L = ['# Co-op readiness over time', '',
         'One line per day (Pacific time), from `tools/scorecard/scorecard.py`. Daily pages: `<date>.md` beside this '
         'file. Playable and Done are *formulas* over measured counts (each daily page says how); a day before '
         '2026-12-07 has no PC result history (earlier game runs on the Mac were not recorded in it), so it shows – for the '
         'in-game numbers. \"Newest triage\" re-reads each day\'s failures with the triage known now, which is the fair '
         'way to compare days.', '',
         '| Day | Playable 2p | Playable 4p | 2p / 4p, newest triage | Done | Scenarios | Run on PC | Latest pass | Real bug | Test fault | '
         'Not triaged | PC results that day | First passes | PRs merged |',
         '|---|---|---|---|---|---|---|---|---|---|---|---|---|---|']
    for d in days:
        i, t, tt = d['idx'], d['tot'], d['today']
        L.append('| [%s](%s.md) | %s | %s | %s / %s | %s | %d | %d | %d | %d | %d | %d | %d | %d | %d |' % (
            d['day'], d['day'], pct(i['play2']), pct(i['play4']), pct(i['play2h']), pct(i['play4h']), pct(i['done']),
            d['scen_n'], t['run'], t['pass'],
            t['real bug'], t['test fault'], t['not triaged'], tt['results'], len(tt['first_pass']), len(tt['prs'])))
    return '\n'.join(L) + '\n'


def summary_html(days):
    """A self-contained page with one line chart of the three indices and the summary table."""
    W, H, P = 760, 260, 40
    n = len(days)
    def xy(k, v):
        x = P + (W - 2 * P) * (k / max(1, n - 1))
        y = H - P - (H - 2 * P) * v
        return '%.1f,%.1f' % (x, y)
    series = [('play2h', 'Playable, 2 players', '#2a6fdb'), ('play4h', 'Playable, 4 players', '#d9822b'),
              ('done', 'Done', '#3a9d5d')]
    svg = ['<svg viewBox="0 0 %d %d" role="img" aria-label="Readiness over time">' % (W, H)]
    for g in (0, .25, .5, .75, 1):
        y = H - P - (H - 2 * P) * g
        svg.append('<line x1="%d" x2="%d" y1="%.1f" y2="%.1f" class="grid"/><text x="%d" y="%.1f" class="ax">%d%%'
                   '</text>' % (P, W - P, y, y, 4, y + 4, g * 100))
    for k, d in enumerate(days):
        if n <= 16 or k % 2 == 0:
            x = P + (W - 2 * P) * (k / max(1, n - 1))
            svg.append('<text x="%.1f" y="%d" class="ax" text-anchor="middle">%s</text>' % (x, H - 12,
                                                                                            d['day'].strftime('%b %d')))
    for key, label, col in series:
        pts = ' '.join(xy(k, d['idx'][key]) for k, d in enumerate(days) if d['idx'][key] is not None)
        svg.append('<polyline points="%s" fill="none" stroke="%s" stroke-width="2.5"/>' % (pts, col))
        for k, d in enumerate(days):
            if d['idx'][key] is None:
                continue
            svg.append('<circle cx="%s" cy="%s" r="3" fill="%s"><title>%s %s: %s</title></circle>' % (
                *xy(k, d['idx'][key]).split(','), col, label, d['day'], pct(d['idx'][key])))
    svg.append('</svg>')
    legend = ''.join('<span><i style="background:%s"></i>%s</span>' % (c, l) for _, l, c in series)
    rows = []
    for d in days:
        i, t, tt = d['idx'], d['tot'], d['today']
        rows.append('<tr><td>%s</td>%s</tr>' % (d['day'], ''.join('<td>%s</td>' % v for v in (
            pct(i['play2']), pct(i['play4']), pct(i['play2h']) + ' / ' + pct(i['play4h']), pct(i['done']), d['scen_n'],
            t['run'], t['pass'], t['real bug'],
            t['test fault'], t['not triaged'], tt['results'], len(tt['first_pass']), len(tt['prs'])))))
    last = days[-1]
    arows = []
    for a, c in last['areas'].items():
        if c['n']:
            arows.append('<tr><td>%s</td>%s</tr>' % (html.escape(a), ''.join('<td>%s</td>' % v for v in (
                c['n'], c['run'], c['pass'], pct(c['pass'] / c['run'] if c['run'] else None), c['real bug'],
                c['test fault'], c['not triaged'], '%d/%d/%d' % (c['n4'], c['run4'], c['pass4'])))))
    return '''<!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><title>Co-op readiness over time</title>
<meta name="claude:search" content="A daily readiness scorecard for a game co-op mod: a line chart of playable and done percentages by day, headline figures, a table by game area and a table by day. Like a project health dashboard or test report.">
<meta name="viewport" content="width=device-width,initial-scale=1">
<link rel="stylesheet" href="https://fonts.googleapis.com/css2?family=Manrope:wght@400;600;700&display=swap"><style>
/* VOICE audit report: finding first, calm. IDEA a test lab's daily readout. PICTURE the readiness lines over time.
   COLOUR white/ink, one warm yellow slab behind the key figure, slate. TYPE Manrope. LAYOUT figure, chart, tables. */
:root{color-scheme:light dark;--bg:light-dark(#fff,#101418);--ink:light-dark(#101418,#e9edf1);--mut:light-dark(#5b6670,#9aa6b1);
--line:light-dark(#e4e7ea,#2a3138);--slab:#ffd84a}
:root[data-theme=light]{color-scheme:light}:root[data-theme=dark]{color-scheme:dark}
*{box-sizing:border-box;min-width:0}
body{margin:0;background:var(--bg);color:var(--ink);font:16px/1.55 Manrope,system-ui,sans-serif;overflow-x:clip}
main{max-width:1100px;margin:0 auto;padding:clamp(20px,4vw,48px) max(4vw,16px)}
h1{font-size:clamp(28px,4vw,40px);line-height:1.05;margin:0 0 .5rem;text-wrap:balance}h2{font-size:20px;margin:2.2rem 0 .6rem}
p{color:var(--mut);max-width:70ch;margin:.4rem 0}
.kpi{display:flex;gap:12px;flex-wrap:wrap;margin:1.2rem 0}.kpi div{padding:.7rem 1rem;min-width:9.5rem;border:1px solid var(--line);border-radius:8px}
.kpi div:first-child{background:var(--slab);color:#101418;border-color:var(--slab)}.kpi div:first-child small{color:#3a3f44}
.kpi b{display:block;font-size:clamp(26px,3.4vw,34px);font-variant-numeric:tabular-nums}.kpi small{color:var(--mut);font-size:13px}
svg{width:100%%;height:auto;display:block}.grid{stroke:var(--line)}.ax{fill:var(--mut);font-size:11px}
.legend span{margin-right:1rem;color:var(--mut);font-size:13px;white-space:nowrap}.legend i{display:inline-block;width:10px;height:10px;border-radius:2px;margin-right:5px}
.scroll{overflow-x:auto}
table{border-collapse:collapse;width:100%%;font-size:14px;font-variant-numeric:tabular-nums}th,td{border-bottom:1px solid var(--line);padding:5px 7px;text-align:right;white-space:nowrap}
th:first-child,td:first-child{text-align:left}th{color:var(--mut);font-weight:600;font-size:13px}
@media(max-width:600px){table{font-size:13px}}
</style></head><body><main>
<h1>Co-op readiness over time</h1>
<p>Latest: %s. Playable and Done are formulas over measured counts (in-game results on the test PC, failure triage,
merged pull requests); the daily scorecard pages say exactly how. Days before 2026-12-07 have no PC result history.</p>
<p>The chart uses the newest triage for every day, so days compare fairly.</p>
<div class="kpi"><div><small>Playable, 2 players</small><b>%s</b></div><div><small>Playable, 4 players</small><b>%s</b></div>
<div><small>Done</small><b>%s</b></div><div><small>Real bugs failing now</small><b>%d</b></div></div>
<div class="legend">%s</div>%s
<h2>Latest day by area</h2><div class="scroll"><table><tr><th>Area</th><th>Scenarios</th><th>Run</th><th>Pass</th><th>Pass rate</th><th>Real bug</th><th>Test fault</th><th>Not triaged</th><th>3-4p n/run/pass</th></tr>%s</table></div>
<h2>By day</h2><div class="scroll"><table><tr><th>Day</th><th>Play 2p</th><th>Play 4p</th><th>2p/4p newest triage</th><th>Done</th><th>Scenarios</th><th>Run</th><th>Pass</th><th>Real bug</th><th>Test fault</th><th>Not triaged</th><th>PC results</th><th>First passes</th><th>PRs</th></tr>%s</table></div>
</main></body></html>''' % (last['day'], pct(last['idx']['play2']), pct(last['idx']['play4']), pct(last['idx']['done']),
                     last['tot']['real bug'], legend, '\n'.join(svg), '\n'.join(arows), '\n'.join(rows))


# ------------------------------------------------------------------ main

def selftest():
    ok = True
    def check(c, what):
        nonlocal ok
        if not c:
            ok = False
            print('FAIL', what)
    check(area_of('ch5-bard-defection', '') == 'Chapter 5', 'chapter from the name')
    check(area_of('choice-faction', '# fixture: ch3-renown chapter 3') == 'Chapter 3', 'chapter from the fixture')
    check(area_of('dlc2-hire-4', '') == "DLC: Varnhold's Lot", 'Varnhold')
    check(area_of('build-ch1-end', '') == TOOLING and area_of('soak-fight', '') == TOOLING, 'tooling left out')
    check(area_of('camp-watch', '') == 'Camp, rest and time', 'camp')
    check(area_of('kingdom-table', '') == 'Kingdom', 'kingdom')
    check(area_of('n-dialog', '') == 'Multiplayer session (join, lag, N players)', 'n-player')
    check(players_of('# players: 3', 'H x') == 3 and players_of('# Needs: a table of 4', 'C3 ping') == 4
          and players_of('# x', 'H y') == 2, 'players')
    day = datetime.date(2026, 12, 9)
    scen = {'a-x': ('Combat and spells', 2), 'b-y': ('Kingdom', 4), 'c-z': ('Kingdom', 2)}
    hist = [['2026-12-09T10:00:00', '?', 'a-x', 'PASS', 'r'], ['2026-12-09T10:00:00', '?', 'b-y', 'FAIL', 'r'],
            ['2026-12-09T11:00:00', '?', 'c-z', 'FAIL', 'r']]
    tri = [['c-z', 'a', '1', 'yes', 'set-up', '2026-12-09'], ['b-y', 'b', '2', 'yes', 'bug', '2026-12-10']]
    d = compute(day, scen, hist, tri, [])
    check(d['tot']['test fault'] == 1 and d['tot']['not triaged'] == 1, 'triage dated after the day is not used')
    check(abs(d['idx']['play2'] - 0.5) < 1e-9, 'play2: combat 1/1, kingdom 0/1 (test fault neutral) -> 50%')
    check(d['idx']['play4'] == 0, 'play4: the only table scenario failed')
    d = compute(day, {'h-x': ('Combat and spells', 2), 'p-x': ('Combat and spells', 2)},
                [['2026-12-09T10:00:00', '?', 'h-x', 'PASS-SKIPS', 'r'], ['2026-12-09T10:00:00', '?', 'p-x', 'PASS', 'r']], [], [])
    check(d['tot']['hollow'] == 1 and d['tot']['pass'] == 1 and d['rows']['h-x'][2] == 'hollow', 'a pass with skips is hollow')
    check(abs(d['idx']['play2'] - 0.5) < 1e-9, 'play2: a hollow pass counts as not passing (1 of 2)')
    print('scorecard selftest: ' + ('ok' if ok else 'FAILED'))
    return 0 if ok else 1


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--data', help='folder with test-history.tsv, triage.tsv, prs.tsv')
    ap.add_argument('--out', help='folder for <date>.md, SUMMARY.md, summary.html')
    ap.add_argument('--repo', default=os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
    ap.add_argument('--day', help='one day (default: yesterday, Pacific); pages of earlier days are rebuilt too')
    ap.add_argument('--first', default='2026-11-27', help='first day of the summary')
    ap.add_argument('--selftest', action='store_true')
    a = ap.parse_args()
    if a.selftest:
        return selftest()
    if not a.data or not a.out:
        ap.error('--data and --out are needed')
    last = (datetime.date.fromisoformat(a.day) if a.day
            else (datetime.datetime.utcnow() + PT).date() - datetime.timedelta(days=1))
    history = read_tsv(os.path.join(a.data, 'test-history.tsv'))
    triage = read_tsv(os.path.join(a.data, 'triage.tsv'))
    prs = read_tsv(os.path.join(a.data, 'prs.tsv'))
    os.makedirs(a.out, exist_ok=True)
    days, prev, day = [], None, datetime.date.fromisoformat(a.first)
    cache = {}
    while day <= last:
        commit = day_end_commit(a.repo, day)
        if commit:
            if commit not in cache:
                cache[commit] = scenarios_at(a.repo, commit)
            d = compute(day, cache[commit], history, triage, prs)
            h = compute(day, cache[commit], history, triage, prs, hindsight=True)
            d['idx']['play2h'], d['idx']['play4h'] = h['idx']['play2'], h['idx']['play4']
            with open(os.path.join(a.out, day.isoformat() + '.md'), 'w', encoding='utf-8') as f:
                f.write(page(d, prev))
            days.append(d)
            prev = d
        day += datetime.timedelta(days=1)
    with open(os.path.join(a.out, 'SUMMARY.md'), 'w', encoding='utf-8') as f:
        f.write(summary(days))
    with open(os.path.join(a.out, 'summary.html'), 'w', encoding='utf-8') as f:
        f.write(summary_html(days))
    d = days[-1]
    print('scorecard %s: playable 2p %s, 4p %s, done %s; %d pages in %s' % (
        d['day'], pct(d['idx']['play2']), pct(d['idx']['play4']), pct(d['idx']['done']), len(days), a.out))
    return 0


if __name__ == '__main__':
    sys.exit(main())
