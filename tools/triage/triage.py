#!/usr/bin/env python3
"""Sorts a PC run's failures by known patterns, so a thread reads only the unknown ones (no Claude usage).

  python3 -I tools/triage/triage.py <run folder>          chunks/*.out (+ INDEX.md and logs/ when there)
  python3 -I tools/triage/triage.py <run folder> --all    also list the known ones, one line each
  python3 -I tools/triage/triage.py --selftest            rules against tools/triage/testdata (CI)

A run folder holds chunks/<chunk>.out as fullsuite.py writes them (SCENARIO / FAIL / SKIP lines), optionally
INDEX.md (chunk -> log files) and logs/. Each failing scenario is judged by its FIRST FAIL line (later ones are
usually its cascade). A rule is (label, class, regex, hint); class is a set-up/test fault, a cascade, a known
kind of mod fault or "game". Add a rule whenever a thread finds a new kind of mistake (CONTEXT.md, "Every mistake
becomes a check"), with a line of it in testdata/ so the selftest keeps it.
"""
import os, re, sys, glob, collections

# (label, class, regex over the first FAIL's text, hint)
RULES = [
    ("settings-drift", "setup", r"settings drift", "an option differs from the baseline (tools: bot 'settings-guard'): 'did not take' = the reset failed, fix the copy by hand; else read which scenario before left it changed"),
    ("wrong-fixture", "setup", r"fixture does not hold:|fixture-chapter \d+ -> (fail: chapter )?\d+", "the loaded save is not the fixture the scenario names (area/chapter/DLC differs): rebuild or fix the header"),
    ("bot-owner-guard", "setup", r"does not belong to this player", "the bot's own owner guard (src/Botowner.cs) refused a member action: the member is another player's, or out of the party on a joined copy (owners there cover party members only); scenariolint not-owner (PC rerun 2026-12-14 dungeon-hub-rest, ch5-dream-party)"),
    ("soak-placeholder", "setup", r"\]: \S+ .*\$[a-z][a-z0-9]*\b.* -> ", "a step still holds a soak placeholder ($unit, $who, $a1 ...): a soak-only scenario ran outside the soak; fullsuite leaves those out even when named or selected (PC rerun round 4 fuzz-talk)"),
    ("member-out-of-play", "unclear", r"in this copy's party list but out of play", "the member is in this copy's party list (party-print agrees) but not controllable here: out of the game or detached after a party change; not a fixture fault. Read the copy's 'the host's party' log lines (players.party.done, the story screen's finish, BringPartyIntoPlay) (PC rerun 2026-12-15 ch5-dream-party)"),
    ("member-in-reserve", "setup", r"is in this copy's reserve, not in the party|would (take them out|bring them in) \(a stale index\?\)", "the member is in the reserve: a scenario's party screen toggle went the wrong way or never brought it back (a stale {name} index); not a fixture fault. Say 'party-screen toggle {x} in|out' (scenariolint toggle-way) (PC rerun 2026-12-15 ch5-dream-party)"),
    ("giveback-member-gone", "setup", r"\]: H assign [A-Za-z][^ ]* (H|C\d*) -> fail: no party member '", "a give-back ('always H assign {x} {x.owner}') named a picked member the scenario itself took out (dismiss, unrecruit, a twins switch): {x} is then the name (PR 1055), not an index; not a fixture fault. Bots after nightly 2026-12-15 answer ok there (Pickfollow.GiveBackGone)"),
    ("fixture-missing-member", "setup", r"no party member '[^']+'|nobody here is named like", "the fixture lacks a character the scenario names"),
    ("no-object-near", "setup", r"-> fail: no usable object named like '[^']+' within \d+ m of", "the fixture does not stand near the object the scenario uses (a seeded dungeon stage puts its altar in a room of its own): give pick a distance ('pick {m} altar 300') or rebuild the fixture (PC fixture job 2026-12-15 dungeon-shrine)"),
    ("fixture-no-talker", "setup", r"nobody (in this area|within \d+ m of \S+ in \S+) has a conversation to offer", "the fixture does not stand at the person who talks: add 'H need talker' (SKIP)"),
    ("no-conversation", "setup", r"no conversation is open|expect-same cue -> host '\(no 'cue'\)'|dialog-state open", "the conversation never opened (wrong area/fixture, or it ended at once): open-or-skip, check the fixture"),
    ("expect-same-no-word", "setup", r"expect-same (\S+) -> host '\(no '\1'\)', (C\d|client) '\(no '\1'\)'", "neither answer before 'expect-same' has the word it compares: the step before printed something else (get-flag before 'expect-same flags'); add the step that prints it (scenariolint expect-same-word; PC rerun round 4 ch6-house-mirrors)"),
    ("tutorial-esc-menu", "cascade", r"mode EscMode|cannot spawn in mode Esc", "the game's tutorial or Esc menu holds the copy (TBMStarted=0, Tutorial_1 zones): see PR 897"),
    ("game-over", "cascade", r"mode GameOver|expect-host-activity gameover|the game is over", "the party died / the game is over: every later step in the chunk fails on it"),
    ("deaths-not-applied", "cascade", r"deaths? still not applied by the host's game", "cleanup waited 15 s for deaths while the game was held (tutorial window, pause): look at the step before"),
    ("revive-not-down", "setup", r"revive \S+ -> fail: .* is not down", "the kill before it had not taken (game paused, or a non-final death undone out of combat): wait for 'life <m> expect Dead' first (scenariolint revive-unchecked; nightly 2026-12-13 key-companion-death); or an 'always H revive' after the scenario's own revive stood the member up (scenariolint always-revive-after-revive; PC rerun 2026-12-14)"),
    ("camp-over-before-attack", "setup", r"camp-note expect attacked.*Camp is over|Camp is over; loading", "the camp ended before the wanted line; a wait that can never succeed"),
    ("ambiguous-name", "setup", r"\d+ unit blueprints are named|enter points match|give one exact name|give the full name or the guid", "a name matches several blueprints/areas: use the guid or exact name"),
    ("goto-in-combat", "setup", r"goto-area .*the party is in combat|not now \(combat", "the party is in combat when the scenario moves: clean up the fight first"),
    ("save-in-combat", "setup", r"(fixture|backup|own)-save \S+ -> fail: the game cannot be saved now \(.*in combat True", "a save while the party is in combat (an area that starts a fight on arrival): 'H clear-enemies' and 'retry 60 H cleanup fight' first (PC fixture job 2026-12-15 build-prologue-hall; scenariolint arrival-fight)"),
    ("save-in-kingdom", "setup", r"the game cannot be saved now \(.*game mode Kingdom", "a save while the host is in the kingdom screens (mode Kingdom is no quiet moment for the mod): 'H kingdom-leave' first (PC rerun 2026-12-14 kingdom-finish; scenariolint save-in-kingdom)"),
    ("save-in-cutscene", "setup", r"(fixture|backup|own)-save \S+ -> fail: the game cannot be saved now \(.*cutscene mode True", "a save while a cutscene holds the game (a new game's opening cutscene opens one conversation after another): 'retry 420 H answer fresh until-quiet' first (PC fixtures job 2026-12-17-fixtures-r18 build-prologue-start; scenariolint preset-opening)"),
    ("save-not-allowed", "cascade", r"the game cannot be saved now|IsSaveAllowed", "a conversation/combat/cutscene holds the game: end it before saving"),
    ("calendar-other-area", "known", r"expect-same calendar|this copy is in another area than the host", "the copies differ in day or area: PR 915 pattern, check the area first"),
    ("instep-host-story-busy", "setup", r"no state check arrived\) \[(a conversation or cutscene is open on the host|the host is not in a game)", "expect-instep while the host's own copy was in a conversation/cutscene or out of the game: the host sends no state check then; close it first ('retry 60 H fixture-dialog-close after-cutscene'; PC rerun 2026-12-14 ch1-end-chapter-switch, ch7-prize-choice)"),
    ("state-check-no-answer", "unclear", r"expect-instep \d+ -> (differs )?\(?no (state check arrived|answer from the client)", "no state check came: the copy is elsewhere, in a dialog, or a real kingdom/state problem"),
    ("zone-walk-story", "setup", r"crosses the story zone|already stands inside \S+ before the walk", "the zone walk's way crosses an armed story zone (a once-only cutscene zone): its cutscene moves the party into the picked zone and starts the area's fight; 'zone-active <id> off' on every copy before zone-pick (PC job 2026-12-16-r16-rerun zone-edge/zone-fight, varnhold-lot-road's Gunderson_StartCutscene)"),
    ("scenario-order", "setup", r"nothing was spawned on this copy|no log line with '|no body with anything on it|has not started \(", "a check ran before the thing it checks could exist: order or wait too short"),
    ("runner-shape", "setup", r"no scenario named '(include|scenarios)'|cannot read script line", "the chunk's script shape is wrong (an include with no fixture line): runner fault"),
    ("order-cancelled-here", "setup", r"order was cancelled on this copy.*may-cancel", "the host decides this order: add may-cancel to the step if that is the point"),
    ("area-left-by-previous", "setup", r"crowd-count at-most 0 -> fail: wanted at most 0 living; living \d+", "hostiles where the fixture has none: the scenario before travelled (goto-area) and the fixture was not reloaded (fullsuite TRAVEL reloads it since 2026-12-14; nightly 2026-12-13 motion after lostlarn-illusion)"),
    ("journey-encounter-rolled", "setup", r"not on the world map \(in (RE|SE)_", "the host's journey rolled a world-map encounter and the party stands in its area: 'H map-encounters off' before the journey (scenariolint journey-encounters; PC rerun round 4 n-drop-map, SE_TutorialEncounter)"),
    ("host-out-of-game", "game", r"the host has been out of the game for \d+ s", "the host copy crashed or sat at the menu: read its log tail"),
    ("mode-not-start", "cascade", r"cannot start: the .* copy|not in the mode this scenario starts in", "the scenario before left a window or conversation open"),
    ("statehash-round-dropped", "known", r"statehash-expect-same -> fail: (player|party|area): no result yet", "a state hash round began on the host while the joined copy still hashed the one before, and was dropped there (q886x015, run 906b); fixed by src/Shbegins.cs: rerun"),
    ("spawned-target-dead", "setup", r"(area-immortal|ability-buffs) spawned.*(it is dead|\[dead,)|C\d? attack \S+ -> fail: no living enemy within", "the spawned enemy was killed by the party before the step: 'H area-immortal spawned' on the line right after the spawn, or 'hp 300' on the spawn (scenariolint immortal-late, attack-unprotected; nightly 2026-12-13 roundsave/savebuff, PC rerun 2026-12-14 spawn-fight)"),
    ("restore-gone-spawn", "setup", r"area-immortal spawned(-prev)?( damage)? off -> fail: no unit 'spawned", "a put-back line ran on a spawn the scenario had already killed (destroyed): the bot passes this since 2026-12-15 (src/Immortalpick.Missing); rerun on a newer build (PC rerun 2026-12-15 pit)"),
    ("uncertain-event-asserted", "setup", r"\[ch6-house-bosses:\d+\].*confusion-state .* follows.*not confused on this copy.*host round none", "the step asserts a random event (confusion, a roll) that never happened on the host: 'if-host' / skip it (PR 1003 ch6-house-bosses)"),
    ("answer-only-suggestion", "setup", r"only a suggestion here|until-closed -> fail: chose .*still open at cue .*\(try \d{2,}\)", "the host's answer ran nothing: a joined player picks the answers (dlgspeaker; dialog-open makes the main character the initiator) or 'answer 0' goes round a hub list; 'H dlgspeaker hand host' after the open, 'answer fresh until-closed' (scenariolint answer-suggestion, rerun 2026-12-14)"),
    ("no-advisor", "setup", r"no free appointed advisor|needs no advisor|advisors \d+ of \d+ seats", "the kingdom has no advisor for this event: skip, not a fault"),
]

