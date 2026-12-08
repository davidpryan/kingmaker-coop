using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "scriptroll" (issues #376, #387, #370 script side; switch "scriptrolls", opt-in), free of game types.
    /// Scripted dice outside conversations are rolled on each copy: the game actions RollSkillCheck and
    /// RollPartySkillCheck (a RuleSkillCheck / RulePartySkillCheck, then OnSuccess or OnFailure), RandomAction (a
    /// weighted pick of one ActionList) and the evaluator RandomPartyUnit (a random party member). With the switch on,
    /// the host sends each result on the host decision channel (src/Decisions.cs, domain "script", #433 step 3). The
    /// subject is <see cref="Key"/>: the kind plus the element's own name (the game names its elements "$Type$guid"),
    /// and both copies count every run of each subject, switch on or off, so a result is used only for the run it was
    /// made for. When none is there a joined copy rolls its own, says so in the log, and compares when the host's
    /// result comes later (and then drops it). Element names are not checked for uniqueness across the blueprints
    /// (they cannot be listed without the game): two elements with one name share one count, which still pairs as long
    /// as both copies run them in the same order.
    /// Conversations keep their own path ("dialog.check").
    /// </summary>
    public static class Scriptroll
    {
        /// <summary>The topic before #433 step 3 (a host of an older build still sends it; ignored).</summary>
        public const string Topic = "script.roll";
        /// <summary>RollSkillCheck (value "1" passed, "0" failed).</summary>
        public const string Check = "check";
        /// <summary>RollPartySkillCheck (value "1" passed, "0" failed).</summary>
        public const string Party = "party";
        /// <summary>RandomAction (value: the index into the action's own Actions array).</summary>
        public const string Pick = "pick";
        /// <summary>RandomPartyUnit (value: the host's unit id).</summary>
        public const string Unit = "unit";

        public const int MaxKey = 200, MaxValue = 64;

        public static bool IsKind(string kind) { return kind == Check || kind == Party || kind == Pick || kind == Unit; }

        public static string Passed(bool passed) { return passed ? "1" : "0"; }
        public static string Index(int i) { return i.ToString(CultureInfo.InvariantCulture); }

        /// <summary>The index in a pick value, or -1.</summary>
        public static int ParseIndex(string value)
        {
            int i;
            return value != null && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out i) ? i : -1;
        }

        /// <summary>The queue key: an element's name plus the kind (one element name never mixes kinds, but a mod's might).</summary>
        public static string Key(string elementName, string kind) { return kind + "|" + (elementName ?? ""); }

        /// <summary>
        /// The key of a run outside an area's round: <see cref="Key"/> plus the loaded game area's name, so two scenes
        /// that share element names (Varnhold and VarnholdBefore share two, blueprint scan row 2) count apart and a
        /// count that drifted in one scene does not carry into the next. Without a scene name, the plain key.
        /// </summary>
        public static string KeyIn(string elementName, string kind, string scene)
        {
            string k = Key(elementName, kind);
            if (string.IsNullOrEmpty(scene)) return k;
            string s = k + "@" + scene.Replace("|", "_");
            return s.Length > Decisions.MaxSubject ? k : s;
        }

        /// <summary>RandomAction (2.1.7b IL): the sum of the weights of the branches whose conditions hold.</summary>
        public static int WeightSum(int[] weights, bool[] allowed)
        {
            int sum = 0;
            if (weights == null) return 0;
            for (int i = 0; i < weights.Length; i++) if (allowed == null || (i < allowed.Length && allowed[i])) sum += weights[i];
            return sum;
        }

        /// <summary>
        /// RandomAction.RunAction (2.1.7b IL), given its one draw roll = Random.Range(0, WeightSum): walk the allowed
        /// branches in order, adding weights; the branch with start &lt;= roll &lt; start + weight runs. Returns the index into
        /// the full Actions array, or -1 when none runs (no allowed branch, or weights that never cover the roll).
        /// </summary>
        public static int PickWeighted(int[] weights, bool[] allowed, int roll)
        {
            if (weights == null) return -1;
            int start = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                if (allowed != null && (i >= allowed.Length || !allowed[i])) continue;
                int end = start + weights[i];
#if COOP_MUT
                if (Mut.On("scriptroll_pick_inclusive")) { if (start <= roll && roll <= end) return i; start = end; continue; }
#endif
                if (start <= roll && roll < end) return i;
                start = end;
            }
            return -1;
        }
    }
}
