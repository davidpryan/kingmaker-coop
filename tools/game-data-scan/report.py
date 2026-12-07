#!/usr/bin/env python3
"""Joins the scan outputs into docs/risks/game-data-types.md (the full per-type table behind
docs/risks/game-data-scan.md). Inputs (none of them game files; keep them in local/):
  lib.tsv    unityscan.py over sharedassets1.assets (the blueprint library)
  scene.tsv  unityscan.py over level* and the other sharedassets*.assets (area scenes); class, objects, files
  hier.tsv   Hier.exe over Assembly-CSharp.dll (base-class chain and the methods each type calls)
Usage: report.py LIB_TSV SCENE_TSV HIER_TSV OUT_MD"""
import sys, re, glob, collections
lib_p, scene_p, hier_p, out_p = sys.argv[1:5]
hier = {}
for l in open(hier_p, encoding='utf8'):
    p = l.rstrip('\n').split('\t')
    if len(p) >= 5: hier[p[0]] = (p[2], p[4])
lib = {}
for i, l in enumerate(open(lib_p, encoding='utf8')):
    p = l.rstrip('\n').split('\t')
    if i and len(p) >= 3: lib[p[0]] = int(p[2])
scene = {}
for i, l in enumerate(open(scene_p, encoding='utf8')):
    p = l.rstrip('\n').split('\t')
    if len(p) >= 3 and p[1].isdigit(): scene[p[0]] = (int(p[1]), int(p[2]))
    elif len(p) >= 4 and p[2].isdigit(): scene[p[0]] = (int(p[2]), int(p[3]))
CATS = [('ContextAction', 'Mechanics.Actions.ContextAction'), ('GameAction', 'ElementsSystem.GameAction'),
        ('Condition', 'ElementsSystem.Condition'), ('Evaluator', 'Evaluator'), ('CutsceneCommand', 'Cutscenes.CommandBase'),
        ('Component', 'Blueprints.BlueprintComponent'), ('Blueprint', 'BlueprintScriptableObject'), ('Scene', 'MonoBehaviour')]
def cat(c):
    ch = hier.get(c, ('', ''))[0]
    for name, key in CATS:
        if key in ch: return name
    return 'Other'
SIG = {'random': r'Random::|Dice::|RuleRoll|RuleSkillCheck|RulePartySkillCheck|PickRandom|Shuffle',
       'rule': r'Rulebook::Trigger|RulebookEventContext', 'travel': r'LoadArea|EnterToArea|Teleport|GlobalMap',
       'units': r'Spawn|CreateUnit|Summon|EntitySpawn|CreateEntity|Recruit',
       'ui': r'UIUtility|MessageBox|ModalMessage|get_UI|UIAccess|ShowWindow|Tutorial|DialogBox',
       'time': r'AdvanceGameTime|TimeController', 'kingdom': r'Kingdom', 'items': r'ItemsCollection|Inventory|Money|AddItem',
       'xp': r'Experience|GainExp', 'save': r'SaveManager|AutoSave|SaveGame'}
root = __file__.rsplit('/tools/', 1)[0]
src = ''
for f in glob.glob(root + '/src/**/*.cs', recursive=True): src += open(f, encoding='utf8', errors='replace').read()
rows = []
for c in set(lib) | set(scene):
    if c.startswith(('UnityEngine', 'TMPro', 'Rewired', 'DG.', 'Ak')): continue
    short = c.split('.')[-1].split('/')[-1]
    calls = hier.get(c, ('', ''))[1]
    s = scene.get(c, (0, 0))
    rows.append((cat(c), c, short, lib.get(c, 0), s[0], s[1], len(re.findall(r'\b' + re.escape(short) + r'\b', src)),
                 ','.join(k for k, p in SIG.items() if re.search(p, calls))))
with open(out_p, 'w', encoding='utf8') as o:
    o.write('# Every game type the content uses (generated)\n\nMade by `tools/game-data-scan/report.py` from a scan of the 2.1.7b '
            'test copy; do not edit by hand. Read `docs/risks/game-data-scan.md` first: it ranks these and says what the '
            'columns mean.\n\nColumns: **library** = instances in the blueprint library (sharedassets1.assets), '
            '**scenes** = instances inside area scenes, **scene files** = how many scene files hold one, **mod** = times '
            'the type\'s short name appears in `src/` (0 means no code names it; it is still subject to the general '
            'corrections), **calls** = what the type\'s own code calls (random, rule, travel, units, ui, time, kingdom, items, '
            'xp, save), from its IL.\n')
    order = ['GameAction', 'ContextAction', 'CutsceneCommand', 'Condition', 'Evaluator', 'Component', 'Blueprint', 'Scene', 'Other']
    for k in order:
        rs = sorted([r for r in rows if r[0] == k], key=lambda r: (-(r[3] + r[4]), r[1]))
        if not rs: continue
        o.write('\n## %s (%d types, %d instances)\n\n| type | library | scenes | scene files | mod | calls |\n|---|---:|---:|---:|---:|---|\n'
                % (k, len(rs), sum(r[3] + r[4] for r in rs)))
        for r in rs:
            o.write('| `%s` | %d | %d | %d | %d | %s |\n' % (r[1].replace('Kingmaker.', ''), r[3], r[4], r[5], r[6], r[7]))
print('rows', len(rows))