SKIP_RULES = [
    ("mode-not-start", "cascade", r"not in the mode this scenario starts in"),
    ("no-advisor", "setup", r"no free appointed advisor|needs no advisor"),
    ("no-vendor-or-npc", "setup", r"no vendor with goods|nobody within"),
    ("caster-cannot-cast", "setup", r"cannot use \S+ now"),   # PC rerun round 4 buffparams/roundsave/timed-buff-clock: the pick took a barbarian; 'pick ... caster'

    ("no-kingdom-on-fixture", "setup", r"no kingdom founded on this copy"),   # PC rerun 2026-12-14 dungeon-hub-rest: calendar-print on a no-kingdom fixture
]

def classify(text):
    for label, cls, rx, hint in RULES:
        if re.search(rx, text):
            return label, cls, hint
    return None, None, None

def parse_out(path):
    """-> dict with chunk, scenarios (ordered name -> {pass,fail,skip,first_fail,fails,first_skip}), notes."""
    chunk = os.path.basename(path)[:-4]
    sc = collections.OrderedDict()
    notes = []
    text = open(path, encoding='utf-8', errors='replace').read()
    for line in text.splitlines():
        m = re.match(r'SCENARIO (.+?): (\d+) passed, (\d+) failed(?:, (\d+) skipped)?', line)
        if m:
            sc[m.group(1)] = dict(passed=int(m.group(2)), failed=int(m.group(3)), skipped=int(m.group(4) or 0), first_fail=None, fails=0, first_skip=None)
            continue
        m = re.match(r'(FAIL|SKIP) step (\d+) \[(.+?):(-?\d+)\]: (.*)', line)   # line -1: the header's checks (fixture, mode) before line 0
        if m:
            kind, step, name, ln, msg = m.groups()
            d = sc.setdefault(name, dict(passed=0, failed=0, skipped=0, first_fail=None, fails=0, first_skip=None))
            if kind == 'FAIL':
                d['fails'] += 1
                if d['first_fail'] is None: d['first_fail'] = "step %s [%s:%s]: %s" % (step, name, ln, msg)
            elif d['first_skip'] is None:
                d['first_skip'] = msg
            continue
        if line.startswith('time limit reached') or line.startswith('no result file') or 'crash' in line.lower() or 'Cannot find path' in line:
            notes.append(line.strip())
    finished = 'finished:' in text
    return dict(chunk=chunk, scenarios=sc, notes=notes, finished=finished)

