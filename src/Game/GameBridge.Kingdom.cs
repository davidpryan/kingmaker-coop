using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using KingmakerCoop.Net;
#if !COOP_STUBS
using Kingmaker.Kingdom;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "kingdom" part. Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        #region kingdom
        // ---------------------------------------------------------------- story.kingdom corrected in place
        //
        // Player 2's copy does not run the kingdom's day (GameBridge.Local blocks KingdomTimelineManager.UpdateTimeline),
        // so every kingdom change on the host used to load the host's save. The repair part now asks for story.kingdom's
        // detail too; this code copies the parts that are plain values and leaves everything else to the save.
        // The decision (which fingerprint parts may differ) is KingdomPatch.Plan in Session.cs, game-free and tested.
        // Checked against Assembly-CSharp 2.1.7b with the IL tools:
        // copied as values (each a plain field or an auto-property setter with no logic, unless noted):
        //   CurrentTurn (field; only UpdateTimelineOneDay touches it), CurrentDay (set_CurrentDay: plain), StartDay (plain), BuildPoints
        //   (set_BuildPoints raises IKingdomBPAmountChangedHandler, implemented only by three console-UI view models),
        //   Unrest (the private auto-setter, NOT SetUnrest: SetUnrest raises IKingdomUnrestHandler, which
        //   KingdomUnrestChangeTrigger, a kingdom-buff component that runs actions, implements), BPPerTurnTotal,
        //   BPPerTurn, BPPrevious, ConsumableEventBonus, LastRavenVisitDay / BPOnLastRavenVisit / UnrestOnLastRavenVisit,
        //   KingdomName, and KingdomStats (Stat.Value / Stat.Rank, plain int fields, changed daily on the host by
        //   SettlementBuilding.Recalculate and KingdomConditionalStatChange.OnNewDay through Changes.Apply).
        //   FinishedEvents: only entries removed (UpdateTimelineOneDay trims shown entries past eight; readers are the
        //   kingdom UI, the host's timeline, KingdomEvent.Resolve/RecurIfNeeded).
        // not copied (the save carries them; a difference there refuses before anything is changed):
        //   founding, claimed resources (LocationData.ClaimResource applies Changes), active events and tasks (creating or
        //   finishing one runs its start/resolve actions and rewards), regions (RegionState.Claim applies Changes),
        //   buildings (SettlementState.Update sets IsFinished and calls Fact.Activate, which runs the building's
        //   components), advisors (LeaderState facts), kingdom buffs (removing one runs Changes.Unapply), artisans,
        //   EventHistory (read by story conditions). (Switch kingdomdeep: event decks, the timeline history, the unrest-change
        //   log and the scheduled settlement improvement are copied in GameBridge.Kingdomdeep.cs.)
        // Neither of the last lists is in the fingerprint except where named in KingdomPatch, so no new reloads come of it.

        public int KingdomPatches, KingdomPatchRefusals;
        string _kingdomLastPatch = "";

