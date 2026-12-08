#if !COOP_STUBS
using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Globalmap;
using Kingmaker.Globalmap.Blueprints;
using Kingmaker.Globalmap.State;
using Kingmaker.Kingdom;
using Kingmaker.Kingdom.Blueprints;
using Kingmaker.Kingdom.Tasks;
using KingmakerCoop.Net;
using CultureInfo = System.Globalization.CultureInfo;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botkingdomfull" part (thread "kingdom across copies", 2026-12-08). Test bot only: nothing
    // here runs for players, sends a message or installs a hook. Reached from BotKingdomRiskAction's default branch.
    //
    // Any copy:
    //   kingdom-full [part]        the whole kingdom, one word per part (src/Kingdomdeep.cs AllParts: day, econ, stats,
    //                              seats, events, tasks, finished, regions, resources, unrestlog, buffs, history, decks,
    //                              timeline, artisans, align, npcs, free) after "kfull <hash of all>", so
    //                              "C* kingdom-full" then "expect-same <part>" compares one part on every copy of a table
    //                              and "expect-same kfull" all of them. With a part name: that part's entries listed.
    // Host (refused until a `backup-save` of this run has finished, like the other kingdom shortcuts):
    //   kingdom-capital            puts the party's world-map place at the capital (the first claimed region's settlement
    //                              location, the founding region first) so the game passes kingdom days. Read in the IL
    //                              (2026-12-08): KingdomTimelineManager.CanAdvanceTime() is true only when
    //                              Player.GlobalMap.PartyLocation is the location of a claimed region's settlement; the
    //                              founding call claims KingdomRoot.BlueprintRegionCapital, whose settlement is prebuilt
    //                              with Location = BlueprintRegion.SettlementGlobalmapLocations[0]. The early save's
    //                              party stands at no such place, so every kingdom-day/kingdom-days answered SKIP (the PC's
    //                              throne-witnessed run, 12 skips). Off the world map it does what the game's
    //                              GlobalMapTeleport action does there: PartyPosition = new MapPosition(location); on the
    //                              map, as BotmapEnterLocation does (TeleportParty, PartyPosition, UpdatePawnPosition).
    //                              kingdom-setup runs it as its last step.
    //   kingdom-buff [name] [days] adds a kingdom buff (KingdomState.AddBuff(bp, capital region, null, days); default
    //                              TradingWithRazmiran, a buff with no components, for 3 days): one that runs out on a
    //                              later kingdom day, which changes nothing the fingerprint held before "kingdomdeep".
    public partial class GameBridge
    {
#if !COOP_STUBS
        string BotKingdomFullAction(string[] w, Session session)
        {
            switch (w[0])
            {
                case "kingdom-full": return BotKingdomFull(w.Length > 1 ? w[1] : null);
                case "kingdom-capital": case "kingdom-buff": break;
                default: return null;
            }
            string no = BotKingdomHostCheck(session, w[0]);
            if (no != null) return no;
            try { return w[0] == "kingdom-capital" ? BotKingdomCapital() : BotKingdomBuff(w); }
            catch (Exception ex)
            {
                Log("Co-op: test bot: " + w[0] + " threw " + ex);
                Session.MarkStoryChanged();
                return "fail: " + w[0] + " threw " + ex.GetType().Name + ": " + ex.Message + " (go back with `H backup-load " + _botgiveBackupName + "`)";
            }
        }

        string BotKingdomFull(string part)
        {
            if (!KingdomState.Founded) return "ok: no kingdom on this copy: kfull none";
            Dictionary<string, IList<string>> parts;
            try { parts = KingdomFullParts(KingdomState.Instance); }
            catch (Exception ex) { Log("Co-op: test bot: kingdom-full threw " + ex); return "fail: kingdom-full threw " + ex.GetType().Name + ": " + ex.Message; }
            if (part == null) return "ok: " + Kingdomdeep.Line(parts) + " print " + (KingdomDeepPrint(KingdomState.Instance) == null ? "off" : string.Join(";", KingdomDeepPrint(KingdomState.Instance).ToArray())) + " copied " + KingdomDeepCopies;
            string p = Kingdomdeep.PartFor(part);
            if (p == null) return "fail: kingdom-full " + part + ": no such part (" + string.Join(", ", Kingdomdeep.AllParts) + ")";
            IList<string> e;
            return "ok: " + Kingdomdeep.List(p, parts.TryGetValue(p, out e) ? e : null);
        }

        static RegionState BotKingdomCapitalRegion(KingdomState k)
        {
            RegionState first = null;
            BlueprintRegion capital = KingdomRoot.Instance != null ? KingdomRoot.Instance.BlueprintRegionCapital : null;
            foreach (RegionState r in k.Regions)
            {
                if (r == null || !r.IsClaimed || r.Settlement == null || r.Settlement.Location == null) continue;
                if (capital != null && r.Blueprint == capital) return r;
                if (first == null) first = r;
            }
            return first;
        }

        string BotKingdomCapital()
        {
            KingdomState k = KingdomState.Instance;
            if (KingdomTimelineManager.CanAdvanceTime())
                return "ok: a kingdom day can pass already (the party is at " + BotKingdomName(Game.Instance.Player.GlobalMap.PartyLocation) + ")";
            RegionState region = BotKingdomCapitalRegion(k);
            if (region == null) return "skip: no claimed region has a settlement with a world-map place (" + k.Regions.Count + " region(s)); the game passes no kingdom day without one";
            BlueprintLocation place = region.Settlement.Location;
            BlueprintLocation was = Game.Instance.Player.GlobalMap.PartyLocation;
            GlobalMapRules rules = GlobalMapRules.Instance;
            string how;
            if (rules != null)
            {
                if (rules.PartyInTravel) return "fail: the party is travelling on the world map";
                rules.TeleportParty(place);
                GlobalMapRules.State.PartyPosition = new MapPosition(place);
                rules.UpdatePawnPosition();
                how = "on the world map, as the game's GlobalMapTeleport action does there";
            }
            else
            {
                Game.Instance.Player.GlobalMap.PartyPosition = new MapPosition(place);
                how = "off the world map, as the game's GlobalMapTeleport action does there (PartyPosition only)";
            }
            Session.MarkStoryChanged();
            bool can = KingdomTimelineManager.CanAdvanceTime();
            Log("Co-op: test bot: kingdom-capital: world-map place " + BotKingdomName(was) + " -> " + place.name + " (" + how + "); a kingdom day can pass: " + can);
            return (can ? "ok: " : "fail: still no kingdom day: ") + "the party's world-map place is " + place.name + " (settlement of " + BotKingdomName(region.Blueprint)
                + ", was " + BotKingdomName(was) + "; " + how + "); a kingdom day can pass now: " + (can ? "yes" : "no");
        }

        string BotKingdomBuff(string[] w)
        {
            string want = w.Length > 1 ? w[1] : "TradingWithRazmiran";
            int days = 3;
            if (w.Length > 2 && (!int.TryParse(w[2], System.Globalization.NumberStyles.Integer, CultureInfo.InvariantCulture, out days) || days < 1 || days > 365))
                return "fail: kingdom-buff " + want + " " + w[2] + ": days must be 1 to 365";
            BlueprintKingdomBuff found = null;
            foreach (BlueprintKingdomBuff bp in ResourcesLibrary.GetBlueprints<BlueprintKingdomBuff>())
            {
                if (bp == null || bp.name == null || bp.name.IndexOf(want, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (found == null || bp.name.Equals(want, StringComparison.OrdinalIgnoreCase) || string.CompareOrdinal(bp.name, found.name) < 0 && !found.name.Equals(want, StringComparison.OrdinalIgnoreCase)) found = bp;
            }
            if (found == null) return "fail: no kingdom buff named like '" + want + "'";
            KingdomState k = KingdomState.Instance;
            RegionState region = BotKingdomCapitalRegion(k);
            KingdomBuff added = k.AddBuff(found, region, null, days);
            Session.MarkStoryChanged();
            if (added == null) return "fail: the game added no buff " + found.name;
            Log("Co-op: test bot: kingdom buff " + found.name + " added, ends on kingdom day " + added.EndsOnDay);
            return "ok: kingdom buff " + found.name + " in " + BotKingdomName(region != null ? region.Blueprint : null) + " ends on kingdom day " + added.EndsOnDay.ToString(CultureInfo.InvariantCulture)
                + " (today " + k.CurrentDay.ToString(CultureInfo.InvariantCulture) + ")";
        }
#endif
    }
}
