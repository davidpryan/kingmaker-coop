using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// The test bot's object pick on a copy ("pick &lt;member&gt; &lt;part of an object's name&gt; [metres] [or-none]",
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

        /// <summary>How far "pick" looks when no distance is given (metres; the old fixed limit).</summary>
        public const int DefaultMetres = 40;
        /// <summary>The farthest a scenario may ask for: a whole dungeon stage (PC fixture job 2026-12-15, dungeon-shrine).</summary>
        public const int MaxMetres = 400;

        /// <summary>
        /// The words without a distance in metres after the object's name ("pick &lt;member&gt; &lt;name&gt; [metres]", call after
        /// <see cref="Strip"/>); <paramref name="metres"/> is that distance, else <see cref="DefaultMetres"/>. PC fixture job
        /// 2026-12-15 (build-fixtures3) dungeon-shrine: "no usable object named like 'altar' within 40 m of Valerie": the stage
        /// the seed picks has its altar in a room of its own, farther than 40 m from where the party arrives. A number out of
        /// 1..<see cref="MaxMetres"/> is left in the words (the caller's usage check then refuses the line).
        /// </summary>
        public static string[] StripMetres(string[] w, out int metres)
        {
            metres = DefaultMetres;
            int m;
            if (w == null || w.Length < 4 || !int.TryParse(w[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out m) || m < 1 || m > MaxMetres) return w;
            metres = m;
            return w.Take(3).Concat(w.Skip(4)).ToArray();
        }

        /// <summary>The answer when no usable object matched within <paramref name="metres"/> of the member.</summary>
        public static string NoneFound(string part, string member, int metres, bool orNone)
        {
            string what = "no usable object named like '" + part + "' within " + metres + " m of " + member;
            return orNone ? "ok: " + what + " (or-none: an object an earlier step used up, as a rest table swapped for its empty one)" : "fail: " + what;
        }
    }
}