def judge(c):
    """Verdict per scenario of a parsed chunk: list of (scenario, status, label, cls, hint, detail)."""
    out = []
    if not c['finished']:
        why = '; '.join(c['notes']) or 'no result'
        # PC job 2026-12-16-hollow-rerun (coronation-stats, spellcast-variant 0/0/0): onepair.ps1 read a game log the game had not
        # made yet; the error ended the chunk before any step (fixed in the ps1 files; fullsuite --selftest checks them)
        if re.search(r"Cannot find path '[^']*\\logs\\[^']*\.log'", why):
            out.append(('(chunk %s)' % c['chunk'], 'HUNG', 'runner-log-missing', 'setup', 'the runner script stopped at boot reading a game log not made yet: not a game run; rerun the chunk', why))
        else:
            out.append(('(chunk %s)' % c['chunk'], 'HUNG', 'hung-chunk', 'unknown', 'the chunk gave no result: read its host log for the last step (fullsuite blames the scenario)', why))
    for name, d in c['scenarios'].items():
        if d['first_fail']:
            label, cls, hint = classify(d['first_fail'])
            out.append((name, 'FAIL', label or 'unknown', cls or 'unknown', hint or '', d['first_fail']))
        elif d['failed'] > 0:
            out.append((name, 'FAIL', 'fail-line-missing', 'unknown', 'the scenario counts a failure but the chunk has no FAIL line for it: read the copy log', ''))
        elif d['first_skip'] and re.search(r'was not in the mode this scenario starts in|cannot start: the', d['first_skip']):
            out.append((name, 'NOT-RUN', 'not-run', 'cascade', 'the scenario never started (a window or conversation left open by the one before); counted as passed by older runners: rerun it', d['first_skip']))
        elif d['passed'] == 0 and d['failed'] == 0 and d['skipped'] == 0 and name != 'main':
            out.append((name, 'NO-STEPS', 'no-steps', 'setup', 'the scenario ran no step', ''))
        elif d['first_skip'] and d['passed'] == 0:
            label = None
            for l, cls, rx in SKIP_RULES:
                if re.search(rx, d['first_skip']): label = (l, cls)
            out.append((name, 'SKIP', label[0] if label else 'unknown-skip', label[1] if label else 'unknown', '', d['first_skip']))
    return out

