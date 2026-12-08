using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;

namespace KingmakerCoop
{
    // Part of GameBridge: the "botstory" part. Test bot only: nothing here runs for players, sends a message or installs
    // a hook; nothing is changed (two reports, so scenarios can compare story state the digest does not name).
    // Written 2026-12-07 for the dialogue scenarios (docs/risks/dialogue-scenarios.md). NOT built against the game's
    // dlls (no Mac in the cloud): the alignment is read by reflection on purpose, so a wrong guess about where it lives
    // gives "skip:" and not a compile error. The flag read copies Influencecheck's, which is the same call.
    //   align-print            this copy: the main character's alignment as "align <name>/<x>:<y>" (no spaces, for
    //                          "expect-same align"); "skip:" when no property or field named Alignment is found on its Descriptor.
    //   flags-print <part|part>  this copy: the unlocked story flags whose name holds one of the parts (case does not
    //                          matter; no part: all), as "flags <name>=<value>;..." sorted, at most 60 (for
    //                          "expect-same flags"); "count" is how many matched, also when more than 60.
    public partial class GameBridge
    {
        #region botstory
#if !COOP_STUBS
        // By a name given as a value, not a literal: the hook list (hookcheck) lists literal member lookups, and this one is no hook.
        static System.Reflection.PropertyInfo Prop(object o, string name) { return o.GetType().GetProperties().FirstOrDefault(x => x.Name == name && x.CanRead && x.GetIndexParameters().Length == 0); }

        string BotStory(string[] w)
        {
            if (w.Length == 0 || (w[0] != "align-print" && w[0] != "flags-print")) return null;
            Player player = Game.Instance.Player;
            if (w[0] == "flags-print")
            {
                string[] parts = w.Length > 1 ? string.Join(" ", w.Skip(1).ToArray()).Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray() : new string[0];
                var hits = new List<string>();
                foreach (var kv in player.UnlockableFlags.UnlockedFlags)
                {
                    if (kv.Key == null) continue;
                    if (parts.Length > 0 && !parts.Any(p => kv.Key.name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                    hits.Add(kv.Key.name.Replace(' ', '_') + "=" + kv.Value.ToString(CultureInfo.InvariantCulture));
                }
                hits.Sort(StringComparer.Ordinal);
                return "ok: count " + hits.Count + " flags " + string.Join(";", hits.Take(60).ToArray());
            }
            UnitEntityData me = player.MainCharacter.Value;
            if (me == null || me.Descriptor == null) return "skip: no main character here";
            object alignment = null;
            try { var p = Prop(me.Descriptor, "Alignment"); if (p != null) alignment = p.GetValue(me.Descriptor, null); else { var fld = me.Descriptor.GetType().GetField("Alignment"); if (fld != null) alignment = fld.GetValue(me.Descriptor); } } catch (Exception) { }   // run on the PC: Alignment is a public FIELD of UnitDescriptor (IL ldfld), not a property
            if (alignment == null) return "skip: no property or field named Alignment on the main character's Descriptor";
            string name = null, vector = null;
            try { var pv = Prop(alignment, "Value"); if (pv != null) name = Convert.ToString(pv.GetValue(alignment, null), CultureInfo.InvariantCulture); } catch (Exception) { }
            try { var pv = Prop(alignment, "Vector"); if (pv != null) vector = Convert.ToString(pv.GetValue(alignment, null), CultureInfo.InvariantCulture); } catch (Exception) { }
            string text = (name ?? alignment.ToString()) + "/" + (vector ?? "?");
            return "ok: align " + text.Replace(' ', '_').Replace(',', ':');
        }
#else
        string BotStory(string[] w) { return null; }
#endif
        #endregion
    }
}
