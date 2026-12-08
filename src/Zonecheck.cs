using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Blueprint scan S4 (switch "zonecheck", report only), free of game types. Area scripts switch script zones on and
    /// off (ScriptZoneActivate 61 and ScriptZoneDeactivate 71 uses in area data; time-of-day triggers such as the troll
    /// lair's night zones; once-only zones switch themselves off when they fire). A zone that is off on one copy and on
    /// on the other starts its scene, fight or spawn there only. Map objects hidden by scripts are compared by
    /// "hostlists"; the zones' on/off state was not compared by anything. This puts it in the state check, the
    /// "npccheck" way: one "info." key, listed with both values when it differs in two checks in a row, never counted,
    /// never corrected, never a reload.
    ///   info.zones.off   the loaded area's script zones that are off (not active) or out of the game
    /// Entries are "&lt;zone name&gt;~&lt;first 8 of its id&gt;" ("-out" added for one out of the game), sorted, at
    /// most Combatprint.MaxShown shown with a hash over all (Combatprint.List). A zone's id is its scene entity id,
    /// the same on every copy.
    /// </summary>
    public static class Zonecheck
    {
        public const string OffKey = "info.zones.off";

        public struct Zone
        {
            public string Id, Name;
            public bool Active, InGame;
        }

        static string Short(string id) { return string.IsNullOrEmpty(id) ? "?" : id.Length > 8 ? id.Substring(0, 8) : id; }

        /// <summary>One zone's entry, or null when it is on and in the game.</summary>
        public static string Entry(Zone z)
        {
            if (z.Active && z.InGame) return null;
            return Combatprint.Clean(z.Name) + "~" + Short(z.Id) + (z.InGame ? "" : "-out");
        }

        /// <summary>info.zones.off: the zones that are off or out of the game ("0" when none).</summary>
        public static string Off(IEnumerable<Zone> zones)
        {
            var items = new List<string>();
            if (zones != null)
                foreach (Zone z in zones)
                {
                    string e = Entry(z);
                    if (e != null) items.Add(e);
                }
            return Combatprint.List(items);
        }

        /// <summary>The kind of a key this file makes ("zoneoff"), or null.</summary>
        public static string Kind(string key) { return key == OffKey ? "zoneoff" : null; }

        /// <summary>
        /// A line for the bot ("zones-print"): "zones &lt;n&gt; offsum &lt;count&gt;#&lt;hash&gt; off &lt;list&gt;".
        /// "expect-same offsum" compares one word that changes with any entry, shown or not.
        /// </summary>
        public static string Line(IList<Zone> zones)
        {
            var entries = new List<string>();
            if (zones != null) foreach (Zone z in zones) { string e = Entry(z); if (e != null) entries.Add(e); }
            return "zones " + (zones == null ? 0 : zones.Count).ToString(CultureInfo.InvariantCulture)
                + " offsum " + Dialoghist.Fold(entries) + " off " + Combatprint.List(entries);
        }

        /// <summary>
        /// Whether a state check's notes (Session.LastStateNotes, "key: host=a here=b; ...") name the zones key: the
        /// bot's "zones-noted yes|no" reads it on the joined copy.
        /// </summary>
        public static bool Noted(string notes) { return Dialoghist.NotesName(notes, OffKey); }
    }
}
