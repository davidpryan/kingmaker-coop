#!/usr/bin/env python3
"""Self-test of check.py on a tiny made-up data set (runs anywhere, also in CI: needs no game data)."""
import gzip, json, os, subprocess, sys, tempfile, zipfile
here = os.path.dirname(os.path.abspath(__file__))
with tempfile.TemporaryDirectory() as d:
    os.makedirs(os.path.join(d, 'bpdump-out2'))
    G = lambda c: c * 32
    names = [(G('a'), 'BlueprintBuff', 'GoodBuff'), (G('b'), 'BlueprintUnit', 'Kobold'), (G('c'), 'BlueprintAreaEnterPoint', 'Cave_Enter'),
             (G('d'), 'BlueprintBuff', 'Calm'), (G('f'), 'BlueprintDialog', 'Talk'), ('c' * 31 + '1', 'BlueprintDialog', 'Rand'), (G('1'), 'BlueprintUnlockableFlag', 'DoorOpen'),
             (G('2'), 'BlueprintKingdomEvent', 'ArcaneRankUpto2'), (G('5'), 'BlueprintAnswer', 'Answer_0001'), (G('6'), 'BlueprintAnswer', 'Answer_0002'),
             (G('7'), 'BlueprintAbility', 'HoldPerson'), (G('8'), 'BlueprintAbility', 'HoldMonster'), (G('0'), 'BlueprintAbility', 'HoldAnimal'),
             (G('4'), 'BlueprintCue', 'Cue_0001'), (G('3'), 'Cutscene', 'Intro'), (G('9'), 'BlueprintQuest', 'Q_Main'), ('d' * 31 + '1', 'BlueprintDialog', 'Gate1'), ('d' * 31 + '2', 'BlueprintCue', 'Cue_0009'),
             ('d' * 31 + '3', 'BlueprintDialog', 'Gate2'), ('d' * 31 + '4', 'BlueprintCue', 'Cue_0010'), ('d' * 31 + '5', 'BlueprintDialog', 'Gate3'), ('d' * 31 + '6', 'BlueprintCue', 'Cue_0011'), ('d' * 31 + '7', 'BlueprintDialog', 'Gate4'), ('d' * 31 + '9', 'BlueprintDialog', 'Gate5'),
             ('a' * 31 + '1', 'BlueprintDialog', 'Mirror'), ('a' * 31 + '6', 'BlueprintAnswer', 'Answer_0016'), ('a' * 31 + '7', 'BlueprintAnswer', 'Answer_0019'),
             ('d' * 31 + 'a', 'BlueprintDialog', 'Gate6'), ('e' * 31 + '1', 'BlueprintCue', 'Cue_0012'), ('f' * 31 + '4', 'BlueprintBuff', 'ThrallBuff'),
             ('b' * 31 + '1', 'BlueprintDialog', 'Gated'), ('b' * 31 + '3', 'BlueprintAnswer', 'Answer_G1'), ('b' * 31 + '4', 'BlueprintAnswer', 'Answer_GC'),
             ('b' * 31 + '6', 'BlueprintDialog', 'Duel')]
    open(os.path.join(d, 'blueprint-names.tsv'), 'w').write(''.join('\t'.join(n) + '\n' for n in names))
    buff = {'guid': G('d'), 'type': 'BlueprintBuff', 'name': 'Calm', 'components': [{'$type': 'BuffStatusCondition', 'Condition': 'Confusion'}]}
    # buff-ends-on-hit (PC rerun round 4 savebuff): Snooze applies SnoozeBuff, which removes itself on incoming damage, like Sleep
    snooze_buff = {'guid': 'f' * 31 + '2', 'type': 'BlueprintBuff', 'name': 'SnoozeBuff', 'components': [{'$type': 'BuffStatusCondition', 'Condition': 'Sleeping'},
                   {'$type': 'AddIncomingDamageTrigger', 'Actions': {'$type': 'ActionList', 'Actions': [{'$type': 'ContextActionRemoveSelf'}]}, 'TriggerOnStatDamageOrEnergyDrain': True}]}
    snooze = {'guid': 'f' * 31 + '1', 'type': 'BlueprintAbility', 'name': 'Snooze', 'components': [{'$type': 'AbilityEffectRunAction', 'Actions': {'$type': 'ActionList', 'Actions': [
              {'$type': 'ContextActionApplyBuff', '$name': 'x', 'Buff': {'$ref': 'f' * 31 + '2', '$type': 'BlueprintBuff', '$name': 'SnoozeBuff'}}]}}]}
    calm_spell = {'guid': 'f' * 31 + '3', 'type': 'BlueprintAbility', 'name': 'CalmSpell', 'components': [{'$type': 'AbilityEffectRunAction', 'Actions': {'$type': 'ActionList', 'Actions': [
              {'$type': 'ContextActionApplyBuff', '$name': 'x', 'Buff': {'$ref': G('d'), '$type': 'BlueprintBuff', '$name': 'Calm'}}]}}]}
    # buff-apply-round-save (PC rerun 2026-12-15 ch5-dominate-owned): ThrallBuff saves each round and removes itself, like DominatePersonBuff
    thrall = {'guid': 'f' * 31 + '4', 'type': 'BlueprintBuff', 'name': 'ThrallBuff', 'components': [{'$type': 'AddFactContextActions', 'Activated': {'$type': 'ActionList', 'Actions': []},
              'NewRound': {'$type': 'ActionList', 'Actions': [{'$type': 'ContextActionSavingThrow', 'Type': 'Will', 'Actions': {'$type': 'ActionList', 'Actions': [
              {'$type': 'ContextActionConditionalSaved', 'Succeed': {'$type': 'ActionList', 'Actions': [{'$type': 'ContextActionRemoveSelf'}]}, 'Failed': {'$type': 'ActionList', 'Actions': []}}]}}]}}]}
    with gzip.open(os.path.join(d, 'bpdump-out2', 'abilities.jsonl.gz'), 'wt') as f: f.write(''.join(json.dumps(o) + '\n' for o in (buff, snooze_buff, snooze, calm_spell, thrall)))
    def rec(t, g, n, fields): return json.dumps({'guid': g, 'type': t, 'name': n, 'fields': fields}) + '\n'
    ref = lambda t, g, n: {'$ref': g, '$type': t, '$name': n}
    with gzip.open(os.path.join(d, 'bpdump-out2', 'quests.jsonl.gz'), 'wt') as f:
        f.write(rec('BlueprintQuestObjective', G('b'), '01_Start', {'m_Quest': ref('BlueprintQuest', G('9'), 'Q_Main')}))
        f.write(rec('BlueprintQuestObjective', '9' * 31 + 'f', '02_Timed', {'m_Quest': ref('BlueprintQuest', G('9'), 'Q_Main'), 'AutoFailDays': 7}))
    with gzip.open(os.path.join(d, 'bpdump-out2', 'cutscenes.jsonl.gz'), 'wt') as f:   # Intro: lock + delay; its end gate holds a dialog start (cutscene-unsafe)
        f.write(json.dumps({'guid': G('3'), 'type': 'Cutscene', 'name': 'Intro', 'fields': {'IsBackground': False, 'm_Tracks': [
            {'m_Commands': [{'$type': 'CommandLockControls'}, {'$type': 'CommandDelay'}], 'm_EndGate': {'$ref': 'a' * 31 + '9', '$type': 'Gate'}, 'm_Repeat': False}]}}) + '\n')
        f.write(json.dumps({'guid': 'a' * 31 + '9', 'type': 'Gate', 'name': 'gate', 'fields': {'m_Tracks': [{'m_Commands': [{'$type': 'CommandStartDialog'}], 'm_EndGate': None, 'm_Repeat': False}]}}) + '\n')
    with gzip.open(os.path.join(d, 'bpdump-out2', 'dialog.jsonl.gz'), 'wt') as f:   # Talk -> Cue_0001 (needs flag DoorOpen) -> Answer_0001
        f.write(rec('BlueprintDialog', G('f'), 'Talk', {'FirstCue': {'Cues': [ref('BlueprintCue', G('4'), 'Cue_0001')]}, 'Conditions': {'Operation': 'And', 'Conditions': []}}))
        f.write(rec('BlueprintCue', G('4'), 'Cue_0001', {'Answers': [ref('BlueprintAnswer', G('5'), 'Answer_0001')], 'Conditions': {'$type': 'ConditionsChecker', 'Operation': 'And', 'Conditions': [
            {'$type': 'FlagUnlocked', 'Not': False, 'ConditionFlag': ref('BlueprintUnlockableFlag', G('1'), 'DoorOpen'), 'ExceptSpecifiedValues': False, 'SpecifiedValues': []}]}}))
        D = lambda n: 'd' * 31 + str(n)
        chk = lambda c: {'$type': 'ConditionsChecker', 'Operation': 'And', 'Conditions': [c]}
        for dn, cn, cond in ((1, 2, {'$type': 'CurrentChapter', 'Not': False, 'Chapter': 3}),
                             (3, 4, {'$type': 'QuestStatus', 'Not': False, 'Quest': ref('BlueprintQuest', G('9'), 'Q_Main'), 'State': 'Started'}),
                             (5, 6, {'$type': 'CurrentChapter', 'Not': True, 'Chapter': 3})):   # Gate1 needs chapter 3, Gate2 a started Q_Main, Gate3 not chapter 3
            f.write(rec('BlueprintDialog', D(dn), 'Gate%d' % ((dn + 1) // 2), {'FirstCue': {'Cues': [ref('BlueprintCue', D(cn), 'C')]}, 'Conditions': {'Operation': 'And', 'Conditions': []}}))
            f.write(rec('BlueprintCue', D(cn), 'C%d' % cn, {'Conditions': chk(cond)}))
        # Gate4: its own Conditions need DoorOpen unlocked (FirstMirror_HATEOT_dialog and MirrorOrder, rerun 2026-12-14)
        f.write(rec('BlueprintDialog', D(7), 'Gate4', {'FirstCue': {'Cues': [ref('BlueprintCue', D(8), 'C')]}, 'Conditions': chk(
            {'$type': 'FlagUnlocked', 'Not': False, 'ConditionFlag': ref('BlueprintUnlockableFlag', G('1'), 'DoorOpen'), 'ExceptSpecifiedValues': False, 'SpecifiedValues': [0]}),
            'FinishActions': {'Actions': [{'$type': 'UnlockFlag', 'flag': ref('BlueprintUnlockableFlag', G('1'), 'DoorOpen'), 'flagValue': 1}]}}))
        f.write(rec('BlueprintCue', D(8), 'C8', {'Conditions': {'$type': 'ConditionsChecker', 'Operation': 'And', 'Conditions': []}}))
        # Gate5 needs DoorOpen 2, else ReplaceActions set it to 0; Gate4's FinishActions set 1 (ThirdMirror after FirstMirror, rerun round 2)
        # Gate6: no own Conditions, one first cue shown once (FirstMirror_HATEOT_dialog's Cue_0001, rerun round 3 2026-12-14)
        f.write(rec('BlueprintDialog', 'd' * 31 + 'a', 'Gate6', {'FirstCue': {'Cues': [ref('BlueprintCue', 'e' * 31 + '1', 'Cue_0012')]}, 'Conditions': {'Operation': 'And', 'Conditions': []}}))
        f.write(rec('BlueprintCue', 'e' * 31 + '1', 'Cue_0012', {'ShowOnce': True, 'ShowOnceCurrentDialog': False, 'Conditions': {'Operation': 'And', 'Conditions': []}}))
        f.write(rec('BlueprintDialog', 'd' * 31 + '9', 'Gate5', {'FirstCue': {'Cues': [ref('BlueprintCue', D(8), 'C')]}, 'Conditions': chk(
            {'$type': 'FlagUnlocked', 'Not': False, 'ConditionFlag': ref('BlueprintUnlockableFlag', G('1'), 'DoorOpen'), 'ExceptSpecifiedValues': False, 'SpecifiedValues': [2]}),
            'ReplaceActions': {'Actions': [{'$type': 'UnlockFlag', 'flag': ref('BlueprintUnlockableFlag', G('1'), 'DoorOpen'), 'flagValue': 0}]}}))
        # Answer_0001 -> CueX (needs objective 01_Start started) else CueY (answer-plays)
        f.write(rec('BlueprintAnswer', G('5'), 'Answer_0001', {'NextCue': {'Cues': [ref('BlueprintCue', '9' * 31 + 'e', 'CueX'), ref('BlueprintCue', '9' * 31 + 'f', 'CueY')]}}))
        f.write(rec('BlueprintCue', '9' * 31 + 'e', 'CueX', {'Conditions': chk({'$type': 'ObjectiveStatus', 'Not': False, 'QuestObjective': ref('BlueprintQuestObjective', G('b'), '01_Start'), 'State': 'Started'})}))
        f.write(rec('BlueprintCue', '9' * 31 + 'f', 'CueY', {'Conditions': {'$type': 'ConditionsChecker', 'Operation': 'And', 'Conditions': []}}))
        f.write(rec('BlueprintAnswer', G('6'), 'Answer_0002', {}))
        # Rand: one answer with a random speaker, one where the player chooses (no-random-answer, no-choose-answer; PC job 2026-12-16-hollow68)
        f.write(rec('BlueprintDialog', 'c' * 31 + '1', 'Rand', {'FirstCue': {'Cues': [ref('BlueprintCue', 'c' * 31 + '2', 'Cue_R')]}, 'Conditions': {'Operation': 'And', 'Conditions': []}}))
        f.write(rec('BlueprintCue', 'c' * 31 + '2', 'Cue_R', {'Answers': [ref('BlueprintAnswer', 'c' * 31 + '3', 'Answer_R'), ref('BlueprintAnswer', 'c' * 31 + '4', 'Answer_M')], 'Conditions': {'Operation': 'And', 'Conditions': []}}))
        f.write(rec('BlueprintAnswer', 'c' * 31 + '3', 'Answer_R', {'CharacterSelection': {'SelectionType': 'Random'}}))
        f.write(rec('BlueprintAnswer', 'c' * 31 + '4', 'Answer_M', {'CharacterSelection': {'SelectionType': 'Manual'}}))
        # cutscene-unreached (PC run 2026-12-16 ch6-house-mirrors): Mirror: M1 -Continue-> M2 (answers Answer_0016 back to M1,
        # Answer_0019 to MC, whose OnShow plays a cutscene), as ThirdMirror_HATEOT_dialog
        A = lambda c: 'a' * 31 + c
        f.write(rec('BlueprintDialog', A('1'), 'Mirror', {'FirstCue': {'Cues': [ref('BlueprintCue', A('2'), 'M1')]}, 'Conditions': {'Operation': 'And', 'Conditions': []}}))
        f.write(rec('BlueprintCue', A('2'), 'M1', {'Continue': {'Cues': [ref('BlueprintCue', A('3'), 'M2')]}, 'Answers': []}))
        f.write(rec('BlueprintCue', A('3'), 'M2', {'Answers': [ref('BlueprintAnswersList', A('4'), 'AL')]}))
        f.write(rec('BlueprintAnswersList', A('4'), 'AL', {'Answers': [ref('BlueprintAnswer', A('6'), 'Answer_0016'), ref('BlueprintAnswer', A('7'), 'Answer_0019')]}))
        f.write(rec('BlueprintAnswer', A('6'), 'Answer_0016', {'NextCue': {'Cues': [ref('BlueprintCue', A('2'), 'M1')]}}))
        f.write(rec('BlueprintAnswer', A('7'), 'Answer_0019', {'NextCue': {'Cues': [ref('BlueprintCue', A('5'), 'MC')]}}))
        f.write(rec('BlueprintCue', A('5'), 'MC', {'OnShow': {'Actions': [{'$type': 'PlayCutscene', 'Cutscene': ref('Cutscene', G('3'), 'Intro')}]}}))
        # seek-gated (PC job 2026-12-16-hollow-rerun dialog-check): Gated: GQ (answers Answer_G1 back to GQ, Answer_GC to a skill check,
        # shown only after Answer_G1), as Dialogue_Start-NEW_Oleg-Tuskgutter's Answer_0012 behind Answer_0010
        B = lambda c: 'b' * 31 + c
        f.write(rec('BlueprintDialog', B('1'), 'Gated', {'FirstCue': {'Cues': [ref('BlueprintCue', B('2'), 'GQ')]}, 'Conditions': {'Operation': 'And', 'Conditions': []}}))
        f.write(rec('BlueprintCue', B('2'), 'GQ', {'Answers': [ref('BlueprintAnswer', B('3'), 'Answer_G1'), ref('BlueprintAnswer', B('4'), 'Answer_GC')]}))
        f.write(rec('BlueprintAnswer', B('3'), 'Answer_G1', {'NextCue': {'Cues': [ref('BlueprintCue', B('2'), 'GQ')]}}))
        f.write(rec('BlueprintAnswer', B('4'), 'Answer_GC', {'NextCue': {'Cues': [ref('BlueprintCheck', B('5'), 'Check_1')]}, 'ShowConditions': {'$type': 'ConditionsChecker', 'Operation': 'Or', 'Conditions': [
            {'$type': 'AnswerSelected', '$name': 'x', 'Not': False, 'Answer': ref('BlueprintAnswer', B('3'), 'Answer_G1'), 'CurrentDialog': False}]}}))
        f.write(rec('BlueprintCheck', B('5'), 'Check_1', {'Type': 'CheckDiplomacy', 'DC': 12}))
        # cross-closes (PC job 2026-12-16-hollow-rerun ch1-stag-lord-choice-4): Duel: one line DQ, each answer to a closing line, as StagLordAfterFight
        f.write(rec('BlueprintDialog', B('6'), 'Duel', {'FirstCue': {'Cues': [ref('BlueprintCue', B('7'), 'DQ')]}, 'Conditions': {'Operation': 'And', 'Conditions': []}}))
        f.write(rec('BlueprintCue', B('7'), 'DQ', {'Answers': [ref('BlueprintAnswer', B('8'), 'Answer_D1'), ref('BlueprintAnswer', B('9'), 'Answer_D2')]}))
        f.write(rec('BlueprintAnswer', B('8'), 'Answer_D1', {'NextCue': {'Cues': [ref('BlueprintCue', B('a'), 'DE1')]}}))
        f.write(rec('BlueprintAnswer', B('9'), 'Answer_D2', {'NextCue': {'Cues': [ref('BlueprintCue', B('b'), 'DE2')]}}))
        f.write(rec('BlueprintCue', B('a'), 'DE1', {'Answers': [], 'Continue': {'Cues': []}}))
        f.write(rec('BlueprintCue', B('b'), 'DE2', {'Answers': [], 'Continue': {'Cues': []}}))
    os.makedirs(os.path.join(d, 'fixtures'))
    with zipfile.ZipFile(os.path.join(d, 'fixtures', 'Manual_1_Coop_fixture_in-cave.zks'), 'w') as z:   # a save with no flags
        z.writestr('header.json', json.dumps({'Area': G('9'), 'SystemSaveTime': '2026'})); z.writestr('player.json', json.dumps({'Chapter': 1, 'm_QuestBook': {'PersistentQuests': []}, 'm_UnlockableFlags': {'m_UnlockedFlags': []}}))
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
        # second batch (2026-12-10): names against the game data
        ('H get-flag doorOPEN', None), ('H get-flag DoorShut', 'flag-missing'), ('H set-flag Nope 1', 'flag-missing'),
        ('H fixture-set objective 01_Start give', None), ('H fixture-set objective Q_Main/01_Start give', None), ('H fixture-set objective 99_Start give', 'objective-missing'),
        ('H objective-start 01_start', None), ('H objective-start Timed', None), ('H objective-start 01_', 'objective-start-none'), ('H objective-start any', None),   # PC job 2026-12-16 quest-fails-event
        ('H dialog-open Talk bk', None), ('H dialog-open Chat bk', 'dialog-missing'),
        ('H dialog-open Talk bk\nH answer Answer_0001 walk', None), ('H dialog-open Talk bk\nH answer Answer_0002 walk', 'answer-unreachable'), ('H answer Answer_0009', 'answer-missing'),
        ('H dialog-open Talk bk\nretry 40 H dlgactor-seek', 'no-random-answer'), ('H dialog-open Rand bk\nretry 40 H dlgactor-seek', None),   # raven-refuse-name 2026-12-16
        ('H book-start book Talk bk\nretry 30 H book-to-choose', 'no-choose-answer'), ('H book-start book Rand bk\nretry 30 H book-to-choose', None),   # dlc2-bulette-flag
        ('H book-start book Talk bk\nC book-answer choose {m}', 'no-choose-answer'), ('H book-start book Talk bk\nH goto-area Cave_Enter\nretry 30 H book-to-choose', None),
        ('H play-cutscene Intro', 'cutscene-unsafe'), ('H play-cutscene Intro here', 'cutscene-unsafe'),   # PC job 2026-12-16 cutscene: WereratLeader's end gate starts a dialog
        ('H play-cutscene Intro force', None), ('H play-cutscene Outro force', 'cutscene-missing'), ('H play-cutscene last', None),
        ('H ability-use {c} HoldPerson at enemy', None), ('H ability-use {c} Nope at enemy', 'ability-missing'), ('H ability-add {c} Hold', 'ability-ambiguous'), ('H ability-add {c} ' + G('7'), None),
        ('H ability-add {c} ' + G('b'), 'guid-type'), ('H npc-fate Kob', None), ('H npc-fate Zzz', 'unit-part-missing'),
        ('H ability-buffs spawned Snooze expect on', 'buff-ends-on-hit'), ('H ability-buffs spawned Snooze expect off', None), ('H ability-buffs spawned Snooze', None),
        ('H ability-buffs spawned CalmSpell expect on', None),
        ('H buff-apply {v} ThrallBuff', 'buff-apply-round-save'), ('H buff-apply {v} ThrallBuff dc 99', None), ('H buff-apply {v} GoodBuff', None),
        ('H flags-print Door|zzz', None), ('H flags-print zzz|yyy', 'filter-empty'), ('H quest-print Q_Ma', None), ('H quest-print Nope', 'filter-empty'),
        ('H list-dialogs book Tal', None), ('H list-dialogs book Zzz', 'filter-empty'), ('H kingdom-assign RankUpto2', None), ('H kingdom-roll audience', 'kingdom-event-missing'),
        ('H give ' + G('a') + ' 2', 'guid-type'), ('H play-cutscene ' + G('3'), None),
        ('# fixture: in-cave chapter 1\nH dialog-open Talk bk', 'dialog-closed'),   # the save holds no DoorOpen flag: Cue_0001 cannot play
        ('# fixture: in-cave chapter 1\nH dialog-open Gate1 bk', 'dialog-closed'), ('# fixture: in-cave chapter 1\nH dialog-open Gate2 bk', 'dialog-closed'),
        ('# fixture: in-cave chapter 1\nH dialog-open Gate3 bk', None),
        ('# fixture: in-cave chapter 1\nH set-flag DoorOpen 1\nC* set-flag DoorOpen 1\nH dialog-open Talk bk', None),
        ('# fixture: in-cave chapter 1\nH fixture-set flag DoorOpen\nwait 10\nexpect-instep 90\nH dialog-open Talk bk', None),
        # dialog-flag-host-only, dialog-start-unread (rerun 2026-12-14: dlc2-centaur-check client cue 'none', ch6-house-mirrors never began)
        ('H set-flag DoorOpen 1\nH dialog-open Talk bk', 'dialog-flag-host-only'),
        ('H set-flag DoorOpen 1\nwait 4\nretry 10 H dialog-state open\nH dialog-open Talk bk', 'dialog-flag-host-only'),
        ('H set-flag DoorOpen 1\nC set-flag DoorOpen 1\nH dialog-open Talk bk', None),
        ('always H set-flag DoorOpen 0\nH dialog-open Talk bk', None),
        ('H dialog-open Gate4 bk', 'dialog-start-unread'),
        ('H fixture-check flag DoorOpen 0\nH dialog-open Gate4 bk', None),
        ('H fixture-set flag DoorOpen 0\nwait 10\nexpect-instep 90\nH dialog-open Gate4 bk', None),
        ('# fixture: in-cave chapter 1\nH dialog-open Gate4 bk', 'dialog-closed'),
        # dialog-replaced (rerun round 2, 2026-12-14: ch6-house-mirrors waited for ThirdMirror_HATEOT_dialog to open with MirrorOrder 1)
        ('H fixture-check flag DoorOpen 0\nH dialog-open Gate4 bk\nH end-dialog\nH dialog-open Gate5 bk\nretry 10 H dialog-state open', 'dialog-replaced'),
        ('H fixture-check flag DoorOpen 0\nH dialog-open Gate4 bk\nH end-dialog\nH dialog-open Gate5 bk\nH dialog-state open-or-note', None),
        ('H fixture-check flag DoorOpen 0\nH dialog-open Gate4 bk\nH end-dialog\nH dialog-open Gate5 bk\nH dialog-open Gate4 bk\nretry 10 H dialog-state open', None),
        ('H fixture-check flag DoorOpen 2\nH dialog-open Gate5 bk\nretry 10 H dialog-state open', None),
        ('H fixture-check flag DoorOpen 0\nH dialog-open Gate4 bk\nH backup-load bk\nH dialog-open Gate5 bk\nretry 10 H dialog-state open', None),
        # dialog-replaced by a ShowOnce first cue already shown (rerun round 3, 2026-12-14: FirstMirror_HATEOT_dialog opened twice)
        ('H dialog-open Gate6 bk\nretry 10 H dialog-state open\nH end-dialog\nH dialog-open Gate6 bk\nretry 10 H dialog-state open', 'dialog-replaced'),
        ('H dialog-open Gate6 bk\nretry 10 H dialog-state open\nH end-dialog\nH dialog-open Gate6 bk\nretry 10 H dialog-state open-or-note', None),
        ('H dialog-open Gate6 bk\nretry 10 H dialog-state open\nH backup-load bk\nH dialog-open Gate6 bk\nretry 10 H dialog-state open', None),
        ('H dialog-open Gate6 bk\nretry 10 H dialog-state open', None),
        # answer-plays (2026-12-14, ch1-end-chapter-switch: Answer_0023 played the no-switch cues on a save without 07_ReportToKesten)
        ('# assume: answer-plays Answer_0001 CueX\nH fixture-check objective 01_Start started\nH dialog-open Talk bk\nH answer Answer_0001 walk', None),
        ('# assume: answer-plays Answer_0001 CueX\nH fixture-check objective 01_Start none\nH dialog-open Talk bk\nH answer Answer_0001 walk', 'answer-plays'),
        ('# assume: answer-plays Answer_0001 CueY\nH fixture-check objective 01_Start none\nH dialog-open Talk bk\nH answer Answer_0001 walk', None),
        ('H dialog-open Mirror bk\nH answer 0 if-open\nH answer 0 if-open\nH cutscene-last', 'cutscene-unreached'),
        ('H dialog-open Mirror bk\nretry 40 H answer Answer_0019 walk\nH cutscene-last need Intro', None),
        ('H dialog-open Mirror bk\nH answer 0\nH answer 1\nH cutscene-last', None),
        ('H dialog-open Talk bk\nH answer 0\nH cutscene-last', None),   # no cutscene anywhere in Talk: nothing to say
        ('H dialog-open Gated bk\nretry 20 H answer seek check if-open', 'seek-gated'),
        ('H dialog-open Gated bk\nretry 20 H answer Answer_G1 walk\nwait 3\nretry 20 H answer seek check if-open', None),
        ('H dialog-open Mirror bk\nretry 20 H answer seek check if-open', None),   # no check at all: not this rule's business
        ('H dialog-open Duel bk\nC answer 1 if-open\nH answer 0 if-open\nwait 4\nC answer 0 if-open', 'cross-closes'),
        ('H dialog-open Duel bk\nC2 answer 1 if-open\nH answer 0 if-open\nwait 4\nH dialog-state\nC3 answer 0 if-open', 'cross-closes'),
        ('H dialog-open Duel bk\nC answer 1 if-open\nH answer 0 if-open\nwait 4\nretry 15 C answer 0 until-closed', None),
        ('H dialog-open Duel bk\nC answer 1 if-open\nwait 4\nH answer 0 if-open\nwait 4\nC answer 0 if-open', None),   # not crossed
        ('H dialog-open Mirror bk\nC answer 1 if-open\nH answer 0 if-open\nwait 4\nC answer 0 if-open', None),   # more than one line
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
