#!/usr/bin/env python3
"""Dry run of scenarios without the game: walks each scenario's steps through a small model of what the bot and the game
can do, and reports steps that can never happen (no Claude, no game files; CI runs it on every pull request).

  python3 -I tools/scenariolint/lint.py [--changed [base]] [scenario.txt ...]   default: all of tests/scenarios
  python3 -I tools/scenariolint/lint.py --selftest

Findings are `file:line: [rule] text`, exit 1 when there is one. Known, not yet fixed ones go in known.txt as
`<scenario>:<line>: <rule>`; a stale entry is an error. Each rule is one mistake a PC run once paid for (q886,
2026-12-09/10); add a rule and a selftest case whenever a run shows a new kind (CONTEXT.md, "Every mistake becomes a check").
Complements: preflight (words and sides), preflight --static (log lines, fixtures), fullsuite --budget (time), datacheck (game data).
"""
import os, re, sys, subprocess

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, '..', '..'))
SCEN = os.path.join(ROOT, 'tests', 'scenarios')

def steps_of(text):
    """-> [(lineno, always, role, words)]; role H, C or '' (bot words: wait, expect-*, include ...)."""
    out = []
    for i, raw in enumerate(text.splitlines(), 1):
        t = raw.strip()
        if not t or t.startswith('#'): continue
        w = t.split()
        always = False
        if w[0] == 'always': always = True; w = w[1:]
        if w and w[0] == 'retry' and len(w) > 2: w = w[2:]
        if not w: continue
        role = ''
        if w[0] == 'H' or re.fullmatch(r'C(\d|\*|\d-\d)?', w[0]): role = w[0][0]; w = w[1:]
        if w: out.append((i, always, role, w))
    return out

OPENERS = ('talk', 'dialog-open', 'start-dialog', 'play-cutscene', 'spawn-talk')

# Areas that open a conversation on arrival, seen in the game: no state check is made while it is open (the joined copy
# is StoryBusy), so an expect-instep after 'goto-area' into one fails with "no state check arrived" (run 906b
# dlc-scene-capital: CapitalSquare's 'c1_after'). Part of an enter point's name, case ignored.
ARRIVAL_DIALOG = ('CapitalSquare', 'VarnholdDLC2')
DIALOG_ENDERS = ('fixture-dialog-close', 'end-dialog', 'answer')

MANIFEST = os.path.join(ROOT, 'src', 'FixtureManifest.cs')
ENTRY = re.compile(r'^\s*E\("([^"]*)", "([^"]*)", (-?\d+), "([^"]*)", "([^"]*)", "([^"]*)", "((?:[^"\\]|\\.)*)"\),\s*$')
KINGDOM_VERBS = ('kingdom-day', 'kingdom-days', 'kingdom-event', 'kingdom-enter', 'kingdom-stat', 'kingdom-stats', 'kingdom-loads', 'kingdom-resolve', 'kingdom-leave')
KINGDOM_MAKERS = ('kingdom-found', 'kingdom-setup', 'fixture-set', 'fixture-load', 'backup-load', 'load-save', 'fixture-save')

def read_manifest(text=None):
    """src/FixtureManifest.cs (PR 919): tag -> {chapter, area, dlc, more}. {} when the file is not there."""
    if text is None:
        if not os.path.exists(MANIFEST): return {}
        text = open(MANIFEST, encoding='utf-8').read()
    out = {}
    for line in text.splitlines():
        m = ENTRY.match(line)
        if m: out[m.group(1)] = dict(chapter=int(m.group(3)), area=m.group(4), dlc=m.group(5), more=m.group(6))
    return out

def fixture_tags(text):
    tags = []
    for line in text.splitlines():
        m = re.match(r'#\s*fixture:\s*(.*)', line)
        if m:
            for item in re.split(r'[;,]', m.group(1)):
                w = item.split()
                if w: tags.append(w[0])
    return tags

