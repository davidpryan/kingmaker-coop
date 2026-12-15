using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// The test bot's object pick on a copy ("pick &lt;member&gt; &lt;part of an object's name&gt; [or-none]",
    /// src/Game/GameBridge.Local.cs), free of game types. PC rerun 2026-12-15 (job rerun-round5, q94663c491002) dungeon-hub-rest:
    /// the scenario's second "C pick {mine} Rest" failed with "no usable object named like 'Rest'": the hub's rest table is
    /// swapped for its empty one by the first use (the cutscene DungeonStartHub_Rest), which is what the scenario wanted to
    /// show ("the second use is refused or does nothing"), but as a FAIL. A last word "or-none" makes "nothing usable named
    /// like that here" a pass; the steps after it (clock, flag, expect-instep) check that nothing changed.
    /// </summary>
    public static class Pickobject
    {
        public const string NoneWord = "or-none";

        /// <summary>The words without a last "or-none"; <paramref name="orNone"/> says whether it was there.</summary>
        public static string[] Strip(string[] w, out bool orNone)
        {
            orNone = w != null && w.Length > 0 && w[w.Length - 1] == NoneWord;
            return orNone ? w.Take(w.Length - 1).ToArray() : w;
        }

        /// <summary>The answer when no usable object matched within <paramref name="metres"/> of the member.</summary>
        public static string NoneFound(string part, string member, int metres, bool orNone)
        {
            string what = "no usable object named like '" + part + "' within " + metres + " m of " + member;
            return orNone ? "ok: " + what + " (or-none: an object an earlier step used up, as a rest table swapped for its empty one)" : "fail: " + what;
        }
    }
}
