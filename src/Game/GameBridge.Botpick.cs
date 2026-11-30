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
    //   spawn-first <name[|name...]> [vendor|talker|vendor-talker] [except <part[|part...]>] [words of "spawn"...]   (host)
    //     vendor         only unit blueprints that carry AddVendorItems with a loot table (their own goods)
    //     talker         only unit blueprints that carry DialogOnClick with a conversation that has a first cue and
    //                    does not start by itself when the party comes near (TriggerOnApproach false)
    //     vendor-talker  both
    //     The alternatives are tried in order (rules: src/Botpick.cs; "any" = the first of the kind by name). The
    //     blueprint found is spawned by the "spawn" action (its guid is handed on, with the remaining words), so
    //     everything else is as there: the clients make the unit under the host's id. The answer is spawn's own, plus
    //     which name was taken for which alternative, the conversation a talker offers, and up to 12 names of the
    //     kind (for the next run's alternatives). Nothing matched: "skip: ..." with those names.
    //
    // Game members used (2.1.7b, from the member lists and IL; none of this has run in the game):
    //   ResourcesLibrary.GetBlueprints<BlueprintUnit>(), BlueprintScriptableObject.ComponentsArray,
    //   Kingmaker.UnitLogic.Interaction.DialogOnClick (public field Dialog : BlueprintDialog; base
    //   UnitInteractionComponent public field TriggerOnApproach), BlueprintDialog.FirstCue.Cues.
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
            const string usage = "fail: spawn-first <name[|name...]> [vendor|talker|vendor-talker] [except <part[|part...]>] [near <member>] [dist <m>] [enemy|neutral|asis] [hp <n>]";
            if (w.Length < 2) return usage;
            if (session.Mode == SessionMode.Client) return "fail: only the host spawns (clients make the host's unit under its id)";
            int at = 2;
            string kind = "";
            if (at < w.Length && (w[at] == "vendor" || w[at] == "talker" || w[at] == "vendor-talker")) kind = w[at++];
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
            Log("Co-op: test bot: spawn-first took " + bp.name + " for '" + used + "' among " + candidates.Count + " " + label);
            return answer + "; spawn-first took " + bp.name + " for '" + used + "'" + (talk != null ? ", conversation " + talk : "") + " among " + candidates.Count + " " + label + ": " + Botpick.Describe(names);
        }

        // In a nested class: its lambdas over blueprint types must not become delegate caches of GameBridge itself (tools/coretypes).
        static class BotpickLib
        {
            /// <summary>The conversation a click on a unit of this blueprint starts, or null: none, an empty one, or one that starts on approach.</summary>
            internal static string DialogName(BlueprintUnit bp)
            {
                if (bp == null || bp.ComponentsArray == null) return null;
                foreach (BlueprintComponent c in bp.ComponentsArray)
                {
                    var click = c as DialogOnClick;
                    if (click == null || click.TriggerOnApproach || click.Dialog == null) continue;
                    if (click.Dialog.FirstCue == null || click.Dialog.FirstCue.Cues == null || click.Dialog.FirstCue.Cues.Count == 0) continue;
                    return click.Dialog.name;
                }
                return null;
            }

            internal static List<BlueprintUnit> Candidates(string kind)
            {
                bool vendor = kind == "vendor" || kind == "vendor-talker", talker = kind == "talker" || kind == "vendor-talker";
                var found = new List<BlueprintUnit>();
                foreach (BlueprintUnit bp in ResourcesLibrary.GetBlueprints<BlueprintUnit>())
                {
                    if (bp == null || bp.name == null) continue;
                    if (vendor && !BotspawnLib.IsVendor(bp, true)) continue;
                    if (talker && DialogName(bp) == null) continue;
                    found.Add(bp);
                }
                found.Sort((a, b) => { int c = string.CompareOrdinal(a.name, b.name); return c != 0 ? c : string.CompareOrdinal(a.AssetGuid, b.AssetGuid); });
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