def lint_text(name, text, manifest=None):
    manifest = read_manifest() if manifest is None else manifest
    f = []
    st = steps_of(text)
    strict = None          # like dialog, but only steps that open a real conversation
    dialog = None          # line where a conversation was opened by a step of this scenario
    camp = None            # 'started' after camp-start, 'ended' after camp-end
    picked = set(['host', 'client', 'c1', 'c2', 'c3', 'c4'])
    last_h = last_c = False
    gold = False           # a step of this scenario gave gold before any buy
    arrival = None         # line of a 'goto-area' into an area that opens a conversation on arrival, not yet closed
    won = None             # line of a 'gameover-run Won' (the game then goes to the main menu)
    def add(line, rule, msg): f.append((name, line, rule, msg))
    for line, always, role, w in st:
        v = w[0]
        rest = w[1:]
        # [won-not-gameover] GameOver(Won) goes to the main menu (Player.GameOver IL: Won -> Game.ResetToMainMenu), never the
        # GameOver mode: a 'mode-check GameOver' after it waits its whole window and fails (run 906b q906b019 epilogue-end)
        if role == 'H' and v == 'gameover-run' and rest[:1] and rest[0].lower() == 'won' and not always: won = line
        if role and v == 'mode-check' and rest[:1] and 'GameOver' in rest[0].split(',') and won is not None and not always:
            add(line, 'won-not-gameover', "'mode-check GameOver' after 'gameover-run Won' (line %d): Won sends every copy to the main menu, there is no GameOver mode; check with 'story-end' (run 906b q906b019)" % won)
        # [death-undone] a party member's death that is not final ('down <x> out|dead ... last-ok') out of combat is undone at
        # once by the game (stood up with 1 hit point), so the game over it is meant to cause never comes (run 906b q906b018)
        if role and v == 'down' and 'last-ok' in rest and 'final' not in rest and not always:
            add(line, 'death-undone', "'down ... last-ok' without 'final': out of combat the game stands the member up again and no game over comes; use 'final' or 'H party-wipe confirm' (run 906b q906b018)")
        # [dialog-order] a conversation step with no step of this scenario that opens one before it
        if role and v in ('answer', 'dlgspeaker') and not always and dialog is None and 'if-open' not in rest and 'until-closed' not in rest:
            add(line, 'dialog-order', "'%s %s' with no talk/dialog-open before it in this scenario (use 'if-open', or open one first)" % (role, v))
        if role and v == 'dialog-state' and rest[:1] == ['open'] and dialog is None and not always:
            add(line, 'dialog-order', "'dialog-state open' with no talk/dialog-open before it in this scenario")
        if role and v in OPENERS and not always:
            dialog = line
            if v != 'play-cutscene': strict = line
        if role and v == 'answer' and 'until-closed' in rest: dialog = strict = None
        if role == 'H' and v in ('end-dialog', 'fixture-dialog-close'): dialog = strict = None
        # [arrival-dialog] goto-area into an area that opens a conversation on arrival, then expect-instep with no close between
        if role == 'H' and v == 'goto-area' and not always and rest and rest[0] != 'list' and any(a.lower() in rest[0].lower() for a in ARRIVAL_DIALOG):
            arrival = line
        if role == 'H' and v in DIALOG_ENDERS: arrival = None
        if not role and v == 'expect-instep' and not always and arrival is not None:
            add(line, 'arrival-dialog', "expect-instep after 'goto-area' (line %d) into an area that opens a conversation on arrival, with no 'H fixture-dialog-close' between: no state check is made while it is open (run 906b dlc-scene-capital)" % arrival)
            arrival = None
        # [camp-order] camp-note expect needs a camp that was started and is not ended
        if v in ('camp-start', 'camp-area') and role == 'H': camp = 'started' if v == 'camp-start' else camp
        if v == 'camp-end' and role == 'H': camp = 'ended'
        if v == 'camp-note' and rest[:2] == ['expect', 'attacked'] and not always and camp != 'started':
            add(line, 'camp-order', "'camp-note expect attacked' while no camp is running (camp-start is missing, or camp-end came before)")
        # [var-unpicked] {name} that no pick/need filled in this scenario: the runner leaves the line out silently
        if v == 'pick' and role == 'H' and rest: picked.add(rest[0])
        if v == 'need' and role == 'H': picked.add('talker'); picked.add('vendor')
        for m in re.findall(r'\{([A-Za-z0-9_]+)(?:\.[a-z]+)?\}', ' '.join(w)):
            if m.lower() not in picked and not always:
                add(line, 'var-unpicked', "{%s} is used but no 'H pick %s' came before it in this scenario" % (m, m))
        # [buy-no-gold] a buy with no 'reward gold' before it: fixtures hold almost no gold (run 906b spawn-vendor: gold 0)
        if role == 'H' and v == 'reward' and 'gold' in rest: gold = True
        if role and v == 'buy' and not always and not gold:
            add(line, 'buy-no-gold', "'%s buy' with no 'H reward gold <n>' before it in this scenario (a fixture may hold no gold; run 906b spawn-vendor)" % role)
        # [expect-same-side] compares a host and a client answer: both must have been asked
        if role == 'H' and v not in ('assign',): last_h = True
        if role == 'C': last_c = True
        if not role and v == 'expect-same' and not (last_h and last_c):
            add(line, 'expect-same-side', "'expect-same' with no %s step before it in this scenario" % ('H' if not last_h else 'C'))
    # [option-not-restored] an option a scenario sets stays set in the copy's settings file for good (q886: turn-based combat
    # left on made every later fight turn-based): a 'tb-set on|toggle' needs an 'always <same role> tb-set restore' after it
    for role in ('H', 'C'):
        sets = [l for l, a, r, w in st if r == role and w[0] == 'tb-set' and w[1:2] in (['on'], ['toggle'])]
        back = [l for l, a, r, w in st if r == role and a and w[0] == 'tb-set' and w[1:2] == ['restore']]
        if sets and not back:
            add(sets[0], 'option-not-restored', "'%s tb-set %s' with no 'always %s tb-set restore': the option stays on in this copy for every later scenario" % (role, 'on', role))
    # fixture rules, from the manifest of the fixtures (src/FixtureManifest.cs): what the save holds, before it is loaded
    tags = fixture_tags(text)
    for tag in tags:
        if manifest and tag not in manifest and not name.startswith('build-'):
            add(1, 'fixture-unknown', "'# fixture: %s' names no entry of src/FixtureManifest.cs" % tag)
    held = [manifest[t] for t in tags if t in manifest]
    if held and all('kingdom no' in e['more'] and 'kingdom yes' not in e['more'] for e in held) and not name.startswith('build-'):
        made = False
        for line, always, role, w in st:
            if w[0] in KINGDOM_MAKERS and not (w[0] == 'fixture-load'): made = True
            if w[0] == 'fixture-set' and 'kingdom' in w: made = True
            if w[0] in KINGDOM_VERBS and not made and not always:
                add(line, 'fixture-no-kingdom', "'%s' on fixture %s, which holds no kingdom (manifest: kingdom no) and no step founded one first" % (w[0], '/'.join(tags)))
                break
    # [dialog-left-open] the scenario opens a conversation and ends with it open: the next scenario starts in mode Dialog
    if strict is not None and not any(a and r == 'H' and v in ('end-dialog', 'fixture-dialog-close') for _, a, r, (v, *_) in st):
        add(strict, 'dialog-left-open', "a conversation opened here is never closed by an 'always H end-dialog' (the next scenario starts in mode Dialog; q886 guard-detect)")
    return f

