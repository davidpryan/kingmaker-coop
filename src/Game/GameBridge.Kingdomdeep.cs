#if !COOP_STUBS
using System;
using System.Collections.Generic;
using Kingmaker.Blueprints;
using Kingmaker.Kingdom;
using Kingmaker.Kingdom.Artisans;
using Kingmaker.Kingdom.Blueprints;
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
            // PR 749 game run: copied in place too (kday, kecon, kstats, kunrestlog), so in the fingerprint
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
            var unrest = new List<string>();
            if (k.UnrestChanges != null)
                foreach (UnrestChangeEntity u in k.UnrestChanges)
                    if (u != null) unrest.Add(u.OldUnrest + ">" + u.NewUnrest + ":" + u.ReasonType + ":" + ((long)u.Date.TotalMinutes).ToString(inv) + (string.IsNullOrEmpty(u.ReasonString) ? "" : ":" + u.ReasonString));
            d["unrestlog"] = unrest;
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
                        artisans.Add(Kingdomdeep.ArtisanLine(KdName(a.Blueprint), KdRegion(r), a.BuildingUnlocked, tiers, a.MasterpieceUnlocked, a.MasterpieceProduced,
                            a.TurnsWithoutMasterpiece, a.ProductionStartedOn, a.ProductionEndsOn, a.CurrentProduction == null ? 0 : a.CurrentProduction.Count, full));   // third review pass: no daily fields in the compared print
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
            return d;
        }

        /// <summary>KingdomPrint's parts from these lists (kbuffs, kdecks, ktimeline, kday, kecon, kstats, kunrestlog, deep); null when the switch is off (left out, as before).</summary>
        List<string> KingdomDeepPrint(KingdomState k)
        {
            if (!FeatureSwitches.On(FeatureSwitches.KingdomDeep)) return null;
            try { return Kingdomdeep.PrintParts(KingdomDeepParts(k, false)); }
            catch (Exception ex) { Once("kingdomdeep", "Co-op: the kingdom's buffs, decks and histories could not be read for the story check: " + ex.Message); return new List<string> { Kingdomdeep.PartName + "=?" }; }
        }

        // ---- the in-place copy of buffs, decks and timeline history (client), from the host's detail

        /// <summary>Client: in-place copies of the kingdom's buffs, decks or timeline (kingdom-patch and kingdom-full report it).</summary>
        public int KingdomDeepCopies;

        static string KdGuid(BlueprintScriptableObject bp) { return bp == null ? "-" : bp.AssetGuid; }

        static List<string> KdBuffIds(KingdomState k)
        {
            var r = new List<string>();
            if (k.ActiveBuffs != null)
                foreach (KingdomBuff b in k.ActiveBuffs.Enumerable)
                    if (b != null) r.Add(KdGuid(b.Blueprint) + "@" + (b.Region == null ? "-" : KdGuid(b.Region.Blueprint)) + ":" + b.EndsOnDay.ToString(CultureInfo.InvariantCulture));
            return r;
        }

        static List<string> KdDeckIds(KingdomState k)
        {
            var r = new List<string>();
            if (k.PriorityEventDeck != null) foreach (EventDeckEntry e in k.PriorityEventDeck) r.Add("P:" + (e == null ? "-" : KdGuid(e.Event) + "/" + KdGuid(e.SourceDeck)));
            if (k.EventDeck != null) foreach (EventDeckEntry e in k.EventDeck) r.Add(e == null ? "-" : KdGuid(e.Event) + "/" + KdGuid(e.SourceDeck));
            return r;
        }

        /// <summary>The unrest log as "old|new|reason|date ticks|reason text" (enum values as numbers; the text may hold '|').</summary>
        static List<string> KdUnrestLog(KingdomState k)
        {
            var r = new List<string>();
            var inv = CultureInfo.InvariantCulture;
            if (k.UnrestChanges != null)
                foreach (UnrestChangeEntity u in k.UnrestChanges)
                    if (u != null) r.Add(((int)u.OldUnrest).ToString(inv) + "|" + ((int)u.NewUnrest).ToString(inv) + "|" + ((int)u.ReasonType).ToString(inv) + "|" + u.Date.Ticks.ToString(inv) + "|" + (u.ReasonString ?? ""));
            return r;
        }

        static void KdPutList(Dictionary<string, string> d, string key, List<string> list)
        {
            if (list == null) return;
            d[key] = list.Count.ToString(CultureInfo.InvariantCulture);
            for (int i = 0; i < list.Count; i++) d[key + "." + i.ToString(CultureInfo.InvariantCulture)] = list[i];
        }

        static List<string> KdGetList(Dictionary<string, string> v, string key)
        {
            string n; int count;
            if (v == null || !v.TryGetValue(key, out n) || !int.TryParse(n, System.Globalization.NumberStyles.Integer, CultureInfo.InvariantCulture, out count) || count < 0 || count > 5000) return null;
            var r = new List<string>();
            for (int i = 0; i < count; i++) { string e; if (!v.TryGetValue(key + "." + i.ToString(CultureInfo.InvariantCulture), out e)) return null; r.Add(e); }
            return r;
        }

        /// <summary>Host: the lists behind kbuffs, kdecks and ktimeline, for the repair answer (KingdomDetail).</summary>
        void KingdomDeepDetail(KingdomState k, Dictionary<string, string> d)
        {
            if (!FeatureSwitches.On(FeatureSwitches.KingdomDeep)) return;
            try
            {
                KdPutList(d, "k.kb", KdBuffIds(k)); KdPutList(d, "k.kd", KdDeckIds(k)); KdPutList(d, "k.kt", KingdomDeepTimeline(k)); KdPutList(d, "k.ku", KdUnrestLog(k));
                d["k.improve"] = k.ScheduledSettlementImprovement.HasValue ? ((int)k.ScheduledSettlementImprovement.Value).ToString(CultureInfo.InvariantCulture) : "-";
            }
            catch (Exception ex) { Once("kingdomdeep.detail", "Co-op: the kingdom's buffs, decks or timeline could not be sent for the in-place copy: " + ex.Message); }
        }

        /// <summary>
        /// Client, inside RepairKingdom after KingdomPatch.Plan agreed and before the numbers are copied: bring the buffs,
        /// decks and timeline history to the host's where those parts differ. Null when done (or nothing to do), else why
        /// not (then nothing here was changed and the host's save is asked for). Buffs are only ever removed, and only
        /// those that ran out by the host's day (as UpdateTimelineOneDay removes them); decks are replaced by the
        /// host's lists of blueprints; the timeline history is only extended.
        /// </summary>
        string KingdomDeepCopy(KingdomState k, Dictionary<string, string> v, ICollection<string> differ, int hostDay, List<string> said)
        {
            bool buffs = differ.Contains(Kingdomdeep.PrintName("buffs")), decks = differ.Contains(Kingdomdeep.PrintName("decks")), timeline = differ.Contains(Kingdomdeep.PrintName("timeline"));
            bool unrestLog = differ.Contains(Kingdomdeep.PrintName("unrestlog")), econ = differ.Contains(Kingdomdeep.PrintName("econ"));
            if (!buffs && !decks && !timeline && !unrestLog && !econ) return null;   // kday, kstats and the rest of kecon: RepairKingdom copies those numbers
            // check everything first
            List<int> buffRemove = null;
            var buffList = new List<KingdomBuff>();
            if (buffs)
            {
                List<string> host = KdGetList(v, "k.kb");
                if (host == null) return "the host did not send its kingdom buffs";
                if (k.ActiveBuffs != null) foreach (KingdomBuff b in k.ActiveBuffs.Enumerable) if (b != null) buffList.Add(b);
                buffRemove = Kingdomdeep.BuffRemovals(KdBuffIds(k), host, hostDay);
                if (buffRemove == null) return "the host's kingdom buffs are not this copy's less the ones that ran out (a buff was added there)";
            }
            var newDeck = new List<EventDeckEntry>();
            var newPriority = new List<EventDeckEntry>();
            if (decks)
            {
                List<string> host = KdGetList(v, "k.kd");
                if (host == null) return "the host did not send its event decks";
                foreach (string e in host)
                {
                    bool prio = e.StartsWith("P:", StringComparison.Ordinal);
                    string[] p = (prio ? e.Substring(2) : e).Split('/');
                    if (p.Length != 2) return "bad deck entry from the host";
                    var ev = ResourcesLibrary.TryGetBlueprint<BlueprintKingdomEvent>(p[0]);
                    var deck = p[1] == "-" ? null : ResourcesLibrary.TryGetBlueprint<BlueprintKingdomDeck>(p[1]);
                    if (ev == null || p[1] != "-" && deck == null) return "a deck entry of the host's is not a blueprint here (" + e + ")";
                    var entry = new EventDeckEntry { Event = ev, SourceDeck = deck };
                    (prio ? newPriority : newDeck).Add(entry);
                }
            }
            List<string> addTimeline = null;
            System.Collections.IList timelineList = null;
            if (timeline)
            {
                List<string> host = KdGetList(v, "k.kt");
                List<string> here = KingdomDeepTimeline(k);
                if (host == null || here == null) return "the timeline history could not be read here or was not sent";
                addTimeline = Kingdomdeep.Appended(here, host);
                if (addTimeline == null) return "the host's timeline history does not continue this copy's";
                timelineList = _kdTimelineField.GetValue(k) as System.Collections.IList;
                if (timelineList == null) return "the timeline history list is missing here";
                foreach (string e in addTimeline) if (e.Split(':').Length != 3) return "bad timeline entry from the host";
            }
            var newUnrest = new List<UnrestChangeEntity>();
            if (unrestLog)
            {
                List<string> host = KdGetList(v, "k.ku");
                if (host == null) return "the host did not send its unrest log";
                if (k.UnrestChanges == null) return "the unrest log is missing here";
                var inv = CultureInfo.InvariantCulture;
                foreach (string e in host)
                {
                    string[] p = e.Split(new[] { '|' }, 5);
                    int o, n, why; long ticks;
                    if (p.Length != 5 || !int.TryParse(p[0], System.Globalization.NumberStyles.Integer, inv, out o) || !int.TryParse(p[1], System.Globalization.NumberStyles.Integer, inv, out n)
                        || !int.TryParse(p[2], System.Globalization.NumberStyles.Integer, inv, out why) || !long.TryParse(p[3], System.Globalization.NumberStyles.Integer, inv, out ticks)
                        || !Enum.IsDefined(typeof(KingdomStatusType), o) || !Enum.IsDefined(typeof(KingdomStatusType), n) || !Enum.IsDefined(typeof(KingdomStatusChangeReason), why))
                        return "bad unrest-log entry from the host";
                    newUnrest.Add(new UnrestChangeEntity { OldUnrest = (KingdomStatusType)o, NewUnrest = (KingdomStatusType)n, ReasonType = (KingdomStatusChangeReason)why, Date = new TimeSpan(ticks), ReasonString = p[4] == "" ? null : p[4] });
                }
            }
            SettlementState.LevelType? improve = null;
            bool improveSet = false;
            if (econ)
            {
                string imp;
                if (!v.TryGetValue("k.improve", out imp)) return "the host did not send its scheduled settlement improvement";
                if (imp != "-")
                {
                    int lv;
                    if (!int.TryParse(imp, System.Globalization.NumberStyles.Integer, CultureInfo.InvariantCulture, out lv) || !Enum.IsDefined(typeof(SettlementState.LevelType), lv))
                        return "bad scheduled settlement improvement from the host";
                    improve = (SettlementState.LevelType)lv;
                }
                improveSet = k.ScheduledSettlementImprovement != improve;
            }
            // apply
            if (unrestLog)
            {
                k.UnrestChanges.Clear(); k.UnrestChanges.AddRange(newUnrest);
                said.Add("unrest log (" + newUnrest.Count + ")");
            }
            if (improveSet)
            {
                k.ScheduledSettlementImprovement = improve;
                said.Add("scheduled settlement improvement");
            }
            if (buffs && buffRemove.Count > 0)
            {
                foreach (int i in buffRemove) k.ActiveBuffs.RemoveFact(buffList[i]);   // highest first; what the host's day did
                said.Add(buffRemove.Count + " kingdom buff(s) that ran out removed");
            }
            if (decks)
            {
                k.EventDeck.Clear(); k.EventDeck.AddRange(newDeck);
                k.PriorityEventDeck.Clear(); k.PriorityEventDeck.AddRange(newPriority);
                said.Add("event decks (" + newDeck.Count + "+" + newPriority.Count + ")");
            }
            if (timeline && addTimeline.Count > 0)
            {
                Type entryType = _kdTimelineField.FieldType.GetGenericArguments()[0];
                foreach (string e in addTimeline)
                {
                    string[] p = e.Split(':');
                    object entry = Activator.CreateInstance(entryType, true);
                    _kdTimelineId.SetValue(entry, p[0]);
                    _kdTimelineDay.SetValue(entry, int.Parse(p[1], CultureInfo.InvariantCulture));
                    _kdTimelineDid.SetValue(entry, p[2] == "y");
                    timelineList.Add(entry);
                }
                said.Add(addTimeline.Count + " timeline entr(ies)");
            }
            KingdomDeepCopies++;
            return null;
        }
#endif
    }
}
