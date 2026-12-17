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

# (verb that changes an option, the always-line that puts it back, only these first words count or None)
OPTION_CLOSERS = (('tb-set', 'tb-set restore', (['on'], ['toggle'])), ('tb-toggle', 'tb-set restore', None),
                  ('autopause-set', 'autopause-set restore', None), ('fullscreen', 'fullscreen off', (['on'],)),
                  ('camp-chance', 'camp-chance restore', (['always'],)),
                  ('map-encounters', 'map-encounters restore', (['off'],)),
                  # what a scenario opens or changes in the copy and must put back by an 'always' line (it runs after a skip too);
                  # the same list as tests/BotTest.cs "#323 sweep" plus 'feature' (nightly 2026-12-13: a scenario that left every
                  # switch off made time-weather-leg and toggles fail in the same chunk, PR 997)
                  ('kingdom-enter', 'kingdom-leave if-open', None), ('sell-put', 'close-trade', None), ('mirror-give', 'mirror-give', None),
                  ('ability-add', 'ability-add', None), ('stealth-set', 'stealth-set', None), ('crowd-waves', 'crowd-stop', None),
                  ('protect', 'protect all off', None), ('feature', 'feature all on', (['safe'], ['off'])),
                  # PC run 2026-12-17: ui-spellbook closed the inventory but not the spellbook, and the next two scenarios
                  # could not start (mode FullScreenUi). The game's own windows the bot opens are closed by an 'always' line.
                  ('ui-inv', 'ui-inv close', (['open'],)), ('ui-spell', 'ui-spell close', (['open'],)), ('ui-vendor', 'ui-vendor close', (['open'],)),
                  ('ui-level', 'ui-level abandon', (['open'],)), ('ui-drag', 'ui-drag cancel', (['begin'],)))
# 'guard-near': putting the party next to a guard whose OnDetect starts a conversation (guard-detect, Irovetti's tent)
OPENERS = ('talk', 'dialog-open', 'start-dialog', 'play-cutscene', 'spawn-talk', 'guard-near')

# Areas that open a conversation on arrival, seen in the game: no state check is made while it is open (the joined copy
# is StoryBusy), so an expect-instep after 'goto-area' into one fails with "no state check arrived" (run 906b
# dlc-scene-capital: CapitalSquare's 'c1_after'). Part of an enter point's name, case ignored.
ARRIVAL_DIALOG = ('CapitalSquare', 'VarnholdDLC2', 'JasonTrip')   # JasonTrip: TrollLair_Exterior, Lonely Jason (PC job 2026-12-16-r15-rerun key-chest)
# Host words that skip when the host and a joined copy share one account (Session.SharedAccountWith; shared-account rule)
SHARED_ACCOUNT_WORDS = ('memory-file', 'turn-end', 'turn-check')
DIALOG_ENDERS = ('fixture-dialog-close', 'end-dialog', 'answer')

# Spell ranges in metres for 'ability-use' (Kingmaker AbilityRange: Close 30 ft, Medium 40 ft, Long 50 ft [guess from the
# game's range helper, not yet read in IL]; Hold Person is Medium in the blueprint dump, 2026-12-10). An ability not listed
# is taken at Long, the farthest ordinary spell range.
CAST_RANGE = {'holdperson': 12.2, 'c7104f7526c4c524f91474614054547e': 12.2}
CAST_RANGE_DEFAULT = 15.2

# Summon spells by guid, for [summon-lists-running] (names with 'ummon' count too): SummonMonsterISingle.
SUMMON_SPELLS = ('8fd74eddd9b6c224693d9ab241f25e84',)
# Name parts of map objects that stay usable after a use, for [repeat-pick]: the candles and braziers of candle-puzzle are
# toggles, picked on and off again on purpose.
REUSABLE_OBJECTS = ('candle', '_candle_')   # the hexagram's candles toggle (candle-puzzle)

# Which verbs print each story section word that 'expect-same <word>' reads (every use on main, 2026-12-14); a verb not listed
# answers in other words (get-flag: "story flag X = 1 here"). Add a verb here when it starts printing the word.
_KINGDOM_PRINTS = {'kingdom-full', 'kingdom-state', 'kingdom-stats'}
SECTION_SOURCES = {'flags': {'choice-print', 'flags-print', 'siding-state', 'soul-jar', 'throne-state'},
                   'quests': {'choice-print', 'fixture-state', 'quest-print'},
                   'events': {'choice-print'} | _KINGDOM_PRINTS,
                   'roster': {'choice-print'},
                   'align': {'choice-print', 'align-print', 'kingdom-full'}}

MANIFEST = os.path.join(ROOT, 'src', 'FixtureManifest.cs')
ENTRY = re.compile(r'^\s*E\("([^"]*)", "([^"]*)", (-?\d+), "([^"]*)", "([^"]*)", "([^"]*)", "((?:[^"\\]|\\.)*)"\),\s*$')
KINGDOM_VERBS = ('kingdom-day', 'kingdom-days', 'kingdom-event', 'kingdom-enter', 'kingdom-stat', 'kingdom-stats', 'kingdom-loads', 'kingdom-resolve', 'kingdom-leave',
                 'calendar-print', 'calendar-jump')   # the calendar is the kingdom's day (PC rerun 2026-12-14 dungeon-hub-rest)
# kingdom steps that change the kingdom on the host (not prints, not the screens' enter/leave): a visit with one may cost a save
KINGDOM_CHANGERS = ('kingdom-day', 'kingdom-days', 'kingdom-event', 'kingdom-resolve', 'kingdom-roll', 'kingdom-assign', 'kingdom-claim',
                    'kingdom-build', 'kingdom-finish', 'kingdom-quit', 'kingdom-capital', 'kingdom-artisan-gift', 'kingdom-buff')
# The bot's owner guard (src/Botowner.cs, tests/BotownerTest.cs keeps the two lists equal): member actions that need a
# member the copy's player controls; NOT_OWNER_FREE are exempt on the host only (cheats with no order).
MEMBER_ACTIONS = ('move', 'talk', 'cast', 'stock', 'travel', 'kill-enemy', 'down', 'revive', 'level-up', 'hurt', 'attack', 'loot-body', 'loot-chest', 'unequip')
NOT_OWNER_FREE = ('kill-enemy', 'hurt')
KINGDOM_MAKERS = ('kingdom-found', 'kingdom-setup', 'fixture-set', 'fixture-load', 'backup-load', 'load-save', 'fixture-save')

SCENE_VERBS = {'trap': {'trap-stats', 'trap-show', 'trap-fire', 'find-traps'}, 'talker': {'talk'},
               'enemy': {'kill-enemy', 'loot-body'}, 'vendor': {'vendor-stock', 'vendor-price', 'buy', 'sell-put'}}
SCENE_MAKERS = {'enemy': re.compile(r'^(spawn|crowd-spawn|crowd-waves|area-spawn|dungeon-kill|summon|map-encounter|encounter|goto-area|ability-use|attack)'),
                'vendor': re.compile(r'^(spawn|goto-area)'), 'trap': re.compile(r'^goto-area'),
                'talker': re.compile(r'^(goto-area|dialog-open|start-dialog|spawn|scene-talk)')}

def read_manifest(text=None):
    """src/FixtureManifest.cs (PR 919): tag -> {chapter, area, dlc, more}. {} when the file is not there."""
    if text is None:
        if not os.path.exists(MANIFEST): return {}
        text = open(MANIFEST, encoding='utf-8').read()
    out = {}
    for line in text.splitlines():
        m = ENTRY.match(line)
        if m: out[m.group(1)] = dict(chapter=int(m.group(3)), area=m.group(4), dlc=m.group(5), more=m.group(6), builder=m.group(2))
    return out

# Kingdom timeline entries whose event ends the game (GameOver KingdomIsDestroyed), with the chapter they belong to: (kingdom day,
# chapter, event). BlueprintKingdomEventTimeline 32138d56e3e0fa14a9471b5fee6629a9, bpdump-out2 kingdom.jsonl (read 2026-12-16).
# The chapter is guessed from the event's name (C22 = chapter 2, C31 = 3, ...); the entries' own conditions are not read.
KINGDOM_DOOM = [(278, 2, 'TrollDestroyedYourKingdom'), (486, 2, 'C22-MonstersDestroyedYourKingdom'), (487, 2, 'C22-DiseaseDestroyedYourKingdom'),
                (690, 3, 'C31-OculusDestroyedYourKingdom'), (940, 4, 'C41-BarbarianHordeDestroyedYourKingdom'), (1600, 6, 'C61-FeyDestroyedYourKingdom')]

def recipe_kingdom_day(builder, text=None):
    """The kingdom day a fixture's recipe leaves: its last 'H fixture-set kingdom-age <n>' or 'kingdom-day <n>'; None when unknown."""
    if text is None:
        if not builder: return None
        p = os.path.join(SCEN, builder + '.txt')
        if not os.path.exists(p): return None
        text = open(p, encoding='utf-8').read()
    day = None
    for m in re.finditer(r'^\s*H fixture-set kingdom-(?:age|day) (\d+)\s*$', text, re.M): day = int(m.group(1))
    return day

