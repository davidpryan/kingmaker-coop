using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.DialogSystem.Blueprints;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "bookchain" part (COVERAGE row "book-chain"). Test bot only: reports, changes nothing, sends
    // nothing, installs no hook. Written 2026-12-08, NOT built against a run in the game (it compiles in the build script;
    // none of it has run).
    //
    //   book-chain [name part]    On every copy. With a name part: the static chain of that conversation (BlueprintDialog,
    //                             found by ResourcesLibrary.GetBlueprints<BlueprintDialog>(), name part case ignored) walked
    //                             from its FirstCue. Without: the open conversation (Game.Instance.DialogController.Dialog)
    //                             walked from its CurrentCue, so the count of skill checks still ahead. One line:
    //                             "ok: chain '<dialog>' cue <name> checks <n> skills <Stat:DC,...> fight <yes|no> hidden <n> acting <name>"
    //                             For expect-same: cue, checks, skills, fight, acting. "checks" falls as the chain is played; a
    //                             copy that took another branch or rolled another outcome shows another cue or count.
    //                             "skip:" when no such conversation or none is open.
    //
    // Game members used (member lists and IL of 2.1.7b): BlueprintCheck (Type: StatType, DC: int, Hidden: bool, Success,
    // Fail, the same fields Botscene's walker already follows), BlueprintDialog.FirstCue.Cues, DialogController.Dialog,
    // .CurrentCue, .ActingUnit. The walk is BotsceneLib.Next (Botscene.cs); a fight is Scenepick.Talk.Fight as found there.
    public partial class GameBridge
    {
#if !COOP_STUBS
        string BotsceneChain(string[] w)
        {
            var d = Dialogs;
            string part = w.Length > 1 ? w[1] : null;
            BlueprintDialog dialog;
            var open = new Queue<BlueprintScriptableObject>();
            string cue = "start";
            if (!string.IsNullOrEmpty(part))
            {
                dialog = ResourcesLibrary.GetBlueprints<BlueprintDialog>().FirstOrDefault(x => x != null && x.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0);
                if (dialog == null) return "skip: no conversation with '" + part + "' in its name";
                if (dialog.FirstCue != null && dialog.FirstCue.Cues != null) foreach (var c in dialog.FirstCue.Cues) open.Enqueue(c);
            }
            else
            {
                dialog = d.Dialog;
                if (dialog == null) return "skip: no conversation is open here";
                if (d.CurrentCue != null) { open.Enqueue(d.CurrentCue); cue = d.CurrentCue.name; }
                // the answers on offer now lead on too
                foreach (BlueprintAnswer a in d.Answers) open.Enqueue(a);
            }
            string chain = BookchainLib.Walk(open);
            var acting = part == null ? d.ActingUnit : null;
            return "ok: chain '" + dialog.name + "' cue " + cue + " " + chain + " acting " + (acting != null ? acting.CharacterName.Replace(" ", "") : "none");
        }

        // A nested class: no lambda over game types lands in GameBridge itself (tools/coretypes).
        static class BookchainLib
        {
            internal static string Walk(Queue<BlueprintScriptableObject> open)
            {
                var talk = new Scenepick.Talk();
                var visited = new HashSet<BlueprintScriptableObject>();
                var skills = new List<string>();
                int checks = 0, hidden = 0;
                while (open.Count > 0 && visited.Count < 800)
                {
                    BlueprintScriptableObject node = open.Dequeue();
                    if (node == null || !visited.Add(node)) continue;
                    var check = node as BlueprintCheck;
                    if (check != null)
                    {
                        checks++;
                        if (check.Hidden) hidden++;
                        skills.Add(check.Type + ":" + check.DC.ToString(CultureInfo.InvariantCulture));
                    }
                    foreach (BlueprintScriptableObject next in BotsceneLib.Next(node, talk)) open.Enqueue(next);
                }
                return "checks " + checks + " skills " + (skills.Count == 0 ? "-" : string.Join(",", skills.ToArray())) + " fight " + (talk.Fight ? "yes" : "no") + " hidden " + hidden;
            }
        }
#endif
    }
}
