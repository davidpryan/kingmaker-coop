using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Game data scan row 5 (switch "npccheck", report only), free of game types. Level scripts change units that are
    /// not the party's outside combat: HideUnit (1,103 uses) takes one out of the game, SwitchToEnemy (902),
    /// SwitchToNeutral (293) and SwitchFaction (280) change its side. They run on both copies when the script runs on
    /// both, but after a one-copy script (a zone, a cutscene, a map object only one copy ran) nothing brings them back:
    /// corrections send sides only in combat and the one-sided repair (`onesided`) looks at whole units, not at a
    /// hidden one. This makes the difference visible first, the "combatcheck" way: two "info." keys in the state check,
    /// listed with both values when they differ in two checks in a row, never counted, never corrected, never a reload.
    ///   info.npcs.out      units of the area (not the party's, not dead) that are out of the game
    ///   info.npcs.side     units in the game whose faction is not their blueprint's own (a script switched it)
    /// Entries are "&lt;blueprint&gt;~&lt;first 8 of the host's id&gt;" (and "&gt;&lt;faction&gt;" for side), sorted,
    /// at most Combatprint.MaxShown shown with a hash over all (Combatprint.List).
    /// </summary>
    public static class Npccheck
    {
        public const string OutKey = "info.npcs.out", SideKey = "info.npcs.side";

        public struct Unit
        {
            public string HostId, Blueprint, Faction, OwnFaction;
            public bool InGame, Party, Dead;
        }

        static string Short(string id) { return string.IsNullOrEmpty(id) ? "?" : id.Length > 8 ? id.Substring(0, 8) : id; }

        static string Entry(Unit u) { return Combatprint.Clean(u.Blueprint) + "~" + Short(u.HostId); }

        /// <summary>info.npcs.out: the area's units that are out of the game (the party and the dead left out).</summary>
        public static string Out(IEnumerable<Unit> units)
        {
            var items = new List<string>();
            if (units != null)
                foreach (Unit u in units)
                    if (!u.Party && !u.Dead && !u.InGame) items.Add(Entry(u));
            return Combatprint.List(items);
        }

        /// <summary>info.npcs.side: units in the game whose faction differs from their blueprint's (party and dead left out).</summary>
        public static string Side(IEnumerable<Unit> units)
        {
            var items = new List<string>();
            if (units != null)
                foreach (Unit u in units)
                    if (!u.Party && !u.Dead && u.InGame && !string.IsNullOrEmpty(u.Faction) && u.Faction != (u.OwnFaction ?? ""))
                        items.Add(Entry(u) + ">" + Combatprint.Clean(u.Faction));
            return Combatprint.List(items);
        }

        /// <summary>The kind of a key this file makes ("npcout", "npcside"), or null.</summary>
        public static string Kind(string key) { return key == OutKey ? "npcout" : key == SideKey ? "npcside" : null; }

        /// <summary>A line for the bot: both texts and how many units were looked at.</summary>
        public static string Line(IList<Unit> units)
        {
            return "out " + Out(units) + " | side " + Side(units) + " | " + (units == null ? 0 : units.Count).ToString(CultureInfo.InvariantCulture) + " unit(s) looked at";
        }
    }
}