def log_context(folder, chunk):
    """One line of facts from the chunk's co-op logs (INDEX.md names them): what the logs say about known causes."""
    idx = os.path.join(folder, 'INDEX.md')
    files, take = [], False
    if os.path.exists(idx):
        for line in open(idx, encoding='utf-8', errors='replace'):
            if line.startswith(chunk + ' '): take = True; continue
            if take and line.strip().startswith('logs:'):
                files = line.split('logs:')[1].split(); break
    elif os.path.isdir(os.path.join(folder, 'logs')):
        files = sorted(os.listdir(os.path.join(folder, 'logs')))   # no INDEX.md: every log of the run counts for every chunk
    facts = collections.Counter()
    for f in files:
        p = os.path.join(folder, 'logs', f)
        if not os.path.exists(p): continue
        for l in open(p, encoding='utf-8', errors='replace'):
            if 'TBMStarted=0' in l: facts['tutorial TBMStarted=0'] += 1
            if 'Tutorial_1' in l and 'on the host' in l: facts['Tutorial_1 zone'] += 1
            if 'mode EscMode' in l: facts['mode EscMode'] += 1
            if 'mode GameOver' in l: facts['mode GameOver'] += 1
            if "map-object states for area 'JamandisMansionThroneroom'" in l: facts['area JamandisMansionThroneroom (prologue)'] += 1
            if re.search(r'turn-based combat setting is the same.*\(on\)', l): facts['turn-based setting (on)'] += 1
            if 'bot settings guard:' in l: facts['settings drift reset/failed (bot settings guard)'] += 1
            if 'switch off' in l.lower(): facts['switch off lines'] += 1
            if re.search(r"must change: 1\) switch '", l): facts['copies have different switches (switches.txt)'] += 1
    return ', '.join('%s x%d' % kv for kv in facts.items())

