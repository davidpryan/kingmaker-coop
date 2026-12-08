#if !COOP_STUBS
using System;
using System.Collections.Generic;
using Kingmaker.Blueprints;
using Kingmaker.Kingdom;
using Kingmaker.Kingdom.Artisans;
using Kingmaker.Kingdom.Settlements;
using Kingmaker.Kingdom.Tasks;
using CultureInfo = System.Globalization.CultureInfo;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "kingdomdeep" part (switch "kingdomdeep", thread "kingdom across copies"). Reads the whole
    // kingdom as named lists of entries; src/Kingdomdeep.cs (game-free, tested) makes the words and the fingerprint's
    // "deep" value. KingdomPrint (GameBridge.cs) adds "deep=<value>" while the switch is on; KingdomPatch never copies
    // that part, so a difference there brings the host's save. The bot words are in GameBridge.BotKingdomFull.cs.
    //
    // Game members read (2.1.7b, member lists and IL in the cloud; nothing here has run in the game):
    //   KingdomState: CurrentDay, CurrentTurn, StartDay, BuildPoints, BPPerTurn, BPPerTurnTotal, BPPrevious,
    //   ConsumableEventBonus, Unrest, LastRavenVisitDay, BPOnLastRavenVisit, UnrestOnLastRavenVisit,
    //   ScheduledSettlementImprovement, Stats (KingdomStats.Stat Type/Value/Rank), Leaders (LeaderState Type,
    //   LeaderSelection (Leader Empty/Blueprint), AssignedTask), ActiveEvents (KingdomEvent EventBlueprint, Region,
    //   StartedOn, IsFinished, AssociatedTask), ActiveTasks (KingdomTask Region, StartedOn, IsStarted, AssignedLeader),
    //   FinishedEvents and EventHistory (KingdomEventHistoryEntry Event, Region, TriggeredOn, SolvedInDays, Type,
    //   WasIgnored), Regions (RegionState Blueprint, IsClaimed, IsUpgraded, UpgradeVariantSelected, Settlement
    //   (SettlementState Level, Buildings, FreeBuildings), Artisans), Resources (BlueprintLocation list),
    //   UnrestChanges (UnrestChangeEntity OldUnrest, NewUnrest, ReasonType, Date), ActiveBuffs.Enumerable
    //   (KingdomBuff Blueprint, Region, EndsOnDay), EventDeck / PriorityEventDeck (EventDeckEntry Event, SourceDeck),
    //   Alignment, AvailableNPCLeaders, FreeBuildings; private m_TimelineHistory (List of the private nested
    //   TimelineHistoryEntry: public fields EventId, Day, DidTrigger; written by StoreTimelineHistory) by reflection,
    //   looked up once, null-safe. Artisan: Blueprint, BuildingUnlocked, TiersUnlocked, MasterpieceUnlocked,
    //   MasterpieceProduced, TurnsWithoutMasterpiece, ProductionStartedOn, ProductionEndsOn, CurrentProduction.
    //   No lambda, no field of a kingdom type (coretypes): loops only.
    public partial class GameBridge
    {
#if !COOP_STUBS
        static System.Reflection.FieldInfo _kdTimelineField, _kdTimelineId, _kdTimelineDay, _kdTimelineDid;
        static bool _kdTimelineLooked;

        static string KdName(UnityEngine.Object bp) { return bp == null ? "-" : bp.name; }
        static string KdRegion(RegionState r) { return r == null ? "-" : KdName(r.Blueprint); }

        /// <summary>The private timeline history, or null when it cannot be read (then the part reads "?").</summary>
        static List<string> KingdomDeepTimeline(KingdomState k)
        {
            if (!_kdTimelineLooked)
            {
                _kdTimelineLooked = true;
                try
                {
                    var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
                    _kdTimelineField = typeof(KingdomState).GetField("m_TimelineHistory", flags);
                    Type entry = _kdTimelineField == null || !_kdTimelineField.FieldType.IsGenericType ? null : _kdTimelineField.FieldType.GetGenericArguments()[0];
                    if (entry != null) { _kdTimelineId = entry.GetField("EventId", flags); _kdTimelineDay = entry.GetField("Day", flags); _kdTimelineDid = entry.GetField("DidTrigger", flags); }
                }
                catch (Exception) { _kdTimelineField = null; }
            }
            if (_kdTimelineField == null || _kdTimelineId == null || _kdTimelineDay == null || _kdTimelineDid == null) return null;
            var list = _kdTimelineField.GetValue(k) as System.Collections.IEnumerable;
            var r = new List<string>();
            if (list == null) return r;
            var inv = CultureInfo.InvariantCulture;
            foreach (object e in list)
                if (e != null) r.Add(Convert.ToString(_kdTimelineId.GetValue(e), inv) + ":" + Convert.ToString(_kdTimelineDay.GetValue(e), inv) + ":" + ((bool)_kdTimelineDid.GetValue(e) ? "y" : "n"));
            return r;
        }

        static string KdHistory(KingdomEventHistoryEntry e)
        {
            var inv = CultureInfo.InvariantCulture;
            return e == null ? "-" : KdName(e.Event) + "@" + KdName(e.Region) + ":" + e.TriggeredOn.ToString(inv) + ":" + e.SolvedInDays.ToString(inv) + ":" + e.Type + (e.WasIgnored ? ":ignored" : "");
        }

        /// <summary>
        /// Only the parts behind the fingerprint's "deep" value (cheap enough for every state check). Not in it even then:
        /// an artisan's production end day, which Artisan.Update moves on every day of a help project (IL), so it would
        /// load a save a day; "full" (the bot's kingdom-full) adds it.
        /// </summary>
        static Dictionary<string, IList<string>> KingdomDeepParts(KingdomState k, bool full)
        {
            var d = new Dictionary<string, IList<string>>();
            var inv = CultureInfo.InvariantCulture;
            var buffs = new List<string>();
            if (k.ActiveBuffs != null)
                foreach (KingdomBuff b in k.ActiveBuffs.Enumerable)
                    if (b != null) buffs.Add(KdName(b.Blueprint) + "@" + KdRegion(b.Region) + ":" + b.EndsOnDay.ToString(inv));
            d["buffs"] = buffs;
            var history = new List<string>();
            if (k.EventHistory != null) foreach (KingdomEventHistoryEntry e in k.EventHistory) history.Add(KdHistory(e));
            d["history"] = history;
            var decks = new List<string>();
            if (k.PriorityEventDeck != null) foreach (EventDeckEntry e in k.PriorityEventDeck) decks.Add("P:" + (e == null ? "-" : KdName(e.Event) + "/" + KdName(e.SourceDeck)));
            if (k.EventDeck != null) foreach (EventDeckEntry e in k.EventDeck) decks.Add(e == null ? "-" : KdName(e.Event) + "/" + KdName(e.SourceDeck));
            d["decks"] = decks;
            d["timeline"] = KingdomDeepTimeline(k);
            var artisans = new List<string>();
            var free = new List<string>();
            if (k.FreeBuildings != null) foreach (BlueprintSettlementBuilding b in k.FreeBuildings) free.Add("kingdom:" + KdName(b));
            foreach (RegionState r in k.Regions)
            {
                if (r == null) continue;
                if (r.Artisans != null)
                    foreach (Artisan a in r.Artisans)
                    {
                        if (a == null) continue;
                        string tiers = "";
                        if (a.TiersUnlocked != null) foreach (bool t in a.TiersUnlocked) tiers += t ? "1" : "0";
                        artisans.Add(KdName(a.Blueprint) + "@" + KdRegion(r) + ":" + (a.BuildingUnlocked ? "b" : "-") + ":t" + tiers
                            + ":" + (a.MasterpieceUnlocked ? "m" : "-") + (a.MasterpieceProduced ? "M" : "-") + a.TurnsWithoutMasterpiece.ToString(inv)
                            + ":p" + a.ProductionStartedOn.ToString(inv) + (full ? "-" + a.ProductionEndsOn.ToString(inv) : "") + ":n" + (a.CurrentProduction == null ? 0 : a.CurrentProduction.Count).ToString(inv));
                    }
                if (r.Settlement != null && r.Settlement.FreeBuildings != null)
                    foreach (BlueprintSettlementBuilding b in r.Settlement.FreeBuildings) free.Add(KdRegion(r) + ":" + KdName(b));
            }
            d["artisans"] = artisans;
            d["free"] = free;
            d["align"] = new List<string> { k.Alignment.ToString() };
            var npcs = new List<string>();
            if (k.AvailableNPCLeaders != null) foreach (BlueprintUnit u in k.AvailableNPCLeaders) npcs.Add(KdName(u));
            d["npcs"] = npcs;
            return d;
        }

        /// <summary>Every part "kingdom-full" reports: the deep ones and the rest.</summary>
        static Dictionary<string, IList<string>> KingdomFullParts(KingdomState k)
        {
            var d = KingdomDeepParts(k, true);
            var inv = CultureInfo.InvariantCulture;
            d["day"] = new List<string> { "day=" + k.CurrentDay.ToString(inv), "turn=" + k.CurrentTurn.ToString(inv), "start=" + k.StartDay.ToString(inv) };
            d["econ"] = new List<string>
            {
                "bp=" + k.BuildPoints.ToString(inv), "bpturn=" + k.BPPerTurn.ToString(inv), "bptotal=" + k.BPPerTurnTotal.ToString(inv),
                "bpprev=" + k.BPPrevious.ToString(inv), "consum=" + k.ConsumableEventBonus.ToString(inv), "unrest=" + k.Unrest,
                "raven=" + k.LastRavenVisitDay.ToString(inv) + "|" + k.BPOnLastRavenVisit.ToString(inv) + "|" + k.UnrestOnLastRavenVisit,
                "improve=" + (k.ScheduledSettlementImprovement.HasValue ? k.ScheduledSettlementImprovement.Value.ToString() : "-"),
            };
            var stats = new List<string>();
            if (k.Stats != null) foreach (KingdomStats.Stat s in k.Stats) if (s != null) stats.Add(s.Type + ":" + s.Value.ToString(inv) + ":" + s.Rank.ToString(inv));
            d["stats"] = stats;
            var seats = new List<string>();
            foreach (LeaderState l in k.Leaders)
            {
                if (l == null) continue;
                KingdomTask t = l.AssignedTask;
                seats.Add(l.Type + "=" + (l.LeaderSelection == null || l.LeaderSelection.Empty ? "-" : KdName(l.LeaderSelection.Blueprint))
                    + (t == null ? "" : ":" + t.GetType().Name + "@" + KdRegion(t.Region)));
            }
            d["seats"] = seats;
            var events = new List<string>();
            foreach (KingdomEvent e in k.ActiveEvents)
            {
                if (e == null) continue;
                KingdomTaskEvent t = e.AssociatedTask;
                events.Add(KdName(e.EventBlueprint) + "@" + KdRegion(e.Region) + ":" + e.StartedOn.ToString(inv) + (e.IsFinished ? ":done" : "")
                    + (t == null ? "" : ":" + (t.IsStarted ? "started" : "waiting") + ":" + (t.AssignedLeader != null ? t.AssignedLeader.Type.ToString() : "-")));
            }
            d["events"] = events;
            var tasks = new List<string>();
            foreach (KingdomTask t in k.ActiveTasks)
                if (t != null && !(t is KingdomTaskEvent))
                    tasks.Add(t.GetType().Name + "@" + KdRegion(t.Region) + ":" + t.StartedOn.ToString(inv) + ":" + (t.IsStarted ? "started" : "waiting") + ":" + (t.AssignedLeader != null ? t.AssignedLeader.Type.ToString() : "-"));
            d["tasks"] = tasks;
            var finished = new List<string>();
            if (k.FinishedEvents != null) foreach (KingdomEventHistoryEntry e in k.FinishedEvents) finished.Add(KdHistory(e));
            d["finished"] = finished;
            var regions = new List<string>();
            foreach (RegionState r in k.Regions)
            {
                if (r == null) continue;
                string s = KdRegion(r) + ":" + (r.IsClaimed ? "claimed" : "-") + (r.IsUpgraded ? ":up" + r.UpgradeVariantSelected.ToString(inv) : "");
                if (r.Settlement != null)
                {
                    var b = new List<string>();
                    foreach (SettlementBuilding x in r.Settlement.Buildings) if (x != null) b.Add(KdName(x.Blueprint) + (x.IsFinished ? "" : "*"));
                    b.Sort(StringComparer.Ordinal);
                    s += ":" + r.Settlement.Level + ":" + string.Join("+", b.ToArray());
                }
                regions.Add(s);
            }
            d["regions"] = regions;
            var resources = new List<string>();
            if (k.Resources != null) foreach (Kingmaker.Globalmap.Blueprints.BlueprintLocation l in k.Resources) resources.Add(KdName(l));
            d["resources"] = resources;
            var unrest = new List<string>();
            if (k.UnrestChanges != null)
                foreach (UnrestChangeEntity u in k.UnrestChanges)
                    if (u != null) unrest.Add(u.OldUnrest + ">" + u.NewUnrest + ":" + u.ReasonType + ":" + ((long)u.Date.TotalMinutes).ToString(inv));
            d["unrestlog"] = unrest;
            return d;
        }

        /// <summary>KingdomPrint's "deep" value; null when the switch is off (then the part is left out, as before).</summary>
        string KingdomDeepPrint(KingdomState k)
        {
            if (!FeatureSwitches.On(FeatureSwitches.KingdomDeep)) return null;
            try { return Kingdomdeep.Print(KingdomDeepParts(k, false)); }
            catch (Exception ex) { Once("kingdomdeep", "Co-op: the kingdom's buffs, decks and histories could not be read for the story check: " + ex.Message); return "?"; }
        }
#endif
    }
}
