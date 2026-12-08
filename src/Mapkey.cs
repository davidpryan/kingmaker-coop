using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The IsRevealed setter lookup of src/Game/GameBridge.Mapcatch.cs belongs to the switch "mapcatch" (see OwnerPart).</summary>
        static readonly OwnerPart MapcatchOwners = new OwnerPart(FeatureSwitches.MapCatch, "src/Mapkey.cs").Files("GameBridge.Mapcatch.cs");
    }

    /// <summary>
    /// Thread "mapkey" (issue #214), free of game types: the state check's world-map value, story.map. It names where
    /// the party stands on the world map (a location, or a road and how far along it, to 0.01) and fingerprints the
    /// revealed locations and the locations whose roads are opened. A copy that is not on the world map has "",
    /// a copy whose party is travelling has "travelling"; neither can be compared, so the check waits (the host
    /// cannot save mid-journey anyway). The value has no spaces (the bot's expect-same compares one word).
    /// Switch "mapcatch" (thread "catch up after time skips", 2026-12-08): a copy off the world map has "offmap|..."
    /// with its places, which are compared (where it stands is not); the closed locations are a third places part; and
    /// a joined copy that lacks some of the host's places takes them in place (MakePlan here, the game part in
    /// src/Game/GameBridge.Mapcatch.cs) instead of loading the host's save.
    /// </summary>
    public static class Mapkey
    {
        public const string Key = "story.map";
        public const string Travelling = "travelling";

        /// <summary>The value for a copy standing on the world map. Names are blueprint names (the same in every game language).</summary>
        public static string Text(string locationName, string locationGuid, string edgeName, string edgeGuid, float edgePosition, IEnumerable<string> revealedGuids, IEnumerable<string> openedGuids)
        {
            return Text(locationName, locationGuid, edgeName, edgeGuid, edgePosition, revealedGuids, openedGuids, null);
        }

        /// <summary>
        /// As above, with the closed locations (LocationData.IsClosed, set by the story) when <paramref name="closedGuids"/>
        /// is not null (switch "mapcatch").
        /// </summary>
        public static string Text(string locationName, string locationGuid, string edgeName, string edgeGuid, float edgePosition, IEnumerable<string> revealedGuids, IEnumerable<string> openedGuids, IEnumerable<string> closedGuids)
        {
            string where = !string.IsNullOrEmpty(locationGuid) ? "at:" + Word(locationName) + "#" + Short(locationGuid)
                : !string.IsNullOrEmpty(edgeGuid) ? "road:" + Word(edgeName) + "#" + Short(edgeGuid) + "@" + Math.Round(edgePosition, 2).ToString("0.00", CultureInfo.InvariantCulture)
                : "nowhere";
            return where + Places(revealedGuids, openedGuids, closedGuids);
        }

        /// <summary>
        /// Switch "mapcatch": the value for a copy that is not on the world map (in an area, in a loading screen) but has
        /// the world map's state. Its places (revealed, opened, closed) are compared like any other value; where the
        /// party stands is not (only the world map knows). Before, such a copy had "" and nothing was compared, so a
        /// location revealed by a conversation in an area, or on arrival after the save kept ready was made in the
        /// loading screen, was never seen as a difference there.
        /// </summary>
        public static string OffMapText(IEnumerable<string> revealedGuids, IEnumerable<string> openedGuids, IEnumerable<string> closedGuids)
        {
            return OffMap + Places(revealedGuids, openedGuids, closedGuids);
        }

        public const string OffMap = "offmap";

        static string Places(IEnumerable<string> revealedGuids, IEnumerable<string> openedGuids, IEnumerable<string> closedGuids)
        {
            return "|revealed:" + Print(revealedGuids) + "|opened:" + Print(openedGuids) + (closedGuids != null ? "|closed:" + Print(closedGuids) : "");
        }

        static string Word(string name) { return string.IsNullOrEmpty(name) ? "?" : name.Replace(' ', '_').Replace('|', '_'); }
        static string Short(string guid) { return guid.Length > 8 ? guid.Substring(0, 8) : guid; }

        static string Print(IEnumerable<string> guids)
        {
            var list = (guids ?? Enumerable.Empty<string>()).Where(g => !string.IsNullOrEmpty(g)).Distinct().ToList();
#if COOP_MUT
            if (!Mut.On("mapkey_unsorted"))
#endif
            list.Sort(StringComparer.Ordinal);
            unchecked
            {
                uint h = 2166136261;
                foreach (string part in list) { foreach (char c in part) { h ^= c; h *= 16777619; } h ^= 31; h *= 16777619; }
                return list.Count.ToString(CultureInfo.InvariantCulture) + ":" + h.ToString("x8");
            }
        }

        /// <summary>Both values can be judged (neither is empty nor "travelling"). Off the world map ("offmap|...") only the places are.</summary>
        public static bool Comparable(string a, string b) { return !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && a != Travelling && b != Travelling; }

        /// <summary>
        /// The state check's verdict: the same, or not comparable now. Each places part (revealed, opened, closed) present
        /// in both values must match; where the party stands must match unless one of the copies is off the world map.
        /// A part only one value has (an older copy without "closed") is not judged.
        /// </summary>
        public static bool Same(string a, string b)
        {
            if (!Comparable(a, b)) return true;
            if (a == b) return true;
            string whereA, whereB;
            Dictionary<string, string> pa = Parts(a, out whereA), pb = Parts(b, out whereB);
            foreach (KeyValuePair<string, string> kv in pa)
            {
                string other;
                if (pb.TryGetValue(kv.Key, out other) && other != kv.Value) return false;
            }
            if (whereA == OffMap || whereB == OffMap) return true;
            return whereA == whereB;
        }

        /// <summary>The places parts of a value ("revealed" -> "2:ab12cd34", ...) and where the party stands (its first part).</summary>
        public static Dictionary<string, string> Parts(string value, out string where)
        {
            var parts = new Dictionary<string, string>(StringComparer.Ordinal);
            where = "";
            if (string.IsNullOrEmpty(value)) return parts;
            string[] bits = value.Split('|');
            where = bits[0];
            for (int i = 1; i < bits.Length; i++)
            {
                int colon = bits[i].IndexOf(':');
                if (colon > 0) parts[bits[i].Substring(0, colon)] = bits[i].Substring(colon + 1);
            }
            return parts;
        }

        /// <summary>Where the party stands in a value: a location, a road, "nowhere", "offmap", "travelling" or "".</summary>
        public static string Where(string value) { string w; Parts(value, out w); return w; }

        /// <summary>
        /// Host, switch "readyonce": the save kept ready counts as out of date when its world-map value could not be judged
        /// then ("" or "travelling": made in a loading screen or mid-journey) and the value now differs. Session's own
        /// comparison treats such a value as "the same", which sent an out-of-date save three times in the game.
        /// </summary>
        public static bool ReadyStale(string atSave, string now)
        {
            atSave = atSave ?? ""; now = now ?? "";
            if (atSave == now) return false;
            if (Comparable(atSave, now)) return !Same(atSave, now);
            return true;
        }

        // ---------------------------------------------------------------- correction in place (switch "mapcatch")

        /// <summary>The repair detail's entries for story.map (host side): where, and the three lists, comma-joined.</summary>
        public const string DetailWhere = "m:where", DetailRevealed = "m:rev", DetailOpened = "m:open", DetailClosed = "m:closed";

        public static void PutDetail(Dictionary<string, string> d, string value, IEnumerable<string> revealed, IEnumerable<string> opened, IEnumerable<string> closed)
        {
            d[DetailWhere] = value ?? "";
            d[DetailRevealed] = Join(revealed);
            d[DetailOpened] = Join(opened);
            d[DetailClosed] = Join(closed);
        }

        static string Join(IEnumerable<string> guids)
        {
            var list = (guids ?? Enumerable.Empty<string>()).Where(g => !string.IsNullOrEmpty(g)).Distinct().ToList();
            list.Sort(StringComparer.Ordinal);
            return string.Join(",", list.ToArray());
        }

        static HashSet<string> Split(Dictionary<string, string> d, string key)
        {
            string text;
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (d != null && d.TryGetValue(key, out text) && !string.IsNullOrEmpty(text)) foreach (string g in text.Split(',')) if (g != "") set.Add(g);
            return set;
        }

        /// <summary>What a joined copy changes to take the host's world-map places, or why it cannot (then the host's save).</summary>
        public sealed class Plan
        {
            public readonly List<string> Reveal = new List<string>(), Open = new List<string>(), Close = new List<string>(), Unclose = new List<string>();
            public string Refused;
            public bool Nothing { get { return Refused == null && Reveal.Count + Open.Count + Close.Count + Unclose.Count == 0; } }
            public string Summary()
            {
                return Refused ?? ("revealed " + Reveal.Count + ", roads opened " + Open.Count + ", closed " + Close.Count + ", reopened " + Unclose.Count);
            }
        }

        /// <summary>
        /// The plan for this copy (game-free): locations the host has revealed and this copy has not are revealed here (no
        /// reveal actions run: the host ran them, and what they did comes with the story keys), the same for opened roads;
        /// closed follows the host's both ways. Refused when the party stands elsewhere on the world map (the host's
        /// save moves it), when this copy has revealed or opened a location the host has not (nothing is hidden here),
        /// or when the host's detail is missing.
        /// </summary>
        public static Plan MakePlan(Dictionary<string, string> host, string hereValue, IEnumerable<string> hereRevealed, IEnumerable<string> hereOpened, IEnumerable<string> hereClosed)
        {
            var plan = new Plan();
            if (host == null || !host.ContainsKey(DetailRevealed) || !host.ContainsKey(DetailOpened)) { plan.Refused = "no world-map places in the host's detail"; return plan; }
            string hostValue; host.TryGetValue(DetailWhere, out hostValue);
            string hw = Where(hostValue), mw = Where(hereValue);
            bool positions = hw != "" && mw != "" && hw != OffMap && mw != OffMap && hw != Travelling && mw != Travelling;
            if (positions && hw != mw) { plan.Refused = "the party stands elsewhere on the world map (host " + hw + ", here " + mw + ")"; return plan; }
            HashSet<string> hr = Split(host, DetailRevealed), ho = Split(host, DetailOpened), hc = Split(host, DetailClosed);
            var mr = new HashSet<string>(hereRevealed ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            var mo = new HashSet<string>(hereOpened ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            var mc = new HashSet<string>(hereClosed ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            var extraR = mr.Where(g => !hr.Contains(g)).OrderBy(g => g, StringComparer.Ordinal).ToList();
            var extraO = mo.Where(g => !ho.Contains(g)).OrderBy(g => g, StringComparer.Ordinal).ToList();
            if (extraR.Count > 0 || extraO.Count > 0)
            {
                plan.Refused = "this copy has " + (extraR.Count > 0 ? extraR.Count + " revealed location(s)" : "") + (extraR.Count > 0 && extraO.Count > 0 ? " and " : "")
                    + (extraO.Count > 0 ? extraO.Count + " opened road(s)" : "") + " the host has not (nothing is hidden here)";
                return plan;
            }
            plan.Reveal.AddRange(hr.Where(g => !mr.Contains(g)).OrderBy(g => g, StringComparer.Ordinal));
            plan.Open.AddRange(ho.Where(g => !mo.Contains(g)).OrderBy(g => g, StringComparer.Ordinal));
            if (host.ContainsKey(DetailClosed))
            {
                plan.Close.AddRange(hc.Where(g => !mc.Contains(g)).OrderBy(g => g, StringComparer.Ordinal));
                plan.Unclose.AddRange(mc.Where(g => !hc.Contains(g)).OrderBy(g => g, StringComparer.Ordinal));
            }
            return plan;
        }
    }
}