TB_OWN = re.compile(r'^(tb-|spawn-turns|turns$|time-weather-leg)')

def relabel(row, ctx):
    """Facts from the chunk's logs can explain a failure the text alone cannot: turn-based combat left ON in the copy's
    settings (q886 rerun, 2026-12-10) outside the tb-* scenarios that set it on purpose. -> a new row, or the same."""
    chunk, name, status, label, cls, hint, detail = row
    if label in ('unknown', 'unknown-skip') and 'turn-based setting (on)' in ctx and not TB_OWN.match(name) and re.search(r'attack|round|sr sent|turn|dice|crowd|summon|confus|fight|enem|death', detail):
        return (chunk, name, status, 'tb-setting-on', 'setup', 'the copy had turn-based combat ON outside a tb-* scenario (a tb-* run left it on): every fight ran turn-based; runner now sends tb-set off first', detail)
    return row

def run(folder, show_all, write):
    outs = sorted(glob.glob(os.path.join(folder, 'chunks', '*.out')) or glob.glob(os.path.join(folder, '*.out')))
    rows = []
    for p in outs:
        c = parse_out(p)
        ctx = log_context(folder, c['chunk'])
        for r in judge(c):
            rows.append(relabel((c['chunk'],) + r, ctx))
    rows += hung_without_out(folder, set(os.path.basename(p)[:-4] for p in outs))
    counts = collections.Counter(r[3] for r in rows)
    write("%d chunk(s), %d failing/skipped/hung scenario(s)" % (len(outs), len(rows)))
    write("by label: " + ", ".join("%s %d" % (k, v) for k, v in counts.most_common()))
    # Set-up errors are reported apart from sync failures (owner, 2026-12-14): the scenario, fixture, runner or bot was
    # wrong, the mod was not tested. Fix the set-up (and add its check); do not open a sync investigation for them.
    by_cls = collections.Counter(r[4] for r in rows)
    setup = [r for r in rows if r[4] == 'setup']
    write("RESULT SPLIT: setup-error %d, cascade %d, mod/game %d, unknown %d" % (by_cls['setup'], by_cls['cascade'], sum(v for k, v in by_cls.items() if k not in ('setup', 'cascade', 'unknown')), by_cls['unknown']))
    if setup:
        write("SETUP-ERROR (%d): not sync failures; the run did not test the mod there" % len(setup))
        for r in setup:
            write("  setup-error %-26s %-22s %s" % (r[1], r[3], r[0]))
    cascade_hint = [r for r in rows if r[4] == 'cascade']
    unknown = [r for r in rows if r[3] in ('unknown', 'unknown-skip', 'hung-chunk') or r[4] == 'unknown']
    if show_all:
        for r in rows:
            if r not in unknown:
                write("known  %-26s %-22s %s  %s" % (r[1], r[3], r[0], r[5][:110]))
    write("")
    write("UNKNOWN (%d): read these" % len(unknown))
    for chunk, name, status, label, cls, hint, detail in unknown:
        write("- %s [%s] %s: %s" % (name, chunk, status, detail[:300]))
        if hint: write("    " + hint)
        ctx = log_context(folder, chunk)
        if ctx: write("    logs of the chunk: " + ctx)
    return rows, unknown

