using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
#if !COOP_STUBS
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic.Class.LevelUp;
#endif
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Kingmaker.View.MapObjects;
using KingmakerCoop.Net;
using UnityEngine;
using UnityModManagerNet;
#if !COOP_STUBS
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.Controllers.Rest;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "guard" part. The rules (GuardBook, the static Guard the call sites use) are game-free in
    // Session.cs. This part points Guard at the session's book, reads guard.txt and offers the bot actions. The call
    // sites are one line each: `if (!Guard.Allow("kind", subject)) <skip, old or safe behaviour>;` in ApplySnapshot
    // (pos.teleport), FeedbackSmooth (pos.glide, pos.glide.stuck), MatchBuffs (buff.fix), ApplyInventory (inv.add,
    // inv.remove), ItemstateMatchGroup (itemstate.fix), StashMatch (container.match: loot, bags and the stash),
    // LootwinOnBag / LootwinClientTick (bag.make, bag.remove), ApplyObject / Corrected (object.fix), PartsRunFollow
    // (part.follow), RepairKingdom (kingdom.patch), the dialog step tick / OutOfStep (dialog.outofstep),
    // SendVendorStock (vendor.stock), PortraitsAsk (portrait.ask), TimeTick (clock.follow, clock.jump); and in Session:
    // save.ask, repair.ask, catchup.auto, refusal.
    public partial class GameBridge
    {
        public const string GuardFile = "guard.txt";

        /// <summary>Main.Load: count in the session's book (session time); read guard.txt from the mod's folder if there is one.</summary>
        public static void GuardSetup(string modPath, Session session, Action<string> log)
        {
            try
            {
                Guard.Book = session.Guards;
                string file = modPath == null ? null : Path.Combine(modPath, GuardFile);
                if (file == null || !File.Exists(file)) return;
                List<string> notes = session.Guards.Configure(File.ReadAllText(file));
                foreach (string n in notes.Take(10)) log("Co-op: " + n);
                log("Co-op: guard settings read from " + GuardFile + (session.Guards.Enabled ? "" : " (the guard is off)"));
            }
            catch (Exception ex) { log("Co-op: could not read " + GuardFile + " (" + ex.Message + "); the guard keeps its defaults"); }
        }

        /// <summary>True when matching these counts would change anything (so only real corrections are counted).</summary>
        static bool GuardCountsDiffer(Dictionary<string, int> want, Dictionary<string, int> have)
        {
            int n;
            foreach (var kv in want) if (!have.TryGetValue(kv.Key, out n) || n < kv.Value) return true;
            foreach (var kv in have) if (kv.Value > (want.TryGetValue(kv.Key, out n) ? n : 0)) return true;
            return false;
        }

        /// <summary>
        /// Bot actions (any copy, also outside a game):
        ///   guard                         what is paused, trips so far
        ///   guard trip kind [subject]     count that kind until it trips (to see the log line, the light and the report)
        ///   guard paused kind [subject]   ok if it is paused now, fail if not
        ///   guard clear                   lift every pause
        /// </summary>
        string GuardBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "guard") return null;
            GuardBook book = Guard.Book;
            if (w.Length == 1)
            {
                List<string> lines = book.WindowLines();
                return "ok: " + book.TripsTotal + " trip(s), " + book.SkippedTotal + " skipped" + (lines.Count > 0 ? "; " + string.Join("; ", lines.ToArray()) : "");
            }
            if (w[1] == "clear") { book.ClearPauses(); return "ok: every pause lifted"; }
            if (w.Length < 3) return "fail: guard trip|paused <kind> [subject]";
            if (w[1] == "trip")
            {
                int before = book.TripsTotal;
                for (int i = 0; i < 5000 && book.TripsTotal == before; i++) book.Allow(w[2], w.Length > 3 ? w[3] : null);
                return book.TripsTotal > before ? "ok: " + book.Trips.Last().Text : "fail: " + w[2] + " did not trip (off, or the guard is off)";
            }
            if (w[1] == "paused")
            {
                string s = w.Length > 3 ? w[3] : null;
                return book.IsPaused(w[2], s) ? "ok: " + w[2] + " is paused" : "fail: " + w[2] + " is not paused";
            }
            return "fail: unknown guard action '" + w[1] + "'";
        }
    }
}