def load_known():
    p = os.path.join(HERE, 'known.txt')
    return set(l.strip() for l in open(p, encoding='utf-8') if l.strip() and not l.startswith('#')) if os.path.exists(p) else set()

def main(argv):
    if '--selftest' in argv: return selftest()
    files = [a for a in argv if a.endswith('.txt')]
    if '--changed' in argv:
        i = argv.index('--changed'); base = argv[i + 1] if i + 1 < len(argv) and not argv[i + 1].startswith('-') and not argv[i + 1].endswith('.txt') else 'origin/main'
        d = subprocess.run(['git', '-C', ROOT, 'diff', '--name-only', base, '--', 'tests/scenarios'], capture_output=True, text=True).stdout.split()
        files = [os.path.join(ROOT, x) for x in d if x.endswith('.txt') and os.path.exists(os.path.join(ROOT, x))]
        if not files: print('scenariolint: no changed scenario'); return 0
    if not files: files = sorted(os.path.join(SCEN, x) for x in os.listdir(SCEN) if x.endswith('.txt'))
    known = load_known(); used = set(); bad = 0
    for p in files:
        name = os.path.basename(p)[:-4]
        for n, line, rule, msg in lint_text(name, open(p, encoding='utf-8').read()):
            key = '%s:%d: %s' % (n, line, rule)
            if key in known: used.add(key); continue
            print('%s:%d: [%s] %s' % (name, line, rule, msg)); bad += 1
    if len(argv) == 0 or all(not a.endswith('.txt') for a in argv):
        if '--changed' not in argv:
            for k in sorted(known - used):
                print('known.txt: stale entry (no longer found): ' + k); bad += 1
    print('scenariolint: %d file(s), %d finding(s)' % (len(files), bad))
    return 1 if bad else 0