def hung_without_out(folder, have):
    """done.tsv rows HUNG-OR-CRASHED whose chunk brought back no .out (nightly 2026-12-13: ch2-audience-stuck and
    n-drop-kingdom were missing from triage's list): -> rows, so a hung chunk is never silently left out."""
    p, rows = os.path.join(folder, 'done.tsv'), []
    if not os.path.exists(p): return rows
    for line in open(p, encoding='utf-8', errors='replace'):
        c = line.rstrip('\n').split('\t')
        if len(c) > 2 and c[1] == 'HUNG-OR-CRASHED' and c[2] not in have:
            why = 'no chunk output was brought back' + (' (the runner wrote none)' if os.path.exists(os.path.join(folder, 'chunks', c[2] + '.missing')) else '')
            rows.append((c[2], c[0], 'HUNG', 'hung-chunk', 'unknown', 'the chunk gave no result and its output is not here: read the host log on the PC (Mods/KingmakerCoop/logs, the newest coop-*.log of the chunk); counts ' + (c[3] if len(c) > 3 else '?'), why))
    return rows

def selftest():
    d = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'testdata')
    exp = {}
    for line in open(os.path.join(d, 'expected.tsv'), encoding='utf-8'):
        line = line.rstrip('\n')
        if line and not line.startswith('#'):
            s, label = line.split('\t')[:2]
            exp[s] = label
    import tempfile
    t = tempfile.mkdtemp(prefix='triage-')
    open(os.path.join(t, 'done.tsv'), 'w').write('a\tPASS\tq1\t1/0/0\nch2-audience-stuck\tHUNG-OR-CRASHED\tq70d844631016\t7/1/0\n')
    hw = hung_without_out(t, set())
    if [(r[0], r[1], r[3]) for r in hw] != [('q70d844631016', 'ch2-audience-stuck', 'hung-chunk')]:
        print('selftest FAIL: a hung chunk with no .out is listed (nightly 2026-12-13)'); return 1
    import shutil; shutil.rmtree(t, ignore_errors=True)
    got = {}
    for p in sorted(glob.glob(os.path.join(d, '*.out'))):
        for chunk_row in judge(parse_out(p)):
            got[chunk_row[0]] = chunk_row[2]
    if classify("step 43 [ch7-prize-choice:30]: retry 180 H answer 0 until-closed -> fail: chose 'Answer_0008' (4 offered) in 'LK_FinalDungeon_FinalDialog'; still open at cue Cue_0003 (try 90)")[0] != 'answer-only-suggestion' \
            or classify("retry 180 H answer fresh until-closed -> fail: 'Answer_0008' is only a suggestion here: Player 2 picks the answers")[0] != 'answer-only-suggestion':
        print('selftest FAIL: answer-only-suggestion (rerun 2026-12-14 ch7-prize-choice)'); return 1
    if classify("step 60 [ch1-end-chapter-switch-4:49]: expect-instep 90 -> C1: differs (no state check arrived) [a conversation or cutscene is open on the host, which sends no state check until it ends]")[0] != 'instep-host-story-busy' \
            or classify("step 193 [ch1-end-chapter-switch:37]: expect-instep 90 -> differs (no state check arrived)")[0] != 'state-check-no-answer':
        print('selftest FAIL: instep-host-story-busy (PC rerun 2026-12-14 ch1-end-chapter-switch)'); return 1
    if classify("step 472 [zone-fight:21]: C zone-walk {mine} -> fail: Linzi already stands inside fd2ff601-1704-4730-a5b5-c6f4dba96a8d before the walk, so the walk proves nothing (zone-pick passes over zones the party stands in; pick again)")[0] != 'zone-walk-story' \
            or classify("C zone-walk {mine} -> fail: the way from Linzi to fd2ff601 crosses the story zone Gunderson_StartCutscene (Dlc2_GundersonStartCutscene) 12b796aa: entering it would run its event")[0] != 'zone-walk-story':
        print('selftest FAIL: zone-walk-story (PC job 2026-12-16-r16-rerun zone-fight)'); return 1
    if classify("step 163 [spawn-fight:17]: C attack {mine} -> fail: no living enemy within 120 m of Vyleen")[0] != 'spawned-target-dead':
        print('selftest FAIL: spawned-target-dead for an attack (PC rerun 2026-12-14 spawn-fight)'); return 1
    if classify("step 360 [ch6-house-mirrors:52]: expect-same flags -> host '(no 'flags')', client '(no 'flags')'")[0] != 'expect-same-no-word' \
            or classify("expect-same cue -> host '(no 'cue')', client '(no 'cue')'")[0] != 'no-conversation' \
            or classify("expect-same flags -> host '(no 'flags')', client '3:abc'")[0] is not None:
        print('selftest FAIL: expect-same-no-word (PC rerun round 4 ch6-house-mirrors)'); return 1
    if classify("step 74 [key-companion-death:18]: H revive 1 -> fail: Valerie is not down")[0] != 'revive-not-down':
        print('selftest FAIL: revive-not-down (nightly 2026-12-13 key-companion-death)'); return 1
    r0 = ('c1', 'attack-wait', 'FAIL', 'unknown', 'unknown', '', 'only 0 attacks paired')
    if relabel(r0, 'turn-based setting (on) x3')[3] != 'tb-setting-on' or relabel(('c1', 'tb-join') + r0[2:], 'turn-based setting (on) x3')[3] != 'unknown' or relabel(r0, 'Tutorial_1 zone x2')[3] != 'unknown':
        print('selftest FAIL: tb-setting-on relabel'); return 1
    if classify("step 9 [ch6-house-bosses:31]: retry 20 C confusion-state {mine} follows -> not confused on this copy; Valerie: confused no, state none, orders free, host round none yet")[0] != 'uncertain-event-asserted':
        print('selftest FAIL: uncertain-event-asserted (nightly 2026-12-13 ch6-house-bosses)'); return 1
    if classify("step 209 [fuzz-talk:0]: H need talker $unit -> fail: no party member '$unit'")[0] != 'soak-placeholder' \
            or classify("step 9 [x:3]: H need talker Linzi -> fail: no party member 'Linzi'")[0] != 'fixture-missing-member':
        print('selftest FAIL: soak-placeholder (PC rerun round 4 fuzz-talk)'); return 1
    if classify("step 349 [choice-unrecruit:43]: H assign Valerie H -> fail: no party member 'Valerie'")[0] != 'giveback-member-gone' \
            or classify("step 61 [n-twins-switch:28]: H assign Kalikke C2 -> fail: no party member 'Kalikke'")[0] != 'giveback-member-gone' \
            or classify("step 20 [x:4]: H assign 3 C -> fail: no party member '3'")[0] != 'fixture-missing-member':
        print('selftest FAIL: giveback-member-gone (nightly 2026-12-15 choice-unrecruit)'); return 1
    if classify("step 54 [ch5-dream-party:44]: C2 move Amiri 2 0 -> fail: no party member 'Amiri' (Amiri is in this copy's party list but out of play: out of the game (IsInGame false); not a fixture fault)")[0] != 'member-out-of-play':
        print('selftest FAIL: member-out-of-play (PC rerun 2026-12-15 ch5-dream-party)'); return 1
    if classify("step 54 [ch5-dream-party:44]: C2 move Amiri 2 0 -> fail: no party member 'Amiri' (Amiri is in this copy's reserve, not in the party)")[0] != 'member-in-reserve' \
            or classify("step 47 [ch5-dream-party:65]: H party-screen toggle 2 in -> fail: Linzi is already in the party: 'toggle ... in' would take them out (a stale index?)")[0] != 'member-in-reserve':
        print('selftest FAIL: member-in-reserve (PC rerun 2026-12-15 ch5-dream-party)'); return 1
    if classify("step 200 [kingdom-finish:13]: H backup-save prefinish -> fail: the game cannot be saved now (combat, a conversation, a cutscene or a load; game mode Kingdom, the game's own save check says allowed; in combat False)")[0] != 'save-in-kingdom' \
            or classify("H backup-save x -> fail: the game cannot be saved now (combat, a conversation, a cutscene or a load; game mode Dialog, the game's own save check says allowed)")[0] != 'save-not-allowed':
        print('selftest FAIL: save-in-kingdom (PC rerun 2026-12-14 kingdom-finish)'); return 1
    if classify("step 22 [build-prologue-start:13]: retry 30 H fixture-save prologue-start -> fail: the game cannot be saved now (combat, a conversation, a cutscene or a load; game mode Dialog, the game's own save check says not allowed; in combat False, cutscene mode True, dialog mode True, encounter False, game over False) (try 15)")[0] != 'save-in-cutscene' \
            or classify("H backup-save x -> fail: the game cannot be saved now (combat, a conversation, a cutscene or a load; game mode Dialog, the game's own save check says not allowed; in combat False, cutscene mode False, dialog mode True)")[0] != 'save-not-allowed':
        print('selftest FAIL: save-in-cutscene (PC fixtures-r18 build-prologue-start)'); return 1
    if classify("step 166 [pit:41]: H area-immortal spawned off -> fail: no unit 'spawned' here (id f056: not in this area's units, destroyed or never made)")[0] != 'restore-gone-spawn' \
            or classify("step 9 [x:3]: H area-immortal spawned -> fail: no unit 'spawned' here (id f056: not in this area's units, destroyed or never made)")[0] == 'restore-gone-spawn':
        print('selftest FAIL: restore-gone-spawn (PC rerun 2026-12-15 pit)'); return 1
    # roundsave of the nightly 2026-12-13 (its name is taken by q886x014 in testdata): the immortal step on a dead enemy
    if classify("step 124 [roundsave:14]: H area-immortal spawned -> fail: Kobold Sentinel (e297) can be killed now; it is dead")[0] != 'spawned-target-dead':
        print('selftest FAIL: spawned-target-dead on roundsave'); return 1
    if classify("step 89 [n-drop-map:16]: retry 180 H map-state arrived -> fail: not on the world map (in SE_TutorialEncounter, mode Default, in combat no, world-map encounter no) (try 85)")[0] != 'journey-encounter-rolled' \
            or classify("retry 180 H map-state arrived -> fail: not on the world map (in ThornRiverCamp, mode Default, in combat no, world-map encounter no)")[0] is not None:
        print('selftest FAIL: journey-encounter-rolled (PC rerun round 4 n-drop-map)'); return 1
    bad = [(s, exp.get(s), got.get(s)) for s in sorted(set(exp) | set(got)) if exp.get(s) != got.get(s)]
    for s, e, g in bad: print("selftest FAIL: %s expected %s got %s" % (s, e, g))
    print("triage selftest: %d scenario(s), %d wrong" % (len(exp), len(bad)))
    return 1 if bad else 0

if __name__ == '__main__':
    a = sys.argv[1:]
    if '--selftest' in a: sys.exit(selftest())
    if not a: print(__doc__); sys.exit(2)
    rows, unknown = run(a[0], '--all' in a, print)
    sys.exit(0)
