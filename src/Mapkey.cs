using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "mapkey" (issue #214), free of game types: the state check's world-map value, story.map. It names where
    /// the party stands on the world map (a location, or a road and how far along it, to 0.01) and fingerprints the
    /// revealed locations and the locations whose roads are opened. A copy that is not on the world map has "",
    /// a copy whose party is travelling has "travelling"; neither can be compared, so the check waits (the host
    /// cannot save mid-journey anyway). The value has no spaces (the bot's expect-same compares one word).
    /// </summary>
    public static class Mapkey
    {
        public const string Key = "story.map";
        public const string Travelling = "travelling";

        /// <summary>The value for a copy standing on the world map. Names are blueprint names (the same in every game language).</summary>
        public static string Text(string locationName, string locationGuid, string edgeName, string edgeGuid, float edgePosition, IEnumerable<string> revealedGuids, IEnumerable<string> openedGuids)
        {
            string where = !string.IsNullOrEmpty(locationGuid) ? "at:" + Word(locationName) + "#" + Short(locationGuid)
                : !string.IsNullOrEmpty(edgeGuid) ? "road:" + Word(edgeName) + "#" + Short(edgeGuid) + "@" + Math.Round(edgePosition, 2).ToString("0.00", CultureInfo.InvariantCulture)
                : "nowhere";
            return where + "|revealed:" + Print(revealedGuids) + "|opened:" + Print(openedGuids);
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

        /// <summary>Both copies stand on the world map: the two values can be judged.</summary>
        public static bool Comparable(string a, string b) { return !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && a != Travelling && b != Travelling; }

        /// <summary>The state check's verdict: the same, or not comparable now.</summary>
        public static bool Same(string a, string b) { return !Comparable(a, b) || a == b; }
    }
}