#if !COOP_STUBS
        const int KingdomMaxFinishedSent = 1000;   // the history is trimmed to about eight when the kingdom is managed normally
        static readonly System.Reflection.MethodInfo KingdomUnrestSetter = HookcheckSetter(() => typeof(KingdomState).GetProperty("Unrest"));   // null-safe: a static initializer that throws stops the whole mod

        static List<string> KingdomFinishedIds(KingdomState k)
        {
            var inv = CultureInfo.InvariantCulture;
            return k.FinishedEvents.Select(e => e == null ? "" : GuidOf(e.Event) + "@" + GuidOf(e.Region) + ":" + e.TriggeredOn.ToString(inv) + ":" + e.SolvedInDays.ToString(inv)).ToList();
        }

        /// <summary>Host: the values behind story.kingdom, for the repair part's answer.</summary>
        void KingdomDetail(Dictionary<string, string> d)
        {
            d["k.print"] = KingdomPrint();
            var k = KingdomState.Instance;
            if (k == null) return;
            var inv = CultureInfo.InvariantCulture;
            d["k.turn"] = k.CurrentTurn.ToString(inv);
            d["k.bp"] = k.BuildPoints.ToString(inv);
            d["k.unrest"] = ((int)k.Unrest).ToString(inv);
            d["k.name"] = k.KingdomName ?? "";
            d["k.day"] = k.CurrentDay.ToString(inv);
            d["k.start"] = k.StartDay.ToString(inv);
            d["k.bpturn"] = k.BPPerTurnTotal.ToString(inv);
            d["k.bpper"] = k.BPPerTurn.ToString(inv);
            d["k.bpprev"] = k.BPPrevious.ToString(inv);
            d["k.consum"] = k.ConsumableEventBonus.ToString(inv);
            d["k.raven"] = k.LastRavenVisitDay.ToString(inv) + "|" + k.BPOnLastRavenVisit.ToString(inv) + "|" + ((int)k.UnrestOnLastRavenVisit).ToString(inv);
            if (k.Stats != null)
                foreach (KingdomStats.Stat s in k.Stats)
                    if (s != null) d["k.stat." + ((int)s.Type).ToString(inv)] = s.Value.ToString(inv) + "|" + s.Rank.ToString(inv);
            KingdomDeepDetail(k, d);   // switch kingdomdeep: buffs, decks, timeline history for the in-place copy
            List<string> fin = KingdomFinishedIds(k);
            if (fin.Count <= KingdomMaxFinishedSent)
            {
                d["k.fin"] = fin.Count.ToString(inv);
                for (int i = 0; i < fin.Count; i++) d["k.fin." + i.ToString(inv)] = fin[i];
            }
        }

        string KingdomRefuse(string why)
        {
            KingdomPatchRefusals++;
            return why;
        }

        /// <summary>Client: bring this copy's kingdom to the host's where only plain values differ. Null when done, else why not.</summary>
        string RepairKingdom(Dictionary<string, string> v)
        {
            var inv = CultureInfo.InvariantCulture;
            string hostPrint = Value(v, "k.print");
            if (hostPrint == "") return KingdomRefuse("no kingdom in the host's detail");
            string here = KingdomPrint();
            if (here == hostPrint) return null;
            if (!Guard.Allow("kingdom.patch")) return KingdomRefuse("kingdom corrections are paused for a while (guard)");
            var k = KingdomState.Instance;
            if (k == null || hostPrint == "none") return KingdomRefuse("the kingdom exists on only one copy");
            if (KingdomUnrestSetter == null) return KingdomRefuse("the game's unrest setter was not found (game version?)");

            Func<string, int?> num = key => { int n; return int.TryParse(Value(v, key), NumberStyles.Integer, inv, out n) ? (int?)n : null; };
            int? turn = num("k.turn"), bp = num("k.bp"), unrest = num("k.unrest"), day = num("k.day"), start = num("k.start"),
                bpTurn = num("k.bpturn"), bpPer = num("k.bpper"), bpPrev = num("k.bpprev"), consum = num("k.consum");
            if (turn == null || bp == null || unrest == null || day == null || start == null || bpTurn == null || bpPer == null || bpPrev == null || consum == null)
                return KingdomRefuse("the host's kingdom detail is incomplete");
            if (!Enum.IsDefined(typeof(KingdomStatusType), unrest.Value)) return KingdomRefuse("unknown unrest level " + unrest.Value);
            if (day.Value < k.CurrentDay) return KingdomRefuse("this copy's kingdom day (" + k.CurrentDay + ") is past the host's (" + day.Value + ")");
            if (turn.Value < k.CurrentTurn) return KingdomRefuse("this copy's kingdom turn (" + k.CurrentTurn + ") is past the host's (" + turn.Value + ")");
            string[] raven = Value(v, "k.raven").Split('|');
            int ravenDay, ravenBp, ravenUnrest;
            if (raven.Length != 3 || !int.TryParse(raven[0], NumberStyles.Integer, inv, out ravenDay) || !int.TryParse(raven[1], NumberStyles.Integer, inv, out ravenBp)
                || !int.TryParse(raven[2], NumberStyles.Integer, inv, out ravenUnrest) || !Enum.IsDefined(typeof(KingdomStatusType), ravenUnrest))
                return KingdomRefuse("the host's kingdom detail is incomplete (raven)");

            // stats: every entry must name a stat this copy has, before anything is changed
            var stats = new List<KeyValuePair<KingdomStats.Stat, int[]>>();
            foreach (var kv in v)
            {
                if (!kv.Key.StartsWith("k.stat.", StringComparison.Ordinal)) continue;
                int type, value, rank;
                string[] p = kv.Value.Split('|');
                if (!int.TryParse(kv.Key.Substring(7), NumberStyles.Integer, inv, out type) || !Enum.IsDefined(typeof(KingdomStats.Type), type) || p.Length != 2
                    || !int.TryParse(p[0], NumberStyles.Integer, inv, out value) || !int.TryParse(p[1], NumberStyles.Integer, inv, out rank))
                    return KingdomRefuse("bad kingdom stat entry " + kv.Key);
                KingdomStats.Stat stat = k.Stats == null ? null : k.Stats[(KingdomStats.Type)type];
                if (stat == null) return KingdomRefuse("kingdom stat " + (KingdomStats.Type)type + " missing here");
                stats.Add(new KeyValuePair<KingdomStats.Stat, int[]>(stat, new[] { value, rank }));
            }

            List<string> hostFinished = null;
            int? finCount = num("k.fin");
            if (finCount != null)
            {
                hostFinished = new List<string>();
                for (int i = 0; i < finCount.Value; i++)
                {
                    string id;
                    if (!v.TryGetValue("k.fin." + i.ToString(inv), out id)) return KingdomRefuse("the host's finished-events list is incomplete");
                    hostFinished.Add(id);
                }
            }
            List<int> removeFinished;
            string why = KingdomPatch.Plan(hostPrint, here, hostFinished, KingdomFinishedIds(k), out removeFinished);
            if (why != null) return KingdomRefuse(why);

            // apply: values only, no action, no event start or resolution
            var said = new List<string>();
            // switch kingdomdeep: buffs that ran out, the decks and the timeline history first (a buff's removal undoes
            // its stat changes; the host's stats are copied below); it checks everything before it changes anything
            string deepWhy = KingdomDeepCopy(k, v, KingdomPatch.Differing(hostPrint, here), day.Value, said);
            if (deepWhy != null) return KingdomRefuse(deepWhy);
            if (k.CurrentTurn != turn.Value) { said.Add("turn " + k.CurrentTurn + "->" + turn.Value); k.CurrentTurn = turn.Value; }
            if (k.BuildPoints != bp.Value) { said.Add("build points " + k.BuildPoints + "->" + bp.Value); k.BuildPoints = bp.Value; }
            if ((int)k.Unrest != unrest.Value) { said.Add("unrest " + k.Unrest + "->" + (KingdomStatusType)unrest.Value); KingdomUnrestSetter.Invoke(k, new object[] { (KingdomStatusType)unrest.Value }); }
            string hostName = Value(v, "k.name");
            if ((k.KingdomName ?? "") != hostName) { said.Add("name"); k.KingdomName = hostName; }
            if (k.CurrentDay != day.Value) { said.Add("day " + k.CurrentDay + "->" + day.Value); k.CurrentDay = day.Value; }
            // Full suite 2026-12-09: the first day is in the "kday" part, which Kingdomdeep.CopiedParts declares copied in place,
            // but a difference used to refuse the whole correction. Only the bot's day jumps (calendar-jump, fixture-set
            // kingdom-day) change it after founding; set_StartDay is a plain backing-field store (IL), read by UpdateTimeline,
            // ToDate/ToDay, HasEventTriggered and QuestObjective.Start, none of which runs here because of the copy.
            if (k.StartDay != start.Value) { said.Add("first day " + k.StartDay + "->" + start.Value); k.StartDay = start.Value; }
            k.BPPerTurnTotal = bpTurn.Value; k.BPPerTurn = bpPer.Value; k.BPPrevious = bpPrev.Value; k.ConsumableEventBonus = consum.Value;
            k.LastRavenVisitDay = ravenDay; k.BPOnLastRavenVisit = ravenBp; k.UnrestOnLastRavenVisit = (KingdomStatusType)ravenUnrest;
            int statsChanged = 0;
            foreach (var s in stats)
            {
                if (s.Key.Value == s.Value[0] && s.Key.Rank == s.Value[1]) continue;
                s.Key.Value = s.Value[0]; s.Key.Rank = s.Value[1]; statsChanged++;
            }
            if (statsChanged > 0) said.Add(statsChanged + " stat(s)");
            foreach (int i in removeFinished) k.FinishedEvents.RemoveAt(i);   // highest first
            if (removeFinished.Count > 0) said.Add(removeFinished.Count + " old finished event(s) dropped");

            string after = KingdomPrint();
            if (after != hostPrint)
                return KingdomRefuse("still differs after copying the plain values (" + string.Join(", ", KingdomPatch.Differing(hostPrint, after).ToArray()) + ")");
            KingdomPatches++;
            _kingdomLastPatch = string.Join(", ", said.ToArray());
            bool screen = KingdomRefreshUi(k);
            Log("Co-op: kingdom corrected in place to the host's (" + (said.Count == 0 ? "no visible change" : _kingdomLastPatch) + "; no event or reward run here"
                + (screen ? "; the open kingdom screen was refreshed" : "") + ")");
            return null;
        }

        /// <summary>After a patch: rebuild the kingdom UI's lists as the game does after each kingdom day. True if a kingdom screen is open.</summary>
        bool KingdomRefreshUi(KingdomState k)
        {
            bool screen = KingdomScreenOpen;
            try
            {
                if (k.UIView != null) k.UIView.Update(true);   // UpdateTimeline does the same; the event it raises reaches UI handlers only
                // IKingdomTimeChanged: implemented by kingdom UI classes only (toolbar, navigation, leaders, event window)
                if (screen) Kingmaker.PubSubSystem.EventBus.RaiseEvent<IKingdomTimeChanged>(new Action<IKingdomTimeChanged>(CtKingdomTimeChanged));
            }
            catch (Exception ex) { Log("Co-op: the kingdom screen could not be refreshed after the correction (" + ex.Message + "); reopen it to see the host's values"); }
            return screen;
        }

        /// <summary>
        /// Test-bot actions: kingdom-print (the story.kingdom fingerprint, for expect-same print), kingdom-patch (counts),
        /// and on the host kingdom-bp N (changes the build points: a plain-value change the client should copy in place).
        /// </summary>
        string KingdomBotAction(string[] w)
        {
            if (w[0] == "kingdom-print") return "ok: print " + KingdomPrint();
            if (w[0] == "kingdom-patch")
                return "ok: kingdom corrected in place " + KingdomPatches + " time(s), refused " + KingdomPatchRefusals + " (each refusal asks for the host's save) deepcopies " + KingdomDeepCopies + (_kingdomLastPatch != "" ? "; last: " + _kingdomLastPatch : "");
            if (w[0] == "kingdom-bp")
            {
                if (Session == null || Session.Mode != SessionMode.Host) return "fail: kingdom-bp is for the host";
                var k = KingdomState.Instance;
                if (k == null || !KingdomState.Founded) return "fail: no kingdom founded";
                int n;
                if (w.Length < 2 || !int.TryParse(w[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return "fail: kingdom-bp <amount>";
                k.BuildPoints = k.BuildPoints + n;
                Session.MarkStoryChanged();
                return "ok: build points now " + k.BuildPoints;
            }
            return null;
        }
#else
        string KingdomBotAction(string[] w) { return null; }
#endif
        #endregion
    }
}
