#if !COOP_STUBS
using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.GameModes;
using Kingmaker.Kingdom;
using Kingmaker.Kingdom.Blueprints;
using Kingmaker.Kingdom.Settlements;
using Kingmaker.Kingdom.Tasks;
using Kingmaker.Kingdom.UI;
using KingmakerCoop.Net;
using CultureInfo = System.Globalization.CultureInfo;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botkingdom" part (issue #354 C). Test bot only: shortcuts that give the bare kingdom
    // of `kingdom-found` what a played one has (advisors, a project, a claimed region, a building, a kingdom day), so
    // the kingdom scenarios test something real from the early save. Nothing here runs for players, sends a message or
    // installs a hook. The choices (which region, which event, how many days, the combined answer) are game-free in
    // src/Kingdomsteps.cs.
    //
    // Host (each refused until a `backup-save` of this run has finished, like kingdom-found and kingdom-enter):
    //   kingdom-advisors            the game's kingdom AI fills the advisor seats from the party (cheat kai_leaders)
    //   kingdom-claim [now]         starts the claim project of a region: one the kingdom screen offers, through the
    //                               screen's own Claim button method; if none is offered yet (its conditions are not
    //                               met on an early save), the first neighbour's claim the way that method does it.
    //                               "now": resolves it at once with success, so the region is claimed.
    //   kingdom-event list [part] | start <name|part>
    //                               kingdom event blueprints by name; starts one in the first claimed region where
    //                               the game allows it (cheat k_start_event, which takes a random one)
    //   kingdom-assign [part|claim] an appointed advisor takes an active event (the event window's assign)
    //   kingdom-day [n]             n kingdom days pass (1 to 7): the kingdom screen's skip-day button
    //   kingdom-resolve [part|claim] [fail]
    //                               resolves an active event with success (or failure) with its advisor, as cheat
    //                               k_resolve_event does with the default resolution
    //   kingdom-build               the game's kingdom AI builds in the settlements (cheat kai_build)
    //   kingdom-setup               advisors, build points to 150 if fewer (cheat k_money), a building, one region
    //                               claimed, a second claim project left running, and the party's world-map place put
    //                               at the capital (kingdom-capital, GameBridge.BotKingdomFull.cs) so kingdom days pass
    // Any kingdom word (here, in GameBridge.BotKingdomRisk.cs and GameBridge.BotKingdomFull.cs) may end in "or-ok": then
    // a "skip:" answer reads "ok: not done here (...)" and the rest of the scenario still runs.
    // Any copy:
    //   kingdom-state               advisors, regions, active events, buildings, day, build points: a report
    // Client (#269):
    //   kingdom-poke advisor|start|day
    //                               calls the hooked game method on this copy's real kingdom (re-choose an appointed
    //                               advisor, start an event's task, skip a day): "ok: refused" when the hook cancelled
    //                               it. If a hook did not refuse, this copy's kingdom changed (the host's save brings it
    //                               back) and the answer is "fail:".
    //
    // Game members used (2.1.7b, member lists and IL; none of this has run in the game):
    //   KingdomState: Instance, Founded, Leaders (LeaderState[]: Type, LeaderSelection (Leader: Empty, CharacterName),
    //   AssignedTask, SetLeaderSelection(Leader) - the kingdom UI's choose-companion click), PossibleLeaders(bool),
    //   Regions (RegionState: Blueprint, IsClaimed, Settlement), ActiveEvents (KingdomEvent: EventBlueprint, Region,
    //   IsFinished, AssociatedTask), BuildPoints, CurrentDay, UIView.Update(bool), AIRunner, SkipTime() (what
    //   KingdomStaticCanvas.SkipTime and the console toolbar's SkipDay call: starts tasks that have an advisor, then
    //   KingdomTimelineManager.Advance: one game day and UpdateTimeline, only when CanAdvanceTime()).
    //   KingdomAIRunner: ImproveLeaderSetup() (LeaderSetup.Init/Fill/ApplyBestSetup -> SetLeaderSelection) and
    //   ImproveSettlements() (SettlementAISettings build lists -> SettlementState.Build) - CheatsKingdom.SetupLeaders
    //   and BuildBuildings call exactly these. CheatsKingdom.Money sets BuildPoints.
    //   KingdomRegionUIView(RegionState) .State (StateType: UnknownDistant, KnownDistant, Neigbour, CanClaim, ...),
    //   .StartClaimProject() (when State is CanClaim and no claim runs: new KingdomTimelineManager().StartEventInRegion(
    //   Blueprint.ClaimEvent, region, 0)); BlueprintRegion.ClaimEvent / Adjacent. BlueprintKingdomClaim.OnFinalResult
    //   calls RegionState.Claim. KingdomTimelineManager() public, StartEventInRegion(bp, region, int), static
    //   CanAdvanceTime(), CanStartEventInRegion(bp, region), CleanUp(). KingdomEvent.Resolve(KingdomTaskEvent,
    //   int? margin, AlignmentMaskType?): a given margin skips the roll (EventResult.MarginToInt(MarginType)); a null task
    //   takes the event's default resolution type (CheatsKingdom.ResolveEvent passes null and margin 0). KingdomTaskEvent.CanAssign(LeaderState),
    //   KingdomTask.HandleByLeader(LeaderState), Start(bool), AssignedLeader, IsStarted.
    //   Hooked on a client (src/Main.cs): SetLeaderSelection, KingdomTask(Event).Start, SkipTime (always), Build (screen).
    public partial class GameBridge
    {
#if !COOP_STUBS
        string _botKingdomStarted;   // blueprint name of the event or project the bot started last

        /// <summary>Bot actions of this part; null when the words are not one of them.</summary>
        string BotKingdomAction(string[] w, Session session)
        {
            // "or-ok" at the end of any kingdom shortcut (thread "kingdom across copies", PC run 2026-12-08: one
            // "kingdom-assign" that found nothing to do skipped the other 117 steps of kingdom-long): a "skip:" answer
            // becomes "ok: not done here (...)", so the long scenarios go on to the days and the comparisons.
            bool soft = w.Length > 1 && w[w.Length - 1] == Kingdomsteps.OrOk;
            if (!soft) return BotKingdomActionInner(w, session);
            var shorter = new string[w.Length - 1];
            Array.Copy(w, shorter, shorter.Length);
            return Kingdomsteps.Soften(BotKingdomActionInner(shorter, session));
        }

        string BotKingdomActionInner(string[] w, Session session)
        {
            switch (w[0])
            {
                case "kingdom-state": return BotKingdomState();
                case "kingdom-poke": return BotKingdomPoke(w, session);
                case "kingdom-setup": case "kingdom-advisors": case "kingdom-claim": case "kingdom-event":
                case "kingdom-assign": case "kingdom-day": case "kingdom-resolve": case "kingdom-build":
                    break;
                default: return BotKingdomRiskAction(w, session);   // GameBridge.BotKingdomRisk.cs: the kingdom risk scenarios' shortcuts
            }
            if (w[0] == "kingdom-event" && w.Length > 1 && w[1] == "list") return BotKingdomList(w.Length > 2 ? w[2] : "");
            string no = BotKingdomHostCheck(session, w[0]);
            if (no != null) return no;
            try
            {
                switch (w[0])
                {
                    case "kingdom-advisors": return BotKingdomAdvisors();
                    case "kingdom-claim": return BotKingdomClaim(w.Length > 1 && w[1] == "now");
                    case "kingdom-event": return BotKingdomEvent(w);
                    case "kingdom-assign": return BotKingdomAssign(w.Length > 1 ? w[1] : null);
                    case "kingdom-day": return BotKingdomDay(w);
                    case "kingdom-resolve": return BotKingdomResolve(w.Length > 1 && w[1] != "fail" ? w[1] : null, Array.IndexOf(w, "fail") > 0);
                    case "kingdom-build": return BotKingdomBuild();
                    default: return BotKingdomSetup();
                }
            }
            catch (Exception ex)
            {
                Log("Co-op: test bot: " + w[0] + " threw " + ex);
                Session.MarkStoryChanged();
                return "fail: " + w[0] + " threw " + ex.GetType().Name + ": " + ex.Message + " (go back with `H backup-load " + _botgiveBackupName + "`)";
            }
        }

        string BotKingdomHostCheck(Session session, string what)
        {
            if (session == null || session.Mode != SessionMode.Host) return "fail: " + what + " is for the host (only the host manages the kingdom)";
            if (LoadingProcess.Instance != null && LoadingProcess.Instance.IsLoadingInProcess) return "fail: still loading";
            if (!KingdomState.Founded) return "fail: no kingdom founded (run `H kingdom-found` first, after `H backup-save <name>`)";
            if (_botgiveBackupWriting != null) return "fail: the backup save is still being written; wait a few seconds";
            if (_botgiveBackupName == null) return "fail: " + what + " changes the kingdom for good; first `H backup-save <name>` in this run and wait for it";
            Game game = Game.Instance;
            GameModeType mode = game.CurrentMode;
            if (game.Player.IsInCombat || mode != GameModeType.Default && mode != GameModeType.Pause && mode != GameModeType.GlobalMap
                && mode != GameModeType.Kingdom && mode != GameModeType.KingdomSettlement)
                return "fail: not now (combat, a conversation, a cutscene or a window; mode " + mode + ")";
            return null;
        }

        static string BotKingdomName(BlueprintScriptableObject bp) { return bp == null ? "(none)" : bp.name; }

        static List<KeyValuePair<string, string>> BotKingdomSeats(KingdomState k)
        {
            var seats = new List<KeyValuePair<string, string>>();
            if (k.Leaders != null)
                foreach (LeaderState l in k.Leaders)
                    if (l != null) seats.Add(new KeyValuePair<string, string>(l.Type.ToString(), l.LeaderSelection == null || l.LeaderSelection.Empty ? "" : l.LeaderSelection.CharacterName));
            return seats;
        }

        static int BotKingdomFilled(KingdomState k)
        {
            int n = 0;
            foreach (var s in BotKingdomSeats(k)) if (s.Value != "") n++;
            return n;
        }

        static string BotKingdomEventLine(KingdomEvent e)
        {
            KingdomTaskEvent t = e.AssociatedTask;
            return BotKingdomName(e.EventBlueprint) + (e.EventBlueprint is BlueprintKingdomClaim ? " (claim)" : "") + " in " + (e.Region != null ? BotKingdomName(e.Region.Blueprint) : "(no region)")
                + (t == null ? "" : t.AssignedLeader != null ? ", " + t.AssignedLeader.Type + (t.IsStarted ? " on it" : " assigned") : ", no advisor");
        }

        static int BotKingdomBuildings(KingdomState k, out int unfinished, List<string> names)
        {
            int n = 0; unfinished = 0;
            foreach (RegionState r in k.Regions)
            {
                if (r == null || !r.IsClaimed || r.Settlement == null) continue;
                foreach (SettlementBuilding b in r.Settlement.Buildings)
                {
                    if (b == null) continue;
                    n++;
                    if (!b.IsFinished) unfinished++;
                    if (names != null && names.Count < 8) names.Add(BotKingdomName(b.Blueprint) + (b.IsFinished ? "" : " (building)") + " in " + r.Settlement.Name);
                }
            }
            return n;
        }

        string BotKingdomState()
        {
            if (!KingdomState.Founded) return "ok: no kingdom on this copy";
            KingdomState k = KingdomState.Instance;
            var inv = CultureInfo.InvariantCulture;
            var claimed = new List<string>();
            foreach (RegionState r in k.Regions) if (r != null && r.IsClaimed) claimed.Add(BotKingdomName(r.Blueprint) + (r.Settlement != null ? " (" + r.Settlement.Name + ")" : ""));
            var events = new List<string>();
            foreach (KingdomEvent e in k.ActiveEvents) if (e != null && !e.IsFinished) events.Add(BotKingdomEventLine(e));
            int unfinished;
            var buildings = new List<string>();
            int built = BotKingdomBuildings(k, out unfinished, buildings);
            return "ok: kingdom day " + k.CurrentDay.ToString(inv) + ", build points " + k.BuildPoints.ToString(inv) + ", unrest " + k.Unrest
                + "; advisors " + Kingdomsteps.Seats(BotKingdomSeats(k))
                + "; regions claimed " + claimed.Count + " of " + k.Regions.Count + " (" + string.Join(", ", claimed.ToArray()) + ")"
                + "; active events " + events.Count + (events.Count > 0 ? " (" + string.Join("; ", events.ToArray()) + ")" : "")
                + "; buildings " + built + (unfinished > 0 ? ", " + unfinished + " not finished" : "") + (buildings.Count > 0 ? " (" + string.Join(", ", buildings.ToArray()) + ")" : "")
                + "; a kingdom day can pass now: " + (KingdomTimelineManager.CanAdvanceTime() ? "yes" : "no");
        }

        string BotKingdomAdvisors()
        {
            KingdomState k = KingdomState.Instance;
            if (k.AIRunner == null) return "fail: the kingdom has no AI runner (game version?)";
            int before = BotKingdomFilled(k);
            int possible = k.PossibleLeaders(false).Length;
            k.AIRunner.ImproveLeaderSetup();
            int after = BotKingdomFilled(k);
            int raised = 0;
            if (after == 0 && k.Stats != null)
            {
                // A fresh kingdom has every stat at rank 0, and a seat of an unranked stat is not available (IsStatAvailable
                // is Rank > 0), so the AI finds nothing to fill. Lift each unranked stat just far enough to get rank 1.
                foreach (KingdomStats.Stat s in k.Stats)
                {
                    if (s == null || s.Rank > 0) continue;
                    for (int v = Math.Max(s.Value, 0) + 1; v <= Math.Max(s.Value, 0) + 40 && s.Rank <= 0; v++) s.Value = v;
                    if (s.Rank > 0) raised++;
                }
                if (raised > 0) { k.AIRunner.ImproveLeaderSetup(); after = BotKingdomFilled(k); }
            }
            int direct = 0;
            if (after == 0 && k.Leaders != null)
            {
                // The game's AI still found nothing (PC runs: "8 possible advisors, 0 of 10 seats filled"). A fixture does not
                // need the AI's choice: put each seat's first still-free possible leader in it with the seat's own setter.
                // Full suite 2026-12-09 (advisor-row): a seat's own PossibleLeaders lists every blueprint the seat could ever hold,
                // companions not yet recruited too (Storyteller, Ekundayo, Jaethal on the early save), which the host then showed
                // in seats a joined copy did not agree on. Only the leaders the game itself offers now (KingdomState.PossibleLeaders:
                // the recruited companions, each with its unit) are seated, by a clone of the game's own Leader.
                LeaderState.Leader[] offered = k.PossibleLeaders(false);
                var taken = new HashSet<BlueprintUnit>();
                foreach (LeaderState seat in k.Leaders)
                {
                    if (seat == null || seat.PossibleLeaders == null || seat.LeaderSelection != null && !seat.LeaderSelection.Empty) continue;
                    foreach (LeaderState.Leader cand in offered ?? new LeaderState.Leader[0])
                    {
                        BlueprintUnit bp = cand == null ? null : cand.Blueprint;
                        if (bp == null || !seat.PossibleLeaders.Contains(bp) || !taken.Add(bp)) continue;
                        try { seat.SetLeaderSelection(cand.Clone()); direct++; }
                        catch (Exception ex) { Log("Co-op: test bot: kingdom advisors: seat " + seat.Type + " refused " + bp.name + ": " + ex.GetType().Name); taken.Remove(bp); continue; }
                        break;
                    }
                }
                after = BotKingdomFilled(k);
            }
            Session.MarkStoryChanged();
            string seats = Kingdomsteps.Seats(BotKingdomSeats(k));
            Log("Co-op: test bot: kingdom advisors by the game's kingdom AI: " + seats);
            if (after == 0) return "skip: no advisor could be appointed (" + possible + " possible advisor(s) in this party); " + seats;
            return "ok: " + seats + (after == before ? " (no change)" : " (was " + before + ")") + "; " + possible + " more possible" + (raised > 0 ? "; " + raised + " stat(s) lifted to rank 1 first" : "") + (direct > 0 ? "; " + direct + " seat(s) filled directly (the game's AI found none)" : "");
        }

        string BotKingdomClaim(bool now)
        {
            KingdomState k = KingdomState.Instance;
            var claimedBps = new HashSet<BlueprintRegion>();
            foreach (RegionState r in k.Regions) if (r != null && r.IsClaimed && r.Blueprint != null) claimedBps.Add(r.Blueprint);
            var kinds = new List<Kingdomsteps.RegionKind>();
            var hasClaim = new List<bool>();
            var running = new List<bool>();
            var views = new List<KingdomRegionUIView>();
            foreach (RegionState r in k.Regions)
            {
                KingdomRegionUIView view = null;
                Kingdomsteps.RegionKind kind = Kingdomsteps.RegionKind.Other;
                if (r != null && r.IsClaimed) kind = Kingdomsteps.RegionKind.Claimed;
                else if (r != null && r.Blueprint != null)
                {
                    try
                    {
                        view = new KingdomRegionUIView(r);   // the kingdom screen's own judgement (conditions, neighbours)
                        if (view.State == KingdomRegionUIView.StateType.CanClaim) kind = Kingdomsteps.RegionKind.CanClaim;
                        else if (view.State == KingdomRegionUIView.StateType.Neigbour) kind = Kingdomsteps.RegionKind.Neighbour;
                    }
                    catch (Exception ex) { view = null; Log("Co-op: test bot: the region view of " + r.Blueprint.name + " threw " + ex.GetType().Name + "; judged by its neighbours"); }
                    if (view == null && r.Blueprint.Adjacent != null)
                        foreach (BlueprintRegion a in r.Blueprint.Adjacent) if (claimedBps.Contains(a)) kind = Kingdomsteps.RegionKind.Neighbour;
                }
                BlueprintKingdomClaim claim = r != null && r.Blueprint != null ? r.Blueprint.ClaimEvent : null;
                bool on = false;
                if (claim != null) foreach (KingdomEvent e in k.ActiveEvents) if (e != null && !e.IsFinished && e.EventBlueprint == claim && e.Region == r) on = true;
                kinds.Add(kind); hasClaim.Add(claim != null); running.Add(on); views.Add(view);
            }
            bool forced;
            int i = Kingdomsteps.ClaimChoice(kinds, hasClaim, running, out forced);
            if (i < 0) return "skip: no region to claim (" + k.Regions.Count + " region(s), " + claimedBps.Count + " claimed; the others have no claim project or one is running)";
            RegionState region = k.Regions[i];
            BlueprintKingdomClaim claimBp = region.Blueprint.ClaimEvent;
            if (!forced) views[i].StartClaimProject();   // the kingdom screen's Claim button
            else new KingdomTimelineManager().StartEventInRegion(claimBp, region, 0);   // what that method does, without the screen's conditions
            Session.MarkStoryChanged();
            KingdomEvent started = null;
            foreach (KingdomEvent e in k.ActiveEvents) if (e != null && !e.IsFinished && e.EventBlueprint == claimBp && e.Region == region) started = e;
            if (started == null) return "fail: the claim project of " + region.Blueprint.name + " did not start";
            _botKingdomStarted = claimBp.name;
            string how = forced ? "forced: the screen does not offer it yet (" + kinds[i] + "), started as its Claim button does" : "through the kingdom screen's Claim button";
            Log("Co-op: test bot: claim project " + claimBp.name + " started in " + region.Blueprint.name + " (" + how + ")");
            if (!now) return "ok: claim project " + claimBp.name + " started in " + region.Blueprint.name + " (" + how + "); `H kingdom-resolve claim` claims it";
            string res = BotKingdomResolveEvent(started, false);
            return (res.StartsWith("ok:", StringComparison.Ordinal) ? "ok: " : "fail: ") + "claim of " + region.Blueprint.name + " (" + how + "): " + res.Substring(res.IndexOf(':') + 1).Trim();
        }

        string BotKingdomList(string part)
        {
            var names = new List<string>();
            foreach (BlueprintKingdomEventBase bp in ResourcesLibrary.GetBlueprints<BlueprintKingdomEventBase>())
                if (bp != null && bp.name != null && (part == "" || bp.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0)) names.Add(bp.name);
            names.Sort(StringComparer.Ordinal);
            return "ok: " + names.Count + " kingdom event blueprint(s)" + (part != "" ? " named like '" + part + "'" : "") + (names.Count == 0 ? "" : ": " + string.Join(", ", names.GetRange(0, Math.Min(15, names.Count)).ToArray()) + (names.Count > 15 ? ", ..." : ""));
        }

        string BotKingdomEvent(string[] w)
        {
            if (w.Length < 3 || w[1] != "start") return "fail: kingdom-event list [part]   or   kingdom-event start <name|part>";
            var bps = new List<BlueprintKingdomEventBase>();
            foreach (BlueprintKingdomEventBase bp in ResourcesLibrary.GetBlueprints<BlueprintKingdomEventBase>()) if (bp != null && bp.name != null) bps.Add(bp);
            bps.Sort(new Comparison<BlueprintKingdomEventBase>(BotKingdomByName));   // explicit: not a delegate cache of GameBridge (tools/coretypes)
            var names = new List<string>();
            foreach (BlueprintKingdomEventBase bp in bps) names.Add(bp.name);
            string used, why;
            int at = Botpick.First(names, w[2], "", out used, out why);
            if (at < 0) return "fail: " + why;
            BlueprintKingdomEventBase evt = bps[at];
            KingdomState k = KingdomState.Instance;
            var manager = new KingdomTimelineManager();
            RegionState where = null;
            foreach (RegionState r in k.Regions) if (r != null && r.IsClaimed && manager.CanStartEventInRegion(evt, r)) { where = r; break; }
            if (where == null) return "skip: " + evt.name + " cannot start in any claimed region now (the game's own check)";
            KingdomEvent e = manager.StartEventInRegion(evt, where, 0);
            Session.MarkStoryChanged();
            if (k.UIView != null) k.UIView.Update(true);
            if (e == null) return "fail: the game did not start " + evt.name;
            _botKingdomStarted = evt.name;
            Log("Co-op: test bot: kingdom event " + evt.name + " started in " + BotKingdomName(where.Blueprint));
            return "ok: started " + BotKingdomEventLine(e);
        }

        static int BotKingdomByName(BlueprintKingdomEventBase a, BlueprintKingdomEventBase b)
        {
            int c = string.CompareOrdinal(a.name, b.name);
            return c != 0 ? c : string.CompareOrdinal(a.AssetGuid, b.AssetGuid);
        }

        /// <summary>The active event a script means (Kingdomsteps.ResolveChoice); null with the reason.</summary>
        KingdomEvent BotKingdomPick(string part, out string why)
        {
            var events = new List<KingdomEvent>();
            foreach (KingdomEvent e in KingdomState.Instance.ActiveEvents) if (e != null) events.Add(e);
            var names = new List<string>(); var isClaim = new List<bool>(); var finished = new List<bool>();
            foreach (KingdomEvent e in events)
            {
                names.Add(e.EventBlueprint != null ? e.EventBlueprint.name : null);
                isClaim.Add(e.EventBlueprint is BlueprintKingdomClaim);
                finished.Add(e.IsFinished);
            }
            int i = Kingdomsteps.ResolveChoice(names, isClaim, finished, _botKingdomStarted, part, out why);
            return i < 0 ? null : events[i];
        }

        string BotKingdomAssign(string part)
        {
            string why;
            KingdomEvent e = BotKingdomPick(part, out why);
            if (e == null) return "skip: " + why;
            KingdomTaskEvent task = e.AssociatedTask;
            if (task == null) return "skip: " + BotKingdomName(e.EventBlueprint) + " needs no advisor";
            if (task.AssignedLeader != null) return "ok: " + BotKingdomEventLine(e) + " (already)";
            KingdomState k = KingdomState.Instance;
            LeaderType wanted = e.EventBlueprint.GetDefaultResolutionType();
            LeaderState pick = null;
            foreach (LeaderState l in k.Leaders)
            {
                if (l == null || l.LeaderSelection == null || l.LeaderSelection.Empty || l.AssignedTask != null || !task.CanAssign(l)) continue;
                if (pick == null || l.Type == wanted && pick.Type != wanted) pick = l;
            }
            if (pick == null) return "skip: no free appointed advisor can take " + BotKingdomName(e.EventBlueprint) + " (advisors " + Kingdomsteps.Seats(BotKingdomSeats(k)) + "; run `H kingdom-advisors`)";
            task.HandleByLeader(pick);   // the event window's assign
            Session.MarkStoryChanged();
            Log("Co-op: test bot: " + pick.LeaderSelection.CharacterName + " (" + pick.Type + ") takes the kingdom event " + BotKingdomName(e.EventBlueprint));
            return "ok: " + pick.LeaderSelection.CharacterName + " (" + pick.Type + (pick.Type == wanted ? ", the event's own advisor" : ", not the event's own " + wanted) + ") takes " + BotKingdomEventLine(e) + "; it starts with the next kingdom day";
        }

        string BotKingdomDay(string[] w)
        {
            int days;
            string bad = Kingdomsteps.Days(w, 1, out days);
            if (bad != null) return bad;
            if (!KingdomTimelineManager.CanAdvanceTime())
                return "skip: the game passes no kingdom day now (KingdomTimelineManager.CanAdvanceTime: the party's world-map place is not a claimed region's settlement; `H kingdom-capital` puts it there)";
            KingdomState k = KingdomState.Instance;
            Game game = Game.Instance;
            int day0 = k.CurrentDay;
            double hours0 = game.TimeController.GameTime.TotalHours;
            for (int i = 0; i < days; i++) k.SkipTime();   // the kingdom screen's skip-day button
            Session.MarkStoryChanged();
            var inv = CultureInfo.InvariantCulture;
            string line = "kingdom day " + day0 + " -> " + k.CurrentDay + ", game clock +" + (game.TimeController.GameTime.TotalHours - hours0).ToString("0.#", inv) + " h";
            Log("Co-op: test bot: " + line);
            int open = 0;
            foreach (KingdomEvent e in k.ActiveEvents) if (e != null && !e.IsFinished) open++;
            return (k.CurrentDay > day0 ? "ok: " : "fail: the day did not change: ") + line + "; " + open + " active event(s), build points " + k.BuildPoints;
        }

        string BotKingdomResolve(string part, bool fail)
        {
            string why;
            KingdomEvent e = BotKingdomPick(part, out why);
            if (e == null) return "skip: " + why;
            return BotKingdomResolveEvent(e, fail);
        }

        string BotKingdomResolveEvent(KingdomEvent e, bool fail)
        {
            KingdomState k = KingdomState.Instance;
            string line = BotKingdomEventLine(e);
            KingdomTaskEvent task = e.AssociatedTask;
            bool claim = e.EventBlueprint is BlueprintKingdomClaim;
            RegionState region = e.Region;
            EventResult.MarginType margin = fail ? EventResult.MarginType.Fail : EventResult.MarginType.Success;
            e.Resolve(task != null && task.AssignedLeader != null ? task : null, EventResult.MarginToInt(margin), null);   // a given margin number skips the roll
            new KingdomTimelineManager().CleanUp();
            if (k.UIView != null) k.UIView.Update(true);
            Session.MarkStoryChanged();
            Log("Co-op: test bot: kingdom event resolved (" + margin + "): " + line);
            string said = "resolved " + line + " with " + margin + "; finished " + e.IsFinished;
            if (claim && !fail) return (region != null && region.IsClaimed ? "ok: " : "fail: the region is not claimed after its claim: ") + said + "; region " + (region != null ? BotKingdomName(region.Blueprint) : "?") + " claimed " + (region != null && region.IsClaimed);
            return (e.IsFinished ? "ok: " : "fail: not finished: ") + said;
        }

        string BotKingdomBuild()
        {
            KingdomState k = KingdomState.Instance;
            if (k.AIRunner == null) return "fail: the kingdom has no AI runner (game version?)";
            int u0, u1;
            int before = BotKingdomBuildings(k, out u0, null);
            int bp0 = k.BuildPoints;
            k.AIRunner.ImproveSettlements();
            Session.MarkStoryChanged();
            var names = new List<string>();
            int after = BotKingdomBuildings(k, out u1, names);
            Log("Co-op: test bot: kingdom build by the game's kingdom AI: buildings " + before + " -> " + after + ", build points " + bp0 + " -> " + k.BuildPoints);
            string said = "buildings " + before + " -> " + after + (u1 > 0 ? " (" + u1 + " not finished: building takes kingdom days)" : "") + ", build points " + bp0 + " -> " + k.BuildPoints
                + (names.Count > 0 ? " (" + string.Join(", ", names.ToArray()) + ")" : "");
            return (after > before ? "ok: " : "skip: the game's build AI built nothing: ") + said;
        }

        string BotKingdomSetup()
        {
            var steps = new List<KeyValuePair<string, string>>();
            steps.Add(BotKingdomStep("advisors", BotKingdomAdvisors));
            steps.Add(BotKingdomStep("build-points", BotKingdomMoney));
            steps.Add(BotKingdomStep("build", BotKingdomBuild));
            steps.Add(BotKingdomStep("claim", BotKingdomClaimNow));
            steps.Add(BotKingdomStep("project", BotKingdomClaimStart));
            steps.Add(BotKingdomStep("capital", BotKingdomCapital));   // GameBridge.BotKingdomFull.cs: without it no kingdom day passes
            string verdict = Kingdomsteps.Verdict(steps);
            Log("Co-op: test bot: kingdom-setup: " + verdict);
            return verdict + " | " + BotKingdomState().Substring(4);
        }

        string BotKingdomClaimNow() { return BotKingdomClaim(true); }
        string BotKingdomClaimStart() { return BotKingdomClaim(false); }

        string BotKingdomMoney()
        {
            KingdomState k = KingdomState.Instance;
            const int want = 150;
            if (k.BuildPoints >= want) return "skip: build points " + k.BuildPoints + " already";
            int was = k.BuildPoints;
            k.BuildPoints = want;   // as the k_money cheat
            Session.MarkStoryChanged();
            return "ok: build points " + was + " -> " + want;
        }

        KeyValuePair<string, string> BotKingdomStep(string name, Func<string> step)
        {
            string a;
            try { a = step(); }
            catch (Exception ex)
            {
                Log("Co-op: test bot: kingdom-setup step " + name + " threw " + ex);
                Session.MarkStoryChanged();
                a = "fail: threw " + ex.GetType().Name + ": " + ex.Message;
            }
            return new KeyValuePair<string, string>(name + ":", a);
        }

        string BotKingdomPoke(string[] w, Session session)
        {
            if (session == null || session.Mode != SessionMode.Client || !session.Welcomed) return "fail: kingdom-poke is for a joined client";
            if (w.Length < 2 || w[1] != "advisor" && w[1] != "start" && w[1] != "day") return "fail: kingdom-poke advisor|start|day";
            if (!KingdomState.Founded) return "skip: no kingdom founded on this copy";
            KingdomState k = KingdomState.Instance;
            int before = KingdomActionsCancelled;
            string what;
            if (w[1] == "advisor")
            {
                LeaderState seat = null;
                foreach (LeaderState l in k.Leaders) if (l != null && l.LeaderSelection != null && !l.LeaderSelection.Empty) { seat = l; break; }
                if (seat == null) return "skip: no advisor appointed on this copy";
                what = "re-choosing " + seat.LeaderSelection.CharacterName + " as " + seat.Type;
                seat.SetLeaderSelection(seat.LeaderSelection);   // the same choice: no change even if it were not refused
            }
            else if (w[1] == "start")
            {
                KingdomTaskEvent task = null;
                foreach (KingdomEvent e in k.ActiveEvents)
                    if (e != null && !e.IsFinished && e.AssociatedTask != null && !e.AssociatedTask.IsStarted) { task = e.AssociatedTask; break; }
                if (task == null) return "skip: no event here whose task has not started";
                what = "starting the task of " + BotKingdomName(task.Event != null ? task.Event.EventBlueprint : null);
                task.Start(true);
            }
            else
            {
                what = "skipping a kingdom day";
                k.SkipTime();
            }
            bool refused = KingdomActionsCancelled > before;
            return refused ? "ok: refused here: " + what + " (kingdom changes refused on this copy: " + KingdomActionsCancelled + ")"
                : "fail: not refused: " + what + " ran on this copy (its kingdom may differ until the host's next save)";
        }
#endif
    }
}
