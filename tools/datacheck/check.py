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
  5. (2026-12-10, "lint scenarios against game data") `set-flag`/`get-flag`/`unflag` name a BlueprintUnlockableFlag (flag-missing);
     `fixture-set objective` and the `quest`/`objective` pairs of `fixture-check` name a quest objective as the bot's resolver
     would (objective-missing, quest-missing); `dialog-open` names a BlueprintDialog (dialog-missing); `answer <Answer_NNNN>` names a
     BlueprintAnswer (answer-missing) that can be reached from the last conversation the scenario opened by name
     (answer-unreachable); `# assume: answer-plays <Answer> <Cue>` (answer-plays): the cue that plays after the answer, given the
     objectives the scenario's own `fixture-check ... objective X state` line names, is that cue (the first of its NextCue whose
     conditions are not certainly false; 2026-12-14: Answer_0023 plays Cue_0038, the chapter switch, only with 07_ReportToKesten
     completed and 10_ReturnToOTP not started); `play-cutscene <name|guid>` a Cutscene (cutscene-missing); `ability-use`/`ability-add` a
     BlueprintAbility the bot's resolver finds (ability-missing, ability-ambiguous); `give <guid>` an item (guid-type); `npc-fate <part>`
     a part of some unit blueprint name (unit-part-missing);
  6. dialog entry (dialog-closed): `start-dialog`/`dialog-open <Dialog>` in a scenario with `# fixture: <tag>`: the dialog's own
     conditions and its first-cue choices are evaluated against the flags, chapter and objectives the fixture save holds
     (/mnt/project-files/fixtures, read like tools/fixtures/audit.py does) plus what the scenario itself sets before; a dialog
     that is certainly closed on that save (every first cue's condition fails on a known flag) is a finding.
  7. (2026-12-14, rerun: dlc2-centaur-check, ch6-house-mirrors) dialog-flag-host-only: `H dialog-open D` after a host-only `set-flag X` /
     `fixture-set flag X` (no expect-instep, no joined-copy set-flag between) where D's own or first-cue conditions name X: the joined
     copy cannot begin it; dialog-start-unread: when the fixture save is not readable, a flag D's own Conditions need that the scenario
     neither sets nor checks before the first dialog-open.
  8. (2026-12-14, rerun round 2: ch6-house-mirrors) dialog-replaced: `H dialog-open D` followed by a wait for `dialog-state open`, where
     D's own Conditions certainly fail on the flag values the scenario itself has made known (fixture-set flag, set-flag,
     fixture-check flag, and the plain UnlockFlag/LockFlag of the Start/Finish/ReplaceActions of the conversations it opened before).
     The game then opens no conversation and runs D's ReplaceActions instead (2.1.7b IL, StartScheduledDialogImmediately); a flag any
     cue or answer of an opened conversation, or a nested action, may change becomes unknown. ThirdMirror_HATEOT_dialog needs
     MirrorOrder 2; after the first mirror it is 1. (Rerun round 3, 2026-12-14) The same path is taken when the dialog's only first
     cue is ShowOnce and a dialog-open earlier in the scenario played it (Player.Dialog.ShownCues; BlueprintCueBase.CanShow, IL):
     FirstMirror_HATEOT_dialog opened a second time. A load clears that memory here.
