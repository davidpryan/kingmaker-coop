using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Weak-spot list 2026-12-08 item 8 (switch "objcheck", report only), free of game types. Breakable walls and
    /// other destructibles are map objects with an invisible "kitten" unit: damage to the kitten runs the level's
    /// DamageToMapObjectTrigger, whose actions hide the object (HideMapObject) and often spawn rubble or a passage.
    /// The host sends map-object states ("local.objects") and a joined copy applies them again every 15 s, but no state
    /// check compared them, so an object broken or hidden on one copy only, or a door, lock, lever or trap that the
    /// repair could not set, stayed unseen. Loot containers were compared only when someone opened one (loot.ask).
    /// This puts all three in the state check, the "npccheck" way: three "info." keys, listed with both values when
    /// they differ in two checks in a row, never counted, never corrected, never a reload.
    ///   info.objects.out     the area's map objects that are out of the game (broken, or hidden by a script)
    ///   info.objects.state   the in-game map objects with a state (revealed, trap off, unlocked, door, lever, ...)
    ///   info.loot            the area's loot containers that hold items, with a count and hash of their contents
    /// Entries are "&lt;name&gt;~&lt;first 8 of the id&gt;" (plus "=&lt;state&gt;" or "=&lt;contents&gt;"), sorted, at
    /// most Combatprint.MaxShown shown with a hash over all (Combatprint.List). An object's id is
    /// MapObjectEntityData.UniqueId (scene or save, the same on every copy).
    /// </summary>
    public static class Objcheck
    {
        public const string OutKey = "info.objects.out", StateKey = "info.objects.state", LootKey = "info.loot";

        public struct MapObject
        {
            public string Id, Name;
            public bool InGame;
            /// <summary>The "local.objects" state text (GameBridge.ObjectState): "-" or "p", trap mark, ";i=flags"...</summary>
            public string State;
        }

        public struct Container
        {
            public string Id, Name;
            /// <summary>Item blueprint -> count (the container's ItemsCollection).</summary>
            public Dictionary<string, int> Items;
        }

        static string Short(string id) { return string.IsNullOrEmpty(id) ? "?" : id.Length > 8 ? id.Substring(0, 8) : id; }

        static string Name(string name, string id) { return Combatprint.Clean(string.IsNullOrEmpty(name) ? "object" : name) + "~" + Short(id); }

        /// <summary>A state or contents text with this format's separators swapped (not cut, unlike a name).</summary>
        static string Safe(string text)
        {
            var sb = new System.Text.StringBuilder(text.Length);
            foreach (char c in text)
                sb.Append(c == ';' ? '|' : c == ',' || c == ' ' || c == '@' || c == '<' || c == ':' || c == '#' || c == '*' ? '_' : c);
            return sb.ToString();
        }

        /// <summary>A state with nothing in it: not perceived, no trap mark, no component state.</summary>
        public static bool Plain(string state) { return string.IsNullOrEmpty(state) || state == "-"; }

        /// <summary>info.objects.out: objects out of the game ("0" when none).</summary>
        public static string Out(IEnumerable<MapObject> objects)
        {
            var items = new List<string>();
            if (objects != null)
                foreach (MapObject o in objects)
                    if (!o.InGame && !string.IsNullOrEmpty(o.Id)) items.Add(Name(o.Name, o.Id));
            return Combatprint.List(items);
        }

        /// <summary>info.objects.state: in-game objects whose state is not plain, with the state ("0" when none).</summary>
        public static string State(IEnumerable<MapObject> objects)
        {
            var items = new List<string>();
            if (objects != null)
                foreach (MapObject o in objects)
                    if (o.InGame && !string.IsNullOrEmpty(o.Id) && !Plain(o.State)) items.Add(Name(o.Name, o.Id) + "=" + Safe(o.State));
            return Combatprint.List(items);
        }

        /// <summary>One container's contents: "&lt;stacks&gt;/&lt;items&gt;/&lt;hash&gt;", or null when empty.</summary>
        public static string Contents(Dictionary<string, int> items)
        {
            if (items == null) return null;
            var lines = new List<string>();
            int total = 0;
            foreach (var kv in items)
            {
                if (string.IsNullOrEmpty(kv.Key) || kv.Value <= 0) continue;
                lines.Add(kv.Key + "=" + kv.Value.ToString(CultureInfo.InvariantCulture));
                total += kv.Value;
            }
            if (lines.Count == 0) return null;
            lines.Sort(System.StringComparer.Ordinal);
            return lines.Count.ToString(CultureInfo.InvariantCulture) + "/" + total.ToString(CultureInfo.InvariantCulture) + "/" + Hash(string.Join("|", lines.ToArray()));
        }

        /// <summary>info.loot: containers that hold anything, with their contents ("0" when none).</summary>
        public static string Loot(IEnumerable<Container> containers)
        {
            var items = new List<string>();
            if (containers != null)
                foreach (Container c in containers)
                {
                    if (string.IsNullOrEmpty(c.Id)) continue;
                    string contents = Contents(c.Items);
                    if (contents != null) items.Add(Name(c.Name, c.Id) + "=" + contents);
                }
            return Combatprint.List(items);
        }

        /// <summary>FNV-1a, 8 hex digits: the same on every copy and every runtime (string.GetHashCode is not).</summary>
        static string Hash(string s)
        {
            uint h = 2166136261;
            foreach (char ch in s) { h ^= ch; h *= 16777619; }
            return h.ToString("x8", CultureInfo.InvariantCulture);
        }

        /// <summary>The kind of a key this file makes ("objout", "objstate", "loot"), or null.</summary>
        public static string Kind(string key) { return key == OutKey ? "objout" : key == StateKey ? "objstate" : key == LootKey ? "loot" : null; }

        /// <summary>A line for the bot ("objects-print"): the three texts and how many objects and containers were looked at.</summary>
        public static string Line(IList<MapObject> objects, IList<Container> containers)
        {
            return "out " + Out(objects) + " | state " + State(objects) + " | loot " + Loot(containers) + " | "
                + (objects == null ? 0 : objects.Count).ToString(CultureInfo.InvariantCulture) + " object(s), "
                + (containers == null ? 0 : containers.Count).ToString(CultureInfo.InvariantCulture) + " container(s) looked at";
        }
    }
}
