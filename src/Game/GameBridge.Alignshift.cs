using System;
using System.Globalization;
using System.Linq;
using KingmakerCoop.Net;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.DialogSystem.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Alignments;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "alignshift" part (COVERAGE row "align-shift (item 10)", scenario align-shift). Test bot only:
    // nothing here runs for players, sends a message or installs a hook. NOT RUN IN THE GAME and not yet compiled against
    // the real libraries when written (2026-12-08, from the IL of Assembly-CSharp 2.1.7b).
    //
    //   align-shift <Direction> [value]   HOST only: moves the main character's alignment by the game's own call,
    //                                     UnitAlignment.Shift(direction, value, provider); Direction is one of the
    //                                     AlignmentShiftDirection names (LawfulGood ... ChaoticEvil, Good, Evil); value is
    //                                     the strength (default 50: a full step, the game divides it by 50 for the vector).
    //                                     The answer reports before and after as "align <name>/<x>:<y>". The joined copy is
    //                                     not touched: what it shows afterwards is what the mod carried over (the point of
    //                                     the scenario). Undo with the scenario's "backup-load".
    //
    // Game members (IL, 2.1.7b): Kingmaker.UnitLogic.UnitDescriptor.Alignment (UnitAlignment), UnitAlignment.Shift(
    // AlignmentShiftDirection, int32, IAlignmentShiftProvider) public, returns at once when value is 0, otherwise adds
    // GetDirection(direction) * value/50 to Vector (kept inside the unit circle), UpdateValue(), then OnChanged (raises
    // IAlignmentShiftHandler.HandleAligmentShift). The provider is [CanBeNull] but OnChanged's history record later
    // reads provider.AlignmentShift, so a real one is used: BlueprintCue and BlueprintAnswer implement
    // IAlignmentShiftProvider (IL); the first BlueprintCue found is passed. GUESSED: that this provider is harmless
    // (its own shift is not applied, only its history record names it), and that the joined copy hears of the shift.
    public partial class GameBridge
    {
#if !COOP_STUBS
        string BotAlignShift(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "align-shift") return null;
            if (session.Mode != SessionMode.Host) return "skip: align-shift is for the host";
            if (w.Length < 2) return "fail: align-shift <LawfulGood|NeutralGood|...|ChaoticEvil|Good|Evil> [value]";
            AlignmentShiftDirection direction;
            try { direction = (AlignmentShiftDirection)Enum.Parse(typeof(AlignmentShiftDirection), w[1], true); }
            catch (ArgumentException) { return "fail: no shift direction named '" + w[1] + "'"; }
            int value = 50;
            if (w.Length > 2 && !int.TryParse(w[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return "fail: value is not a number: " + w[2];
            UnitEntityData me = Game.Instance.Player.MainCharacter.Value;
            if (me == null || me.Descriptor == null || me.Descriptor.Alignment == null) return "skip: no main character alignment here";
            try
            {
                UnitAlignment alignment = me.Descriptor.Alignment;
                string before = AlignText(alignment);
                IAlignmentShiftProvider provider = ResourcesLibrary.GetBlueprints<BlueprintCue>().FirstOrDefault();
                alignment.Shift(direction, value, provider);
                return "ok: align-shift " + direction + " " + value.ToString(CultureInfo.InvariantCulture) + " from " + before + " to " + AlignText(alignment);
            }
            catch (Exception ex)
            {
                Log("Co-op: test bot: align-shift threw " + ex);
                return "fail: align-shift threw " + ex.GetType().Name + ": " + ex.Message;
            }
        }

        static string AlignText(UnitAlignment a)
        {
            return a.Value + "/" + a.Vector.x.ToString("0.##", CultureInfo.InvariantCulture) + ":" + a.Vector.y.ToString("0.##", CultureInfo.InvariantCulture);
        }
#else
        string BotAlignShift(string[] w, Session session) { return null; }
#endif
    }
}