Usage: check.py <data-dir> [scenario ...]   (data dir holds blueprint-names.tsv and bpdump-out2/; default: all scenarios)
Known findings that are not fixed yet go in tools/datacheck/known.txt as "<scenario>:<line>: <rule>" and are reported
as "known"; a known entry that no longer fires is an error (so the list shrinks).
"""
import gzip, json, os, re, sys, glob, zipfile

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
    return re.sub(r'^(always\s+)?(retry\s+\d+\s+)?((H|C(\d(-\d)?|\*)?)\s+)?', '', s)   # C1..C3, C*, C1-3 too (table scenarios)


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


def check_file(path, by_guid, by_name, buffs, areas, report, manifest=None, ctx=None):
    scen = os.path.basename(path)[:-4]
    def err(i, rule, msg): report.append((scen, i, rule, msg))
    fixture_area, trips, left = None, 0, False
    state = {'fixture': None}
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
            if m: state['fixture'] = m.group(1)
            m = re.match(r'#\s*assume:\s*answer-plays\s+(\S+)\s+(\S+)\s*$', s)
            if m: state.setdefault('plays', {})[m.group(1)] = (m.group(2), i); continue
            m = re.match(r'#\s*assume:\s*(\S+)\s*(.*)', s)
            if m: check_assume(m.group(1), m.group(2).split(), by_name, buffs, areas, err, i)
            continue
        body = strip_side(s)
        parts = body.split()
        if not parts: continue
        verb, args = parts[0], parts[1:]
        m = re.match(r'^(?:always\s+)?(?:retry\s+\d+\s+)?(H|C)', s)
        state['role'] = m.group(1) if m and re.match(r'^(?:always\s+)?(?:retry\s+\d+\s+)?(H|C[\d*]?(-\d)?)\s', s) else ''
        state['always'] = s.startswith('always')
        if ctx is not None: check_start_flags(ctx, s, i, verb, args, err, state)
        if ctx is not None: check_replaced(ctx, s, i, verb, args, err, state)
        if ctx is not None: check_data_rules(ctx, scen, i, verb, args, err, state)
        want = {'buff': 'BlueprintBuff', 'ability-add': 'BlueprintAbility', 'ability-use': 'BlueprintAbility', 'buff-give': 'BlueprintBuff', 'buff-apply': 'BlueprintBuff', 'spawn': 'BlueprintUnit',
                'area-spawn': 'BlueprintAbilityAreaEffect'}.get(verb)
        for g in HEX.findall(body):
            if g not in by_guid: err(i, 'guid-missing', '%s: %s is not in the names list' % (verb, g))
            elif verb == 'give' and not by_guid[g][0].startswith('BlueprintItem'): err(i, 'guid-type', 'give wants an item, %s is %s %s' % (g, by_guid[g][0], by_guid[g][1]))
            elif verb == 'play-cutscene' and by_guid[g][0] not in ('Cutscene', 'Gate'): err(i, 'guid-type', 'play-cutscene wants a Cutscene, %s is %s %s' % (g, by_guid[g][0], by_guid[g][1]))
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
        if verb == 'start-dialog' and args and re.fullmatch(r'[A-Za-z0-9_][A-Za-z0-9_-]*', args[0]) and not HEX.fullmatch(args[0]):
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


def cond_holds(c, env):
    """Three-valued: True, False, or None (cannot tell from the save alone). env: flags {guid: value} (absent = locked), chapter (the
    game's own number, 11 21 ...), quests {guid: state}, objectives {guid: state} (absent = None). The game's own code (IL, 2026-12-10):
    CurrentChapter is Player.Chapter == Chapter; QuestStatus/ObjectiveStatus compare the state for equality; the base Condition applies Not.
    Companions are not readable from the save: None."""
    t = (c or {}).get('$type')
    flags = env['flags']
    if t == 'FlagUnlocked':
        g = (c.get('ConditionFlag') or {}).get('$ref')
        if g is None: return None
        r = g in flags
        if r and c.get('SpecifiedValues'):
            hit = flags.get(g) in c['SpecifiedValues']
            r = (not hit) if c.get('ExceptSpecifiedValues') else hit
    elif t == 'FlagInRange':
        g = (c.get('Flag') or {}).get('$ref')
        if g is None: return None
        r = c.get('MinValue', 0) <= (flags.get(g, 0) or 0) <= c.get('MaxValue', 0)
    elif t == 'CurrentChapter':
        if env.get('chapter') is None: return None
        r = env['chapter'] == c.get('Chapter')
    elif t in ('QuestStatus', 'ObjectiveStatus'):
        ref = c.get('Quest') if t == 'QuestStatus' else c.get('QuestObjective')
        g = (ref or {}).get('$ref')
        table = env.get('quests') if t == 'QuestStatus' else env.get('objectives')
        if g is None or table is None or c.get('State') is None: return None
        r = table.get(g, 'none').lower() == str(c['State']).lower()
    elif t == 'ConditionsChecker':
        return checker_holds(c, env)
    else:
        return None
    return (not r) if c.get('Not') else r


def checker_holds(chk, flags):
    cs = (chk or {}).get('Conditions') or []
    if not cs: return True
    vals = [cond_holds(x, flags) for x in cs]   # `flags` is the env
    if (chk.get('Operation') or 'And') == 'Or':
        return True if any(v is True for v in vals) else (None if any(v is None for v in vals) else False)
    return False if any(v is False for v in vals) else (None if any(v is None for v in vals) else True)


OBJ_STATES = ('give', 'complete', 'fail', 'reset')


def resolve_name(all_names, wanted):
    """Fixtureedit.Resolve / BotgiveLib.Spell: an exact match (any case) wins, else the single name containing it. -> (name|None, count)."""
    exact = [n for n in all_names if n.lower() == wanted.lower()]
    if len(exact) == 1: return exact[0], 1
    if exact: return None, len(exact)
    part = [n for n in all_names if wanted.lower() in n.lower()]
    return (part[0], 1) if len(part) == 1 else (None, len(part))


class Ctx:
    """Data the second batch of rules needs (built once in main; every field may be empty in a selftest)."""
    def __init__(self):
        self.flags = set(); self.flag_lc = set(); self.objectives = {}; self.quests = set(); self.abilities = []; self.units = []
        self.dialogs = set(); self.answers = set(); self.dialog_dir = None; self._graph = None; self.fixture_state = {}
        self.dialog_fields = {}; self.touches = {}; self.show_once = set()
        self.dialog_cache = {}; self.flag_guid = {}; self.kingdom_events = []; self.kingdom_events_norm = ''; self.cutscene_guids = set(); self.cutscene_lc = set()
        self.obj_days = {}   # objective name (lower case) -> AutoFailDays (objective-start-none)
        self.ability_objs = {}; self.buff_by_guid = {}   # BlueprintAbility by name, BlueprintBuff by guid (buff-ends-on-hit)
        self.answer_sel = {}   # BlueprintAnswer guid -> CharacterSelection.SelectionType (no-random-answer, no-choose-answer)
        self._cutscenes = None; self._safe_commands = set()   # cutscenes.jsonl.gz by guid, Scenepick.SafeCommands (cutscene-unsafe)

    def dialog_graph(self):
        """guid -> (type, name, [child guids]) of the dialog dump, loaded when a scenario needs it."""
        if self._graph is None:
            g = {}
            path = os.path.join(self.dialog_dir, 'bpdump-out2', 'dialog.jsonl.gz') if self.dialog_dir else None
            if path and os.path.exists(path):
                with gzip.open(path, 'rt', encoding='utf-8') as f:
                    for line in f:
                        try: o = json.loads(line)
                        except ValueError: continue
                        if o['type'] not in ('BlueprintDialog', 'BlueprintCue', 'BlueprintAnswer', 'BlueprintAnswersList', 'BlueprintCueSequence',
                                              'BlueprintSequenceExit', 'BlueprintCheck', 'BlueprintBookPage'): continue
                        fl = o.get('fields') or {}
                        kids = []
                        for key in ('FirstCue', 'Answers', 'Continue', 'NextCue', 'Cues', 'Exit', 'Success', 'Fail'):
                            collect_refs(fl.get(key), kids)
                        g[o['guid']] = (o['type'], o['name'], kids, fl.get('Conditions'), fl.get('ShowConditions'))
                        if o['type'] == 'BlueprintAnswer': self.answer_sel[o['guid']] = (fl.get('CharacterSelection') or {}).get('SelectionType')
                        if o['type'] == 'BlueprintDialog': self.dialog_fields[o['guid']] = fl
                        if fl.get('ShowOnce') and not fl.get('ShowOnceCurrentDialog'): self.show_once.add(o['guid'])   # Player.Dialog.ShownCues
                        else: self.touches[o['guid']] = flag_actions(fl)
            self._graph = g
        return self._graph

    def selections(self, name):
        """The CharacterSelection types of every answer reachable in the dialog of this name, or None (no such dialog)."""
        g = self.dialog_graph()
        start = [k for k, v in g.items() if v[0] == 'BlueprintDialog' and v[1].lower() == name.lower()]
        if not start: return None
        seen, todo, out = set(), list(start), set()
        while todo:
            k = todo.pop()
            if k in seen or k not in g: continue
            seen.add(k)
            if g[k][0] == 'BlueprintAnswer': out.add(self.answer_sel.get(k))
            todo.extend(g[k][2])
        return out
    def cutscene_why(self, name):
        """Why the bot's play-cutscene refuses this scene without 'force' (Scenepick.Why, first reason), or None: walked over the
        whole gate chain (every track's commands, then its m_EndGate) as the game part does. None also when the dump is absent."""
        if self._cutscenes is None:
            self._cutscenes = {}
            path = os.path.join(self.dialog_dir, 'bpdump-out2', 'cutscenes.jsonl.gz') if self.dialog_dir else None
            if path and os.path.exists(path):
                with gzip.open(path, 'rt', encoding='utf-8') as f:
                    for line in f:
                        try: o = json.loads(line)
                        except ValueError: continue
                        self._cutscenes[o['guid']] = o
            sp = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'src', 'Scenepick.cs')
            m = re.search(r'SafeCommands\s*=\s*\{(.*?)\};', open(sp, encoding='utf-8').read(), re.S) if os.path.exists(sp) else None
            self._safe_commands = set(re.findall(r'"([A-Za-z]+)"', m.group(1))) if m else set()
        start = [o for o in self._cutscenes.values() if o.get('type') == 'Cutscene' and o.get('name', '').lower() == name.lower()]
        if not start or not self._safe_commands: return None
        c = start[0]
        if (c.get('fields') or {}).get('IsBackground'): return 'a background cutscene (no player sees it; not watched by the mod)'
        cmds, repeats, seen, todo = [], False, set(), [c['guid']]
        while todo:
            g = todo.pop()
            if g in seen or g not in self._cutscenes: continue
            seen.add(g)
            for t in (self._cutscenes[g].get('fields') or {}).get('m_Tracks') or []:
                if not isinstance(t, dict): continue
                if t.get('m_Repeat'): repeats = True
                cmds += [x.get('$type') for x in t.get('m_Commands') or [] if isinstance(x, dict)]
                eg = (t.get('m_EndGate') or {}).get('$ref')
                if eg: todo.append(eg)
        if repeats: return 'a track repeats (it would not end by itself)'
        if not cmds: return 'no commands'
        bad = next((x for x in cmds if x not in self._safe_commands), None)
        return ('command %s may change the story or needs its scene' % bad) if bad else None

    def fixture_flags(self, tag):
        """{flag guid: value} of the newest fixture save of this tag in <data>/fixtures, or None (no save, not readable)."""
        if tag in self.fixture_state: return self.fixture_state[tag]
        out = None
        fdir = os.path.join(self.dialog_dir or '', 'fixtures')
        best = None
        if os.path.isdir(fdir):
            for n in os.listdir(fdir):
                m = re.search(r'Coop_fixture_([A-Za-z0-9_-]+?)\.zks$', n)
                if m and m.group(1).replace('_', '-') == tag:
                    try:
                        with zipfile.ZipFile(os.path.join(fdir, n)) as z:
                            h = json.loads(z.read('header.json').decode('utf-8-sig')); pl = json.loads(z.read('player.json').decode('utf-8-sig'))
                    except Exception: continue
                    when = str(h.get('SystemSaveTime') or '')
                    if best is None or when > best[0]: best = (when, pl)
        if best:
            flags = {}
            for kv in ((best[1].get('m_UnlockableFlags') or {}).get('m_UnlockedFlags') or []):
                if isinstance(kv, dict) and 'Key' in kv: flags[kv['Key']] = kv.get('Value')
            quests, objectives = {}, {}
            for q in (best[1].get('m_QuestBook') or {}).get('PersistentQuests') or []:
                if not isinstance(q, dict): continue
                quests[q.get('Blueprint')] = str(q.get('m_State') or 'None')
                for o in q.get('PersistentObjectives') or []:
                    if isinstance(o, dict): objectives[o.get('Blueprint')] = str(o.get('m_State') or 'None')
            out = dict(flags=flags, chapter=int(best[1].get('Chapter') or 0), quests=quests, objectives=objectives)
        self.fixture_state[tag] = out
        return out

    def dialog_closed(self, name, state):
        """Why the dialog certainly ends at once on the scenario's fixture save (plus the flags it set itself), or None."""
        fx = state.get('fixture')
        if not fx or state.get('moved'): return None
        info = self.fixture_flags(fx)
        if info is None: return None
        env = dict(info); flags = dict(info['flags']); env['flags'] = flags
        for n, v in (state.get('flags_set') or {}).items():
            g = self.flag_guid.get(n)
            if g is None: continue
            try: val = int(v)
            except ValueError: val = 1
            if val: flags[g] = val
            else: flags.pop(g, None)
        g = self.dialog_graph()
        ds = [v for v in g.values() if v[0] == 'BlueprintDialog' and v[1].lower() == name.lower()]
        if len(ds) != 1: return None
        d = ds[0]
        if checker_holds(d[3], env) is False: return 'its own Conditions fail on the %s fixture save (flags it needs are unset)' % fx
        firsts = [k for k in d[2] if k in g]
        if not firsts: return None
        verdicts = [checker_holds(g[k][3], env) for k in firsts]
        if all(v is False for v in verdicts):
            need = sorted(self.flag_names_in(g[k][3]) for k in firsts)
            return 'no first cue can play on the %s fixture save: each needs %s' % (fx, '; '.join(', '.join(n) or '?' for n in need))
        return None

    def start_flags(self, name):
        """(own, first): lower-case flag names the dialog's own Conditions name without Not, and those its first cues' conditions
        name (any sense); None when the dialog is not in the dump."""
        g = self.dialog_graph()
        ds = [v for v in g.values() if v[0] == 'BlueprintDialog' and v[1].lower() == name.lower()]
        if len(ds) != 1: return None
        d = ds[0]
        own = set(n.lower() for n in self.flag_names_in(d[3]) if not n.startswith('not ') and ' ' not in n)
        first = set()
        for k in d[2]:
            if k in g: first |= set(n[4:].lower() if n.startswith('not ') else n.lower() for n in self.flag_names_in(g[k][3]))
        return own, set(n for n in first if ' ' not in n)

    def flag_names_in(self, o):
        out = []
        def walk(x):
            if isinstance(x, dict):
                if x.get('$type') in ('FlagUnlocked', 'FlagInRange'):
                    ref = x.get('ConditionFlag') or x.get('Flag') or {}
                    out.append(('not ' if x.get('Not') else '') + str(ref.get('$name')))
                elif x.get('$type') == 'CurrentChapter': out.append(('not ' if x.get('Not') else '') + 'chapter %s' % x.get('Chapter'))
                elif x.get('$type') in ('QuestStatus', 'ObjectiveStatus'):
                    ref = x.get('Quest') or x.get('QuestObjective') or {}
                    out.append('%s%s %s' % ('not ' if x.get('Not') else '', ref.get('$name'), x.get('State')))
                for v in x.values(): walk(v)
            elif isinstance(x, list):
                for v in x: walk(v)
        walk(o)
        return out

    def answer_plays(self, dialog_name, answer, objs):
        """The cue that plays after `answer` in that conversation when the objectives are `objs` ({objective name: state}, absent = none):
        the answer's NextCue list, first cue (or sequence) whose Conditions are not certainly false (Strategy First). (name, None) or (None, why)."""
        g = self.dialog_graph()
        start = [k for k, v in g.items() if v[0] == 'BlueprintDialog' and v[1].lower() == dialog_name.lower()]
        seen, todo, hits = set(), list(start), []
        while todo:
            k = todo.pop()
            if k in seen or k not in g: continue
            seen.add(k)
            if g[k][0] == 'BlueprintAnswer' and g[k][1] == answer: hits.append(k)
            todo.extend(g[k][2])
        if len(hits) != 1: return None, '%d answers named %s in %s' % (len(hits), answer, dialog_name)
        env = dict(flags={}, chapter=None, quests={}, objectives={self.objectives[q]: st for q, st in objs.items() if q in self.objectives})
        for k in g[hits[0]][2]:
            if k in g and checker_holds(g[k][3], env) is not False: return g[k][1], None
        return None, 'no cue of its NextCue can play'

    def dialog_nodes(self):
        """guid -> {type, name, cont, answers, next, cutscene} of the dialog dump (cutscene-unreached), loaded once."""
        if getattr(self, '_nodes', None) is None:
            n = {}
            path = os.path.join(self.dialog_dir, 'bpdump-out2', 'dialog.jsonl.gz') if self.dialog_dir else None
            if path and os.path.exists(path):
                with gzip.open(path, 'rt', encoding='utf-8') as f:
                    for line in f:
                        try: o = json.loads(line)
                        except ValueError: continue
                        fl = o.get('fields') or {}
                        refs = lambda k: [c['$ref'] for c in ((fl.get(k) or {}).get('Cues') or []) if isinstance(c, dict) and '$ref' in c]
                        lst = lambda k: [c['$ref'] for c in (fl.get(k) or []) if isinstance(c, dict) and '$ref' in c]
                        # gates (seek-gated): the answers an AnswerSelected show condition of this answer names (Not false)
                        gates = [m.group(1) for m in re.finditer(r'"\$type": "AnswerSelected", [^{}]*?"Not": false, "Answer": \{"\$ref": "[0-9a-f]{32}", "\$type": "BlueprintAnswer", "\$name": "([^"]+)"', json.dumps(fl.get('ShowConditions') or {}))]
                        n[o['guid']] = dict(type=o['type'], name=o['name'], first=refs('FirstCue'), cont=refs('Continue'), next=refs('NextCue'),
                                            answers=lst('Answers'), cutscene='"PlayCutscene"' in line, gates=gates,
                                            success=[fl[k]['$ref'] for k in ('Success', 'Fail') if isinstance(fl.get(k), dict) and '$ref' in fl[k]])
            self._nodes = n
        return self._nodes

    def cutscene_unreached(self, dialog_name, answer_lines):
        """None when the scenario's answers (each a list of words after 'answer') reach a cue or answer that plays a cutscene in
        that conversation, or when the walk cannot be followed (an answer word it does not model, a node it does not know, no
        cutscene in the conversation); else why not. Cue conditions are not evaluated: of a NextCue list the first is followed,
        and any of them playing a cutscene counts (ThirdMirror_HATEOT_dialog: Cue_0010/Cue_0011, one per WrigglingManState)."""
        n = self.dialog_nodes()
        start = [g for g, v in n.items() if v['type'] == 'BlueprintDialog' and v['name'].lower() == dialog_name.lower()]
        if len(start) != 1: return None
        seen, todo, any_cut = set(), list(n[start[0]]['first']), False
        while todo:
            g = todo.pop()
            if g in seen or g not in n: continue
            seen.add(g); any_cut = any_cut or n[g]['cutscene']
            todo.extend(n[g]['cont'] + n[g]['next'] + n[g]['answers'])
        if not any_cut: return None
        def offered(cue):
            out = []
            for a in n[cue]['answers']:
                if a in n and n[a]['type'] == 'BlueprintAnswersList': out.extend(x for x in n[a]['answers'] if x in n)
                elif a in n: out.append(a)
            return out
        pos = n[start[0]]['first'][0] if n[start[0]]['first'] else None
        reached = lambda g: g in n and n[g]['cutscene']
        if pos is None or pos not in n: return None
        if reached(pos): return None
        given = []
        for words in answer_lines:
            if pos is None: break
            w0 = words[0]
            walk = len(words) > 1 and words[1] == 'walk'
            for _ in range(30):
                if n.get(pos, {}).get('type') != 'BlueprintCue': return None   # sequences, checks: not modelled
                opts = offered(pos)
                if opts:
                    if re.fullmatch(r'\d+', w0): pick = opts[min(int(w0), len(opts) - 1)]
                    elif w0 == 'last': pick = opts[-1]
                    elif w0.startswith('Answer'):
                        hit = [a for a in opts if n[a]['name'] == w0]
                        if not hit: return None
                        pick = hit[0]
                    else: return None
                    given.append(n[pick]['name'])
                    if reached(pick) or any(reached(c) for c in n[pick]['next']): return None
                    pos = n[pick]['next'][0] if n[pick]['next'] else None
                    break
                if not n[pos]['cont']: pos = None; break
                given.append('continue')
                pos = n[pos]['cont'][0]
                if reached(pos): return None
                if not (walk and w0.startswith('Answer')): break
            if pos is not None and pos not in n: return None
        stop = n[pos]['name'] if pos in n else 'the end of the conversation'
        return 'the answers given (%s) stop at %s; no cue or answer on that path plays a cutscene (walk to the answer that does, e.g. "retry 40 H answer <Answer_NNNN> walk")' % (', '.join(given) or 'none', stop)

    def seek_gated(self, dialog_name, given):
        """seek-gated: None when some answer of the conversation that leads straight to a skill check (BlueprintCheck in its NextCue)
        can show without an earlier answer, or its AnswerSelected gate is an answer in `given` (names the scenario answered by name
        before), or the walk cannot be followed; else why not. Other show conditions are not evaluated (they may still hide it)."""
        n = self.dialog_nodes()
        start = [g for g, v in n.items() if v['type'] == 'BlueprintDialog' and v['name'].lower() == dialog_name.lower()]
        if len(start) != 1: return None
        seen, todo, checks = set(), list(n[start[0]]['first']), []
        while todo:
            g = todo.pop()
            if g in seen or g not in n: continue
            seen.add(g)
            v = n[g]
            if v['type'] == 'BlueprintAnswer' and any(c in n and n[c]['type'] == 'BlueprintCheck' for c in v['next']): checks.append(v)
            todo.extend(v['cont'] + v['next'] + v['answers'] + v.get('success', []))
        if not checks: return None   # no check at all: another rule's business (the bot's seek says so)
        if any(not v['gates'] or any(x in given for x in v['gates']) for v in checks): return None
        gates = sorted(set(x for v in checks for x in v['gates']))
        return 'every answer of %s that leads to a skill check (%s) shows only after an earlier answer (%s), and no line of the scenario before gives one, so the seek skips "no answer here leads to a check"; walk to one first ("retry 20 H answer %s walk")' % (
            dialog_name, ', '.join(sorted(set(v['name'] for v in checks))), ' or '.join(gates), gates[0])

    def one_decision(self, dialog_name):
        """cross-closes: why the conversation can be over after one crossed click (its only line with answers leads, by every
        answer, to a closing line with no answers and no Continue), or None (more lines, or the walk cannot be followed)."""
        n = self.dialog_nodes()
        start = [g for g, v in n.items() if v['type'] == 'BlueprintDialog' and v['name'].lower() == dialog_name.lower()]
        if len(start) != 1: return None
        def offered(cue):
            out = []
            for a in n[cue]['answers']:
                if a in n and n[a]['type'] == 'BlueprintAnswersList': out.extend(x for x in n[a]['answers'] if x in n)
                elif a in n: out.append(a)
            return out
        seen, todo, deciding = set(), list(n[start[0]]['first']), []
        while todo:
            g = todo.pop()
            if g in seen or g not in n: continue
            seen.add(g)
            v = n[g]
            if v['type'] != 'BlueprintCue' and v['type'] != 'BlueprintAnswer': return None   # checks, sequences: not modelled
            if v['type'] == 'BlueprintCue' and offered(g): deciding.append(g)
            todo.extend(v['cont'] + v['next'] + (offered(g) if v['type'] == 'BlueprintCue' else []))
        if len(deciding) != 1: return None
        ends = [c for a in offered(deciding[0]) for c in n[a]['next']]
        if not ends or any(c not in n or n[c]['type'] != 'BlueprintCue' or n[c]['cont'] or offered(c) for c in ends): return None
        return '%s has one line with answers (%s); every answer leads to a closing line (%s) that the next click ends' % (
            dialog_name, n[deciding[0]]['name'], ', '.join(sorted(set(n[c]['name'] for c in ends))))

    def reachable_answers(self, dialog_name):
        if dialog_name in self.dialog_cache: return self.dialog_cache[dialog_name]
        g = self.dialog_graph()
        start = [k for k, v in g.items() if v[0] == 'BlueprintDialog' and v[1].lower() == dialog_name.lower()]
        seen, todo, names = set(), list(start), set()
        while todo:
            k = todo.pop()
            if k in seen or k not in g: continue
            seen.add(k)
            if g[k][0] == 'BlueprintAnswer': names.add(g[k][1])
            todo.extend(g[k][2])
        self.dialog_cache[dialog_name] = names if start else None
        return self.dialog_cache[dialog_name]


def collect_refs(o, out):
    if isinstance(o, dict):
        if '$ref' in o: out.append(o['$ref'])
        else:
            for v in o.values(): collect_refs(v, out)
    elif isinstance(o, list):
        for v in o: collect_refs(v, out)


def check_start_flags(ctx, s, i, verb, args, err, state):
    """Rerun 2026-12-14 (dlc2-centaur-check, ch6-house-mirrors): flags a host conversation needs to begin.
    dialog-flag-host-only: `H dialog-open D` after `H set-flag X` / `H fixture-set flag|unflag X` with no `expect-instep` and no
      joined-copy `set-flag X` between, where X is in D's own Conditions or its first cues' conditions: the joined copy plays the
      host's start without X (flags reach it only through the state check), so no first cue is possible there and its
      conversation ends at once (client cue 'none'; CentaursvsSettlers_DLC2_end_dialog Cue_0001 needs CentaurIntroAttacked = 2).
    dialog-start-unread: the first `dialog-open D` when the fixture save is not readable here: a flag D's own Conditions need
      (FlagUnlocked/FlagInRange, not Not) that the scenario neither sets nor checks (`fixture-check flag X ...`) before it. The game
      starts nothing when they fail (2.1.7b IL, StartScheduledDialogImmediately: "start conditions failed"); FirstMirror_HATEOT_dialog
      needs MirrorOrder unlocked at 0, which only the mirrors' own dialogs set."""
    if s.startswith('always'): return
    m = re.match(r'^(retry\s+\d+\s+)?([HC][0-9*]*)\s', s)
    role = m.group(2) if m else ''
    edits = state.setdefault('host_flag_edits', {})
    named = state.setdefault('flags_named', set())
    if verb == 'expect-instep': edits.clear()
    flag = None
    if verb == 'set-flag' and args: flag = args[0].lower()
    if verb == 'fixture-set' and len(args) >= 2 and args[0] in ('flag', 'unflag'): flag = args[1].lower()
    if flag:
        named.add(flag)
        if role == 'H': edits[flag] = i
        elif role.startswith('C'): edits.pop(flag, None)
    if verb == 'fixture-check':
        for j, a in enumerate(args[:-1]):
            if a == 'flag': named.add(args[j + 1].lower())
    if verb != 'dialog-open' or role != 'H' or not args: return
    sf = ctx.start_flags(args[0])
    if sf is None: return
    own, first = sf
    for f in sorted((own | first) & set(edits)):
        err(i, 'dialog-flag-host-only', 'dialog-open %s needs flag %s to begin, set on the host only (line %d) with no expect-instep or joined-copy set-flag between: the joined copy cannot begin it' % (args[0], f, edits[f]))
    if not state.get('start_checked'):
        state['start_checked'] = True
        fx = state.get('fixture')
        if fx and ctx.fixture_flags(fx) is not None: return   # dialog-closed reads the save itself
        missing = sorted(own - named)
        if missing:
            err(i, 'dialog-start-unread', 'dialog-open %s begins only with flag(s) %s, and the fixture save is not readable here: set them (fixture-set flag) or check them (fixture-check flag ...) first' % (args[0], ', '.join(missing)))


FLAG_ACTIONS = ('UnlockFlag', 'LockFlag', 'IncrementFlagValue')


def flag_actions(o):
    """Lower-case names of the flags any UnlockFlag/LockFlag/IncrementFlagValue anywhere in `o` changes."""
    out = set()
    def walk(x):
        if isinstance(x, dict):
            if x.get('$type') in FLAG_ACTIONS:
                n = (x.get('flag') or x.get('Flag') or {}).get('$name') if isinstance(x.get('flag') or x.get('Flag'), dict) else None
                if n: out.add(n.lower())
            for v in x.values(): walk(v)
        elif isinstance(x, list):
            for v in x: walk(v)
    walk(o)
    return out


def apply_actions(actions, known):
    """The plain top-level flag actions of an ActionList on `known` ({lower-case flag: value, None = locked}); a flag a nested action
    (Conditional, ...) changes becomes unknown (dropped)."""
    for a in ((actions or {}).get('Actions') or []):
        if not isinstance(a, dict): continue
        t = a.get('$type')
        ref = a.get('flag') or a.get('Flag')
        n = ref.get('$name').lower() if isinstance(ref, dict) and ref.get('$name') else None
        if t == 'UnlockFlag' and n: known[n] = a.get('flagValue', 0)
        elif t == 'LockFlag' and n: known[n] = None
        else:
            for f in flag_actions(a): known.pop(f, None)


def own_conditions_fail(conds, known):
    """The flag of the first FlagUnlocked in an And of the dialog's own Conditions that certainly fails on `known`, or None."""
    if not isinstance(conds, dict) or (conds.get('Operation') or 'And') != 'And': return None
    for c in conds.get('Conditions') or []:
        if not isinstance(c, dict) or c.get('$type') != 'FlagUnlocked': continue
        ref = c.get('ConditionFlag') or {}
        n = (ref.get('$name') or '').lower()
        if n not in known: continue
        v = known[n]
        r = v is not None
        if r and c.get('SpecifiedValues'):
            hit = v in c['SpecifiedValues']
            r = (not hit) if c.get('ExceptSpecifiedValues') else hit
        if c.get('Not'): r = not r
        if not r: return '%s is %s here, its Conditions need %s%s' % (ref.get('$name'), 'locked' if v is None else v, 'not ' if c.get('Not') or c.get('ExceptSpecifiedValues') else '', c.get('SpecifiedValues') or 'unlocked')
    return None


def check_replaced(ctx, s, i, verb, args, err, state):
    """Rerun round 2, 2026-12-14 (ch6-house-mirrors: ThirdMirror_HATEOT_dialog opened with MirrorOrder 1): dialog-replaced, rule 8."""
    if s.startswith('always'): return
    m = re.match(r'^(retry\s+\d+\s+)?([HC][0-9*]*)\s', s)
    role = m.group(2) if m else ''
    known = state.setdefault('known_flags', {})
    def val(x):
        try: return int(x)
        except (TypeError, ValueError): return 1
    if role in ('H', ''):
        if verb == 'set-flag' and args: known[args[0].lower()] = val(args[1] if len(args) > 1 else 1)
        if verb == 'fixture-set' and len(args) >= 2 and args[0] == 'flag': known[args[1].lower()] = val(args[2] if len(args) > 2 else 1)
        if verb == 'fixture-set' and len(args) >= 2 and args[0] == 'unflag': known[args[1].lower()] = None
        if verb == 'fixture-check':
            for j, a in enumerate(args[:-2]):
                if a == 'flag': known[args[j + 1].lower()] = val(args[j + 2])
    shown = state.setdefault('shown_cues', set())   # ShowOnce first cues a conversation this scenario opened has played
    if verb in ('backup-load', 'load-save', 'load-latest', 'fixture-load'): shown.clear()
    if verb in ('goto-area', 'backup-load', 'load-save', 'fixture-load', 'talk', 'spawn-talk', 'scene-talk', 'play-cutscene'):
        known.clear(); state['replaced'] = None
    if verb == 'dialog-state' and role == 'H' and args[:1] == ['open'] and state.get('replaced'):
        at, name, why = state['replaced']
        state['replaced'] = None
        err(i, 'dialog-replaced', 'dialog-state open after dialog-open %s (line %d): %s, so the game opens no conversation and runs its ReplaceActions (wait with open-or-note and compare the flags instead)' % (name, at, why))
    if verb != 'dialog-open' or role != 'H' or not args: return
    state['replaced'] = None
    g = ctx.dialog_graph()
    ds = [k for k, v in g.items() if v[0] == 'BlueprintDialog' and v[1].lower() == args[0].lower()]
    if len(ds) != 1 or ds[0] not in ctx.dialog_fields:
        known.clear(); return
    fl = ctx.dialog_fields[ds[0]]
    why = own_conditions_fail(fl.get('Conditions'), known)
    # Rerun round 3, 2026-12-14 (ch6-house-mirrors: FirstMirror_HATEOT_dialog opened a second time): its one first cue is ShowOnce
    # and was shown by the first opening, so BlueprintCueBase.CanShow is false (ShownCues, 2.1.7b IL), the first cue cannot be
    # selected ("could not select first cue") and StartScheduledDialogImmediately takes the same ReplaceActions path.
    first = []
    collect_refs(fl.get('FirstCue'), first)
    shown_at = state.setdefault('shown_at', {})
    if not why and len(first) == 1 and first[0] in shown:
        why = 'its only first cue %s is shown once (ShowOnce) and was shown when this scenario opened it at line %d' % (g[first[0]][1] if first[0] in g else first[0], shown_at.get(first[0], 0))
    if why:
        state['replaced'] = (i, args[0], why)
        apply_actions(fl.get('ReplaceActions'), known)
        return
    if len(first) == 1 and first[0] in ctx.show_once:
        shown.add(first[0]); shown_at[first[0]] = i
    seen, todo = set(), list(g[ds[0]][2])   # every cue and answer of the conversation: what they change is not known here
    while todo:
        k = todo.pop()
        if k in seen or k not in g: continue
        seen.add(k)
        for f in ctx.touches.get(k, ()): known.pop(f, None)
        todo.extend(g[k][2])
    apply_actions(fl.get('StartActions'), known)
    apply_actions(fl.get('FinishActions'), known)   # StopDialog (the bot's end-dialog) runs them too (2.1.7b IL)


def check_data_rules(ctx, scen, i, verb, args, err, state):
    """The second batch (see the docstring, 5 and 6). `state` carries what earlier lines of the scenario set."""
    if verb in ('set-flag', 'get-flag', 'unflag') and args and ctx.flags:
        if re.fullmatch(r'[A-Za-z0-9_]+', args[0]) and args[0].lower() not in ctx.flag_lc:
            err(i, 'flag-missing', '%s %s: no BlueprintUnlockableFlag with that name (the bot matches the whole name, any case)' % (verb, args[0]))
        if verb == 'set-flag' and len(args) > 1: state.setdefault('flags_set', {})[args[0].lower()] = args[1]
    if verb == 'fixture-set' and len(args) >= 2 and args[0] == 'flag' and ctx.flags:
        state.setdefault('flags_set', {})[args[1].lower()] = args[2] if len(args) > 2 else '1'
    if verb == 'fixture-set' and len(args) >= 2 and args[0] == 'unflag':
        state.setdefault('flags_set', {})[args[1].lower()] = '0'
    if verb == 'fixture-set' and len(args) >= 2 and args[0] == 'objective' and ctx.objectives:
        keys = sorted(ctx.objectives)
        w = args[1]
        if '/' in w:
            ok = sum(1 for k in keys if k.lower() == w.lower()) == 1
        else:
            plain = [k for k in keys if k.split('/', 1)[1].lower() == w.lower()]
            ok = len(plain) == 1 or (not plain and sum(1 for k in keys if w.lower() in k.split('/', 1)[1].lower()) == 1)
            if len(plain) > 1: err(i, 'objective-missing', 'fixture-set objective %s: an objective of %d quests, write Quest/Objective' % (w, len(plain))); ok = True
        if not ok: err(i, 'objective-missing', 'fixture-set objective %s: no single quest objective matches (the bot resolves like Fixtureedit.ResolveObjective)' % w)
        if len(args) > 2 and args[2] not in OBJ_STATES: err(i, 'objective-state', 'fixture-set objective %s %s: state is one of %s' % (w, args[2], '/'.join(OBJ_STATES)))
    # [objective-start-none] 'objective-start <part>' that the bot's Questclock.PickToStart can never take: no objective has that
    # whole name and none with a deadline (AutoFailDays > 0) contains the part (PC job 2026-12-16 quest-fails-event: a 0-day
    # objective was named by a part only before the bot took whole names)
    if verb == 'objective-start' and args and args[0] != 'any' and ctx.obj_days:
        w = args[0].lower()
        if w not in ctx.obj_days and not any(w in n and d > 0 for n, d in ctx.obj_days.items()):
            err(i, 'objective-start-none', 'objective-start %s: no objective has that whole name and none with a deadline contains it, so the bot always skips' % args[0])
    if verb == 'fixture-check':
        for j, a in enumerate(args[:-2]):
            if a == 'objective': state.setdefault('objs', {})[args[j + 1]] = args[j + 2]
    if verb == 'answer' and args and (state.get('plays') or {}).get(args[0]) and state.get('dialog') and state.get('objs'):
        want, at = state['plays'][args[0]]
        objs = {}
        for n, st in state['objs'].items():
            for q, g in ctx.objectives.items():
                if q.split('/', 1)[1] == n: objs[q] = st
        got, why = ctx.answer_plays(state['dialog'], args[0], objs)
        if got != want:
            err(i, 'answer-plays', 'answer %s plays %s, not %s, with the objectives the scenario checks (%s)' % (args[0], got or why, want, ', '.join('%s %s' % kv for kv in sorted(state['objs'].items()))))
    if verb == 'fixture-check' and ctx.quests:
        for j, a in enumerate(args[:-1]):
            if a == 'quest' and re.fullmatch(r'[A-Za-z0-9_]+', args[j + 1]) and args[j + 1] not in ctx.quests:
                err(i, 'quest-missing', 'fixture-check quest %s: no BlueprintQuest with that name' % args[j + 1])
            if a == 'objective' and re.fullmatch(r'[A-Za-z0-9_]+', args[j + 1]) and not any(k.split('/', 1)[1] == args[j + 1] for k in ctx.objectives):
                err(i, 'objective-missing', 'fixture-check objective %s: no quest objective with that name' % args[j + 1])
    if verb == 'dialog-open' and args and ctx.dialogs and args[0].lower() not in ctx.dialogs:
        err(i, 'dialog-missing', 'dialog-open %s: no BlueprintDialog with that name' % args[0])
    if verb in ('dialog-open', 'start-dialog') and args and re.fullmatch(r'[A-Za-z0-9_][A-Za-z0-9_-]*', args[0]):
        state['dialog'] = args[0]
        if not state.get('opened'):   # only the first conversation: later ones follow story steps that change flags
            state['opened'] = True
            why = ctx.dialog_closed(args[0], state)
            if why: err(i, 'dialog-closed', '%s %s: %s' % (verb, args[0], why))
    # [no-random-answer] / [no-choose-answer] (PC job 2026-12-16-hollow68): 'dlgactor-seek' walks to an answer whose speaker is a
    # random party member (CharacterSelection Random), 'book-to-choose' / 'book-answer choose' to one where the player chooses the
    # character (Manual). raven-refuse-name sought a Random answer in Dialogue_Raven_FirstTalk and dlc2-bulette-flag a Manual one
    # in Bulette_DLC2_GMBE; neither conversation has one anywhere, so both scenarios skipped and passed hollow.
    if verb in ('dialog-open', 'start-dialog') and args and re.fullmatch(r'[A-Za-z0-9_][A-Za-z0-9_-]*', args[0]): state['sel_dialog'] = args[0]
    if verb == 'book-start' and args:
        named = [a for a in args if a.lower() in ctx.dialogs] if ctx.dialogs else []
        state['sel_dialog'] = named[0] if named else None
    if verb == 'dlgactor-seek' and state.get('sel_dialog'):
        sels = ctx.selections(state['sel_dialog'])
        if sels is not None and 'Random' not in sels:
            err(i, 'no-random-answer', 'dlgactor-seek: %s has no answer whose speaker is a random party member (CharacterSelection Random) anywhere, so the seek can only skip' % state['sel_dialog'])
    if (verb == 'book-to-choose' or (verb == 'book-answer' and args[:1] == ['choose'])) and state.get('sel_dialog'):
        sels = ctx.selections(state['sel_dialog'])
        if sels is not None and 'Manual' not in sels:
            err(i, 'no-choose-answer', '%s: %s has no choose-character answer (CharacterSelection Manual) anywhere, so this can only skip' % (verb, state['sel_dialog']))
    if verb in ('talk', 'spawn-talk', 'scene-talk', 'guard-near', 'play-cutscene', 'goto-area', 'fixture-load', 'backup-load', 'load-save'): state['dialog'] = None; state['sel_dialog'] = None
    if verb in ('dialog-open', 'start-dialog'): state['answers'] = []
    if verb == 'answer' and args and state.get('dialog') is not None: state.setdefault('answers', []).append(args)
    # [cross-closes] (PC job 2026-12-16-hollow-rerun ch1-stag-lord-choice-4): a joined copy's answer and the host's on adjacent lines
    # (crossed clicks), then 'answer ... if-open', in a conversation with one line of answers whose answers all lead to a closing line
    # (StagLordAfterFight): when the joined click reaches the host first, the host's click answers the closing line too, the
    # conversation is over and the if-open answer skips the rest of the scenario. Timing decides; answer with 'until-closed'.
    if state.get('always'): pass
    elif verb in ('dialog-open', 'start-dialog', 'talk', 'end-dialog', 'backup-load', 'fixture-load'): state['xprev'] = None; state['crossed'] = None
    elif verb == 'answer' and state.get('role') in ('H', 'C'):
        if state.get('xprev') not in (None, state['role']): state['crossed'] = i
        elif state.get('crossed') and args and args[-1] == 'if-open' and state.get('dialog'):
            why = ctx.one_decision(state['dialog'])
            if why: err(i, 'cross-closes', "answer ... if-open after the crossed clicks at line %d: %s, so when the joined click lands first the conversation is over here and the rest is skipped; use 'retry 15 <side> answer %s until-closed'" % (state['crossed'], why, args[0]))
            state['crossed'] = None
        state['xprev'] = state['role']
    else: state['xprev'] = None
    # [seek-gated] (PC job 2026-12-16-hollow-rerun dialog-check, lag-moderate): 'answer seek check' in a conversation whose check
    # answers all show only after an earlier answer (AnswerSelected): Dialogue_Start-NEW_Oleg-Tuskgutter's Answer_0012 needs Answer_0010
    # or Answer_0016 chosen first, so the seek found no check and the scenario passed hollow twice.
    if verb == 'answer' and args[:2] == ['seek', 'check'] and state.get('dialog') and state.get('answers') is not None:
        given = set(a[0] for a in state['answers'] if a and a[0].startswith('Answer'))
        why = ctx.seek_gated(state['dialog'], given)
        if why: err(i, 'seek-gated', 'answer seek check: %s' % why)
    if verb == 'cutscene-last' and state.get('dialog') and state.get('answers') is not None:
        why = ctx.cutscene_unreached(state['dialog'], state['answers'])
        if why: err(i, 'cutscene-unreached', 'cutscene-last after %s: %s' % (state['dialog'], why))
        state['answers'] = None
    if verb in ('talk', 'spawn-talk', 'scene-talk', 'guard-near', 'play-cutscene', 'goto-area', 'fixture-load', 'backup-load', 'load-save'): state['dialog'] = None
    if verb in ('goto-area', 'backup-load', 'load-save', 'answer', 'play-cutscene', 'fixture-set') and not (verb == 'fixture-set' and args[:1] in (['flag'], ['unflag'])): state['moved'] = True
    if verb == 'answer' and args and re.fullmatch(r'Answer_[0-9A-Za-z_]+', args[0]) and ctx.answers:
        if args[0] not in ctx.answers: err(i, 'answer-missing', 'answer %s: no BlueprintAnswer with that name' % args[0])
        elif state.get('dialog'):
            reach = ctx.reachable_answers(state['dialog'])
            if reach is not None and args[0] not in reach:
                err(i, 'answer-unreachable', 'answer %s: not an answer anywhere in %s' % (args[0], state['dialog']))
    if verb == 'play-cutscene' and args and args[0] not in ('pick', 'last') and not args[0] in ('here', 'force', 'rest'):
        a = args[0]
        if (HEX.fullmatch(a) and a not in ctx.cutscene_guids) or (not HEX.fullmatch(a) and re.fullmatch(r'[A-Za-z0-9_]+', a) and a.lower() not in ctx.cutscene_lc):
            if ctx.cutscene_lc: err(i, 'cutscene-missing', 'play-cutscene %s: no Cutscene with that %s' % (a, 'guid' if HEX.fullmatch(a) else 'name'))
    # [cutscene-unsafe] 'play-cutscene <name>' without 'force' for a scene the bot refuses (Scenepick.Why over the whole gate chain):
    # PC job 2026-12-16-hollow68 cutscene (WereratLeader: CommandStartDialog), cutscene-buff (TartukCutscene:
    # CommandAddFogOfWarRevealer), cutscene-steps (LinziQ2_BardsFear: a repeating track); the headers had read the first gate only.
    if verb == 'play-cutscene' and args and 'force' not in args and re.fullmatch(r'[A-Za-z0-9_]+', args[0]) and args[0] not in ('pick', 'last'):
        why = ctx.cutscene_why(args[0])
        if why: err(i, 'cutscene-unsafe', "play-cutscene %s: the bot refuses it without 'force': %s (read over every gate of the scene)" % (args[0], why))
    if verb in ('ability-use', 'ability-add') and len(args) >= 2 and ctx.abilities:
        a = args[1]
        if HEX.fullmatch(a): pass   # the type of a guid is checked above
        elif re.fullmatch(r'[A-Za-z0-9_]+', a):
            n, c = resolve_name(ctx.abilities, a)
            if n is None: err(i, 'ability-missing' if c == 0 else 'ability-ambiguous', '%s %s: %s' % (verb, a, 'no BlueprintAbility name holds it' if c == 0 else '%d ability names match, the bot refuses (write the full name or the guid)' % c))
    # [buff-ends-on-hit] 'ability-buffs <unit> <ability> expect on' for an ability whose buff ends itself at the first damage
    # rule against its bearer (AddIncomingDamageTrigger -> ContextActionRemoveSelf; BuffSleeping), whatever the amount: a party
    # that fights the target wakes it at once, so the step's result depends on whether a hit came first. PC rerun round 4
    # savebuff: Sleep (CloakofDreamsEffectBuff) on an immortal kobold the party kept hitting, "0 buff(s) from Sleep" after two
    # casts at DC 60. [IL 2.1.7b] AddIncomingDamageTrigger.OnEventDidTrigger(RuleDealDamage) runs its actions with no check.
    if verb == 'ability-buffs' and len(args) >= 4 and args[2:4] == ['expect', 'on'] and ctx.ability_objs and re.fullmatch(r'[A-Za-z0-9_]+', args[1]):
        n, c = resolve_name(sorted(ctx.ability_objs), args[1])
        o = ctx.ability_objs.get(n) if n else None
        if o is not None:
            refs = set()
            for m in re.finditer(r'"\$type": "ContextActionApplyBuff".{0,400}?"Buff": \{"\$ref": "([0-9a-f]{32})"', json.dumps(o)): refs.add(m.group(1))
            for g in sorted(refs):
                b = ctx.buff_by_guid.get(g)
                if b is None: continue
                why = [c.get('$type') for c in b.get('components') or [] if c.get('$type') == 'BuffSleeping'
                       or (c.get('$type') == 'AddIncomingDamageTrigger' and 'ContextActionRemoveSelf' in json.dumps(c))]
                if why:
                    err(i, 'buff-ends-on-hit', 'ability-buffs %s %s expect on: its buff %s ends at the first damage rule on the target (%s), so a fight in between makes the step fail by timing; check that the host applied it (savebuff-state applied) or keep the target out of the fight' % (args[0], args[1], b.get('name'), why[0]))
                    break
    # [buff-apply-round-save] 'buff-apply <who> <Buff>' with no 'dc' for a buff whose own NewRound runs a saving throw and
    # removes itself when it passes (AddFactContextActions NewRound: ContextActionSavingThrow ... ContextActionRemoveSelf). The
    # plain AddBuff gives AbilityParams.Empty, DC 11 [IL 2.1.7b, GameBridge.Buffparams.cs], so the member throws it off in a
    # round or two and every step after that is hollow. PC rerun 2026-12-15 ch5-dominate-owned: DominatePersonBuff gone 23 s
    # after it was given, 11 skips. 'dc 99' leaves only a natural 20 (src/Buffapply.cs).
    if verb == 'buff-apply' and len(args) >= 2 and 'dc' not in args[2:] and ctx.buff_by_guid and re.fullmatch(r'[A-Za-z0-9_]+', args[1]):
        for b in ctx.buff_by_guid.values():
            if b.get('name') != args[1]: continue
            for c in b.get('components') or []:
                if c.get('$type') != 'AddFactContextActions': continue
                nr = json.dumps(c.get('NewRound') or {})
                if 'ContextActionSavingThrow' in nr and 'ContextActionRemoveSelf' in nr:
                    err(i, 'buff-apply-round-save', "buff-apply %s %s: the buff makes a saving throw each round and ends itself when it passes; without 'dc' it gets DC 11 and is thrown off in a round or two (PC rerun 2026-12-15 ch5-dominate-owned); add 'dc 99'" % (args[0], args[1]))
                    break
            break
    if verb == 'flags-print' and args and ctx.flags:
        parts = [x.strip() for x in ' '.join(args).split('|') if x.strip()]   # alternatives: one live part is enough
        if parts and not any(part.lower() in n.lower() for part in parts for n in ctx.flags): err(i, 'filter-empty', 'flags-print %s: no story flag name contains any part, so it always prints nothing' % ' '.join(args))
    if verb == 'quest-print' and args and ctx.quests:
        if not any(' '.join(args).lower() in n.lower() for n in ctx.quests): err(i, 'filter-empty', 'quest-print %s: no BlueprintQuest name contains it' % ' '.join(args))
    if verb == 'list-dialogs' and len(args) >= 2 and ctx.dialogs:
        if not any(args[1].lower() in n for n in ctx.dialogs): err(i, 'filter-empty', 'list-dialogs %s %s: no BlueprintDialog name contains it' % (args[0], args[1]))
    if verb in ('kingdom-assign', 'kingdom-roll', 'kingdom-resolve') and args and ctx.kingdom_events:
        for alt in args[0].split('|'):
            if re.fullmatch(r'[A-Za-z0-9_-]+', alt) and alt not in KEYWORDS and alt.lower().replace('_', '').replace('-', '') not in ctx.kingdom_events_norm:
                err(i, 'kingdom-event-missing', '%s %s: no kingdom event blueprint name contains it' % (verb, alt))
    if verb == 'npc-fate' and args and len(args[0]) >= 3 and ctx.units:
        if not any(args[0].lower() in u for u in ctx.units): err(i, 'unit-part-missing', 'npc-fate %s: no BlueprintUnit name contains it' % args[0])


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


def build_ctx(d, by_guid, by_name):
    c = Ctx()
    c.dialog_dir = d
    of = lambda t: {n for n, v in by_name.items() if any(x == t for x, _ in v)}
    c.flags = of('BlueprintUnlockableFlag'); c.flag_lc = {n.lower() for n in c.flags}
    c.flag_guid = {n.lower(): g for n, v in by_name.items() for t, g in v if t == 'BlueprintUnlockableFlag'}
    c.kingdom_events = sorted(n for n, v in by_name.items() if any(t in KINGDOM_EVENT_TYPES for t, _ in v))
    c.kingdom_events_norm = '\n'.join(n.lower().replace('_', '').replace('-', '') for n in c.kingdom_events)
    c.quests = of('BlueprintQuest'); c.dialogs = {n.lower() for n in of('BlueprintDialog')}
    c.answers = of('BlueprintAnswer'); c.abilities = sorted(of('BlueprintAbility')); c.units = [n.lower() for n in of('BlueprintUnit')]
    cs = {(t, g) for n, v in by_name.items() for t, g in v if t == 'Cutscene'}
    c.cutscene_guids = {g for _, g in cs}; c.cutscene_lc = {n.lower() for n, v in by_name.items() if any(t == 'Cutscene' for t, _ in v)}
    for objs in load_dump(d, ['quests']).values():
        for o in objs:
            if o['type'] != 'BlueprintQuestObjective': continue
            q = ((o.get('fields') or {}).get('m_Quest') or {}).get('$name')
            if q: c.objectives[q + '/' + o['name']] = o['guid']
            c.obj_days[o['name'].lower()] = int((o.get('fields') or {}).get('AutoFailDays') or 0)
    return c


def main(argv):
    if len(argv) < 2: print(__doc__); return 2
    d = argv[1]
    here = os.path.dirname(os.path.abspath(__file__))
    files = argv[2:] or sorted(glob.glob(os.path.join(here, '..', '..', 'tests', 'scenarios', '*.txt')))
    by_guid, by_name = load_names(d)
    add_dump_guids(d, by_guid, by_name)
    dumps = load_dump(d, ['abilities', 'random', 'misc', 'dialog'])
    buffs = {k: v for k, v in dumps.items() if any(o['type'] == 'BlueprintBuff' for o in v)}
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
    ctx = build_ctx(d, by_guid, by_name)
    ctx.ability_objs = {o['name']: o for v in dumps.values() for o in v if o['type'] == 'BlueprintAbility'}
    ctx.buff_by_guid = {o['guid']: o for v in dumps.values() for o in v if o['type'] == 'BlueprintBuff'}
    for p in files: check_file(p, by_guid, by_name, buffs, areas, report, manifest, ctx)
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
