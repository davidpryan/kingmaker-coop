using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.DialogSystem.Blueprints;
using Kingmaker.DialogSystem.State;
using Kingmaker.Kingdom;
using Kingmaker.Kingdom.Blueprints;
using Kingmaker.Kingdom.Tasks;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botmemory" part. Test bot only: reports, changes nothing, sends nothing, installs no hook.
    // Written 2026-12-08 for three scenarios (auto-check-memory, soul-jar-choice, alliance-projects). NOT built against
    // a run in the game; the members were read from the IL of Assembly-CSharp.dll 2.1.7b (ikdasm):
    //   Player.Dialog (DialogState) with public fields SelectedAnswers (HashSet<BlueprintAnswer>), AnswerChecks
    //   (Dictionary<BlueprintAnswer, CheckResult>, CheckResult = Passed 0 / Failed 1: the game's memory of a skill check),
    //   ShownDialogs (HashSet<BlueprintDialog>), ShownCues, ShownAnswerLists.
    //   KingdomTimelineManager.CanStartEventInRegion(BlueprintKingdomEventBase, RegionState) (as BotKingdomEvent uses it).
    // Names read from the game's blueprint list: dialogs SoulJars_bookevent, VordakaiTombLevel2_VordakaiSoulJars; flags
    // SoulJarsReleased, SoulJarsSold, VordakaiSaved, VordakaiDefeated; project SellingSoulJars; projects of the alliance answer
    // (StrategicPartnershipBrevoy, TradingWithSurtova, AldoriFightingSchool, ClosedBorders, ...).
    //
    //   check-memory [part|part]   "ok: memory checks <n:hash> selected <n:hash> dialogs <n:hash>": what the game remembers of the
    //                              conversations here: answer=Passed|Failed (AnswerChecks), the selected answers, the dialogs shown.
    //                              Only entries whose name holds a part (none: all). For "expect-same checks" (or selected, dialogs).
    //   project-list [part|part]   "ok: projects offered <n:hash> started <n:hash> finished <n:hash>": the kingdom's projects
    //                              (BlueprintKingdomProject): offered = the game's own CanStartEventInRegion is true in some claimed
    //                              region; started = in ActiveEvents; finished = in FinishedEvents. n/a without a kingdom.
    //   soul-jar                   "ok: souljar flags <n:hash> answers <n:hash> dialogs <n:hash> offered <n:hash> started <n:hash>
    //                              finished <n:hash>": the soul-jar choice (flags SoulJars*/Vordakai*, selected answers and dialogs
    //                              with "Jar", the SellingSoulJars project) on this copy.
    // The entries are in the log ("Co-op: test bot: check-memory checks 2: ...") so two logs can be compared.
    public partial class GameBridge
    {
        #region botmemory
#if !COOP_STUBS
        string BotMemory(string[] w)
        {
            if (w.Length == 0) return null;
            if (w[0] == "check-memory") return BotMemoryChecks(Storychoice.Parts(w, 1));
            if (w[0] == "project-list") return BotMemoryProjects(Storychoice.Parts(w, 1), "projects");
            if (w[0] == "soul-jar") return BotMemorySoulJar();
            return null;
        }

        string MemoryToken(string name, List<string> entries)
        {
            if (entries != null) Log("Co-op: test bot: " + Storychoice.LogText(name, entries));
            return entries == null ? "n/a" : Storychoice.Token(entries);
        }

        static List<string> MemoryChecks(DialogState d, string[] parts)
        {
            var all = new List<KeyValuePair<string, string>>();
            foreach (KeyValuePair<BlueprintAnswer, CheckResult> kv in d.AnswerChecks)
                if (kv.Key != null) all.Add(new KeyValuePair<string, string>(ChoiceName(kv.Key), kv.Value.ToString()));
            return Storychoice.Select(all, parts);
        }

        static List<string> MemorySelected(DialogState d, string[] parts)
        {
            var all = new List<KeyValuePair<string, string>>();
            foreach (BlueprintAnswer a in d.SelectedAnswers)
                if (a != null) all.Add(new KeyValuePair<string, string>(ChoiceName(a), "selected"));
            return Storychoice.Select(all, parts);
        }

        static List<string> MemoryDialogs(DialogState d, string[] parts)
        {
            var all = new List<KeyValuePair<string, string>>();
            foreach (BlueprintDialog b in d.ShownDialogs)
                if (b != null) all.Add(new KeyValuePair<string, string>(ChoiceName(b), "shown"));
            return Storychoice.Select(all, parts);
        }

        string BotMemoryChecks(string[] parts)
        {
            DialogState d = Game.Instance.Player.Dialog;
            if (d == null) return "skip: this copy has no dialog state";
            string a = MemoryToken("check-memory checks", MemoryTry(d, parts, 0));
            string b = MemoryToken("check-memory selected", MemoryTry(d, parts, 1));
            string c = MemoryToken("check-memory dialogs", MemoryTry(d, parts, 2));
            return "ok: memory checks " + a + " selected " + b + " dialogs " + c;
        }

        List<string> MemoryTry(DialogState d, string[] parts, int which)
        {
            try { return which == 0 ? MemoryChecks(d, parts) : which == 1 ? MemorySelected(d, parts) : MemoryDialogs(d, parts); }
            catch (Exception ex) { Log("Co-op: test bot: check-memory part " + which + " could not be read: " + ex.GetType().Name + " " + ex.Message); return null; }
        }

        // Offered / started / finished kingdom projects. Not filtered by claimed region count; a copy without a kingdom answers n/a.
        string BotMemoryProjects(string[] parts, string label)
        {
            List<string> offered = null, started = null, finished = null;
            try
            {
                if (!KingdomState.Founded) { offered = null; }
                else
                {
                    KingdomState k = KingdomState.Instance;
                    var allOffered = new List<KeyValuePair<string, string>>();
                    var manager = new KingdomTimelineManager();
                    foreach (BlueprintKingdomProject bp in Kingmaker.Blueprints.ResourcesLibrary.GetBlueprints<BlueprintKingdomProject>())
                    {
                        if (bp == null || bp.name == null || !Storychoice.Matches(bp.name, parts)) continue;
                        bool can = false;
                        foreach (RegionState r in k.Regions)
                        {
                            if (r == null || !r.IsClaimed) continue;
                            try { if (manager.CanStartEventInRegion(bp, r)) { can = true; break; } }
                            catch (Exception) { }
                        }
                        if (can) allOffered.Add(new KeyValuePair<string, string>(bp.name, "offered"));
                    }
                    offered = Storychoice.Select(allOffered, parts);
                    var allStarted = new List<KeyValuePair<string, string>>();
                    foreach (KingdomEvent e in k.ActiveEvents)
                        if (e != null && !e.IsFinished && (object)e.EventBlueprint is BlueprintKingdomProject) allStarted.Add(new KeyValuePair<string, string>(ChoiceName(e.EventBlueprint), "active"));
                    started = Storychoice.Select(allStarted, parts);
                    var allDone = new List<KeyValuePair<string, string>>();
                    foreach (var e in k.FinishedEvents)
                        if (e != null && (object)e.Event is BlueprintKingdomProject) allDone.Add(new KeyValuePair<string, string>(ChoiceName((object)e.Event), "finished"));
                    finished = Storychoice.Select(allDone, parts);
                }
            }
            catch (Exception ex) { Log("Co-op: test bot: project-list could not be read: " + ex.GetType().Name + " " + ex.Message); offered = started = finished = null; }
            string line = label + " offered " + MemoryToken("project-list offered", offered) + " started " + MemoryToken("project-list started", started) + " finished " + MemoryToken("project-list finished", finished);
            if (offered == null) return "ok: " + line + " (no kingdom here, or unreadable)";
            return "ok: " + line;
        }

        string BotMemorySoulJar()
        {
            Player player = Game.Instance.Player;
            string[] flagParts = { "SoulJar", "Vordakai" };
            string[] jar = { "Jar" };
            string flags = MemoryToken("soul-jar flags", MemorySafe(player, flagParts, 0));
            string answers = MemoryToken("soul-jar answers", MemorySafe(player, jar, 1));
            string dialogs = MemoryToken("soul-jar dialogs", MemorySafe(player, jar, 2));
            string projects = BotMemoryProjects(new[] { "SoulJar" }, "").Substring(4).Trim();   // "offered .. started .. finished .."
            return "ok: souljar flags " + flags + " answers " + answers + " dialogs " + dialogs + " " + projects;
        }

        List<string> MemorySafe(Player player, string[] parts, int which)
        {
            try
            {
                if (which == 0) return ChoiceFlags(player, parts);
                DialogState d = player.Dialog;
                return d == null ? null : which == 1 ? MemorySelected(d, parts) : MemoryDialogs(d, parts);
            }
            catch (Exception ex) { Log("Co-op: test bot: soul-jar part " + which + " could not be read: " + ex.GetType().Name + " " + ex.Message); return null; }
        }
#else
        string BotMemory(string[] w) { return null; }
#endif
        #endregion
    }
}
