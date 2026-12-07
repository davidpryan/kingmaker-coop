#if !COOP_STUBS
using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Interaction;
using KingmakerCoop.Net;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botpick" part. Test bot only; nothing here runs for players.
    //
    // `spawn vendor` takes the first vendor blueprint by name, and the one a run in the game got (a book peddler)
    // did not stay on the host (#179). Blueprint names cannot be read outside a running game, so a scenario cannot
    // name one for certain either. This action lets a scenario name several, in order, among the blueprints of one
    // kind, and rule known-bad ones out:
    //
    //   spawn-first <name[|name...]> [vendor|talker|plain-talker|vendor-talker|vendor-plain-talker] [except <part[|part...]>] [words of "spawn"...]   (host)
    //     vendor         only unit blueprints that carry AddVendorItems with a loot table (their own goods)
    //     talker         only unit blueprints that carry DialogOnClick with a conversation that has a first cue and
    //                    does not start by itself when the party comes near (TriggerOnApproach false)
    //     plain-talker   a talker whose conversation is "plain" (rule: Botpick.PlainConversation): its whole graph
    //                    of cues, answers, checks, sequences and pages was read (up to 300 nodes), no line shifts
    //                    the alignment, and the only game action anywhere in it is opening the trade window. Such
    //                    a conversation cannot set a flag, move a quest, give an item or start a fight.
    //     check-talker   a plain talker whose conversation holds at least one skill check (BlueprintCheck)
    //                    (run B on 0.9.4: dialog-check-decide had nobody with a check to talk to)
    //     vendor-talker, vendor-plain-talker   both
    //     The alternatives are tried in order (rules: src/Botpick.cs; "any" = the first of the kind by name). The
    //     blueprint found is spawned by the "spawn" action (its guid is handed on, with the remaining words), so
    //     everything else is as there: the clients make the unit under the host's id. The answer is spawn's own, plus
    //     which name was taken for which alternative, the conversation a talker offers, and up to 12 names of the
    //     kind (for the next run's alternatives). Nothing matched: "skip: ..." with those names.
    //
    // Game members used (2.1.7b, from the member lists and IL; none of this has run in the game):
    //   ResourcesLibrary.GetBlueprints<BlueprintUnit>(), BlueprintScriptableObject.ComponentsArray,
    //   Kingmaker.UnitLogic.Interaction.DialogOnClick (public field Dialog : BlueprintDialog; base
    //   UnitInteractionComponent public field TriggerOnApproach; NoDialogActions), BlueprintDialog.FirstCue.Cues,
    //   .StartActions / .FinishActions / .ReplaceActions; BlueprintCue (OnShow, OnStop, AlignmentShift, Answers,
    //   Continue), BlueprintAnswer (OnSelect, AlignmentShift, NextCue), BlueprintCheck (Success, Fail),
    //   BlueprintAnswersList.Answers, BlueprintCueSequence (Cues, Exit), BlueprintSequenceExit (Answers, Continue),
    //   BlueprintBookPage (Cues, Answers, OnShow); ActionList.Actions.
    //   UnitEntityData.Initialize calls UnitPartInteractions.SetupBlueprintInteractions, which adds the blueprint's
    //   UnitInteractionComponents to the new unit: a spawned unit offers its blueprint's conversation on a click
    //   (DialogOnClick.IsAvailable: its Conditions, and a Dialog with a first cue). No hook, no lookup.
    public partial class GameBridge
    {
#if !COOP_STUBS
        /// <summary>Bot action of this part; null when the words are not it.</summary>
        string BotpickAction(string[] w, Session session)
        {
            if (w[0] != "spawn-first") return null;
            const string usage = "fail: spawn-first <name[|name...]> [vendor|talker|plain-talker|check-talker|vendor-talker|vendor-plain-talker] [except <part[|part...]>] [near <member>] [dist <m>] [enemy|neutral|asis] [hp <n>]";
            if (w.Length < 2) return usage;
            if (session.Mode == SessionMode.Client) return "fail: only the host spawns (clients make the host's unit under its id)";
            int at = 2;
            string kind = "";
            if (at < w.Length && Botpick.Kinds.Contains(w[at])) kind = w[at++];
            string except = "";
            if (at < w.Length && w[at] == "except") { if (at + 1 >= w.Length) return usage; except = w[at + 1]; at += 2; }

            List<BlueprintUnit> candidates = BotpickLib.Candidates(kind);
            List<string> names = BotpickLib.Names(candidates);
            string label = (kind == "" ? "" : kind + " ") + "unit blueprint(s)";
            string used, why;
            int index = Botpick.First(names, w[1], except, out used, out why);
            if (index < 0) return "skip: " + why + " among " + candidates.Count + " " + label + ": " + Botpick.Describe(names);

            BlueprintUnit bp = candidates[index];
            var words = new List<string> { "spawn", bp.AssetGuid };
            for (int i = at; i < w.Length; i++) words.Add(w[i]);
            string answer = BotspawnAction(words.ToArray(), session);
            if (answer == null) return "fail: the spawn action did not answer";
            string talk = BotpickLib.DialogName(bp);
            if (talk != null) { string holds; int checks; bool plain = BotpickLib.Plain(bp, out holds, out checks); talk += " (" + (plain ? "plain" : "NOT plain") + ": " + holds + ", skill checks " + checks + ")"; }
            Log("Co-op: test bot: spawn-first took " + bp.name + " for '" + used + "' among " + candidates.Count + " " + label);
            return answer + "; spawn-first took " + bp.name + " for '" + used + "'" + (talk != null ? ", conversation " + talk : "") + " among " + candidates.Count + " " + label + ": " + Botpick.Describe(names);
        }

        // In a nested class: its lambdas over blueprint types must not become delegate caches of GameBridge itself (tools/coretypes).
        static class BotpickLib
        {
            /// <summary>The conversation a click on a unit of this blueprint starts, or null: none, an empty one, or one that starts on approach.</summary>
            internal static string DialogName(BlueprintUnit bp)
            {
                DialogOnClick click = Click(bp);
                return click == null ? null : click.Dialog.name;
            }

            static DialogOnClick Click(BlueprintUnit bp)
            {
                if (bp == null || bp.ComponentsArray == null) return null;
                foreach (BlueprintComponent c in bp.ComponentsArray)
                {
                    var click = c as DialogOnClick;
                    if (click == null || click.TriggerOnApproach || click.Dialog == null) continue;
                    if (click.Dialog.FirstCue == null || click.Dialog.FirstCue.Cues == null || click.Dialog.FirstCue.Cues.Count == 0) continue;
                    return click;
                }
                return null;
            }

            static void Note(Kingmaker.ElementsSystem.ActionList list, List<string> actions)
            {
                if (list == null || list.Actions == null) return;
                foreach (Kingmaker.ElementsSystem.GameAction a in list.Actions) if (a != null) actions.Add(a.GetType().Name);
            }

            static void Next<T>(IEnumerable<T> nodes, Queue<BlueprintScriptableObject> open) where T : BlueprintScriptableObject
            {
                if (nodes == null) return;
                foreach (T n in nodes) if (n != null) open.Enqueue(n);
            }

            /// <summary>Whether the blueprint's click conversation is plain (Botpick.PlainConversation), and what it holds.
            /// Every node is read, shown now or not: what cannot be said today could be said after a flag changes.</summary>
            internal static bool Plain(BlueprintUnit bp, out string holds, out int checks)
            {
                holds = "no conversation"; checks = 0;
                DialogOnClick click = Click(bp);
                if (click == null) return false;
                var actions = new List<string>();
                bool shift = false;
                Note(click.NoDialogActions, actions);
                Kingmaker.DialogSystem.Blueprints.BlueprintDialog dialog = click.Dialog;
                Note(dialog.StartActions, actions); Note(dialog.FinishActions, actions); Note(dialog.ReplaceActions, actions);
                var visited = new HashSet<BlueprintScriptableObject>();
                var open = new Queue<BlueprintScriptableObject>();
                Next(dialog.FirstCue.Cues, open);
                const int limit = 300;
                while (open.Count > 0 && visited.Count < limit)
                {
                    BlueprintScriptableObject node = open.Dequeue();
                    if (node == null || !visited.Add(node)) continue;
                    if (node.ComponentsArray != null) foreach (BlueprintComponent extra in node.ComponentsArray) if (extra != null) actions.Add("component " + extra.GetType().Name);   // logic attached to a line: not plain
                    var cue = node as Kingmaker.DialogSystem.Blueprints.BlueprintCue;
                    var answer = node as Kingmaker.DialogSystem.Blueprints.BlueprintAnswer;
                    var check = node as Kingmaker.DialogSystem.Blueprints.BlueprintCheck;
                    var list = node as Kingmaker.DialogSystem.Blueprints.BlueprintAnswersList;
                    var sequence = node as Kingmaker.DialogSystem.Blueprints.BlueprintCueSequence;
                    var page = node as Kingmaker.DialogSystem.Blueprints.BlueprintBookPage;
                    var exit = node as Kingmaker.DialogSystem.Blueprints.BlueprintSequenceExit;
                    if (cue != null)
                    {
                        Note(cue.OnShow, actions); Note(cue.OnStop, actions);
                        if (cue.AlignmentShift != null && cue.AlignmentShift.Value != 0) shift = true;
                        Next(cue.Answers, open);
                        if (cue.Continue != null) Next(cue.Continue.Cues, open);
                    }
                    else if (answer != null)
                    {
                        Note(answer.OnSelect, actions);
                        if (answer.AlignmentShift != null && answer.AlignmentShift.Value != 0) shift = true;
                        if (answer.NextCue != null) Next(answer.NextCue.Cues, open);
                    }
                    else if (check != null) { checks++; if (check.Success != null) open.Enqueue(check.Success); if (check.Fail != null) open.Enqueue(check.Fail); }
                    else if (list != null) Next(list.Answers, open);
                    else if (sequence != null) { Next(sequence.Cues, open); if (sequence.Exit != null) open.Enqueue(sequence.Exit); }
                    else if (page != null) { Note(page.OnShow, actions); Next(page.Cues, open); Next(page.Answers, open); }
                    else if (exit != null) { Next(exit.Answers, open); if (exit.Continue != null) Next(exit.Continue.Cues, open); }
                    else actions.Add("unknown node " + node.GetType().Name);   // a node kind this walk does not know: not plain
                }
                bool plain = Botpick.PlainConversation(actions, shift, open.Count == 0, out holds);
                holds = visited.Count + " node(s), " + holds;
                return plain;
            }

            internal static List<BlueprintUnit> Candidates(string kind)
            {
                bool vendor, talker, plainOnly, checkOnly;
                Botpick.KindOf(kind, out vendor, out talker, out plainOnly, out checkOnly);
                var found = new List<BlueprintUnit>();
                var plainOf = new Dictionary<BlueprintUnit, bool>();
                foreach (BlueprintUnit bp in ResourcesLibrary.GetBlueprints<BlueprintUnit>())
                {
                    if (bp == null || bp.name == null) continue;
                    if (vendor && !BotspawnLib.IsVendor(bp, true)) continue;
                    if (talker && DialogName(bp) == null) continue;
                    if (plainOnly || checkOnly)
                    {
                        string holds; int checks; bool plain = Plain(bp, out holds, out checks);
                        if (!Botpick.Fits(plainOnly, checkOnly, plain, checks)) continue;
                        plainOf[bp] = plain;
                    }
                    found.Add(bp);
                }
                found.Sort((a, b) =>
                {
                    bool pa, pb; plainOf.TryGetValue(a, out pa); plainOf.TryGetValue(b, out pb);
                    return Botpick.PlainFirst(pa, a.name, a.AssetGuid, pb, b.name, b.AssetGuid);
                });
                return found;
            }

            internal static List<string> Names(List<BlueprintUnit> blueprints)
            {
                var names = new List<string>();
                foreach (BlueprintUnit bp in blueprints) names.Add(bp.name);
                return names;
            }
        }
#endif
    }
}
