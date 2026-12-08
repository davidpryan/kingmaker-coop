using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Bot part "botrest" (risk list: camp, rest, time, weather, fatigue, encumbrance). Game-free: the words of the
    /// "rest-state" answer, so that "expect-same <word>" can compare the host's and the joined copy's camp, clock,
    /// weather, meal buffs, weariness and load. The game side is src/Game/GameBridge.Botrest.cs.
    /// </summary>
    public static class Botrest
    {
        /// <summary>True for a buff whose name looks like a camp meal, a hunting or cooking result or a rest bonus (name parts, case ignored). Names from the blueprint list (2026-12-08): HeartyMeal, <Dish>Buff such as HuntersRoastBuff, MastodonSteakBuff, HeartyPurpleSoupBuff, OnionSoupBuff, BlackLinnormStewBuff; which of them a camp gives is GUESSED (not run).</summary>
        public static bool IsMealBuff(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (string part in new[] { "meal", "food", "wellfed", "well_fed", "stew", "feast", "campfire", "rested", "cook", "hunt", "steak", "roast", "soup" })
                if (name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>The meal buffs of the party as one token, by name and then member, remaining time in whole hours ("Linzi:MealBuff:23"), "none" for no one. The order of the party does not matter.</summary>
        public static string Meals(IEnumerable<string> member, IEnumerable<string> buff, IEnumerable<double> hoursLeft)
        {
            var m = (member ?? new string[0]).ToList(); var b = (buff ?? new string[0]).ToList(); var h = (hoursLeft ?? new double[0]).ToList();
            var items = new List<string>();
            for (int i = 0; i < b.Count && i < m.Count; i++)
            {
                if (!IsMealBuff(b[i])) continue;
                string left = i < h.Count ? (h[i] < 0 ? "permanent" : Math.Floor(h[i] + 0.5).ToString("0", CultureInfo.InvariantCulture)) : "?";
                items.Add(Clean(m[i]) + ":" + Clean(b[i]) + ":" + left);
            }
            items.Sort(StringComparer.Ordinal);
            return items.Count == 0 ? "none" : string.Join(",", items.ToArray());
        }

        /// <summary>
        /// "rations N day D hour H weather W meals M weary Y load L" for expect-same. The hour is the whole hour of the day (so it
        /// moves only when a copy's clock is off by an hour), the load a whole number of pounds ("?" when the game gave none).
        /// </summary>
        public static string Line(int rations, int day, int hourOfDay, string weather, string meals, string weary, double load)
        {
            return "rations " + rations.ToString(CultureInfo.InvariantCulture) + " day " + day.ToString(CultureInfo.InvariantCulture) + " hour " + hourOfDay.ToString(CultureInfo.InvariantCulture)
                + " weather " + Clean(weather ?? "?") + " meals " + (string.IsNullOrEmpty(meals) ? "none" : meals) + " weary " + (string.IsNullOrEmpty(weary) ? "none" : weary)
                + " load " + (load < 0 ? "?" : Math.Floor(load).ToString("0", CultureInfo.InvariantCulture));
        }

        /// <summary>Which camp job a "camp-role" word names: "hunter", "cook", "builder", "special", "guard"; null for anything else.</summary>
        public static string Role(string word)
        {
            switch ((word ?? "").ToLowerInvariant())
            {
                case "hunter": case "hunt": return "hunter";
                case "cook": case "cooker": return "cook";
                case "builder": return "builder";
                case "special": return "special";
                case "guard": case "watch": return "guard";
                default: return null;
            }
        }

        static string Clean(string s) { return (s ?? "?").Replace(" ", "").Replace(",", "").Replace(":", ""); }
    }
}