def by_hand_builds():
    """Fixture tags whose recipe runs on a save loaded by hand (BY_HAND in tools/fullsuite/fullsuite.py): no base fixture."""
    p = os.path.join(ROOT, 'tools', 'fullsuite', 'fullsuite.py')
    if not os.path.exists(p): return set()
    m = re.search(r'^BY_HAND\s*=\s*\{(.*)\}\s*$', open(p, encoding='utf-8').read(), re.M)
    return set(re.findall(r"'([a-z0-9-]+)'\s*:", m.group(1))) if m else set()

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
    last_hv = last_cv = None   # verb of the newest H / C step (expect-same-word)
    gold = False           # a step of this scenario gave gold before any buy
    arrival = None         # line of a 'goto-area' into an area that opens a conversation on arrival, not yet closed
    opening = None         # line of an 'H fixture-preset *StartGame*' whose opening cutscene is not yet walked (preset-opening)
    won = None             # line of a 'gameover-run Won' (the game then goes to the main menu)
    near = {}              # member word -> (line, metres) of the last 'spawn ... near <member> dist <m>'
    cast_at, cast_kept = None, False   # line of the last 'ability-use'; an 'H ability-buffs ... keep' after it
    fset = None            # line of an 'H fixture-set' not yet followed by an expect-instep
    cue_open = None        # line of an 'expect-same cue' (the scenario takes a conversation as open) with no answer/close since
    spawn_at = None        # line of the last 'H spawn enemy' not yet made immortal
    spawn_gap = None       # line of the first wait/unpause/retry after it (the party may fight and kill it there)
    immortal = False       # 'area-immortal spawned' came after the last spawn
    main_vars = set()      # pick names that are the main character (first alternative 0, no not-main)
    main_joined = None     # line of an 'H assign {main} C..' still in force
    joined_speaker = None  # line of a 'dialog-open' while the main character was a joined player's, not handed to the host
    speaker_rule = True    # 'feature dlgspeaker off' turns the rule off
    road_short = None      # line of an 'H map-ready road' without 'far' (the one road it opens can be a few seconds long)
    journey = None         # line of an 'H map-go' not yet followed by 'H map-state arrived'
    enc_off = False        # 'map-encounters off' came before (journey-encounters)
    enc_go = None          # line of an 'H map-go' made while random encounters were on
    kscreen = None         # line of an 'H kingdom-enter' not yet followed by a kingdom-leave or a load
    travel_at, protected = None, False     # line of an 'H goto-area <place>'; 'H protect all' came before (travel-unprotected)
    zwalk_in, zwalk_unpaused = None, False   # line of the last 'zone-walk <m>' (in); an 'H unpause' since (zone-walk-paused)
    walk_paused_at = None                  # line of an 'H pause' / 'H cleanup fight' with no 'H unpause' since (walk-paused)
    zspawn, zheld = None, set()            # line of the first 'H spawn enemy'; members held with 'hold' (zone-walk-fight)
    lgo_at = None                          # line of an 'H loottrig-go' with no clear-enemies/cleanup since (loot-open-fight)
    def add(line, rule, msg): f.append((name, line, rule, msg))
    pick_line = {}         # pick name -> (line, words) (caster-pick)
    caster_said = set()
    # [owners-unknown] a table scenario (it hands members to C2/C3) that picks 'owned H' with no 'H assign all H' before: the
    # owners at its start are whatever the scenario or chunk before left (PC rerun round 4 ch1-oleg-defence-4: every member was
    # already a joined player's, "no party member like '3|any' controlled by the host"). Soak cycles keep the players' owners.
    if not name.startswith(('soak-', 'fuzz-')):
        table = any(r == 'H' and w[0] == 'assign' and len(w) > 2 and re.fullmatch(r'C[23]', w[2]) for _, a, r, w in st)
        reset = False
        for line, always, role, w in st:
            if role == 'H' and w[:3] == ['assign', 'all', 'H']: reset = True
            if table and not reset and not always and role == 'H' and w[0] == 'pick' and 'owned' in w and w[w.index('owned') + 1:w.index('owned') + 2] == ['H']:
                add(line, 'owners-unknown', "'pick ... owned H' in a table scenario with no 'H assign all H' before it: the owners are whatever the one before left (PC rerun round 4 ch1-oleg-defence-4: every member was a joined player's); put 'H assign all H' first")
                break
    # [beyond-table] a line for C2/C3 in a scenario whose '# players: N' (2 without it) has no such copy: the bot answers "skip: needs
    # C2" and every later step is not run, so the scenario passes hollow (PC job 2026-12-16 hollow68: ch3-sweep, ch4-sweep). Ask for
    # the table ('# players: 4') or keep a pair version without those lines and a '-4' table port with them.
    # [shared-account] memory-file / turn-end / turn-check on a pair: the PC's copies share one Steam account and these answer
    # "skip: ... share one account" (PC job 2026-12-16 hollow68: partymemory, host-turns); a table of three gives each joined copy
    # a key of its own (Botsteam.TableKey), or '# needs: steam' runs it on two accounts.
    if not name.startswith(('soak-', 'fuzz-')):
        pm = re.search(r'^# *players: *(\d)', text, re.M)
        players = int(pm.group(1)) if pm else 2
        steam = re.search(r'^# *needs:.*\bsteam\b', text, re.M) is not None
        raw_lines = text.splitlines()
        for line, always, role, w in st:
            raw = raw_lines[line - 1].split()
            if raw[:1] == ['always']: raw = raw[1:]
            if raw[:1] == ['retry']: raw = raw[2:]
            m = re.fullmatch(r'C(\d)', raw[0]) if raw else None
            if m and int(m.group(1)) + 1 > players:
                add(line, 'beyond-table', "'%s' needs a table of %d copies, and this scenario asks for %d ('# players:'): the bot skips the line and every later step is not run, so it passes hollow (PC job 2026-12-16 ch3-sweep); say '# players: %d', or keep a pair version without it and a '-4' table port" % (' '.join(raw[:2]), int(m.group(1)) + 1, players, int(m.group(1)) + 1))
                break
        if players < 3 and not steam:
            for line, always, role, w in st:
                if role == 'H' and w[0] in SHARED_ACCOUNT_WORDS and not always:
                    add(line, 'shared-account', "'H %s' on a pair: the PC's copies share one Steam account, and this answers \"skip: ... share one account\" (PC job 2026-12-16 partymemory, host-turns passed hollow); say '# players: 3' (each joined copy of a table has a key of its own) or '# needs: steam'" % w[0])
                    break
    for line, always, role, w in st:
        v = w[0]
        rest = w[1:]
        # [journey-encounters] 'H map-go' and later 'map-state arrived' with random encounters on: the road's dice can take the
        # party into an encounter's area and it never arrives (PC rerun round 4 n-drop-map: SE_TutorialEncounter, "not on the
        # world map" for 170 s). 'H map-encounters off' before the journey (and 'always H map-encounters restore').
        if role == 'H' and v == 'map-encounters' and not always: enc_off = rest[:1] == ['off']
        if role == 'H' and v == 'map-go' and not always and not enc_off and enc_go is None: enc_go = line
        if role == 'H' and v == 'map-state' and rest[:1] == ['arrived'] and enc_go is not None and not always:
            add(enc_go, 'journey-encounters', "'H map-go' with world-map random encounters on, then 'map-state arrived' (line %d): an encounter on the road leaves the party in its area and it never arrives (PC rerun round 4 n-drop-map, SE_TutorialEncounter); put 'H map-encounters off' before the journey and 'always H map-encounters restore'" % line)
            enc_go = None
        # [caster-pick] 'ability-use {x} ...' where x was picked without 'caster': the pick can take a member who cannot cast
        # (PC rerun round 4: "Amiri cannot use HoldPerson now" in buffparams, roundsave, timed-buff-clock; a barbarian's rage
        # forbids spells). 'H pick x ... caster' passes over such members while another fits.
        if role == 'H' and v == 'pick' and rest and not always: pick_line[rest[0]] = (line, rest)
        if v == 'ability-use' and rest and not always:
            m = re.fullmatch(r'\{([A-Za-z0-9_-]+)\}', rest[0])
            if m and m.group(1) in pick_line and 'caster' not in pick_line[m.group(1)][1][1:] and m.group(1) not in caster_said:
                caster_said.add(m.group(1))
                add(pick_line[m.group(1)][0], 'caster-pick', "'pick %s' without 'caster', and line %d casts with it: the pick can take a member who cannot cast spells (PC rerun round 4 buffparams: \"Amiri cannot use HoldPerson now\"); end the pick with 'caster'" % (m.group(1), line))
        # [immortal-late] 'H spawn enemy' near the party, then a wait/unpause before 'area-immortal spawned' (or no immortal
        # at all before 'ability-buffs spawned ... expect on'): the party fights the spawned enemy in that gap and can kill it,
        # so the step that needs it alive fails with "it is dead" (nightly 2026-12-13 roundsave, savebuff: Kobold Sentinel
        # dead at hp -3). Make it immortal on the line right after the spawn, as gaze-random-pick does.
        if not always and role == 'H' and v == 'spawn' and rest[:1] == ['enemy']:
            spawn_at, spawn_gap, immortal = line, None, False
            # 'hp <n>' of 100 or more raises its hit points out of a few seconds' reach (spawn-fight, PC rerun 2026-12-14)
            if 'hp' in rest and rest.index('hp') + 1 < len(rest) and rest[rest.index('hp') + 1].isdigit() and int(rest[rest.index('hp') + 1]) >= 100: immortal = True
        elif not always and spawn_at is not None and not immortal and spawn_gap is None and v in ('wait', 'unpause'):
            spawn_gap = line
        if not always and role == 'H' and v == 'area-immortal' and rest[:1] == ['spawned'] and 'off' not in rest and spawn_at is not None:
            if spawn_gap is not None and not immortal:
                add(line, 'immortal-late', "'area-immortal spawned' comes after a wait/unpause (line %d) that follows the spawn (line %d): the party can kill the enemy in between (nightly 2026-12-13 roundsave); put it on the line right after the spawn" % (spawn_gap, spawn_at))
            immortal = True
        if not always and role == 'H' and v == 'area-immortal' and rest[:1] == ['spawned'] and 'off' in rest: immortal, spawn_at = False, None
        # [attack-unprotected] the same gap before a joined player's attack order on it: "C attack {mine} -> fail: no living enemy within 120 m"
        # (PC rerun 2026-12-14 spawn-fight). 'kill-enemy ... if-any' already passes with none left.
        # PC run 2026-12-16 hollow68 combat-check: the same with a host's spell 'ability-use <m> <a> at enemy' ("no living enemy within 60 m")
        if not always and role and v == 'ability-use' and len(rest) >= 4 and rest[2] == 'at' and rest[3] == 'enemy' and spawn_at is not None and not immortal and spawn_gap is not None:
            add(line, 'attack-unprotected', "'ability-use ... at %s' on an enemy spawned at line %d after a wait/unpause, never protected: the party can kill it first (PC run 2026-12-16 combat-check); add 'hp 300' to the spawn or 'H area-immortal spawned damage' right after it" % (rest[3], spawn_at))
            spawn_at = None
        if not always and role == 'C' and v == 'attack' and spawn_at is not None and not immortal and spawn_gap is not None:
            add(line, 'attack-unprotected', "'C attack' on an enemy spawned at line %d after a wait/unpause, never protected: the party can kill it first (PC rerun 2026-12-14 spawn-fight); add 'hp 300' to the spawn or 'H area-immortal spawned damage' right after it" % spawn_at)
            spawn_at = None
        if not always and role and v == 'ability-buffs' and rest[:1] == ['spawned'] and 'on' in rest and spawn_at is not None and not immortal and spawn_gap is not None:
            add(line, 'immortal-late', "'ability-buffs spawned ... expect on' on an enemy spawned at line %d and never made immortal: the party can kill it first (nightly 2026-12-13 savebuff); add 'H area-immortal spawned' right after the spawn" % spawn_at)
            spawn_at = None
        # [cast-walk] 'ability-use <m> <ability> at spawned|enemy' when the target was spawned near <m> farther than the
        # ability reaches: the caster walks first, and a fight that starts on the way drops the cast (the party AI gives the
        # caster an attack instead). q930002 roundsave: Hold Person (Medium, ~12 m) at a kobold 24 m away never landed.
        if role and v == 'spawn' and 'near' in rest and 'dist' in rest:
            i, j = rest.index('near'), rest.index('dist')
            try:
                if i + 1 < len(rest) and j + 1 < len(rest): near[rest[i + 1]] = (line, float(rest[j + 1]))
            except ValueError: pass
        if role and v == 'ability-use' and len(rest) >= 4 and rest[2] == 'at' and rest[3] in ('spawned', 'enemy') and rest[0] in near and not always:
            reach = CAST_RANGE.get(rest[1].lower(), CAST_RANGE_DEFAULT)
            sl, d = near[rest[0]]
            if d > reach:
                add(line, 'cast-walk', "'ability-use %s %s' at a unit spawned %g m away (line %d), beyond its reach (~%g m): the caster walks first and a fight that starts on the way drops the cast (q930002 roundsave); spawn it closer" % (rest[0], rest[1], d, sl, reach))
        # [cast-short] a cast condition waited on for rounds ('roundsave-state expect left') without 'H ability-buffs ... keep':
        # an ability given by 'ability-add' casts at caster level 1, so a rounds-per-level buff (Hold Person) ends after one
        # round on the host and MatchBuffs takes it from the joined copies before a round passes there (PC rerun 2026-12-15 roundsave)
        if role and v == 'ability-use' and not always: cast_at, cast_kept = line, False
        if role == 'H' and v == 'ability-buffs' and 'keep' in rest and not always: cast_kept = True
        if role and v == 'roundsave-state' and rest[:2] == ['expect', 'left'] and cast_at is not None and not cast_kept and not always:
            add(line, 'cast-short', "'roundsave-state expect left' waits for rounds of the condition cast at line %d, never kept: a cast at caster level 1 lasts one round (PC rerun 2026-12-15 roundsave); add 'keep' to the host's 'ability-buffs ... expect on'" % cast_at)
            cast_at = None
        # [healthtrig-unfixtured] 'healthtrig-hit' needs an area whose BlueprintArea has a UnitHealthTrigger and a living unit of
        # its blueprint; with no '# fixture:' the scenario runs in the chunk's default save, which has none (PC run 2026-12-16
        # hollow68: healthtrig and boss-phase skipped "this area has no health trigger with a living owner listening")
        if role == 'H' and v == 'healthtrig-hit' and not always and not fixture_tags(text):
            add(line, 'healthtrig-unfixtured', "'H healthtrig-hit' in a scenario with no '# fixture:' line: the default save's area has no health trigger (PC run 2026-12-16 hollow68 healthtrig, boss-phase); name a fixture in an area with one (ch3-soul-jars: VordakaiTombLevel2) and spawn the trigger's unit")
        # [zone-unfixtured] 'zone-pick' with no '# fixture:': the default save's area (Jamandi's throne room) has only script zones
        # that start inactive, so the pick skips (PC run 2026-12-16 hollow68 zone-fight, zone-edge)
        if role == 'H' and v == 'zone-pick' and not always and not fixture_tags(text):
            add(line, 'zone-unfixtured', "'H zone-pick' in a scenario with no '# fixture:' line: the default save has no active quiet script zone (PC run 2026-12-16 zone-fight); name a fixture with one (varnhold-lot-road)")
        # [travel-unprotected] a member's walk (keychest open, walkup go, loottrig-open, zone-walk) after 'H goto-area <place>' with no
        # 'H protect all' before it: the area's own enemies (roaming, or beyond clear-enemies' radius) can wipe the party during the
        # walk, the game goes to mode GameOver and nothing opens (PC job 2026-12-16-r16-rerun key-chest: TrollLair_Exterior's trolls,
        # "game mode GameOver" at the cleanup after "chest still locked" for 30 s)
        if role == 'H' and not always and v == 'protect' and rest[:1] == ['all'] and rest[-1:] != ['off']: protected = True
        if role == 'H' and not always and v == 'goto-area' and rest and rest[0] not in ('home', 'list'): travel_at = line
        if role and not always and travel_at is not None and not protected and (v in ('loottrig-open', 'zone-walk') or (v == 'keychest' and rest[:1] == ['open']) or (v == 'walkup' and rest[:1] == ['go'])):
            add(line, 'travel-unprotected', "'%s' after 'H goto-area' (line %d) with no 'H protect all' before it: the area's enemies can wipe the party during the walk and the game goes to mode GameOver (PC job 2026-12-16-r16-rerun key-chest); put 'H protect all' before the trip and 'always H protect all off'" % (' '.join(w[:2]), travel_at))
            travel_at = None
        # [walk-paused] a step that makes a member walk (loottrig-open, zone-walk, keychest open, walkup go) after 'H pause' or 'H cleanup
        # fight' (which pauses again when the game was paused: a fight's auto-pause) with no 'H unpause' between: nobody moves, and
        # the step after the walk fails (PC job 2026-12-16-r15-rerun loot-trigger-p2: "loottrig-close -> no loot window is open
        # here" after the first chest's fight, its cleanup and the trip to the second chest)
        if role == 'H' and not always and (v == 'pause' or (v == 'cleanup' and rest[:1] == ['fight'])): walk_paused_at = line
        if role == 'H' and v == 'unpause' and not always: walk_paused_at = None
        # [loot-open-fight] 'loottrig-open <m> close' after 'H loottrig-go' with no 'H clear-enemies' / 'H cleanup' between: the party
        # stands 3 m from the container, and hostiles there start a fight before the window opens, so the close list's own fight is not
        # what the step sees (PC job 2026-12-16-r16-rerun loot-trigger-p2: 11 units into combat before the open, then "no loot window")
        if role == 'H' and not always and v == 'loottrig-go': lgo_at = line
        if role == 'H' and not always and v in ('clear-enemies', 'cleanup', 'kill-enemy'): lgo_at = None
        if role and not always and lgo_at is not None and v == 'loottrig-open' and 'close' in rest:
            add(line, 'loot-open-fight', "'loottrig-open ... close' after 'H loottrig-go' (line %d) with no 'H clear-enemies' or 'H cleanup' between: hostiles near the container start a fight before the window opens (PC job 2026-12-16-r16-rerun loot-trigger-p2); put 'H clear-enemies 40' and 'retry 60 H cleanup fight' and 'H unpause' before it" % lgo_at)
            lgo_at = None
        if role and not always and walk_paused_at is not None and (v in ('loottrig-open', 'zone-walk') or (v == 'keychest' and rest[:1] == ['open']) or (v == 'walkup' and rest[:1] == ['go'])):
            add(line, 'walk-paused', "'%s' after line %d ('H pause' or 'H cleanup fight', which leaves a paused game paused) with no 'H unpause' between: the member does not move while the game is paused (PC job 2026-12-16-r15-rerun loot-trigger-p2); put 'H unpause' before it" % (' '.join(w[:2]), walk_paused_at))
            walk_paused_at = None
        # [zone-walk-paused] 'zone-walk <m> back' with no 'H unpause' since the walk in: an auto-pause during the walk in keeps the
        # walk back from moving, and 'zone-inside ... no' fails for its whole window (PC job 2026-12-16-r15-rerun zone-edge: Linzi
        # 14.4 m from her start, never moved; the next scenario's unpause let her out)
        # [zone-walk-fight] 'zone-walk <m>' (the walk in) after an 'H spawn enemy' with no '<role> hold <m>' before it: in the fight
        # the member goes for the enemies on its own and can stand in (or leave) the zone before the bot's walk (same job, zone-fight)
        if role == 'H' and v == 'unpause' and not always: zwalk_unpaused = True
        if role == 'H' and v == 'spawn' and rest[:1] == ['enemy'] and not always and zspawn is None: zspawn = line
        if role and v == 'hold' and rest and not always: zheld.add(rest[0])
        if role and v == 'zone-walk' and rest and not always:
            if rest[1:2] == ['back']:
                if zwalk_in is not None and not zwalk_unpaused:
                    add(line, 'zone-walk-paused', "'zone-walk %s back' with no 'H unpause' since the walk in (line %d): an auto-pause during the walk in keeps the walk back from moving (PC job 2026-12-16-r15-rerun zone-edge); put 'H unpause' right before it" % (rest[0], zwalk_in))
            else:
                zwalk_in, zwalk_unpaused = line, False
                if zspawn is not None and rest[0] not in zheld:
                    add(line, 'zone-walk-fight', "'zone-walk %s' after 'H spawn enemy' (line %d) with no 'hold %s' before it: in the fight the member walks on its own and can stand in the zone before the walk (PC job 2026-12-16-r15-rerun zone-fight); put '<role> hold %s' before the spawn and 'always <role> stop %s'" % (rest[0], zspawn, rest[0], rest[0], rest[0]))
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
        if role and v in ('answer', 'dlgspeaker') and not always and dialog is None and 'if-open' not in rest and 'until-closed' not in rest and 'until-quiet' not in rest:
            add(line, 'dialog-order', "'%s %s' with no talk/dialog-open before it in this scenario (use 'if-open', or open one first)" % (role, v))
        if role and v == 'dialog-state' and rest[:1] == ['open'] and dialog is None and not always:
            add(line, 'dialog-order', "'dialog-state open' with no talk/dialog-open before it in this scenario")
        if role and v in OPENERS and not always:
            dialog = line
            if v != 'play-cutscene': strict = line
        if role and v == 'answer' and ('until-closed' in rest or 'until-quiet' in rest): dialog = strict = None
        # [preset-opening] a new game from one of the game's StartGame presets plays the opening cutscene, which holds the
        # controls and opens one conversation after another; a fixture-save before 'answer <pick> until-quiet' meets "cutscene
        # mode True, dialog mode True" (PC fixtures job 2026-12-17-fixtures-r18 build-prologue-start; fixture-dialog-close
        # ends one conversation only and the cutscene opens the next)
        if role == 'H' and v == 'fixture-preset' and not always and rest and 'StartGame' in rest[0]: opening = line
        if role == 'H' and v == 'answer' and 'until-quiet' in rest: opening = None
        if role == 'H' and v == 'fixture-save' and not always and opening is not None:
            add(line, 'preset-opening', "fixture-save after 'fixture-preset %s' (line %d) with no 'retry 420 H answer fresh until-quiet' between: the new game's opening cutscene holds the game in conversations and no save is allowed (PC fixtures-r18 build-prologue-start)" % (next(w[1] for l, a, r, w in st if l == opening), opening))
            opening = None
        if role == 'H' and v in ('end-dialog', 'fixture-dialog-close'): dialog = strict = None
        # [arrival-dialog] goto-area into an area that opens a conversation on arrival, then expect-instep with no close between
        if role == 'H' and v == 'goto-area' and not always and rest and rest[0] != 'list' and any(a.lower() in rest[0].lower() for a in ARRIVAL_DIALOG):
            arrival = line
        if role == 'H' and v in DIALOG_ENDERS: arrival = None
        if not role and v == 'expect-instep' and not always and arrival is not None:
            add(line, 'arrival-dialog', "expect-instep after 'goto-area' (line %d) into an area that opens a conversation on arrival, with no 'H fixture-dialog-close' between: no state check is made while it is open (run 906b dlc-scene-capital)" % arrival)
            arrival = None
        # [instep-in-dialog] 'expect-instep' right after an 'expect-same cue' with no answer, close or wait-for-close between: the
        # scenario itself takes the conversation as open there, and the host sends no state check while a conversation or cutscene is
        # open on its copy (Session digest tick: InGame && !StoryBusy), so the step can only fail (PC rerun round 3, 2026-12-14
        # ch1-thornford-akiros: "expect-instep 30 -> differs (no state check arrived) [a conversation or cutscene is open on the host
        # ...]"). Compare after the conversation ends instead.
        if not role and v == 'expect-same' and rest[:1] == ['cue'] and not always: cue_open = line
        if role and (v in DIALOG_ENDERS or v in OPENERS or v.startswith('book-') and v not in ('book-state',) or v in ('goto-area', 'backup-load', 'fixture-load', 'load-save')): cue_open = None
        if not role and v == 'expect-instep' and not always and cue_open is not None:
            add(line, 'instep-in-dialog', "expect-instep after 'expect-same cue' (line %d) with no answer or 'H end-dialog' between: the conversation is open, and the host sends no state check until it ends (PC rerun 2026-12-14 ch1-thornford-akiros); compare after it ends" % cue_open)
            cue_open = None
        # [short-journey] a joined copy leaves or drops during a world-map journey made on the road 'map-ready road' opened
        # without 'far': that road can be one waypoint, a few seconds of travel, so the journey is over before the copy is
        # back, and every joined copy loads the host's arrival save (PC rerun 2026-12-14 n-drop-map: journey 4 s, C2's
        # "rejoinhold-expect noload" met that load). 'map-ready road far' opens a road up to 3 roads away (ch2-map-travel).
        if not always and role == 'H' and v == 'map-ready' and rest[:1] == ['road']: road_short = None if 'far' in rest else line
        if not always and role == 'H' and v == 'map-go': journey = line
        if role == 'H' and v == 'map-state' and rest[:1] == ['arrived']: journey = None
        if not always and role == 'C' and v in ('rejoin', 'soak-drop', 'leave') and journey is not None and road_short is not None:
            add(line, 'short-journey', "'%s' during the journey of 'map-go' (line %d) on the road 'map-ready road' opened without 'far' (line %d): it may end before the copy is back, and the arrival save loads everywhere (PC rerun 2026-12-14 n-drop-map); use 'map-ready road far'" % (v, journey, road_short))
            road_short = None
        # [save-in-kingdom] a save while the host is in the kingdom screens: game mode Kingdom is not a quiet moment for the mod's saves
        # (GameBridge.QuietMoment: Default, Pause, or the world map standing still), although the game's own IsSaveAllowed says yes
        # (PC rerun round 3, 2026-12-14 kingdom-finish: "H backup-save prefinish -> the game cannot be saved now ... game mode Kingdom").
        # Leave the screens first ('H kingdom-leave', wait for the return) and enter them again after the save.
        if not always and role == 'H' and v == 'kingdom-enter': kscreen = line
        if role == 'H' and (v == 'kingdom-leave' or v in ('backup-load', 'fixture-load', 'load-save', 'load-latest')): kscreen = None
        if not always and role == 'H' and v in ('backup-save', 'fixture-save', 'own-save') and kscreen is not None:
            add(line, 'save-in-kingdom', "'H %s' while the host is in the kingdom screens ('kingdom-enter' at line %d, no 'kingdom-leave' since): mode Kingdom is no quiet moment and the save is refused (PC rerun 2026-12-14 kingdom-finish); leave the screens first" % (v, kscreen))
            kscreen = None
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
        # nightly 2026-12-13 vendor-buyback: 'C buyback' with the party at 2 gold after the scenario 'vendor' had spent it
        if role and v in ('buy', 'buyback') and not always and not gold:
            add(line, 'buy-no-gold', "'%s %s' with no 'H reward gold <n>' before it in this scenario (a fixture may hold no gold; run 906b spawn-vendor, nightly 2026-12-13 vendor-buyback)" % (role, v))
        # [fixture-set-unsynced] 'H fixture-set' edits the host's game only; joined copies get flags, quests, chapter and kingdom
        # day only through the state check (a repair or the host's save), so a comparison before an 'expect-instep' meets the
        # old value there (nightly 2026-12-14 ch6-house-mirrors: "expect-same quests -> host '5:be4e18e7', client '0:-'" 6 s after
        # 'fixture-set objective ... give'). The scenarios that pass do 'wait 10' + 'expect-instep 90' first.
        if role == 'H' and v == 'fixture-set' and not always: fset = line
        if not role and v == 'expect-instep': fset = None
        if not role and v == 'expect-same' and fset is not None and not always:
            add(line, 'fixture-set-unsynced', "'expect-same' after 'H fixture-set' (line %d) with no 'expect-instep' between: the edit is the host's alone until a state check brings it to the joined copies (nightly 2026-12-14 ch6-house-mirrors); put 'wait 10' and 'expect-instep 90' after it" % fset)
            fset = None
        # [answer-suggestion] dialog-open makes the main character the initiator; when a joined player controls it, that player
        # picks the answers (switch dlgspeaker) and every 'H answer' only suggests (rerun 2026-12-14: ch7-word-battle,
        # ch7-prize-choice, ch7-storyteller, ch1-end-chapter-switch "still open at cue ..."). Hand it over first.
        if not always and role == 'H' and v == 'pick' and len(rest) >= 2 and rest[1].split('|')[0] == '0' and 'not-main' not in rest: main_vars.add(rest[0])
        if not always and role == 'H' and v == 'assign' and len(rest) >= 2 and rest[0].strip('{}') in main_vars:
            main_joined = line if re.match(r'^C\d?$|^\{client\}$', rest[1]) else None
        if not always and role == 'H' and v == 'feature' and rest[:2] == ['dlgspeaker', 'off']: speaker_rule = False
        if not always and role == 'H' and v == 'feature' and rest[:2] == ['dlgspeaker', 'on']: speaker_rule = True
        if not always and role == 'H' and v == 'dialog-open': joined_speaker = line if (main_joined and speaker_rule) else None
        if role == 'H' and v == 'dlgspeaker' and rest[:1] == ['hand']: joined_speaker = None
        if role == 'H' and v in ('end-dialog', 'fixture-dialog-close'): joined_speaker = None
        if not always and role == 'H' and v == 'answer' and joined_speaker is not None:
            add(line, 'answer-suggestion', "'H answer' in a conversation opened by dialog-open (line %d) while the main character is a joined player's (line %d): that player picks the answers (dlgspeaker) and the host's answer only suggests (rerun 2026-12-14 ch7-prize-choice); put 'H dlgspeaker hand host' after the open" % (joined_speaker, main_joined))
            joined_speaker = None
        # [expect-same-side] compares a host and a client answer: both must have been asked
        if role == 'H' and v not in ('assign',): last_h = True
        if role == 'C': last_c = True
        # [expect-same-word] 'expect-same flags|quests|events|roster|align' reads that word in the newest H and C answers; only
        # the verbs in SECTION_SOURCES print it. PC rerun round 4 ch6-house-mirrors (after PR 1027): 'expect-same flags' right
        # after 'get-flag' ("story flag MirrorOrder = 1 here") failed with "host '(no 'flags')', client '(no 'flags')'".
        if role == 'H' and v not in ('assign',): last_hv = v
        if role == 'C': last_cv = v
        if not role and v == 'expect-same' and rest and rest[0] in SECTION_SOURCES and not always:
            bad = [x for x in (last_hv, last_cv) if x and x not in SECTION_SOURCES[rest[0]]]
            if bad:
                add(line, 'expect-same-word', "'expect-same %s' after '%s', whose answer has no word '%s' (it is printed by %s): the step can only fail with \"(no '%s')\" (PC rerun round 4 ch6-house-mirrors); add the printing step for both sides first" % (rest[0], bad[0], rest[0], ', '.join(sorted(SECTION_SOURCES[rest[0]])), rest[0]))
        if not role and v == 'expect-same' and not (last_h and last_c):
            add(line, 'expect-same-side', "'expect-same' with no %s step before it in this scenario" % ('H' if not last_h else 'C'))
    # [option-not-restored] an option a scenario sets stays set in the copy's settings file for good (q886: turn-based combat
    # left on made every later fight turn-based): each verb in OPTION_CLOSERS needs its 'always <same role> <closer>' in the file.
    # (tests/BotTest.cs holds the same table for the C# suite; settings-guard resets what still slips through, per scenario.)
    for role in ('H', 'C'):
        for verb, closer, only in OPTION_CLOSERS:
            sets = [l for l, a, r, w in st if r == role and w[0] == verb and not a and (only is None or w[1:2] in only) and w[1:2] != ['restore']
                    and not (verb == 'protect' and (w[-1] == 'off' or name.startswith('field-')))]
            back = [l for l, a, r, w in st if r == role and a and ' '.join(w).startswith(closer)]
            if sets and not back:
                add(sets[0], 'option-not-restored', "'%s %s' with no 'always %s %s': the option stays changed in this copy for every later scenario" % (role, verb, role, closer))
    # [goto-after-fight] a second 'H goto-area <place>' after a step that starts a fight (a container's own lists: loottrig-go/
    # loottrig-open/take-all/loottrig-close; an attack; an enemy spawn) with no 'H cleanup fight' / 'H clear-enemies' / 'H kill-enemy'
    # between: the game refuses travel in combat (PC job 2026-12-16-hollow-rerun loot-trigger-p2: "goto-area BigNarlmarches_EnterPoint
    # -> fail: the party is in combat", after the first chest's take list started a fight).
    FIGHT_STARTERS = ('loottrig-go', 'loottrig-open', 'loottrig-close', 'take-all', 'attack')
    fought = None
    for line, always, role, w in st:
        if always: continue
        v = w[0]
        if v in FIGHT_STARTERS or (role == 'H' and v == 'spawn' and 'enemy' in w[1:] and 'neutral' not in w[1:]): fought = fought or line
        if role == 'H' and v in ('clear-enemies', 'kill-enemy', 'cleanup'): fought = None   # 'cleanup' kills spawns and enemies in combat, with or without 'fight'
        if role == 'H' and v == 'goto-area' and len(w) > 1 and w[1] not in ('list',) and fought is not None:
            add(line, 'goto-after-fight', "'H goto-area %s' after line %d, which can start a fight, with no 'H cleanup fight' / 'H clear-enemies' between: the game refuses travel in combat (PC job 2026-12-16 loot-trigger-p2)" % (w[1], fought))
            fought = None
    # [home-without-trip] 'H goto-area home' with no trip of this scenario before it (a 'goto-area <enter point>'): the bot
    # answers "skip: no trip was made from here" and the rest of the scenario is skipped (PC fixture job 2026-12-15
    # twins-taldor-leave on the preset-made fixture wildcards-taldor). Leave the area by name instead.
    tripped = False
    for line, always, role, w in st:
        if role == 'H' and w[0] == 'goto-area' and len(w) > 1:
            if w[1] == 'home' and not tripped and not always:
                add(line, 'home-without-trip', "'H goto-area home' with no 'H goto-area <enter point>' before it in this scenario: there is no trip to go back from, so it skips; name the area to go to")
                break
            if w[1] not in ('home', 'list'): tripped = True
        if role == 'H' and w[0] == 'need' and w[1:2] == ['trip']: tripped = True   # field-home: a trip of an earlier scenario, checked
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
    # [build-chapter-base] a build recipe whose base fixture (its '# fixture:' header, else ch1-olegs, the early save the runner
    # loads, as tools/fullsuite build_base) is at another chapter than the fixture it saves, with no step that changes the
    # chapter (fixture-set chapter, a new game from a preset, a load): fixture-save refuses it (PC fixture job 2026-12-15
    # build-prologue-hall: "should be chapter 0 ... but chapter 11", built from ch1-olegs).
    if name.startswith('build-') and manifest:
        saved = sorted({w[1] for line, always, role, w in st if role == 'H' and w[0] == 'fixture-save' and len(w) > 1})
        base = tags[0] if tags else 'ch1-olegs'
        moves = any(role == 'H' and not always and ((w[0] == 'fixture-set' and 'chapter' in w) or w[0] in ('fixture-preset', 'fixture-load', 'load-save', 'backup-load'))
                    for line, always, role, w in st)
        for t in [x for x in saved if x not in by_hand_builds()]:
            want, have = manifest.get(t, {}).get('chapter', -1), manifest.get(base, {}).get('chapter', -1)
            if want >= 0 and have >= 0 and want != have and not moves:
                line = next(l for l, a, r, w in st if r == 'H' and w[0] == 'fixture-save' and w[1:2] == [t])
                add(line, 'build-chapter-base', "saves %s (manifest chapter %d) from base fixture %s (chapter %d) and no step changes the chapter: name the right base with '# fixture: <tag>' or add 'H fixture-set chapter N'" % (t, want, base, have))
    # [scene-object-unguarded] a verb that needs a scene object (a trap, a merchant, a talker, an enemy body) with nothing that
    # makes it exist or checks it first ('H need <trap|talker|...>', a '# needs:' header, a spawn, a goto-area, a conversation):
    # on a fixture without that object the bot answers skip/fail and the pass is hollow or the run fails by the save, not the
    # mod (nightly 2026-12-09: fight/vendor/traps found nothing in range; owner 2026-12-14, "prevent test setup failures").
    needs_hdr = ' '.join(l.lower() for l in text.splitlines() if l.lower().startswith('# needs:'))
    guarded = set(); flagged = set()
    for line, always, role, w in st:
        if always: continue
        if w[0] == 'need' and w[1:2]: guarded.add(w[1])
        if w[0] == 'find-traps' and w[1:2] == ['go']: guarded.add('trap')   # skips when the area has no armed trap
        for kind, rx in SCENE_MAKERS.items():
            if rx.match(w[0]): guarded.add(kind)
        for kind, verbs in SCENE_VERBS.items():
            if w[0] in verbs and kind not in guarded and kind not in needs_hdr and kind not in flagged:
                flagged.add(kind)
                add(line, 'scene-object-unguarded', "'%s' needs a %s in range, and nothing before it makes one exist or checks for one: add 'H need %s' (SKIP), a '# needs: %s' header, or spawn one (the fixture may stand where there is none)" % (w[0], kind, kind, kind))
    # [immortal-immune] a spell cast at, or a buff expected on, a unit under the plain 'area-immortal' (the game's cheat buff:
    # immune to Poison, Paralysis and Death buffs and to the Paralyzed condition, src/Immortalpick.cs): Hold Person and
    # Phantasmal Killer never land (PC rerun 2026-12-14 buffparams: "0 buff(s) from HoldPerson" at DC 60, kobold alive).
    # 'area-immortal <unit> damage' only stops damage.
    cheat = {}
    for line, always, role, w in st:
        if always or role != 'H' and w[0] != 'ability-buffs' and w[0] != 'ability-use': continue
        if role == 'H' and w[0] == 'area-immortal' and len(w) > 1:
            if 'off' in w: cheat.pop(w[1], None)
            elif 'damage' in w: cheat.pop(w[1], None)
            else: cheat[w[1]] = line
            continue
        if role == 'H' and w[0] == 'spawn' and w[1:2] == ['enemy']: cheat.pop('spawned', None)
        target = None
        if w[0] == 'ability-use' and len(w) > 4 and w[3] == 'at': target = 'spawned' if w[4] in ('spawned', 'enemy') else w[4]
        if w[0] == 'ability-buffs' and len(w) > 1 and 'on' in w[2:]: target = w[1]
        if target in cheat:
            add(line, 'immortal-immune', "'%s' at %s while 'H area-immortal %s' (line %d) holds: the cheat buff is immune to Poison, Paralysis and Death (Hold Person, Phantasmal Killer never land; PC rerun 2026-12-14 buffparams); use 'H area-immortal %s damage'" % (w[0], target, target, cheat[target], target))
            cheat.pop(target, None)
    # [revive-unchecked] 'revive <m>' after 'down <m> final|dead' with no 'life <m> expect Dead' between: out of combat or while
    # paused the kill may not have taken yet (UnitLifeController does not tick in Pause; a non-final death is undone at once),
    # so revive answers "not down" (nightly 2026-12-13 key-companion-death; raise-after-death had it in the run of 2026-12-08)
    downed = {}
    for line, always, role, w in st:
        if always: continue
        if role == 'H' and w[0] == 'down' and len(w) > 2 and w[2] in ('final', 'dead'): downed[w[1]] = line
        if role and w[0] == 'life' and len(w) > 3 and w[2] == 'expect' and w[3].lower() == 'dead': downed.pop(w[1], None)
        if role == 'H' and w[0] == 'revive' and len(w) > 1 and w[1] in downed:
            add(line, 'revive-unchecked', "'revive %s' after 'down %s' (line %d) with no 'retry 20 H life %s expect Dead' between: the kill may not have taken (paused, or undone out of combat) and revive answers 'not down' (nightly 2026-12-13 key-companion-death)" % (w[1], w[1], downed[w[1]], w[1]))
            downed.pop(w[1], None)
    # [always-revive-after-revive] 'always H revive <m>' after the scenario's own 'H revive <m>': when the scenario passed, the
    # member already stands and the cleanup line answers "fail: ... is not down", which fails a run whose steps all passed
    # (PC rerun 2026-12-14 key-companion-death, step tag :23 = the always line). 'H cleanup' stands up every member the bot
    # downed (GameBridge.Botcleanup.cs), so the always line is not needed.
    revived = {}
    for line, always, role, w in st:
        if role == 'H' and w[0] == 'revive' and len(w) > 1:
            if not always: revived[w[1]] = line
            elif w[1] in revived:
                add(line, 'always-revive-after-revive', "'always H revive %s' after 'H revive %s' (line %d): once the scenario's revive took, this cleanup answers 'not down' and fails a passing run; 'always H cleanup' stands up the members the bot downed (PC rerun 2026-12-14 key-companion-death)" % (w[1], w[1], revived[w[1]]))
    # [ids-no-summon] 'ids-expect-same N' counts only HOST SUMMONS made on the joined copy (the bot's spawn and summon spells),
    # not encounter units or story units (run 906b: ch1-thylacine-fork, ch1-stag-lord-wine paired 0): a spawn must come first
    spawned = False
    for line, always, role, w in st:
        if role == 'H' and (w[0].startswith('spawn') or w[0] == 'crowd-spawn' or 'summon' in w[0] or (w[0] == 'ability-use' and any('ummon' in x for x in w))): spawned = True
        if w[0] == 'ids-mark': spawned = False
        if w[0] == 'ids-expect-same' and not always and not spawned and w[1:2] != ['0']:
            add(line, 'ids-no-summon', "'ids-expect-same' with no host spawn/summon before it: it counts host summons only (encounter and story units are never counted; run 906b). Compare 'mid-state' with 'expect-same hostile' instead")
            break
    # [mid-state-running] 'expect-same n|fpi|fp' over 'mid-state' looks taken while a fight runs (an 'unpause' or an attack
    # order since the last 'H pause'): the host looks first and each joined copy a moment later, so a unit that dies (or is hit)
    # between the looks differs without any sync fault. Run qda2e6b4d1001 (2026-12-13) ch5-bard-defection-4: three joined
    # players' attack orders, then "expect-same n -> host '7', C1 '6'". Pause first (boss-phase, crowd-allies and npc-brawl do).
    fight = False; running = None; looked = False
    for line, always, role, w in st:
        v = w[0]
        if role == 'H' and v in ('spawn', 'spawn-first', 'crowd-spawn', 'crowd-waves') and 'neutral' not in w: fight = True
        if role == 'H' and v == 'pause': running = None
        if role and v in ('unpause', 'attack') and not always: running = line
        if role and v == 'mid-state': looked = True
        # crowd-count looks race the same way (PC rerun 2026-12-14 ch1-oleg-defence-4: "expect-same living 1 -> host '8', C1 '7'"
        # on all three joined copies, 10 s into a running fight)
        if role and v == 'crowd-count' and not w[1:2]: looked = True
        if not role and v == 'expect-same' and w[1:2] and w[1] in ('living', 'hurt', 'dead') and looked and fight and running is not None and not always:
            add(line, 'crowd-count-running', "'expect-same %s' compares crowd-count looks taken in a running fight (line %d unpaused it or ordered an attack; no 'H pause' since): a death between the host's look and a joined copy's differs by timing alone. Put 'H pause' and 'wait 3' before the 'H crowd-count' (PC rerun 2026-12-14 ch1-oleg-defence-4)" % (w[1], running))
        if not role and v == 'expect-same' and w[1:2] and w[1] in ('n', 'fpi', 'fp') and looked and fight and running is not None and not always:
            add(line, 'mid-state-running', "'expect-same %s' compares mid-state looks taken in a running fight (line %d unpaused it or ordered an attack; no 'H pause' since): a death or hit between the host's look and a joined copy's differs by timing alone. Put 'H pause' and a short wait before the 'H mid-state' (run qda2e6b4d1001 ch5-bard-defection-4)" % (w[1], running))
    # [summon-lists-running] 'expect-same lists' over 'summon-lists' looks taken while the game runs (an 'unpause' since the last
    # 'H pause') after a game summon spell ('ability-use' of a Summon Monster): the game's lists hold every summon, and such a
    # summon lasts one round per caster level, so one ending between the host's look and a joined copy's differs by timing
    # alone. PC rerun 2026-12-15 (q94663c491005) n-summon: "expect-same lists 1 -> host 'ctl8-all8', C1 'ctl7-all7'" about 20 s
    # after the first dog. Pause first, and compare a dog's own entry ('expect-same summon 1') once an earlier one may have ended.
    running = None; summoned = False; looked = False
    for line, always, role, w in st:
        v = w[0]
        if role == 'H' and v == 'pause': running = None
        if role and v == 'unpause' and not always: running = line
        if role and v == 'ability-use' and any('ummon' in x.lower() or x.lower() in SUMMON_SPELLS for x in w[1:]): summoned = True
        if role and v == 'summon-lists': looked = True
        if not role and v == 'expect-same' and w[1:2] == ['lists'] and looked and summoned and running is not None and not always:
            add(line, 'summon-lists-running', "'expect-same lists' compares summon-lists looks taken while the game runs (line %d unpaused it; no 'H pause' since) after a summon spell: a timed summon ending between the host's look and a joined copy's differs by timing alone. Put 'H pause' and 'wait 3' before the 'H summon-lists' (PC rerun 2026-12-15 n-summon)" % running)
    # [print-skip-hollows] a print that answers "skip:" when nothing came ('cutscene-last' without 'need') with comparisons after
    # it: its skip skips the rest of the scenario and the pass is hollow (PC fixture job 2026-12-15 hour-of-rage-late and -4:
    # 17 steps skipped after "no foreground cutscene started"). Use 'cutscene-last need [name]', or put the print last.
    for i, (line, always, role, w) in enumerate(st):
        if not always and w[0] == 'cutscene-last' and 'need' not in w[1:2] and any(x[3][0].startswith('expect') for x in st[i + 1:] if not x[1]):
            add(line, 'print-skip-hollows', "'%s cutscene-last' skips when no cutscene came, and so does the rest of the scenario (a hollow pass): write 'cutscene-last need [name]' or move it after the comparisons" % role)
            break
    # [kill-pool-unguarded] 'H kill-pool' answers "skip:" when no named pool has a living member, and the skip skips the rest of
    # the scenario: a hollow pass (PC fixture job 2026-12-15 build-fixtures3 hour-of-rage-late and -4: "no living member in the
    # pools named; killed 0 (BarbarianGateDefenders 0)", 27 steps skipped). Before it, one of its pools must be filled
    # ('H pool-summon <pool> ...') or checked ('H pool-state <pool>' and an 'expect-min members 1 H' after it), so an empty pool
    # FAILs as a set-up fault instead.
    filled = set(); checked = None
    for line, always, role, w in st:
        v = w[0]
        if role == 'H' and v == 'pool-summon' and len(w) > 1: filled.add(w[1])
        if role == 'H' and v == 'pool-state' and len(w) > 1: checked = w[1]
        if not role and v == 'expect-min' and w[1:2] == ['members'] and checked: filled.add(checked); checked = None
        if role == 'H' and v == 'kill-pool' and len(w) > 1 and not always:
            pools = [p for p in w[1].split('|') if p]
            if not any(p in filled for p in pools):
                add(line, 'kill-pool-unguarded', "'H kill-pool %s' skips (and so does the rest of the scenario) when its pools have no living member: fill one first ('H pool-summon <pool> neutral 1') or check it ('H pool-state <pool>' then 'expect-min members 1 H') (PC fixture job 2026-12-15 hour-of-rage-late)" % w[1])
    # [pool-trigger-unemptied] a story check after 'H kill-pool <pool>' ('cutscene-last ... need', 'expect-min =' on a get-flag)
    # with no 'pool-state <pool> expect 0' between: a "pool reaches 0" trigger (SummonPoolTrigger Count 0 [IL]) runs only when
    # the pool is empty, and hidden or kept-dead members stay in it. PC job 2026-12-16-rerun-round9 hour-of-rage-late(-4):
    # the flag and the cutscene never came and nothing said whether the pool had reached 0 (src/Poolcount.cs).
    killed = None; emptied = False
    for line, always, role, w in st:
        if always: continue
        v = w[0]
        if role == 'H' and v == 'kill-pool' and len(w) > 1: killed = (line, w[1]); emptied = False
        if v == 'pool-state' and w[2:4] == ['expect', '0']: emptied = True
        story = (v == 'cutscene-last' and 'need' in w[1:]) or (not role and v == 'expect-min' and w[1:2] == ['='])
        if killed and story and not emptied:
            add(line, 'pool-trigger-unemptied', "'%s' after 'H kill-pool %s' (line %d) with no 'H pool-state <pool> expect 0' between: a trigger on the pool reaching 0 runs only when it is empty, and hidden members stay in a pool (PC job 2026-12-16 hour-of-rage-late); check the pool first, and use 'kill-pool ... with-hidden' if hidden members hold it up" % (' '.join(w[:3]), killed[1], killed[0]))
            killed = None
    # [capital-orders] in a capital area (manifest area Capital*) the game lets only the main character take orders
    # (UnitEntityData.IsDirectlyControllable [IL]): a joined copy's order for another member is cancelled there (run 906b
    # ch7-curse-aura on ch6-cursed-king). The fixture is the '# fixture:' one, else the first fixture tag the header names
    # (as tools/fullsuite plans it). Guard with 'C need controllable {member}' (SKIP), or name another fixture.
    named = list(tags)
    if not named:
        head = '\n'.join(l for l in text.splitlines() if l.startswith('#'))
        found = sorted((head.find(t), -len(t), t) for t in manifest
                       if t != 'party' and re.search(r'(?<![a-z0-9-])' + re.escape(t) + r'(?![a-z0-9]|-[a-z])', head))
        named = [found[0][2]] if found else []
    capital = [t for t in named if t in manifest and manifest[t]['area'].startswith('Capital')]
    if capital and not any(w[0] == 'need' and w[1:2] == ['controllable'] for _, _, _, w in st):
        for line, always, role, w in st:
            if role == 'C' and w[0] in ('attack', 'move', 'cast', 'ability-use', 'use-ability', 'interact') and not always and 'may-cancel' not in w:
                add(line, 'capital-orders', "'C %s' on fixture %s (area %s): in a capital area only the main character takes orders; add 'C need controllable <member>' before it, or name another fixture" % (w[0], capital[0], manifest[capital[0]]['area']))
                break
    # [pick-before-handover] 'H pick b <alts> owned H' made after 'H pick a ...' and before 'H assign {a} C..': at b's pick a was
    # still the host's, so b can be the very member handed over next, and b's host-side steps then meet another player's
    # character (PC job 2026-12-16-hollow-rerun zone-fight: mine = Linzi, hosts = '2' = Linzi, "H attack 2 -> Linzi does not
    # belong to this player"). Pick b after the hand-over.
    pick_at = {}           # name -> (line, owned_h)
    order = []
    for line, always, role, w in st:
        if always or role != 'H': continue
        if w[0] == 'pick' and len(w) >= 3 and not w[1].startswith('{'):
            pick_at[w[1]] = (line, 'owned' in w and w[w.index('owned') + 1:w.index('owned') + 2] == ['H'], w[2].split('|')[0] == '0', 'not-main' in w)
            order = [n for n in order if n != w[1]] + [w[1]]
        if w[0] == 'assign' and len(w) >= 3 and re.match(r'^\{(\w+)\}$', w[1]) and re.match(r'^C\d?$', w[2]):
            a = w[1][1:-1]
            if a in order:
                for b in order[order.index(a) + 1:]:
                    if pick_at[b][1] and not (pick_at[a][2] and pick_at[b][3]):   # a = the main character, b 'not-main': never the same
                        add(pick_at[b][0], 'pick-before-handover', "'pick %s ... owned H' comes before 'assign {%s} %s' (line %d): %s was still the host's at the pick, so %s can be that same member, now another player's (PC job 2026-12-16 zone-fight: \"H attack 2 -> Linzi does not belong to this player\"); pick %s after the hand-over" % (b, a, w[2], line, a, b, b))
                order = [n for n in order if n != a]
    # [arrival-fight] a save ('fixture-save', 'backup-save', 'own-save') after 'goto-area' into an enter point where the game
    # starts a fight on arrival, with no 'cleanup fight' or 'clear-enemies' between: the game refuses every save while the party
    # is in combat (PC fixture job 2026-12-15 build-fixtures3 build-prologue-hall: "in combat True" for all 15 tries).
    ARRIVAL_FIGHT = ('JamandisMansion_Enter',)
    fight_at = None
    for line, always, role, w in st:
        v = w[0]
        if role == 'H' and v == 'goto-area' and not always and len(w) > 1 and w[1] != 'list':
            fight_at = line if any(a.lower() in w[1].lower() for a in ARRIVAL_FIGHT) else None
        if role == 'H' and (v == 'clear-enemies' or (v == 'cleanup' and 'fight' in w[1:])): fight_at = None
        if role == 'H' and v in ('fixture-save', 'backup-save', 'own-save') and not always and fight_at is not None:
            add(line, 'arrival-fight', "'H %s' after 'goto-area' (line %d) into a place where the game starts a fight on arrival, with no 'H clear-enemies' / 'H cleanup fight' between: the game refuses a save in combat (PC fixture job 2026-12-15 build-prologue-hall)" % (v, fight_at))
            fight_at = None
    # [kingdom-days-unkept] a long run of kingdom days with no "keep" (every stat 80 and 'kingdom-unrest 4', as kingdom-long): a
    # shortcut or fixture kingdom with few advisors leaves its events unresolved, its stats fall and the kingdom falls (game over);
    # every later step then fails on "mode GameOver" (PC job 2026-12-16-hollow-rerun: dlc-event-guest after 200 days, host unrest
    # Crumbling; kingdom-artisan after 120). More than 60 days with no 'kingdom-unrest' before them, or more than 120 since the
    # last one, is flagged. A scenario that wants the game over ('expect-host-activity gameover') is left alone.
    if not re.search(r'expect-host-activity gameover', text):
        since = 0; kept = False; flagged = False
        for line, always, role, w in st:
            if role == 'H' and w[0] == 'kingdom-unrest' and not always: since = 0; kept = True
            if role == 'H' and w[0] == 'kingdom-days' and not always and len(w) > 1 and w[1].isdigit():
                since += int(w[1])
                if not flagged and since > (120 if kept else 60):
                    add(line, 'kingdom-days-unkept', "%d kingdom days %s: a kingdom with few advisors falls over such a run (game over; PC job 2026-12-16 dlc-event-guest, kingdom-artisan); put the keep lines first: 'H kingdom-stat <each stat> 80 or-ok' and 'H kingdom-unrest 4 or-ok' (as kingdom-long), and again every 50-100 days" % (since, 'since the last kingdom-unrest' if kept else "with no 'kingdom-unrest' before them"))
                    flagged = True
    # [kingdom-doom] kingdom days that pass a day of the kingdom timeline whose event ends the game (BlueprintKingdomEventTimeline
    # 32138d56..., bpdump kingdom.jsonl: TrollDestroyedYourKingdom on kingdom day 278 in chapter 2, ...): CheckTimeline starts the
    # entry on that KingdomState.CurrentDay [IL 2.1.7b] and its GameOver(KingdomIsDestroyed) comes whatever the stats (PC job
    # 2026-12-16-r15-rerun dlc-event-guest: ch2-kingdom is kingdom day 100, 205 days went to 305; the host was at GameOver and the
    # joined copy one run behind). The start day is the fixture recipe's last 'fixture-set kingdom-age|kingdom-day', then the
    # scenario's own 'fixture-set kingdom-day'. A scenario that wants the game over is left alone.
    tags = [t for t in fixture_tags(text) if t in manifest]
    if tags and not re.search(r'expect-host-activity gameover', text):
        fx = manifest[tags[0]]
        day = recipe_kingdom_day(fx.get('builder'))
        dooms = [d for d, ch, n in KINGDOM_DOOM if ch == fx['chapter']]
        for line, always, role, w in st:
            if day is None or always or role != 'H': continue
            if w[:2] == ['fixture-set', 'kingdom-day'] and len(w) > 2 and w[2].isdigit(): day = int(w[2])
            if w[0] == 'kingdom-days' and len(w) > 1 and w[1].isdigit():
                end = day + int(w[1])
                hit = [d for d in dooms if day < d <= end]
                if hit:
                    name = [n for d, ch, n in KINGDOM_DOOM if d == hit[0]][0]
                    add(line, 'kingdom-doom', "kingdom days %d -> %d pass day %d of the kingdom timeline, %s, which ends the game whatever the stats (PC job 2026-12-16-r15-rerun dlc-event-guest); start lower with 'H fixture-set kingdom-day <n>' after the backup-save, or pass fewer days" % (day, end, hit[0], name))
                    day = None
                    continue
                day = end
    # [kingdom-visit-loads] 'kingdom-loads at-most N' over more than N kingdom visits that change the kingdom (days, events,
    # rolls, ...): each such visit may bring one host save on its return, by design (Session.KingdomScreenTravel: plain values
    # are corrected in place, anything else - a new or resolved event, a region - loads the host's save once; KingdomPatch).
    # Run qda2e6b4d1004 (2026-12-13) jaethal-news-day: two visits (the day pass started KTC41-JaethalQ2, the second resolved
    # it), 'at-most 1' over both -> "2 since the mark". Mark again before each visit. A visit after which the host's game is
    # over (expect-host-activity gameover / game-over-shown before the check) sends no save and is not counted.
    # Outside the kingdom screens kingdomhold holds nothing, so each change there (a run of days, an event started; a run of
    # changers with no other step between counts once) brings the host's save once (PC job 2026-12-16-r16-rerun dlc-event-guest:
    # an event start and five runs of days outside the screens, 'at-most 1' over all -> "5 since the mark").
    mark = None; inside = False; changed = False; counted = []; prev_out = False
    for line, always, role, w in st:
        v = w[0]
        if v == 'kingdom-loads' and w[1:2] == ['mark']: mark = line; counted = []
        if role == 'H' and v == 'kingdom-enter' and not inside: inside = True; changed = False
        if role == 'H' and v in KINGDOM_CHANGERS and inside: changed = True
        out_change = role == 'H' and v in KINGDOM_CHANGERS and not inside and not always and mark is not None
        if out_change and not prev_out: counted.append(line)
        prev_out = out_change
        if role == 'H' and v == 'kingdom-leave' and inside:
            inside = False
            if changed: counted.append(line)
        if (v == 'game-over-shown' or (v == 'expect-host-activity' and w[1:2] == ['gameover'])) and counted: counted.pop()
        if v == 'kingdom-loads' and w[1:2] == ['at-most'] and mark is not None and not always:
            try: most = int(w[2])
            except (IndexError, ValueError): continue
            if len(counted) > most:
                add(line, 'kingdom-visit-loads', "'kingdom-loads at-most %d' covers %d changes of the kingdom since the mark (line %d; kingdom visits that changed it, returns at lines, and changes outside the kingdom screens: %s): each may load the host's save once (events, regions travel only in a save). Put 'kingdom-loads at-most 1' and a new 'kingdom-loads mark' between them (run qda2e6b4d1004 jaethal-news-day; PC job 2026-12-16-r16-rerun dlc-event-guest)" % (most, len(counted), mark, ', '.join(str(x) for x in counted)))
    # [pick-random-area] an object 'pick' (C pick <member> <object>, no distance) on a fixture whose area is random (manifest
    # area '*': a seeded dungeon stage): the object need not be within the default 40 m of where the party arrives (PC fixture
    # job 2026-12-15 build-fixtures3 dungeon-shrine: "no usable object named like 'altar' within 40 m of Valerie"). Give the
    # pick a distance ('C pick {m} altar 300') after clearing the way, or make the fixture stand at the object.
    rnd = [t for t in tags if t in manifest and manifest[t]['area'] == '*']
    if rnd:
        for line, always, role, w in st:
            ws = [x for x in w if x != 'or-none']
            if role == 'C' and ws[0] == 'pick' and len(ws) == 3 and ws[1].startswith('{') and not always:
                add(line, 'pick-random-area', "'C pick %s %s' looks only 40 m around the member, but fixture %s stands in a random area (a seeded stage): give a distance ('C pick %s %s 300') or make the fixture stand at the object (PC fixture job 2026-12-15 dungeon-shrine)" % (ws[1], ws[2], rnd[0], ws[1], ws[2]))
    # [talker-synthetic-fixture] 'need talker' / 'talk' on a fixture whose manifest area is '*' (a synthetic fixture: state only,
    # the party stays wherever its recipe's base save stood) with no goto-area before it: nobody with the conversation stands
    # there (PC job 2026-12-16-hollow68: choice-alliance, alliance-projects, ch2-taxes-alignment, jaethal-quest-needs-party, all
    # "nobody within 200 m of Valerie in JamandisMansionThroneroom has a conversation to offer"). Open the conversation by name
    # ('H dialog-open <Dialog> <backup>'), or travel first.
    if rnd and not name.startswith('build-'):
        for line, always, role, w in st:
            if always: continue
            if w[0] in ('goto-area', 'map-go', 'spawn', 'spawn-first', 'spawn-talk') and w[1:2] != ['list']: break
            if role == 'H' and (w[:2] == ['need', 'talker'] or w[0] == 'talk'):
                add(line, 'talker-synthetic-fixture', "'%s' on fixture %s, whose area is '*' in src/FixtureManifest.cs (a synthetic fixture: the party stands where the recipe's base save stood): nobody with the conversation is there (PC job 2026-12-16 choice-alliance); open it by name with 'H dialog-open <Dialog> <backup>' or travel first" % (' '.join(w[:2]), rnd[0]))
                break
    # [book-through-plain] 'H book-through' without 'retry': it answers "fail: still open" after every answer until the book has
    # closed, so a plain line FAILs (dlc2-bulette-flag, PC job 2026-12-16-hollow68: three plain lines, never reached before)
    for line, always, role, w in st:
        if role == 'H' and w[0] == 'book-through' and not always and not re.match(r'^(always )?retry ', text.splitlines()[line - 1].strip()):
            add(line, 'book-through-plain', "'H book-through' without 'retry': it says \"fail: still open\" after each answer until the book closes; write 'retry 90 H book-through' (dlc2-bulette-flag, PC job 2026-12-16)")
    # [trap-fixture-unreached] a trap step ('need trap', 'trap-fire', 'trap-show') in a scenario on a fixture save, with no
    # 'H find-traps go' before it: the 40 m those steps look is around where the fixture's recipe left the party, which is
    # seldom at a trap. PC job 2026-12-16-rerun-round9 prologue-hallway-trap (fixture prologue-hall, saved at the mansion's
    # entrance): "H need trap 1 -> skip: no trap within 40 m of Valerie in JamandisMansion", a hollow pass. 'H find-traps go
    # [metres]' puts the party a few metres short of the area's nearest armed trap first.
    if tags:
        went = False
        for line, always, role, w in st:
            if always: continue
            if role == 'H' and w[0] == 'find-traps' and w[1:2] == ['go']: went = True
            if not went and ((w[0] == 'need' and w[1:2] == ['trap']) or w[0] in ('trap-fire', 'trap-show')):
                add(line, 'trap-fixture-unreached', "'%s' on fixture %s with no 'H find-traps go' before it: the fixture's party need not stand within 40 m of a trap (PC job 2026-12-16 prologue-hallway-trap skipped hollow); put 'H find-traps go 6' first" % (' '.join(w[:2]), tags[0]))
                break
    # [not-owner] a member action (the bot's owner guard, src/Botowner.cs) by a copy whose player does not control that member:
    # the bot answers "fail: <name> does not belong to this player" before the mod sees anything. Two ways: the member was
    # assigned to another role ('H assign {x} C' then 'H move {x}'; PC runs 2026-12-13/14 dungeon-hub-rest 'H hurt' before
    # hurt became a host cheat), or a joined role orders a member it owns while that member is out of the party ('H party-screen
    # toggle {x}' an odd number of times): a joined copy keeps owners for party members only (the host's lobby party list,
    # Session MsgType.Lobby), so the member counts as the host's there (PC rerun 2026-12-14 ch5-dream-party, C2 move {cut}).
    owner = {}; out = set(); toggled = {}
    def role_of(r): return 'C1' if r == 'C' else r
    lines = text.splitlines()
    for line, always, role, w in st:
        if not role or always: continue
        raw = lines[line - 1].split()
        if raw[:1] == ['retry']: raw = raw[2:]
        role = raw[0] if raw else role   # C1/C2/C3/C* kept apart (steps_of folds them into C)
        v = w[0]
        if role == 'H' and v == 'assign' and len(w) > 2 and w[1].startswith('{'):
            owner[w[1]] = None if w[2].startswith('{') else role_of(w[2]) if w[2] not in ('host', 'H') else 'H'
        # 'H owner-is {x} R' passing means R controls {x} now (a stand-in, n-standin): take it as the controller
        if role == 'H' and v == 'owner-is' and len(w) > 2 and w[1].startswith('{'): owner[w[1]] = 'H' if w[2] in ('host', 'H') else role_of(w[2])
        if role == 'H' and v == 'party-screen' and w[1:2] == ['toggle'] and len(w) > 2:
            # [toggle-way] a member toggled again must say which way (in|out): PC rerun 2026-12-15 ch5-dream-party, the second
            # 'toggle {cut}' got a stale index and took another member out instead of bringing the cut one back
            if w[2] in toggled and w[3:4] not in (['in'], ['out']):
                add(line, 'toggle-way', "'party-screen toggle %s' again (first at line %d) without 'in' or 'out': a toggle the wrong way (another member taken out) goes unseen until later steps fail (PC rerun 2026-12-15 ch5-dream-party); say 'in' or 'out'" % (w[2], toggled[w[2]]))
            toggled.setdefault(w[2], line)
            out.symmetric_difference_update([w[2]])
        if v not in MEMBER_ACTIONS or len(w) < 2 or not re.fullmatch(r'H|C\d?', role): continue
        if v == 'stock' or (v == 'level-up' and w[2:3] in (['xp'], ['window'])) or (role == 'H' and v in NOT_OWNER_FREE): continue
        who = owner.get(w[1])
        if who is not None and who != role_of(role):
            add(line, 'not-owner', "'%s %s %s' while %s is assigned to %s: the bot refuses a member action for a member this player does not control (\"does not belong to this player\"; PC run 2026-12-14 dungeon-hub-rest); act from %s, or before the assign" % (role, v, w[1], w[1], who, who))
        elif role != 'H' and w[1] in out:
            add(line, 'not-owner', "'%s %s %s' while %s is out of the party (party-screen toggle): a joined copy keeps owners for party members only, so the bot refuses it there (PC rerun 2026-12-14 ch5-dream-party)" % (role, v, w[1], w[1]))
    # [own-save-in-combat] 'own-save <name> in-combat': no save made in a fight can exist. SaveManager.IsSaveAllowed is false while
    # Player.IsInCombat and Game.SaveGame's SaveRoutine returns without saving then (docs/game/README.md); the bot answers skip,
    # and the steps after it pass hollow. PC job 2026-12-16-rerun-round9 load-combat-save. Save just before the fight instead.
    for line, always, role, w in st:
        if w[0] == 'own-save' and 'in-combat' in w[2:]:
            add(line, 'own-save-in-combat', "'own-save %s in-combat': the game never saves in a fight (SaveManager.IsSaveAllowed false in combat; SaveRoutine returns without saving), so this step can only skip and the scenario passes hollow (PC job 2026-12-16 load-combat-save); save out of combat just before the fight and start it after the load" % (w[1] if len(w) > 1 else ''))
    # [save-after-enemy-spawn] an 'own-save' after an enemy spawn ('spawn ...' on the enemy side: 'spawn enemy' unless
    # neutral|friend|asis, or any spawn with 'enemy' after the blueprint) with no 'cleanup' between: an enemy spawned by the
    # party sees it and starts the fight at once, and the game refuses the save (PC job 2026-12-16-rerun-round10b
    # load-combat-save: "H combat-state out -> the party is in combat ... 2 living enemies", then own-save failed). Spawn it
    # 'neutral' and turn it with 'mid-side enemy' after the save, or save first.
    hostile = None
    for line, always, role, w in st:
        if always: continue
        if w[0] == 'spawn' and len(w) > 1:
            rest = w[2:]
            side = next((x for x in rest if x in ('enemy', 'neutral', 'friend', 'asis')), None)
            if side == 'enemy' or (side is None and w[1] == 'enemy'): hostile = line
        if w[0] == 'cleanup': hostile = None
        if w[0] == 'own-save' and 'in-combat' not in w[2:] and hostile is not None:
            add(line, 'save-after-enemy-spawn', "'own-save %s' after the enemy spawned at line %d with no 'cleanup' between: an enemy spawned by the party starts the fight at once and the game refuses the save (PC job 2026-12-16 load-combat-save); spawn it 'neutral' and turn it with 'mid-side enemy' after the save" % (w[1] if len(w) > 1 else '', hostile))
            hostile = None
    # [pick-owned-taken] 'H pick <x> <alternatives> owned H' with no 'any' alternative, where every alternative is a member an
    # earlier 'H pick <v> <same alternative>' + 'H assign {v} C..' handed to a joined player and no 'assign ... H' gave back: the
    # pick can only skip and the steps after it pass hollow. A load keeps the owners (PC job 2026-12-16-rerun-round11
    # load-combat-save: "H pick mine 0 owned H -> no party member like '0' controlled by the host (party: Vyleen=C, ...)").
    var_alt = {}           # pick name -> its alternatives
    joined = {}            # alternative word -> line of the assign that gave it to a joined player
    for line, always, role, w in st:
        if always or role != 'H': continue
        if w[0] == 'assign' and len(w) > 2:
            if w[1] == 'all': joined = {} if w[2] == 'H' else joined; continue
            m = re.fullmatch(r'\{([^}.]+)\}', w[1])
            alts = var_alt.get(m.group(1)) if m else [w[1]]
            if alts and len(alts) == 1:
                if re.fullmatch(r'C\d?', w[2]): joined[alts[0]] = line
                else: joined.pop(alts[0], None)
            continue
        if w[0] != 'pick' or len(w) < 3: continue
        alts = w[2].split('|')
        owned_h = 'owned' in w and w[w.index('owned') + 1:w.index('owned') + 2] == ['H']
        if owned_h and 'any' not in alts and all(a in joined for a in alts):
            add(line, 'pick-owned-taken', "'pick %s %s owned H': every alternative was handed to a joined player (line %d) and never given back, so the pick skips and the rest passes hollow (a load keeps the owners; PC job 2026-12-16 load-combat-save); drop 'owned H', add '|any', or 'H assign ... H' first" % (w[1], w[2], joined[alts[0]]))
        var_alt[w[1]] = alts
    # [repeat-pick] the same object picked again by the same member (a copy's 'pick <member> <object>', not the host's party
    # pick) without 'or-none': an object's first use may use it up, and then the second pick finds nothing usable and FAILs.
    # PC rerun 2026-12-15 (q94663c491002) dungeon-hub-rest: the hub's rest table is swapped for its empty one by its first use,
    # so the second 'C pick {mine} Rest' ("the second use is refused or does nothing") failed with "no usable object named
    # like 'Rest'". Objects that stay usable after a use are listed in REUSABLE_OBJECTS.
    used = {}
    for line, always, role, w in st:
        if always or role != 'C' or w[0] != 'pick' or len(w) < 3: continue
        key = (w[1], w[2].lower())
        if key in used and w[-1] != 'or-none' and w[2].lower() not in REUSABLE_OBJECTS:
            add(line, 'repeat-pick', "'pick %s %s' again (first at line %d): its first use may have used the object up (the dungeon hub's rest table becomes its empty one), and then this pick FAILs with \"no usable object\". End the line with 'or-none' when finding nothing is the expected refusal (PC rerun 2026-12-15 dungeon-hub-rest), or add the name part to REUSABLE_OBJECTS when the object stays usable" % (w[1], w[2], used[key]))
        used.setdefault(key, line)
    # [control-lost-order] a joined copy's order for a member the host's game controls (dominated, confused: the host's
    # 'last-order <x> expect control lost' passed) without 'may-cancel': the mod cancels it on that copy ("the host decides
    # this"), and the bot fails a move whose order was cancelled (nightly 2026-12-15 q3f531f0b1017 ch5-dominate-owned)
    lost = {}
    for line, always, role, w in st:
        if always or not role: continue
        if role == 'H' and w[0] == 'last-order' and len(w) > 3 and w[2:5] == ['expect', 'control', 'lost']: lost[w[1]] = line
        if role == 'H' and w[0] in ('buff-drop', 'control-hold') and len(w) > 1: lost.pop(w[1], None)
        if role == 'C' and w[0] in ('move', 'attack') and len(w) > 1 and w[1] in lost and w[-1] != 'may-cancel':
            add(line, 'control-lost-order', "'C %s %s' while the host's game controls %s (control lost, line %d): the mod cancels the joined copy's order there (\"the host decides this\"); end the line with 'may-cancel' (nightly 2026-12-15 ch5-dominate-owned)" % (w[0], w[1], w[1], lost[w[1]]))
    # [seek-after-seek] 'answer seek <kind>' again with only waits since the last one: the first seek takes the answer that leads
    # to the check (or trade, fight) and the game runs it, so the line after it offers no such answer and the second seek
    # skips the rest of the scenario (PC job 2026-12-16-hollow68 auto-check-memory: "no answer here leads to a check (1 offered
    # in 'Dialogue_StrenghtCheck')"). A line with only the game's Continue is walked by 'retry N H answer seek ...'.
    prev_seek = None
    for line, always, role, w in st:
        if always: continue
        if w[0] == 'wait': continue
        if w[0] == 'answer' and len(w) > 2 and w[1] == 'seek':
            if prev_seek is not None and prev_seek[1] == (role, w[2]):
                add(line, 'seek-after-seek', "'answer seek %s' again right after the one at line %d: the first one already took the answer that leads there, so this one finds none and skips the rest (PC job 2026-12-16 auto-check-memory); drop it, or walk a Continue line with 'retry N H answer seek %s'" % (w[2], prev_seek[0], w[2]))
            prev_seek = (line, (role, w[2]))
            continue
        prev_seek = None
    # Set-up steps a PC run found missing (PC job 2026-12-16 hollow68; each skip ended its scenario, which passed hollow):
    # [kingdom-roll-unstarted] 'H kingdom-roll X' after 'H kingdom-assign X' with no kingdom day between: the advisor starts with
    #   the next kingdom day, so the roll skips "has not started" (ch5-war-clock).
    # [pick-owned-unassigned] 'pick x ... owned C..' with no 'H assign ... C..' before: nobody is a joined player's yet
    #   (item-use-answers: "no party member like 'any' controlled by a joined player").
    # [hand-after-note] 'H dlgspeaker hand' after 'dialog-state open-or-note': that line accepts a book that closed at once, and
    #   then the hand-over skips "no conversation is open to hand on" (epilogue-end).
    # [deadline-reused] a second 'objective-deadline' after a wait longer than the first one's seconds with no 'objective-start'
    #   between: the first objective has failed (on the host, and the joined copy takes it), so nothing is left to time (quest-deadline).
    assigned = None; given = set(); noted = None; deadline = None
    for line, always, role, w in st:
        if always: continue
        v = w[0]
        if role == 'H' and v == 'kingdom-assign': assigned = (line, w[1] if len(w) > 1 else '')
        if v in ('kingdom-day', 'kingdom-days', 'kingdom-auto'): assigned = None
        if role == 'H' and v == 'kingdom-roll' and assigned is not None and (len(w) < 2 or assigned[1] == '' or w[1] == assigned[1]):
            add(line, 'kingdom-roll-unstarted', "'H kingdom-roll' right after 'H kingdom-assign' (line %d) with no kingdom day between: the advisor starts with the next day, so the roll skips \"has not started\" (PC job 2026-12-16 ch5-war-clock); put 'H kingdom-day 1' between" % assigned[0])
            assigned = None
        if role == 'H' and v == 'assign' and len(w) > 2:
            if re.fullmatch(r'C\d?', w[2]): given.add('C1' if w[2] == 'C' else w[2])
            if w[1] == 'all' and w[2] == 'H': given = set()
        if v == 'pick' and 'owned' in w and not name.startswith(('soak-', 'fuzz-')):   # soak cycles keep the owners
            o = w[w.index('owned') + 1:w.index('owned') + 2]
            if o and re.fullmatch(r'C\d?', o[0]) and ('C1' if o[0] == 'C' else o[0]) not in given:
                add(line, 'pick-owned-unassigned', "'pick %s ... owned %s' with no 'H assign ... %s' before: no member is that player's yet, so the pick skips (PC job 2026-12-16 item-use-answers); hand one over first ('H pick x 1|any owned H not-main', 'H assign {x} %s', 'always H assign {x} {x.owner}')" % (w[1], o[0], o[0], o[0]))
        if role == 'H' and v == 'dialog-state' and w[1:2] == ['open-or-note']: noted = line
        if role == 'H' and v in ('dialog-open', 'talk', 'start-dialog'): noted = None if v != 'dialog-open' else noted
        if role == 'H' and v == 'dlgspeaker' and w[1:2] == ['hand'] and noted is not None:
            add(line, 'hand-after-note', "'H dlgspeaker hand' after 'dialog-state open-or-note' (line %d): when the conversation closed at once the hand-over skips and every later step is not run (PC job 2026-12-16 epilogue-end); give the joined player a member that is not the main character instead (the host's main character then answers)" % noted)
            noted = None
        if v == 'objective-start': deadline = None
        if v == 'objective-deadline' and len(w) > 1:
            if deadline is not None and deadline[2] >= deadline[1]:
                add(line, 'deadline-reused', "'objective-deadline' again after the one at line %d ran out (%gs waited, %gs given) with no 'objective-start' between: that objective has failed, so this one skips \"no started objective with a deadline\" (PC job 2026-12-16 quest-deadline); start another objective first" % (deadline[0], deadline[2], deadline[1]))
                deadline = None
            elif role == 'H':   # the host's deadline is the one whose fail every copy takes
                try: deadline = (line, float(w[1]), 0.0)
                except ValueError: deadline = None
        elif v == 'wait' and deadline is not None and len(w) > 1:
            try: deadline = (deadline[0], deadline[1], deadline[2] + float(w[1]))
            except ValueError: pass
    # [home-without-trip] 'goto-area home' with no travel before it: 'goto-area list <part>' only lists enter points, so nothing
    # remembered a place to go back to and the line skips ("no trip was made from here"), and every compare after the list
    # compared the area the party never left (PC job 2026-12-16-hollow68 companion-required).
    travelled = name.startswith(('fuzz-', 'soak-'))   # their travel words come from the soak plan
    for line, always, role, w in st:
        if role == 'H' and w[:2] == ['need', 'trip']: travelled = True   # a trip an earlier scenario made, checked (field-home)
        if role == 'H' and w[0] == 'goto-area' and len(w) > 1 and w[1] not in ('list', 'home'): travelled = True
        if role == 'H' and w[0] in ('map-go', 'travel', 'zone-teleport', 'script-teleport', 'soak-travel', 'area-exit', 'exit-area'): travelled = True
        if role == 'H' and w[:2] == ['goto-area', 'home'] and not travelled:
            add(line, 'home-without-trip', "'goto-area home' with no travel before it ('goto-area list' only lists): it skips with \"no trip was made from here\" and the steps between compared the area the party never left (PC job 2026-12-16 companion-required); travel with 'H goto-area <EnterPoint>' first")
            break
    # [gameover-try-after-end] 'C gameover-try' after a host step that ends the host's game (gameover-run, party-wipe, a kingdom event
    # named like a defeat) with no load between: the bot skips it by design ("the host's game is over, so a game-over action is not
    # refused here"), PC job 2026-12-16-hollow-rerun ch5-war-clock. Check that the host's end reached the copy instead:
    # 'retry 60 C expect-host-activity gameover'.
    ended = None
    for line, always, role, w in st:
        if role == 'H' and (w[0] in ('gameover-run', 'party-wipe') or (w[:2] == ['kingdom-event', 'start'] and len(w) > 2 and re.search(r'Destroy|GameOver|Defeat', w[2]))):
            ended = line
        if w[0] in ('fixture-load', 'backup-load', 'load-save', 'load-latest'): ended = None
        if role == 'C' and w[0] == 'gameover-try' and ended is not None and not always:
            add(line, 'gameover-try-after-end', "'gameover-try' after the host's game was ended at line %d: the bot skips it by design (the host's game is over, so the action is not refused here) and the scenario passes hollow (PC job 2026-12-16 ch5-war-clock); check the end reached this copy: 'retry 60 C* expect-host-activity gameover'" % ended)
    # [object-unfixtured] a pick of a scene object the default save's area (Jamandi's throne room) does not have: 'walkup pick',
    # 'keychest pick', 'spot-hidden', with no '# fixture:' line and no 'goto-area <enter point>' before it; each skipped and the
    # scenario passed hollow (PC jobs 2026-12-16 hollow68 and hollow-rerun: walkup-lever, key-chest, perception-trigger)
    if not fixture_tags(text):
        went = False
        for line, always, role, w in st:
            if role == 'H' and w[0] == 'goto-area' and len(w) > 1 and w[1] not in ('list', 'home'): went = True
            if role and not always and not went and (w[:2] in (['walkup', 'pick'], ['keychest', 'pick']) or w[0] == 'spot-hidden'):
                add(line, 'object-unfixtured', "'%s' with no '# fixture:' line and no 'goto-area <enter point>' before it: the default save's area has no such object, so it skips and the scenario passes hollow (PC job 2026-12-16 walkup-lever, key-chest, perception-trigger); name a fixture or travel to an area the scene tour shows one in" % ' '.join(w[:2]))
                break
    # [layout-unfilled] / [rename-outside-screen] (PC jobs 2026-12-16 hollow68, hollow-rerun): a 'layout-swap' with no 'layout-fill' on
    # the same side before it (the fixture's bars were empty: "slots 0 and 1 are both empty", layout-keep), and a joined 'kingdom-try
    # rename' with no 'kingdom-enter view' on that side before it (refused only in the kingdom screen, so it skipped: kingdom-view)
    filled, viewing = set(), set()
    for line, always, role, w in st:
        if always or not role: continue
        side = role
        if w[0] == 'layout-fill': filled.add(side)
        if w[:2] == ['kingdom-enter', 'view']: viewing.add(side)
        if w[0] == 'kingdom-leave' and 'view' in w: viewing.discard(side)
        if w[0] == 'layout-swap' and side not in filled:
            add(line, 'layout-unfilled', "'layout-swap' with no '%s layout-fill <member> <a> <b>' before it: a member's first slots can be empty (the game fills bars only with its autofill option), so it skips and the scenario passes hollow (PC job 2026-12-16 layout-keep)" % side)
            filled.add(side)
        if side == 'C' and w[:2] == ['kingdom-try', 'rename'] and side not in viewing:
            add(line, 'rename-outside-screen', "'C kingdom-try rename' with no 'C kingdom-enter view' before it: a settlement's name is refused only in the kingdom screen, so it skips (PC job 2026-12-16 kingdom-view); open the joined copy's view first ('C kingdom-enter view', 'retry 60 C kingdom-try screen', and 'always C kingdom-leave if-open view')")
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
    KEEP = "H kingdom-stat Community 80 or-ok\nH kingdom-unrest 4 or-ok\n"
    mf = read_manifest('E("fx-nok", "b", 1, "A", "none", "kingdom no", "w"),\nE("fx-yes", "b", 3, "A", "none", "kingdom yes", "w"),\nE("fx-cap", "b", 6, "CapitalSquare", "none", "kingdom yes", "w"),\nE("fx-rnd", "b", -1, "*", "Endless", "kingdom no", "w"),\nE("fx-k2", "build-ch2-kingdom", 2, "*", "none", "kingdom yes", "w"),')
    mcases = [
        ('# fixture: fx-k2 chapter 2\nH backup-save x\n%sH kingdom-days 100\n%sH kingdom-days 100\n' % (KEEP, KEEP), ['kingdom-doom']),   # PC job 2026-12-16-r15-rerun dlc-event-guest (recipe: kingdom-age 100)
        ('# fixture: fx-k2 chapter 2\nH backup-save x\nH fixture-set kingdom-day 50\nexpect-instep 90\n%sH kingdom-days 100\n%sH kingdom-days 100\n' % (KEEP, KEEP), []),
        ('# fixture: fx-k2 chapter 2\nH backup-save x\n%sH kingdom-days 100\n%sH kingdom-days 100\nexpect-host-activity gameover\n' % (KEEP, KEEP), []),
        ('# fixture: fx-nok chapter 1\nH kingdom-day 1\n', ['fixture-no-kingdom']),
        ('# fixture: fx-nok chapter 1\nH calendar-print\nC* calendar-print\nexpect-same calendar\n', ['fixture-no-kingdom']),   # PC rerun 2026-12-14 dungeon-hub-rest
        ('# fixture: fx-nok chapter 1\nH kingdom-found x\nH kingdom-day 1\n', []),
        ('# fixture: fx-yes chapter 3\nH kingdom-day 1\n', []),
        ('# fixture: nope chapter 3\nH wait\n', ['fixture-unknown']),
        ('# fixture: fx-cap chapter 6\nH pick mine 1\nC attack {mine}\n', ['capital-orders']),
        ('# Needs: any save; the fixture fx-cap is closer to the story\nH pick mine 1\nC attack {mine}\n', ['capital-orders']),
        ('# fixture: fx-cap chapter 6\nH pick mine 1\nC need controllable {mine}\nC attack {mine}\n', []),
        ('# fixture: fx-nok chapter 1\nH pick mine 1\nC attack {mine}\n', []),
        ('# fixture: fx-cap chapter 6\nH pick mine 1\nC move {mine} 2 0 may-cancel\n', []),
        ('# fixture: fx-rnd\nH pick mine 0\nH assign {mine} C\nC pick {mine} altar\nalways H assign {mine} {mine.owner}\n', ['pick-random-area']),   # PC fixture job 2026-12-15 dungeon-shrine
        ('# fixture: fx-rnd\nH pick mine 0\nH assign {mine} C\nC pick {mine} altar 300\nalways H assign {mine} {mine.owner}\n', []),
        ('# fixture: fx-nok\nH pick mine 0\nH assign {mine} C\nC pick {mine} altar\nalways H assign {mine} {mine.owner}\n', []),
        ('# fixture: fx-rnd\nH pick hosts 1|any owned H\nH need talker {hosts}\nH talk {hosts} now\nalways H end-dialog\n', ['talker-synthetic-fixture']),   # PC job 2026-12-16 choice-alliance
        ('# fixture: fx-rnd\nH goto-area Cave_Enter\nH need talker 1\nH talk 1 now\nalways H end-dialog\nalways H goto-area home\n', []),
        ('# fixture: fx-nok\nH need talker 1\nH talk 1 now\nalways H end-dialog\n', []),
        ('# fixture: fx-nok chapter 1\nH pick mine 1\nH need trap {mine}\nH trap-fire {mine}\n', ['trap-fixture-unreached']),   # PC job 2026-12-16 prologue-hallway-trap
        ('# fixture: fx-nok chapter 1\nH pick mine 1\nH find-traps go 6\nwait 4\nH need trap {mine}\nH trap-fire {mine}\n', []),
        ('H pick mine 1\nH need trap {mine}\nH trap-fire {mine}\n', []),
    ]
    cases = [
        ('beyond-pair', 'H pick a 1\nH assign {a} C2\nC2 move {a} 2 0\nalways H assign {a} {a.owner}\n', ['beyond-table']),   # PC job 2026-12-16 ch3-sweep
        ('beyond-table3', '# players: 3\nH pick a 1\nH assign {a} C3\nC3 move {a} 2 0\nalways H assign {a} {a.owner}\n', ['beyond-table']),
        ('beyond-ok', '# players: 4\nH pick a 1\nH assign {a} C3\nretry 10 C3 move {a} 2 0\nalways H assign {a} {a.owner}\n', []),
        ('shared-pair', 'H memory-file 1\n', ['shared-account']),   # PC job 2026-12-16 partymemory
        ('shared-table', '# players: 3\nH memory-file 1\n', []),
        ('shared-steam', '# needs: steam\nH turn-end\n', []),
        ('cl-print', 'H pool-summon A neutral 1\nH kill-pool A\nH cutscene-last\nC cutscene-last\nH flags-print x\nC flags-print x\nexpect-same flags\n', ['print-skip-hollows']),   # PC fixture job 2026-12-15 hour-of-rage-late
        ('cl-need', 'H pool-summon A neutral 1\nH kill-pool A\nretry 20 H pool-state A expect 0\nretry 30 H cutscene-last need X\nH flags-print x\nC flags-print x\nexpect-same flags\n', []),
        ('pool-unemptied', 'H pool-summon A neutral 1\nH kill-pool A\nwait 10\nH get-flag F\nC get-flag F\nexpect-min = 0 H\n', ['pool-trigger-unemptied']),   # PC job 2026-12-16 hour-of-rage-late
        ('pool-unemptied-cl', 'H pool-summon A neutral 1\nH kill-pool A with-hidden\nretry 30 H cutscene-last need X\n', ['pool-trigger-unemptied']),
        ('pool-emptied', 'H pool-summon A neutral 1\nH kill-pool A with-hidden\nretry 20 H pool-state A expect 0\nH get-flag F\nC get-flag F\nexpect-min = 0 H\n', []),
        ('kill-pool-unguarded', 'H backup-save x\nH kill-pool A|B\nH flags-print x\nC flags-print x\nexpect-same flags\n', ['kill-pool-unguarded']),   # PC fixture job 2026-12-15 build-fixtures3
        ('kill-pool-summoned', 'H backup-save x\nH pool-summon B neutral 1\nH kill-pool A|B\n', []),
        ('kill-pool-checked', 'H backup-save x\nH pool-state A\nC pool-state A\nexpect-min members 1 H\nH kill-pool A|B\n', []),
        ('kill-pool-printed', 'H backup-save x\nH pool-state A\nH kill-pool A\n', ['kill-pool-unguarded']),
        ('loot-open-fight', 'H pick mine 0\nH assign {mine} C\nH loottrig-go close 3\nH unpause\nC loottrig-open {mine} close\nalways H assign {mine} {mine.owner}\n', ['loot-open-fight']),   # PC job 2026-12-16-r16-rerun loot-trigger-p2
        ('loot-open-cleared', 'H pick mine 0\nH assign {mine} C\nH loottrig-go close 3\nH clear-enemies 40\nretry 60 H cleanup fight\nH unpause\nC loottrig-open {mine} close\nalways H assign {mine} {mine.owner}\n', []),
        ('cl-last', 'H flags-print x\nC flags-print x\nexpect-same flags\nH cutscene-last\n', []),
        ('healthtrig-unfixtured', 'H healthtrig-hit half\nH healthtrig-state sent\n', ['healthtrig-unfixtured']),   # PC run 2026-12-16 hollow68 healthtrig
        ('healthtrig-fixtured', '# fixture: ch3-soul-jars chapter 3\nH healthtrig-hit cross\n', []),
        ('cast-unprotected', 'H spawn enemy near 1 dist 8\nwait 3\nH unpause\nH ability-use 1 29ccc62632178d344ad0be0865fd3113 at enemy\n', ['attack-unprotected']),   # PC run 2026-12-16 combat-check
        ('cast-protected', 'H spawn enemy near 1 dist 8 hp 300\nwait 3\nH unpause\nH ability-use 1 29ccc62632178d344ad0be0865fd3113 at enemy\n', []),
        ('zone-unfixtured', 'H zone-pick\nC zone-pick\nexpect-same picked\n', ['zone-unfixtured']),   # PC run 2026-12-16 zone-fight
        ('walk-paused', 'H pick mine 0\nH assign {mine} C\nH protect all\nH cleanup fight\nH goto-area X_EnterPoint\nC loottrig-open {mine} close\nalways H assign {mine} {mine.owner}\nalways H protect all off\n', ['walk-paused']),   # PC job 2026-12-16-r15-rerun loot-trigger-p2
        ('walk-unpaused', 'H pick mine 0\nH assign {mine} C\nH protect all\nH cleanup fight\nH goto-area X_EnterPoint\nH unpause\nC loottrig-open {mine} close\nalways H assign {mine} {mine.owner}\nalways H protect all off\n', []),
        ('zone-walk-paused', '# fixture: varnhold-lot-road\nH zone-pick\nC zone-walk 1\nwait 3\nC zone-walk 1 back\n', ['zone-walk-paused']),   # PC job 2026-12-16-r15-rerun zone-edge
        ('zone-walk-unpaused', '# fixture: varnhold-lot-road\nH zone-pick\nH unpause\nC zone-walk 1\nwait 3\nH unpause\nC zone-walk 1 back\n', []),
        ('zone-walk-fight', '# fixture: varnhold-lot-road\nH zone-pick\nH spawn enemy near 2 dist 10 hp 300\nH unpause\nC zone-walk 1\n', ['zone-walk-fight']),   # PC job 2026-12-16-r15-rerun zone-fight
        ('zone-walk-held', '# fixture: varnhold-lot-road\nC hold 1\nH zone-pick\nH spawn enemy near 2 dist 10 hp 300\nH unpause\nC zone-walk 1\nalways C stop 1\n', []),
        ('zone-fixtured', '# fixture: varnhold-lot-road\nH zone-pick\nC zone-pick\nexpect-same picked\n', []),
        ('summon-lists-running', 'H unpause\nC1 ability-use {a} 8fd74eddd9b6c224693d9ab241f25e84 at self\nwait 8\nH summon-lists {a}\nC* summon-lists {a}\nexpect-same lists 1\n', ['summon-lists-running', 'var-unpicked']),   # PC rerun 2026-12-15 n-summon
        ('summon-lists-paused', 'H unpause\nC1 ability-use {a} 8fd74eddd9b6c224693d9ab241f25e84 at self\nwait 8\nH pause\nwait 3\nH summon-lists {a}\nC* summon-lists {a}\nexpect-same lists 1\n', ['var-unpicked']),
        ('seek-twice', 'H dialog-open D x\nH answer seek check if-open\nwait 3\nH answer seek check if-open\nwait 3\nH answer check if-open\nalways H end-dialog\n', ['seek-after-seek']),   # PC job 2026-12-16 auto-check-memory
        ('seek-once', 'H dialog-open D x\nH answer seek check if-open\nwait 3\nH answer check if-open\nH dialog-state\nH answer seek check if-open\nalways H end-dialog\n', []),
        ('book-through-plain', 'H book-start book B x\nH book-through\nalways H end-dialog\n', ['book-through-plain']),   # PC job 2026-12-16 dlc2-bulette-flag
        ('book-through-retry', 'H book-start book B x\nretry 90 H book-through\nalways H end-dialog\n', []),
        ('home-list-only', 'H goto-area list Cave_Enter\nwait 25\nH party-print\nalways H goto-area home\n', ['home-without-trip']),   # PC job 2026-12-16 companion-required
        ('home-after-trip', 'H goto-area list Cave_Enter\nH goto-area Cave_Enter\nretry 120 C expect-with-host\nalways H goto-area home\n', []),
        ('repeat-pick', 'H pick mine 0\nH assign {mine} C\nC pick {mine} Rest\nwait 10\nC pick {mine} Rest\nalways H assign {mine} {mine.owner}\n', ['repeat-pick']),   # PC rerun 2026-12-15 dungeon-hub-rest
        ('repeat-pick-none', 'H pick mine 0\nH assign {mine} C\nC pick {mine} Rest\nwait 10\nC pick {mine} Rest or-none\nalways H assign {mine} {mine.owner}\n', []),
        ('repeat-pick-candle', 'H pick mine 0\nH assign {mine} C\nC pick {mine} candle\nwait 3\nC pick {mine} candle\nalways H assign {mine} {mine.owner}\n', []),
        ('ms-running', 'H spawn enemy near 1 dist 8\nH unpause\nC attack {mine}\nH mid-state\nC mid-state\nexpect-same n\n', ['mid-state-running', 'var-unpicked', 'attack-unprotected']),
        ('ms-paused', 'H spawn enemy near 1 dist 8\nH unpause\nH pause\nwait 3\nH mid-state\nC mid-state\nexpect-same n\nexpect-same fpi\n', []),
        ('ms-no-fight', 'H unpause\nH mid-state\nC mid-state\nexpect-same n\n', []),
        ('own-save-in-combat', 'H spawn enemy near 1 dist 6\nretry 60 H own-save fightsave in-combat\n', ['own-save-in-combat']),   # PC job 2026-12-16 load-combat-save
        ('pick-owned-taken', 'H pick mine 0\nH assign {mine} C\nH load-save manual name x\nH pick mine 0 owned H\nalways H assign {mine} {mine.owner}\n', ['pick-owned-taken']),   # PC job 2026-12-16-rerun-round11 load-combat-save
        ('pick-owned-any', 'H pick mine 0\nH assign {mine} C\nH pick k 0|any owned H\nalways H assign {mine} {mine.owner}\n', []),
        ('pick-owned-back', 'H pick mine 0\nH assign {mine} C\nH assign {mine} H\nH pick mine 0 owned H\nalways H assign {mine} {mine.owner}\n', []),
        ('pick-owned-reset', 'H pick mine 0\nH assign {mine} C\nH assign all H\nH pick mine 0 owned H\nalways H assign {mine} {mine.owner}\n', []),
        ('own-save-plain', 'H own-save precombat\nH load-save manual name precombat\n', []),
        ('save-after-enemy-spawn', 'H spawn enemy near 1 dist 6 hp 300\nH unpause\nretry 60 H own-save precombat\n', ['save-after-enemy-spawn']),   # PC job 2026-12-16-rerun-round10b load-combat-save
        ('save-after-neutral-spawn', 'H spawn enemy near 1 dist 6 neutral hp 300\nretry 60 H own-save precombat\nH mid-side enemy\n', []),
        ('save-after-cleanup', 'H spawn enemy near 1 dist 6\nH cleanup fight\nH own-save precombat\n', []),
        ('won-mode', 'H backup-save x\nH gameover-run Won\nretry 30 C* mode-check GameOver\n', ['won-not-gameover']),
        ('won-storyend', 'H backup-save x\nH gameover-run Won\nretry 30 C* story-end\n', []),
        ('quest-mode', 'H backup-save x\nH gameover-run QuestFailed\nretry 30 C* mode-check GameOver\n', []),
        ('down-undone', 'H down 0 dead last-ok\n', ['death-undone']),
        ('down-final', 'H down 0 final last-ok\n', []),
        ('revive-unchecked', 'H pick f 1\nH down {f} final\nwait 4\nH revive {f}\n', ['revive-unchecked']),
        ('revive-checked', 'H pick f 1\nH down {f} final\nH unpause\nretry 20 H life {f} expect Dead\nH revive {f}\n', []),
        ('revive-always', 'H pick f 1\nH down {f} out\nalways H revive {f}\n', []),
        ('always-revive-after', 'H pick f 1\nH down {f} final\nH unpause\nretry 20 H life {f} expect Dead\nH revive {f}\nalways H revive {f}\nalways H cleanup\n', ['always-revive-after-revive']),
        ('cleanup-only', 'H pick f 1\nH down {f} final\nH unpause\nretry 20 H life {f} expect Dead\nH revive {f}\nalways H cleanup\n', []),
        ('tb-no-restore', 'H tb-set on\nC tb-set on\nalways H tb-set restore\n', ['option-not-restored']),
        ('tb-restored', 'H tb-set on\nC tb-set on\nalways H tb-set restore\nalways C tb-set restore\n', []),
        ('same-word-getflag', 'H get-flag MirrorOrder\nC get-flag MirrorOrder\nexpect-same flags\n', ['expect-same-word']),
        ('same-word-choice', 'H get-flag MirrorOrder\nC get-flag MirrorOrder\nH choice-print Mirror\nC choice-print Mirror\nexpect-same flags\n', []),
        ('same-word-other', 'H get-flag MirrorOrder\nC get-flag MirrorOrder\nexpect-same MirrorOrder 2\n', []),
        ('journey-enc-on', 'H map-go far\nretry 180 H map-state arrived\n', ['journey-encounters']),
        ('journey-enc-off', 'H map-encounters off\nH map-go far\nretry 180 H map-state arrived\nalways H map-encounters restore\n', []),
        ('journey-enc-unrestored', 'H map-encounters off\nH map-go far\nretry 180 H map-state arrived\n', ['option-not-restored']),
        ('journey-enc-wanted', 'H map-go far\nretry 240 H encounter-check\n', []),
        ('caster-missing', 'H pick hosts 2|1|any owned H\nH ability-use {hosts} HoldPerson at spawned\n', ['caster-pick']),
        ('caster-given', 'H pick hosts 2|1|any owned H caster\nH ability-use {hosts} HoldPerson at spawned\n', []),
        ('caster-notmain', 'H pick a 1|any owned H not-main caster\nH ability-use {a} Grease at spawned\n', []),
        ('owners-unknown', 'H pick mine 0\nH assign {mine} C1\nH pick b 2|any owned H not-main\nH assign {b} C2\nalways H assign {b} {b.owner}\nalways H assign {mine} {mine.owner}\n', ['owners-unknown']),
        ('owners-reset', 'H assign all H\nH pick mine 0\nH assign {mine} C1\nH pick b 2|any owned H not-main\nH assign {b} C2\nalways H assign {b} {b.owner}\nalways H assign {mine} {mine.owner}\n', []),
        ('owners-pair', 'H pick mine 0\nH assign {mine} C\nH pick hosts 1|any owned H\nalways H assign {mine} {mine.owner}\n', []),
        ('answer-first', 'H answer 0\n', ['dialog-order']),
        ('answer-ifopen', 'H answer 0 if-open\n', []),
        ('guard-then-open', 'H guard-near 2\nretry 20 C* dialog-state open\nH end-dialog\n', []),
        ('talk-then', 'H need talker 100\nH talk {hosts} now\nH answer 0\nH end-dialog\n'.replace('{hosts}', '1'), []),
        ('left-open', 'H dialog-open X y\nH answer 0\n', ['dialog-left-open']),
        ('closed-always', 'H dialog-open X y\nH answer 0\nalways H end-dialog\n', []),
        ('camp-before', 'retry 300 C camp-note expect attacked\n', ['camp-order']),
        ('camp-ok', 'H camp-start\nretry 300 C camp-note expect attacked\nH camp-end\n', []),
        ('camp-after-end', 'H camp-start\nH camp-end\nC camp-note expect attacked\n', ['camp-order']),
        ('camp-state-after-end', 'H camp-start\nH camp-end\nC camp-note expect host camping no\n', []),
        ('unpicked', 'H assign {mine} C\n', ['var-unpicked']),
        ('picked', 'H pick mine 0\nH assign {mine} C\n', []),
        ('not-owner-host', 'H pick mine 0\nH assign {mine} C\nH move {mine} 2 0\n', ['not-owner']),
        ('not-owner-hurt', 'H pick mine 0\nH assign {mine} C\nH hurt {mine} 5\nH kill-enemy {mine} if-any\nC move {mine} 1 0\n', ['scene-object-unguarded']),
        ('not-owner-other-joined', 'H pick a 1\nH assign {a} C2\nC1 attack {a}\n', ['not-owner']),
        ('not-owner-standin', '# players: 3\nH pick a 1\nH assign {a} C1\nC1 fullscreen EscapeMenu\nH owner-is {a} C2\nC2 move {a} 2 0\n', []),
        ('not-owner-cut', '# players: 3\nH pick cut 2\nH assign {cut} C2\nH party-screen open\nH party-screen toggle {cut} out\nH party-screen go\nC2 move {cut} 2 0\nH party-screen toggle {cut} in\nC2 move {cut} 2 0\nalways H party-screen close\n', ['not-owner']),
        ('toggle-way', 'H pick cut 2\nH party-screen open\nH party-screen toggle {cut}\nH party-screen go\nH party-screen open\nH party-screen toggle {cut}\nH party-screen go\nalways H party-screen close\n', ['toggle-way']),
        ('toggle-way-said', 'H pick cut 2\nH party-screen open\nH party-screen toggle {cut}\nH party-screen go\nH party-screen open\nH party-screen toggle {cut} in\nH party-screen go\nalways H party-screen close\n', []),
        ('not-owner-back', 'H pick mine 0\nH assign {mine} C\nH move {mine} 1 0\nalways H assign {mine} {mine.owner}\n', ['not-owner']),
        ('pick-before-handover', 'H pick mine Linzi|any owned H\nH pick hosts 2|1|any owned H\nH assign {mine} C\nH attack {hosts}\nalways H assign {mine} {mine.owner}\n', ['pick-before-handover']),   # PC job 2026-12-16 zone-fight
        ('travel-unprotected', 'H pick mine 0\nH assign {mine} C\nH goto-area EnterPoint_JasonTrip\nH unpause\nC keychest open {mine}\nalways H assign {mine} {mine.owner}\n', ['travel-unprotected']),   # PC job 2026-12-16-r16-rerun key-chest
        ('travel-protected', 'H pick mine 0\nH assign {mine} C\nH protect all\nH goto-area EnterPoint_JasonTrip\nH unpause\nC keychest open {mine}\nalways H assign {mine} {mine.owner}\nalways H protect all off\n', []),
        ('travel-list-only', 'H pick mine 0\nH assign {mine} C\nH goto-area list TrollLair_Exterior\nH unpause\nC walkup go {mine}\nalways H assign {mine} {mine.owner}\n', []),
        ('pick-before-handover-main', 'H pick mine 0\nH pick hosts 2|1|any owned H not-main\nH assign {mine} C\nalways H assign {mine} {mine.owner}\n', []),   # tb-join
        ('pick-before-handover-any', 'H pick mine Linzi|any owned H\nH pick spot 2\nH assign {mine} C\nalways H assign {mine} {mine.owner}\n', []),
        ('pick-after-handover', 'H pick mine Linzi|any owned H\nH assign {mine} C\nH pick hosts 2|1|any owned H\nH attack {hosts}\nalways H assign {mine} {mine.owner}\n', []),
        ('not-owner-host-again', 'H pick mine 0\nH assign {mine} C\nC move {mine} 1 0\nH assign {mine} host\nH move {mine} 1 0\n', []),
        ('same-no-client', 'H x\nexpect-same y\n', ['expect-same-side']),
        ('same-ok', 'H x\nC x\nexpect-same y\n', []),
        ('fset-unsynced', 'H backup-save x\nH fixture-set objective A give\nwait 6\nH choice-print A\nC choice-print A\nexpect-same quests\n', ['fixture-set-unsynced']),
        ('fset-instep', 'H backup-save x\nH fixture-set objective A give\nwait 10\nexpect-instep 90\nH choice-print A\nC choice-print A\nexpect-same quests\n', []),
        ('main-joined-answer', 'H pick mine 0|any\nH assign {mine} C\nH backup-save x\nH dialog-open X x\nH answer 0 if-open\nalways H end-dialog\n', ['answer-suggestion']),
        ('main-joined-handed', 'H pick mine 0|any\nH assign {mine} C\nH backup-save x\nH dialog-open X x\nH dlgspeaker hand host\nH answer 0 if-open\nalways H end-dialog\n', []),
        ('other-joined-answer', 'H pick mine 0|any not-main\nH assign {mine} C\nH backup-save x\nH dialog-open X x\nH answer 0 if-open\nalways H end-dialog\n', []),
        ('main-joined-speaker-off', 'H pick mine 0\nH assign {mine} C1\nH feature dlgspeaker off\nH dialog-open X x\nH answer 0 if-open\nalways H end-dialog\nalways H feature dlgspeaker on\n', []),
        ('buy-no-gold', 'H need vendor 300\nC buy\n', ['buy-no-gold']),
        ('buy-gold', 'H need vendor 300\nH reward gold 500\nC buy\n', []),
        ('buyback-no-gold', 'C sell-mark\nC buyback\n', ['buy-no-gold']),
        ('buyback-gold', 'H reward gold 500\nC sell-mark\nC buyback\n', []),
        ('ids-no-spawn', 'H units\nC ids-expect-same 1\n', ['ids-no-summon']),
        ('ids-spawn', 'H spawn enemy near 1 dist 8\nretry 20 C spawn-check\nC ids-expect-same 1\n', []),
        ('ids-after-mark', 'H spawn enemy near 1 dist 8\nC ids-mark\nC ids-expect-same 1\n', ['ids-no-summon']),
        ('short-journey', 'retry 300 H map-ready road\nH map-encounters off\nH map-go far\nC1 rejoin 25\nretry 180 H map-state arrived\nalways H map-encounters restore\n', ['short-journey']),
        ('far-journey', '# players: 3\nretry 300 H map-ready road far\nH map-encounters off\nH map-go far\nC2 soak-drop\nretry 180 H map-state arrived\nalways H map-encounters restore\n', []),
        ('drop-after-arrival', '# players: 3\nretry 300 H map-ready road\nH map-encounters off\nH map-go far\nretry 180 H map-state arrived\nC2 soak-drop\nalways H map-encounters restore\n', []),
        ('arrival-fight', 'H backup-save x\nH goto-area JamandisMansion_Enter\nretry 120 C expect-with-host\nretry 30 H fixture-save t\n', ['arrival-fight']),   # PC fixture job 2026-12-15 build-prologue-hall
        ('arrival-fight-ended', 'H backup-save x\nH goto-area JamandisMansion_Enter\nH clear-enemies 80\nretry 60 H cleanup fight\nretry 30 H fixture-save t\n', []),
        ('arrival-fight-other', 'H backup-save x\nH goto-area JamandisMansionThroneroom_Enter\nretry 30 H fixture-save t\n', []),
        ('arrival-open', 'H goto-area CapitalSquare_EntranceFromGlobalMap try\nretry 120 C expect-with-host\nexpect-instep 60\n', ['arrival-dialog']),
        ('arrival-jason', 'H goto-area EnterPoint_JasonTrip\nwait 20\nretry 120 C expect-with-host\nexpect-instep 90\n', ['arrival-dialog']),   # PC job 2026-12-16-r15-rerun key-chest
        ('arrival-jason-closed', 'H goto-area EnterPoint_JasonTrip\nwait 20\nretry 60 H fixture-dialog-close after-cutscene\nexpect-instep 90\n', []),
        ('arrival-closed', 'H goto-area CapitalSquare_EntranceFromGlobalMap try\nretry 60 H fixture-dialog-close after-cutscene\nexpect-instep 60\n', []),
        ('arrival-other-area', 'H goto-area OldSycamoreOutdoor_Enter try\nexpect-instep 60\n', []),
        ('arrival-list', 'H goto-area list CapitalSquare\nexpect-instep 60\n', []),
        ('instep-in-dialog', 'H dialog-open X y\nH answer 0 if-open\nH dialog-state\nC dialog-state\nexpect-same cue\nexpect-instep 30\nalways H end-dialog\n', ['instep-in-dialog']),
        ('instep-after-end', 'H dialog-open X y\nH dialog-state\nC dialog-state\nexpect-same cue\nH end-dialog\nwait 4\nexpect-instep 30\nalways H end-dialog\n', []),
        ('instep-after-answer', 'H dialog-open X y\nH dialog-state\nC dialog-state\nexpect-same cue\nH answer 0 until-closed\nexpect-instep 30\nalways H end-dialog\n', []),
        ('cast-short', 'H ability-add 1 HoldPerson dc 60\nH ability-use 1 HoldPerson at spawned\nretry 20 H ability-buffs spawned HoldPerson expect on\nretry 30 C roundsave-state expect left\nalways H ability-add 1 HoldPerson off\n', ['cast-short']),
        ('cast-kept', 'H ability-add 1 HoldPerson dc 60\nH ability-use 1 HoldPerson at spawned\nretry 20 H ability-buffs spawned HoldPerson expect on keep\nretry 30 C roundsave-state expect left\nalways H ability-add 1 HoldPerson off\n', []),
        ('control-lost-order', 'H pick victim 1\nH buff-apply {victim} DominatePersonBuff\nH last-order {victim} expect control lost\nC move {victim} 2 0\nH buff-drop {victim} Dominate\nC move {victim} 2 0\nalways H buff-drop {victim} Dominate\n', ['control-lost-order']),
        ('control-lost-may-cancel', 'H pick victim 1\nH buff-apply {victim} DominatePersonBuff\nH last-order {victim} expect control lost\nC move {victim} 2 0 may-cancel\nH buff-drop {victim} Dominate\nC move {victim} 2 0\nalways H buff-drop {victim} Dominate\n', []),
        ('cast-far', 'H pick hosts 1 caster\nH spawn enemy near {hosts} dist 24\nH ability-use {hosts} HoldPerson at spawned\n', ['cast-walk']),
        ('cast-near', 'H pick hosts 1 caster\nH spawn enemy near {hosts} dist 8\nH ability-use {hosts} HoldPerson at spawned\n', []),
        ('cast-far-unknown', 'H pick a 1 caster\nH spawn enemy near {a} dist 20\nH ability-use {a} 134cb6d492269aa4f8662700ef57449f at enemy\n', ['cast-walk']),
        ('cast-other-anchor', 'H pick a 1\nH pick b 2 caster\nH spawn enemy near {a} dist 24\nH ability-use {b} HoldPerson at spawned\n', []),
        ('kv-two-visits', 'C kingdom-loads mark\nH kingdom-enter\nH kingdom-day 3\nalways H kingdom-leave if-open\nH kingdom-enter\nH kingdom-event start X\nH kingdom-leave if-open\nC kingdom-loads at-most 1\n', ['kingdom-visit-loads']),
        ('kv-remarked', 'C kingdom-loads mark\nH kingdom-enter\nH kingdom-day 3\nalways H kingdom-leave if-open\nC kingdom-loads at-most 1\nC kingdom-loads mark\nH kingdom-enter\nH kingdom-event start X\nH kingdom-leave if-open\nC kingdom-loads at-most 1\n', []),
        ('kv-outside', 'C kingdom-loads mark\nH kingdom-event start X\nwait 5\nexpect-instep 90\nH kingdom-stat Community 80 or-ok\nH kingdom-days 20\nH kingdom-stat Community 80 or-ok\nH kingdom-days 20\nwait 10\nexpect-instep 90\nC kingdom-loads at-most 1\n', ['kingdom-visit-loads']),   # PC job 2026-12-16-r16-rerun dlc-event-guest
        ('kv-outside-remarked', 'C kingdom-loads mark\nH kingdom-event start X\nwait 5\nexpect-instep 90\nC kingdom-loads at-most 1\nC kingdom-loads mark\nH kingdom-stat Community 80 or-ok\nH kingdom-days 20\nwait 10\nexpect-instep 90\nC kingdom-loads at-most 1\n', []),
        ('kv-outside-together', 'C kingdom-loads mark\nH kingdom-assign Regent 1\nH kingdom-day 1\nwait 10\nC kingdom-loads at-most 1\n', []),
        ('kv-look-only', 'C kingdom-loads mark\nH kingdom-enter\nH kingdom-stats\nH kingdom-leave\nC kingdom-loads at-most 0\nalways H kingdom-leave if-open\n', []),
        ('kv-gameover', 'C kingdom-loads mark\nH kingdom-enter\nH kingdom-day 3\nH kingdom-leave\nH kingdom-enter\nH kingdom-day 4\nH kingdom-leave\nretry 30 C expect-host-activity gameover\nC kingdom-loads at-most 1\nalways H kingdom-leave if-open\n', []),
        ('immortal-late', 'H spawn enemy near 1 dist 8\nwait 3\nH unpause\nretry 20 H spawn-check\nH area-immortal spawned\n', ['immortal-late']),
        ('immortal-early', 'H spawn enemy near 1 dist 8\nH area-immortal spawned\nwait 3\nH unpause\n', []),
        ('immortal-buff-mortal', 'H spawn enemy near 1 dist 12\nwait 3\nH ability-use 1 Sleep at spawned\nretry 20 H ability-buffs spawned Sleep expect on\n', ['immortal-late']),
        ('immortal-buff-ok', 'H spawn enemy near 1 dist 12\nH area-immortal spawned damage\nwait 3\nretry 20 H ability-buffs spawned Sleep expect on\n', []),
        ('immortal-cheat-cast', 'H spawn enemy near 1 dist 8\nH area-immortal spawned\nH ability-use 1 HoldPerson at spawned\nretry 20 H ability-buffs spawned HoldPerson expect on\nalways H area-immortal spawned off\n', ['immortal-immune']),
        ('immortal-damage-cast', 'H spawn enemy near 1 dist 8\nH area-immortal spawned damage\nH ability-use 1 HoldPerson at spawned\nretry 20 H ability-buffs spawned HoldPerson expect on\n', []),
        ('immortal-off-cast', 'H spawn enemy near 1 dist 8\nH area-immortal spawned\nwait 1\nH area-immortal spawned off\nH ability-use 1 HoldPerson at enemy\n', []),
        ('attack-mortal', 'H pick mine 0\nH assign {mine} C\nH spawn enemy near {mine} dist 8\nwait 3\nH unpause\nretry 20 C spawn-check\nC attack {mine}\n', ['attack-unprotected']),
        ('attack-hp', 'H pick mine 0\nH assign {mine} C\nH spawn enemy near {mine} dist 8 hp 300\nwait 3\nH unpause\nretry 20 C spawn-check\nC attack {mine}\n', []),
        ('immortal-off-again', 'H spawn enemy near 1 dist 6\nH area-immortal spawned\nwait 2\nH area-immortal spawned off\nwait 2\nH area-immortal spawned\n', []),
        ('feature-left-off', 'H feature safe on\nC feature safe on\nalways H feature all on\n', ['option-not-restored']),
        ('feature-restored', 'H feature safe on\nC feature safe on\nalways H feature all on\nalways C feature all on\n', []),
        ('feature-plain-toggle', 'H feature glide off\nH feature glide on\n', []),
        ('protect-left-on', 'H protect all on\nC protect all off\n', ['option-not-restored']),
        ('spellbook-left-open', 'C ui-spell open 0\nC ui-spell memorize 0 Magic\nalways C ui-inv close\n', ['option-not-restored']),
        ('spellbook-closed', 'C ui-spell open 0\nC ui-spell memorize 0 Magic\nalways C ui-spell close\n', []),
        ('kingdom-left-open', 'H kingdom-enter\nH kingdom-day 1\nH kingdom-leave if-open\n', ['option-not-restored']),
        ('kingdom-closed', 'H kingdom-enter\nalways H kingdom-leave if-open\n', []),
        ('save-in-kingdom', 'H backup-save a\nH kingdom-enter\nH kingdom-day 1\nH backup-save b\nalways H kingdom-leave if-open\n', ['save-in-kingdom']),
        ('save-after-leave', 'H backup-save a\nH kingdom-enter\nH kingdom-day 1\nH kingdom-leave\nwait 30\nH backup-save b\nalways H kingdom-leave if-open\n', []),
        ('save-after-load', 'H backup-save a\nH kingdom-enter\nalways H kingdom-leave if-open\nH backup-load a\nH backup-save b\n', []),
        ('goto-after-fight', 'H loottrig-go any 3\nC take-all\nH goto-area BigNarlmarches_EnterPoint\n', ['goto-after-fight']),   # PC job 2026-12-16 loot-trigger-p2
        ('goto-after-cleanup', 'H loottrig-go any 3\nC take-all\nH cleanup fight\nH goto-area BigNarlmarches_EnterPoint\n', []),
        ('home-no-trip', 'H backup-save x\nH goto-area home\n', ['home-without-trip']),   # PC fixture job 2026-12-15 twins-taldor-leave
        ('home-need-trip', 'H need trip\nH goto-area home force\n', []),
        ('home-trip', 'H goto-area OlegsTradingPost_Enter\nretry 120 C expect-with-host\nH goto-area home\n', []),
        ('scene-trap', 'H trap-stats\n', ['scene-object-unguarded']),
        ('scene-trap-needed', 'H need trap 40\nH trap-stats\n', []),
        ('scene-vendor-spawned', 'H spawn-first Merchant near 1 dist 3\nH vendor-stock nearest\n', []),
        ('scene-enemy', 'H kill-enemy 1 if-any\n', ['scene-object-unguarded']),
        ('crowd-running', 'H crowd-waves 2 6 every 20 near 1 dist 14\nH unpause\nwait 10\nH crowd-count\nC* crowd-count\nexpect-same living 1\nalways H crowd-stop\n', ['crowd-count-running']),
        ('crowd-paused', 'H crowd-waves 2 6 every 20 near 1 dist 14\nH unpause\nwait 10\nH pause\nwait 3\nH crowd-count\nC* crowd-count\nexpect-same living 1\nalways H crowd-stop\n', []),
        ('cast-self', 'H pick a 1 caster\nH spawn enemy near {a} dist 24\nH ability-use {a} HoldPerson at self\n', []),
        ('days-unkept', 'H backup-save k\nH kingdom-days 60\nH kingdom-days 60\n', ['kingdom-days-unkept']),   # PC job 2026-12-16-hollow-rerun kingdom-artisan
        ('days-kept', 'H backup-save k\nH kingdom-stat Loyalty 80 or-ok\nH kingdom-unrest 4 or-ok\nH kingdom-days 60\nH kingdom-unrest 4 or-ok\nH kingdom-days 60\n', []),
        ('days-kept-too-long', 'H backup-save k\nH kingdom-unrest 4 or-ok\nH kingdom-days 100\nH kingdom-days 100\n', ['kingdom-days-unkept']),
        ('days-gameover-wanted', 'H backup-save k\nH kingdom-days 90\nH kingdom-days 90\nretry 30 C expect-host-activity gameover\n', []),
        ('roll-unstarted', 'H kingdom-assign P\nwait 3\nH kingdom-roll P\n', ['kingdom-roll-unstarted']),   # PC job 2026-12-16 ch5-war-clock
        ('roll-started', 'H kingdom-assign P\nH kingdom-day 1\nH kingdom-roll P\n', []),
        ('owned-c-unassigned', 'H pick mine any owned C\n', ['pick-owned-unassigned']),   # PC job 2026-12-16 item-use-answers
        ('owned-c-assigned', 'H pick m 1|any owned H not-main\nH assign {m} C\nH pick mine any owned C\nalways H assign {m} {m.owner}\n', []),
        ('hand-after-note', 'H pick b 1|any not-main\nH dialog-open X x\nretry 10 H dialog-state open-or-note\nH dlgspeaker hand host\nalways H end-dialog\n', ['hand-after-note']),   # PC job 2026-12-16 epilogue-end
        ('deadline-reused', 'H backup-save q\nH objective-start A\nH objective-deadline 20\nwait 40\nC objective-deadline 10\n', ['deadline-reused']),   # PC job 2026-12-16 quest-deadline
        ('gameover-after-end', 'H backup-save g\nH kingdom-event start C51-PitaxWonAndDestroyedYourKingdom\nH kingdom-day 1\nC* gameover-try\nalways H backup-load g\n', ['gameover-try-after-end']),   # PC job 2026-12-16-hollow-rerun ch5-war-clock
        ('gameover-before-end', 'H backup-save g\nC* gameover-try\nH gameover-run\nretry 60 C* expect-host-activity gameover\nalways H backup-load g\n', []),
        ('object-unfixtured', 'H pick mine 0\nH assign {mine} C\nH walkup pick device 30\nalways H assign {mine} {mine.owner}\n', ['object-unfixtured']),   # PC job 2026-12-16 walkup-lever
        ('object-fixtured', '# fixture: prologue-hall chapter 0\nH spot-hidden 80\n', []),
        ('object-travelled', 'H goto-area X_Enter\nretry 120 C expect-with-host\nH keychest pick 45\nC keychest pick 45\nalways H goto-area home\n', []),
        ('layout-unfilled', 'H pick m 1 not-main\nH assign {m} C\nC layout-swap {m} 0 1\nalways H assign {m} {m.owner}\n', ['layout-unfilled']),   # PC job 2026-12-16 layout-keep
        ('layout-filled', 'H pick m 1 not-main\nH assign {m} C\nC layout-fill {m} 0 1\nC layout-swap {m} 0 1\nalways C layout-fill {m} undo\nalways H assign {m} {m.owner}\n', []),
        ('rename-outside', 'C kingdom-try rename\n', ['rename-outside-screen']),   # PC job 2026-12-16 kingdom-view
        ('rename-inside', 'C kingdom-enter view\nretry 60 C kingdom-try screen\nC kingdom-try rename\nC kingdom-leave view\nalways C kingdom-leave if-open view\n', []),
        ('deadline-restarted', 'H backup-save q\nH objective-start A\nH objective-deadline 20\nwait 40\nH objective-start B\nC objective-deadline 10\n', []),
    ]
    bmf = read_manifest('E("ch1-olegs", "b", 1, "OlegsTradingPost", "none", "kingdom no", "w"),\nE("prologue", "b", 0, "T", "none", "kingdom no", "w"),\nE("p-hall", "b", 0, "H", "none", "kingdom no", "w"),\nE("ch4", "b", 4, "*", "none", "kingdom yes", "w"),\nE("dl", "b", -1, "*", "Endless", "kingdom no", "w"),')
    bcases = [   # PC fixture job 2026-12-15 build-prologue-hall
        ('build-p-hall', 'H goto-area X_Enter\nretry 30 H fixture-save p-hall\n', ['build-chapter-base']),
        ('build-p-hall', '# fixture: prologue chapter 0\nH goto-area X_Enter\nretry 30 H fixture-save p-hall\n', []),
        ('build-ch4', 'H fixture-set chapter 4\nH fixture-save ch4\n', []),
        ('build-dl', 'H fixture-preset P\nH fixture-save dl\n', []),
        # PC fixtures job 2026-12-17-fixtures-r18 build-prologue-start: the opening cutscene held the save
        ('build-dl', 'H fixture-preset X_StartGame_Preset\nH fixture-dialog-close\nretry 30 H fixture-save dl\n', ['preset-opening']),
        ('build-dl', 'H fixture-preset X_StartGame_Preset\nretry 420 H answer fresh until-quiet\nretry 30 H fixture-save dl\n', []),
    ]
    bad = 0
    for name, text, want in bcases:
        got = sorted(set(r for _, _, r, _ in lint_text(name, text, bmf)))
        if got != sorted(want): print('selftest FAIL %s: want %s got %s' % (name, want, got)); bad += 1
    for i, (text, want) in enumerate(mcases):
        got = sorted(set(r for _, _, r, _ in lint_text('m%d' % i, text, mf)))
        if got != sorted(want): print('selftest FAIL m%d: want %s got %s' % (i, want, got)); bad += 1
    for name, text, want in cases:
        got = sorted(set(r for _, _, r, _ in lint_text(name, text, {})))
        if got != sorted(want): print('selftest FAIL %s: want %s got %s' % (name, want, got)); bad += 1
    print('scenariolint selftest: %d case(s), %d wrong' % (len(cases) + len(mcases) + len(bcases), bad))
    return 1 if bad else 0

if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