def selftest():
    mf = read_manifest('E("fx-nok", "b", 1, "A", "none", "kingdom no", "w"),\nE("fx-yes", "b", 3, "A", "none", "kingdom yes", "w"),')
    mcases = [
        ('# fixture: fx-nok chapter 1\nH kingdom-day 1\n', ['fixture-no-kingdom']),
        ('# fixture: fx-nok chapter 1\nH kingdom-found x\nH kingdom-day 1\n', []),
        ('# fixture: fx-yes chapter 3\nH kingdom-day 1\n', []),
        ('# fixture: nope chapter 3\nH wait\n', ['fixture-unknown']),
    ]
    cases = [
        ('won-mode', 'H backup-save x\nH gameover-run Won\nretry 30 C* mode-check GameOver\n', ['won-not-gameover']),
        ('won-storyend', 'H backup-save x\nH gameover-run Won\nretry 30 C* story-end\n', []),
        ('quest-mode', 'H backup-save x\nH gameover-run QuestFailed\nretry 30 C* mode-check GameOver\n', []),
        ('down-undone', 'H down 0 dead last-ok\n', ['death-undone']),
        ('down-final', 'H down 0 final last-ok\n', []),
        ('tb-no-restore', 'H tb-set on\nC tb-set on\nalways H tb-set restore\n', ['option-not-restored']),
        ('tb-restored', 'H tb-set on\nC tb-set on\nalways H tb-set restore\nalways C tb-set restore\n', []),
        ('answer-first', 'H answer 0\n', ['dialog-order']),
        ('answer-ifopen', 'H answer 0 if-open\n', []),
        ('talk-then', 'H talk {hosts} now\nH answer 0\nH end-dialog\n'.replace('{hosts}', '1'), []),
        ('left-open', 'H dialog-open X y\nH answer 0\n', ['dialog-left-open']),
        ('closed-always', 'H dialog-open X y\nH answer 0\nalways H end-dialog\n', []),
        ('camp-before', 'retry 300 C camp-note expect attacked\n', ['camp-order']),
        ('camp-ok', 'H camp-start\nretry 300 C camp-note expect attacked\nH camp-end\n', []),
        ('camp-after-end', 'H camp-start\nH camp-end\nC camp-note expect attacked\n', ['camp-order']),
        ('camp-state-after-end', 'H camp-start\nH camp-end\nC camp-note expect host camping no\n', []),
        ('unpicked', 'H assign {mine} C\n', ['var-unpicked']),
        ('picked', 'H pick mine 0\nH assign {mine} C\n', []),
        ('same-no-client', 'H x\nexpect-same y\n', ['expect-same-side']),
        ('same-ok', 'H x\nC x\nexpect-same y\n', []),
        ('buy-no-gold', 'C buy\n', ['buy-no-gold']),
        ('buy-gold', 'H reward gold 500\nC buy\n', []),
        ('arrival-open', 'H goto-area CapitalSquare_EntranceFromGlobalMap try\nretry 120 C expect-with-host\nexpect-instep 60\n', ['arrival-dialog']),
        ('arrival-closed', 'H goto-area CapitalSquare_EntranceFromGlobalMap try\nretry 60 H fixture-dialog-close after-cutscene\nexpect-instep 60\n', []),
        ('arrival-other-area', 'H goto-area OldSycamoreOutdoor_Enter try\nexpect-instep 60\n', []),
        ('arrival-list', 'H goto-area list CapitalSquare\nexpect-instep 60\n', []),
    ]
    bad = 0
    for i, (text, want) in enumerate(mcases):
        got = sorted(set(r for _, _, r, _ in lint_text('m%d' % i, text, mf)))
        if got != sorted(want): print('selftest FAIL m%d: want %s got %s' % (i, want, got)); bad += 1
    for name, text, want in cases:
        got = sorted(set(r for _, _, r, _ in lint_text(name, text, {})))
        if got != sorted(want): print('selftest FAIL %s: want %s got %s' % (name, want, got)); bad += 1
    print('scenariolint selftest: %d case(s), %d wrong' % (len(cases) + len(mcases), bad))
    return 1 if bad else 0

if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
