#if !COOP_STUBS
using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.Kingdom;
using Kingmaker.Kingdom.Artisans;
using Kingmaker.Kingdom.Tasks;
using CultureInfo = System.Globalization.CultureInfo;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botkingdomrisk" part. Test bot only, like GameBridge.BotKingdom.cs: shortcuts for the
    // kingdom risk scenarios (docs/risks/wiki-systems.md entries 1, 2, 6 and A to C: kingdom-chain, kingdom-roll,
    // kingdom-advisor-quit, kingdom-projects, kingdom-gameover, kingdom-artisan, kingdom-coronation). Nothing here runs
    // for players, sends a message or installs a hook. The rules (day limits, stat words, one-word tokens) are game-free
    // in src/Kingdomrisk.cs. Reached from BotKingdomAction's default branch, so GameBridge.cs needs no edit.
    //
    // Any copy:
    //   kingdom-stats              "ok: stats <Name:value:rank,...> unrest <n> bp <n> day <n> seats <Post=Name,...> events <n>
    //                              finished <n> eventnames <a,b>" in single words, so `expect-same stats` (also unrest, bp,
    //                              day, seats, events, finished, eventnames) compares both copies
    // Host (each refused until a `backup-save` of this run has finished, like the other kingdom shortcuts):
    //   kingdom-days <n>           n kingdom days (1 to 120) by the screen's skip-day, one after the other; stops early when the
    //                              game passes no more days; answers the stats before and after (a long speed-up)
    //   kingdom-roll [part]        resolves the active event with the game's own roll (no margin given): the dice, the advisor's
    //                              bonus and the unrest modifier decide. Needs an assigned, started advisor, else SKIP.
    //   kingdom-stat <stat> <n>    sets a kingdom stat's value (as the repair does; the rank is the game's to recompute at the
    //                              next day) - to put a stat low for a penalty or game-over scenario
    //   kingdom-quit [post|name]   an advisor leaves for good: KingdomState.ForceRemoveLeader(LeaderType) (what a quit calls)
    //   kingdom-artisan-gift [part] unlocks the artisan's shop and first tier, asks for a gift (first item deck); collects it when ready
    //   kingdom-artisan-gift collect [part]  collects a gift asked for before (fails while it is not ready)
    //   kingdom-auto               the kingdom AI plays one day itself (KingdomAIRunner.PlayOneDay): advisors resolve events alone
    // Any copy (more): kingdom-history (last five events' roll, DC, margin, modifier as one word, `expect-same history`),
    //   kingdom-artisans (`expect-same artisans`), kingdom-regions (`expect-same regions`)
    //   kingdom-unrest <0-4>       sets the unrest level (KingdomStatusType number), through the game's own setter
    //
    // Game members used (2.1.7b): the same as GameBridge.BotKingdom.cs and GameBridge.Kingdom.cs (KingdomStats.Stat Type,
    // Value, Rank, KingdomState.Stats[type], Unrest through KingdomUnrestSetter, FinishedEvents, ActiveEvents,
    // KingdomEvent.Resolve(task, int? margin, mask) with a null margin = the game rolls). Nothing is guessed (no reflection: the hook
    // check lists every lookup, and a new one needs the game's dlls). None of this has run in the game.
    public partial class GameBridge
    {
#if !COOP_STUBS
        /// <summary>Bot actions of this part; null when the words are not one of them.</summary>
        string BotKingdomRiskAction(string[] w, Session session)
        {
            switch (w[0])
            {
                case "kingdom-stats": return BotKingdomStats();
                case "kingdom-history": return BotKingdomHistory();
                case "kingdom-artisans": return BotKingdomArtisans();
                case "kingdom-regions": return BotKingdomRegions();
                case "kingdom-days": case "kingdom-roll": case "kingdom-stat": case "kingdom-unrest":
                case "kingdom-quit": case "kingdom-artisan-gift": case "kingdom-auto":
                    break;
                default: return BotKingdomFullAction(w, session);   // GameBridge.BotKingdomFull.cs: kingdom-full, kingdom-capital, kingdom-buff
            }
            string no = BotKingdomHostCheck(session, w[0]);
            if (no != null) return no;
            try
            {
                switch (w[0])
                {
                    case "kingdom-days": return BotKingdomDays(w);
                    case "kingdom-roll": return BotKingdomRoll(w.Length > 1 ? w[1] : null);
                    case "kingdom-stat": return BotKingdomStatSet(w);
                    case "kingdom-quit": return BotKingdomQuit(w.Length > 1 ? w[1] : null);
                    case "kingdom-artisan-gift": return w.Length > 1 && w[1] == "collect" ? BotKingdomArtisanGift(w.Length > 2 ? w[2] : null, true) : BotKingdomArtisanGift(w.Length > 1 ? w[1] : null, false);
                    case "kingdom-auto": return BotKingdomAuto();
                    default: return BotKingdomUnrestSet(w);
                }
            }
            catch (Exception ex)
            {
                Log("Co-op: test bot: " + w[0] + " threw " + ex);
                Session.MarkStoryChanged();
                return "fail: " + w[0] + " threw " + ex.GetType().Name + ": " + ex.Message + " (go back with `H backup-load " + _botgiveBackupName + "`)";
            }
        }

        static void BotKingdomStatLists(KingdomState k, List<string> names, List<int> values, List<int> ranks)
        {
            if (k.Stats == null) return;
            foreach (KingdomStats.Stat s in k.Stats)
                if (s != null) { names.Add(s.Type.ToString()); values.Add(s.Value); ranks.Add(s.Rank); }
        }

        static string BotKingdomStatsToken(KingdomState k)
        {
            var names = new List<string>(); var values = new List<int>(); var ranks = new List<int>();
            BotKingdomStatLists(k, names, values, ranks);
            return Kingdomrisk.StatsToken(names, values, ranks);
        }

        string BotKingdomStats()
        {
            if (!KingdomState.Founded) return "ok: no kingdom on this copy: stats none";
            KingdomState k = KingdomState.Instance;
            var inv = CultureInfo.InvariantCulture;
            var seats = new List<string>();
            foreach (var s in BotKingdomSeats(k)) seats.Add(s.Key + "=" + Kingdomrisk.Word(s.Value));
            var open = new List<string>();
            foreach (KingdomEvent e in k.ActiveEvents) if (e != null && !e.IsFinished) open.Add(BotKingdomName(e.EventBlueprint));
            open.Sort(StringComparer.Ordinal);
            int finished = k.FinishedEvents != null ? k.FinishedEvents.Count : 0;
            return "ok: stats " + BotKingdomStatsToken(k) + " unrest " + ((int)k.Unrest).ToString(inv) + " bp " + k.BuildPoints.ToString(inv) + " day " + k.CurrentDay.ToString(inv)
                + " seats " + Kingdomrisk.ListToken(seats) + " events " + open.Count.ToString(inv) + " finished " + finished.ToString(inv) + " eventnames " + Kingdomrisk.ListToken(open);
        }

        string BotKingdomDays(string[] w)
        {
            int days;
            string bad = Kingdomrisk.Days(w, out days);
            if (bad != null) return bad;
            if (!KingdomTimelineManager.CanAdvanceTime())
                return "skip: the game passes no kingdom day now (KingdomTimelineManager.CanAdvanceTime: the party's world-map place is not a claimed region's settlement; `H kingdom-capital` puts it there)";
            KingdomState k = KingdomState.Instance;
            int day0 = k.CurrentDay, passed = 0;
            string before = BotKingdomStatsToken(k);
            for (int i = 0; i < days && KingdomTimelineManager.CanAdvanceTime(); i++) { k.SkipTime(); passed++; }
            Session.MarkStoryChanged();
            string line = "kingdom day " + day0 + " -> " + k.CurrentDay + " (" + passed + " skipped), stats before " + before + " after " + BotKingdomStatsToken(k) + " unrest " + (int)k.Unrest + " bp " + k.BuildPoints;
            Log("Co-op: test bot: " + line);
            return (k.CurrentDay > day0 ? (passed < days ? "ok: stopped early: " : "ok: ") : "fail: the day did not change: ") + line;
        }

        string BotKingdomRoll(string part)
        {
            string why;
            KingdomEvent e = BotKingdomPick(part, out why);
            if (e == null) return "skip: " + why;
            KingdomTaskEvent task = e.AssociatedTask;
            if (task == null || task.AssignedLeader == null) return "skip: " + BotKingdomName(e.EventBlueprint) + " has no advisor to roll (assign one: `H kingdom-assign`)";
            if (!task.IsStarted) return "skip: " + BotKingdomName(e.EventBlueprint) + " has not started (an advisor starts with the next kingdom day: `H kingdom-day 1`)";
            KingdomState k = KingdomState.Instance;
            string line = BotKingdomEventLine(e), before = BotKingdomStatsToken(k);
            e.Resolve(task, null, null);   // a null margin: the game rolls (die + advisor + unrest modifier)
            new KingdomTimelineManager().CleanUp();
            if (k.UIView != null) k.UIView.Update(true);
            Session.MarkStoryChanged();
            Log("Co-op: test bot: kingdom event rolled by the game: " + line);
            return (e.IsFinished ? "ok: " : "fail: not finished: ") + "rolled " + line + "; stats before " + before + " after " + BotKingdomStatsToken(k);
        }

        string BotKingdomStatSet(string[] w)
        {
            string word; int value;
            string bad = Kingdomrisk.StatArgs(w, out word, out value);
            if (bad != null) return bad;
            KingdomState k = KingdomState.Instance;
            int number;
            KingdomStats.Stat stat = null;
            if (int.TryParse(word, out number))
            {
                if (!Enum.IsDefined(typeof(KingdomStats.Type), number)) return "fail: no kingdom stat number " + number;
                stat = k.Stats[(KingdomStats.Type)number];
            }
            else
            {
                var names = new List<string>(); var values = new List<int>(); var ranks = new List<int>();
                BotKingdomStatLists(k, names, values, ranks);
                string why;
                int at = Kingdomrisk.StatChoice(names, word, out why);
                if (at < 0) return "fail: " + why;
                stat = k.Stats[(KingdomStats.Type)Enum.Parse(typeof(KingdomStats.Type), names[at])];
            }
            if (stat == null) return "fail: this kingdom has no such stat";
            int was = stat.Value;
            stat.Value = value;
            Session.MarkStoryChanged();
            Log("Co-op: test bot: kingdom stat " + stat.Type + " " + was + " -> " + value);
            return "ok: " + stat.Type + " " + was + " -> " + value + " (rank " + stat.Rank + ")";
        }

        /// <summary>The last five finished events' own record (the game's history entry): roll, DC, margin, modifiers.</summary>
        string BotKingdomHistory()
        {
            if (!KingdomState.Founded) return "ok: no kingdom on this copy: history none";
            KingdomState k = KingdomState.Instance;
            var inv = CultureInfo.InvariantCulture;
            var parts = new List<string>();
            int n = k.EventHistory != null ? k.EventHistory.Count : 0;
            for (int i = Math.Max(0, n - 5); i < n; i++)
            {
                KingdomEventHistoryEntry h = k.EventHistory[i];
                if (h == null) continue;
                parts.Add(Kingdomrisk.Word(BotKingdomName(h.Event)) + "/roll" + h.Roll.ToString(inv) + "/dc" + h.DC.ToString(inv) + "/margin" + h.Margin.ToString(inv) + "/mod" + h.Modifier.ToString(inv)
                    + "/rank" + h.Rank.ToString(inv) + "/unrest" + h.Unrest.ToString(inv) + "/by" + h.SolverLeader + (h.WasIgnored ? "/ignored" : "") + "/day" + h.TriggeredOn.ToString(inv));
            }
            return "ok: history " + Kingdomrisk.ListToken(parts) + " entries " + n.ToString(inv);
        }

        static string BotKingdomArtisanLine(Artisan a)
        {
            var inv = CultureInfo.InvariantCulture;
            return Kingdomrisk.Word(BotKingdomName(a.Blueprint)) + "/shop" + (a.BuildingUnlocked ? 1 : 0) + "/gift" + (a.HasGift ? 1 : 0) + "/help" + (a.HasHelpProject ? 1 : 0)
                + "/master" + (a.MasterpieceProduced ? 1 : 0) + "/turns" + a.TurnsWithoutMasterpiece.ToString(inv) + "/ends" + a.ProductionEndsOn.ToString(inv);
        }

        string BotKingdomArtisans()
        {
            if (!KingdomState.Founded) return "ok: no kingdom on this copy: artisans none";
            var lines = new List<string>();
            foreach (RegionState r in KingdomState.Instance.Regions)
                if (r != null && r.Artisans != null) foreach (Artisan a in r.Artisans) if (a != null) lines.Add(BotKingdomArtisanLine(a));
            return "ok: artisans " + Kingdomrisk.ListToken(lines) + " count " + lines.Count;
        }

        string BotKingdomRegions()
        {
            if (!KingdomState.Founded) return "ok: no kingdom on this copy: regions none";
            var parts = new List<string>();
            foreach (RegionState r in KingdomState.Instance.Regions)
                if (r != null) parts.Add(Kingdomrisk.Word(BotKingdomName(r.Blueprint)) + "/" + (r.IsClaimed ? "claimed" : "free") + (r.IsClaimed && r.IsUpgraded ? "/upgraded" : "") + "/noevent" + r.TurnsWithoutEvent);
            return "ok: regions " + Kingdomrisk.ListToken(parts);
        }

        /// <summary>An advisor leaves for good, by the game's own ForceRemoveLeader (what a quit calls).</summary>
        string BotKingdomQuit(string part)
        {
            KingdomState k = KingdomState.Instance;
            var posts = new List<string>(); var who = new List<string>();
            foreach (LeaderState l in k.Leaders)
                if (l != null && l.LeaderSelection != null && !l.LeaderSelection.Empty) { posts.Add(l.Type.ToString()); who.Add(l.LeaderSelection.CharacterName); }
            if (posts.Count == 0) return "skip: no advisor appointed (run `H kingdom-advisors`)";
            string why;
            int at = string.IsNullOrEmpty(part) ? 0 : Kingdomrisk.StatChoice(posts, part, out why);
            if (at < 0)
            {
                at = Kingdomrisk.StatChoice(who, part, out why);
                if (at < 0) return "skip: no appointed advisor or post matches '" + part + "' (" + string.Join(", ", posts.ToArray()) + ")";
            }
            LeaderType type = (LeaderType)Enum.Parse(typeof(LeaderType), posts[at]);
            k.ForceRemoveLeader(type);
            Session.MarkStoryChanged();
            Log("Co-op: test bot: advisor " + who[at] + " (" + type + ") removed by ForceRemoveLeader");
            return "ok: " + who[at] + " (" + type + ") left; advisors " + Kingdomsteps.Seats(BotKingdomSeats(k));
        }

        /// <summary>An artisan's gift: unlock the shop, ask for a gift from the first deck, collect it into the party's inventory.</summary>
        string BotKingdomArtisanGift(string part, bool collect)
        {
            KingdomState k = KingdomState.Instance;
            Artisan pick = null;
            foreach (RegionState r in k.Regions)
                if (r != null && r.Artisans != null)
                    foreach (Artisan a in r.Artisans)
                        if (a != null && pick == null && (string.IsNullOrEmpty(part) || BotKingdomName(a.Blueprint).IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0)) pick = a;
            if (pick == null) return "skip: no artisan " + (string.IsNullOrEmpty(part) ? "" : "named like '" + part + "' ") + "in the kingdom's regions (`H kingdom-artisans`)";
            string line = BotKingdomArtisanLine(pick);
            if (pick.Blueprint.ItemDecks == null || pick.Blueprint.ItemDecks.Count == 0) return "skip: " + line + " has no item deck";
            if (!collect)
            {
                pick.BuildingUnlocked = true;
                // [IL 2.1.7b] ScheduleProoduction returns at once while no tier is unlocked (what building the artisan's shop
                // upgrades does); the first tier is unlocked here, as a bare kingdom has none (PC job 2026-12-16: "ends0").
                if (pick.TiersUnlocked != null && pick.TiersUnlocked.Length > 0 && Array.IndexOf(pick.TiersUnlocked, true) < 0) pick.TiersUnlocked[0] = true;
                if (!pick.HasGift && pick.CurrentProduction.Count == 0) pick.RequestGift(pick.Blueprint.ItemDecks[0]);
                Session.MarkStoryChanged();
            }
            string wait = Kingdomrisk.GiftAnswer(collect, pick.HasGift, pick.CurrentProduction.Count, k.CurrentDay, pick.ProductionEndsOn, BotKingdomArtisanLine(pick));
            if (wait != null) { Log("Co-op: test bot: artisan gift: " + wait); return wait; }
            pick.CollectGift(Game.Instance.Player.Inventory);
            Session.MarkStoryChanged();
            Log("Co-op: test bot: artisan gift collected: " + line);
            return "ok: gift collected from " + line + " -> " + BotKingdomArtisanLine(pick);
        }

        /// <summary>The kingdom AI plays one day on its own (advisors take and resolve events without the player): the game's PlayOneDay.</summary>
        string BotKingdomAuto()
        {
            KingdomState k = KingdomState.Instance;
            if (k.AIRunner == null) return "fail: the kingdom has no AI runner (game version?)";
            string before = BotKingdomStatsToken(k);
            int day0 = k.CurrentDay, fin0 = k.FinishedEvents != null ? k.FinishedEvents.Count : 0;
            bool more = k.AIRunner.PlayOneDay();
            Session.MarkStoryChanged();
            return "ok: the kingdom AI played a day (more to do: " + more + "): day " + day0 + " -> " + k.CurrentDay + ", finished " + fin0 + " -> " + (k.FinishedEvents != null ? k.FinishedEvents.Count : 0) + "; stats before " + before + " after " + BotKingdomStatsToken(k);
        }

        string BotKingdomUnrestSet(string[] w)
        {
            int level;
            if (w.Length < 2 || !int.TryParse(w[1], out level) || !Enum.IsDefined(typeof(KingdomStatusType), level)) return "fail: kingdom-unrest <level number of KingdomStatusType>";
            if (KingdomUnrestSetter == null) return "fail: the game's unrest setter was not found (game version?)";
            KingdomState k = KingdomState.Instance;
            KingdomStatusType was = k.Unrest;
            KingdomUnrestSetter.Invoke(k, new object[] { (KingdomStatusType)level });
            Session.MarkStoryChanged();
            return "ok: unrest " + was + " -> " + k.Unrest;
        }
#endif
    }
}
