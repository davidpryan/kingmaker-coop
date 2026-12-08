using System;
using KingmakerCoop.Net;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Enums;
using Kingmaker.EntitySystem.Entities;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: test-bot actions for the alignment of the main character (risk walkthrough-early item 17,
    // ch2-taxes-alignment). Bot only; nothing here runs for players, sends a message or installs a hook. NOT COMPILED
    // AGAINST A RUNNING GAME YET: written 2026-12-07 from the member lists (Assembly-CSharp 2.1.7b read with reflection).
    //
    //   alignment-print                 any copy: the main character's alignment on this copy (for "expect-same alignment")
    //   alignment-set <name|restore>    THIS copy only (host or joined): UnitAlignment.Set(Alignment) on the main character,
    //                                   name as the enum spells it (LawfulGood, NeutralGood, TrueNeutral, ...). "restore" puts the
    //                                   value from before the first change back; the others' copies are left alone, so this makes
    //                                   the two copies disagree on purpose.
    //
    // Game members used: Player.MainCharacter.Value (UnitEntityData), Descriptor.Alignment (UnitAlignment, public field),
    // UnitAlignment.Value (get) and .Set(Alignment), enum Kingmaker.Enums.Alignment.
    public partial class GameBridge
    {
#if !COOP_STUBS
        int? _botAlignmentWas;   // an int, not the enum: coretypes forbids a game type in a field

        string BotalignAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "alignment-print" && w[0] != "alignment-set")) return null;
            UnitEntityData main = Game.Instance.Player.MainCharacter.Value;
            if (main == null) return "fail: no main character here";
            var alignment = main.Descriptor.Alignment;
            if (w[0] == "alignment-print") return "ok: alignment " + alignment.Value;
            if (w.Length != 2) return "fail: alignment-set <LawfulGood|NeutralGood|...|restore>";
            if (w[1] == "restore")
            {
                if (_botAlignmentWas == null) return "ok: nothing to restore";
                alignment.Set((Alignment)_botAlignmentWas.Value);
                _botAlignmentWas = null;
                return "ok: alignment back to " + alignment.Value + " on this copy";
            }
            Alignment wanted;
            try { wanted = (Alignment)Enum.Parse(typeof(Alignment), w[1], true); }
            catch (ArgumentException) { return "fail: no alignment named '" + w[1] + "'"; }
            if (_botAlignmentWas == null) _botAlignmentWas = (int)alignment.Value;
            alignment.Set(wanted);
            return "ok: alignment " + alignment.Value + " on this copy only (was " + (Alignment)_botAlignmentWas.Value + ")";
        }
#else
        string BotalignAction(string[] w, Session session) { return null; }
#endif
    }
}
