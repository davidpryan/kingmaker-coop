using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Optional, next to IGame (#111 follow-up, "tablehold"): how many items lie on this copy's sell table while its vendor
    /// window trades. Implemented by GameBridge (GameBridge.Selltable.cs); a game without it never holds anything.
    /// </summary>
    public interface ISellTableGame
    {
        /// <summary>Items on this copy's sell table now (0 when not trading).</summary>
        int SellTableItems { get; }
    }

    /// <summary>
    /// Game-free rule (PC rerun 2026-12-14, sell-table-worn: "RESYNCED: 1 automatic resend ... inv for items.total,
    /// items.print"). A joined player puts a copy of an item on its own sell table; the host sells its own copy of the
    /// same item (a deal on the host). The joined copy now holds one more than the host, but that copy is on its table:
    /// the belongings sync leaves it there on purpose until the player's deal or cancel (#111, GameBridge.ApplyInventory
    /// "on the sell table, so left alone"), and the party's figures count the table (GetInventory). So the state check saw
    /// items.total/items.print differ for as long as the table stayed open, three checks in a row made an automatic resend
    /// of the inventory, and the bot failed a run in which the live sync had done what it should (the cancel's returned
    /// copy is removed by the next belongings tick, one second later).
    ///
    /// The rule: while this copy's sell table holds items, the inventory's item keys do not count towards the automatic
    /// catch-up (their run of differing checks starts again). Gold is not held (a deal moves it, and the trade hold has its
    /// own rule), nor anything else. Once the table is empty the keys count again from zero, so a difference that
    /// outlasts the table still gets its resend three checks later.
    /// </summary>
    public static class Tablehold
    {
        /// <summary>The state check's keys the table can make differ: the item counts.</summary>
        public static readonly string[] Keys = { "items.total", "items.print", "items.kinds" };

        public static bool Covers(string key) { return key != null && Keys.Contains(key); }

        /// <summary>The differing keys that count towards the automatic catch-up: all of them unless items lie on the table.</summary>
        public static List<string> Counted(IEnumerable<string> keys, int tableItems)
        {
            var list = (keys ?? Enumerable.Empty<string>()).ToList();
            if (tableItems <= 0) return list;
            return list.Where(k => !Covers(k)).ToList();
        }

        /// <summary>The line said once while a hold takes keys out of a state check.</summary>
        public static string HeldLine(IEnumerable<string> held, int tableItems)
        {
            return "Co-op: " + string.Join(", ", (held ?? Enumerable.Empty<string>()).ToArray()) + " differ while " + tableItems
                + " item(s) lie on this copy's sell table; not counted as a drift until the deal or the cancel";
        }
    }
}
