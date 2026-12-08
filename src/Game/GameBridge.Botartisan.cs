using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Kingdom;
using Kingmaker.Kingdom.Artisans;
using CultureInfo = System.Globalization.CultureInfo;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botartisan" part. Test bot only, read-only: nothing here runs for players, sends a message or
    // installs a hook. docs/risks/COVERAGE.md entry C: the artisans' tier (stat value vs rank) was not compared.
    //
    //   artisan-tier   any copy: "ok: artisan-tier <Name/tiers=<unlocked>of<all>/top<index>/prod<n>/ends<day>,...> stats <Name:value:rank,...>"
    //                  per artisan of the kingdom's regions: Artisan.TiersUnlocked (a bool per BlueprintKingdomArtisan.Tiers entry;
    //                  each tier's unlock is a ConditionsChecker on the blueprint, which this bot does not run), the highest
    //                  unlocked tier (-1 none), CurrentProduction count, ProductionEndsOn; then the kingdom's stats as value:rank
    //                  (KingdomStats.Stat.Value and .Rank), so a tier that follows the value where the game means the rank (or the
    //                  other way round) shows in `expect-same artisan-tier` between the copies, and by hand against the stats.
    //                  Nothing is changed.
    // Game members (IL, 2026-12-08, not run): Artisan.Blueprint, TiersUnlocked (public bool[]), CurrentProduction,
    // ProductionEndsOn; BlueprintKingdomArtisan.Tiers; KingdomState.Instance.Regions / Stats; KingdomStats.Stat Type/Value/Rank.
    public partial class GameBridge
    {
        string BotartisanAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "artisan-tier") return null;
#if COOP_STUBS
            return "fail: not in the stand-in game";
#else
            if (session == null) return "fail: no session";
            if (!InGame) return "fail: not in a game (loading?)";
            try { return BotartisanReport(); }
            catch (Exception ex) { Log("Bot artisan-tier threw " + ex); return "fail: artisan-tier threw " + ex.GetType().Name + ": " + ex.Message; }
#endif
        }

#if !COOP_STUBS
        string BotartisanReport()
        {
            if (!KingdomState.Founded) return "ok: no kingdom on this copy: artisan-tier none";
            KingdomState k = KingdomState.Instance;
            var inv = CultureInfo.InvariantCulture;
            var lines = new List<string>();
            foreach (RegionState r in k.Regions)
            {
                if (r == null || r.Artisans == null) continue;
                foreach (Artisan a in r.Artisans)
                {
                    if (a == null) continue;
                    bool[] t = a.TiersUnlocked;
                    int unlocked = 0, top = -1, all = a.Blueprint != null && a.Blueprint.Tiers != null ? a.Blueprint.Tiers.Length : 0;
                    if (t != null) for (int i = 0; i < t.Length; i++) if (t[i]) { unlocked++; top = i; }
                    lines.Add(BotKingdomName(a.Blueprint) + "/tiers=" + unlocked.ToString(inv) + "of" + all.ToString(inv) + "/top" + top.ToString(inv)
                        + "/prod" + (a.CurrentProduction == null ? 0 : a.CurrentProduction.Count).ToString(inv) + "/ends" + a.ProductionEndsOn.ToString(inv));
                }
            }
            string text = "artisan-tier " + (lines.Count == 0 ? "none" : string.Join(",", lines.ToArray())) + " stats " + BotKingdomStatsToken(k);
            Log("Bot artisan-tier: " + text);
            return "ok: " + text;
        }
#endif
    }
}
