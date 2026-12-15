using System;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// The bot's "ability-buffs &lt;member|spawned&gt; &lt;ability&gt; [expect on|off] [keep]" words, and how a buff's time
    /// left is said. Game-free.
    ///
    /// PC rerun 2026-12-15 (job rerun-round6, main 24a69391, roundsave): the joined copy had the host's HoldPersonBuff at
    /// 03:36:26 ("the host's, copied") and none 9 s later; the host's own round-save hook was asked once in 40 s. An ability
    /// given with "ability-add" casts at caster level 1 (the bot sets only the DC): Hold Person lasts rounds by caster level,
    /// so the buff ended after at most one round on the host and MatchBuffs rightly took it from the joined copy before a
    /// round passed there. "keep" makes the host's buff from that ability permanent (Buff.MakePermanent) at the moment it is
    /// seen, so a scenario that needs rounds of a cast condition gets them; the answer says each buff's time left.
    /// </summary>
    public static class Buffkeep
    {
        public const string Usage = "fail: ability-buffs <member> <ability guid|name> [expect on|off] [keep]";

        /// <summary>The words after the action name; null when they are not a valid use (then answer <see cref="Usage"/>).
        /// want: -1 when nothing is expected, else 1 for "on" and 0 for "off".</summary>
        public sealed class Args { public string Who, Ability; public int Want = -1; public bool Keep; }

        public static Args Parse(string[] w)
        {
            if (w == null || w.Length < 3) return null;
            var a = new Args { Who = w[1], Ability = w[2] };
            int i = 3;
            if (i < w.Length && w[i] == "expect")
            {
                if (i + 1 >= w.Length || (w[i + 1] != "on" && w[i + 1] != "off")) return null;
                a.Want = w[i + 1] == "on" ? 1 : 0;
                i += 2;
            }
            if (i < w.Length && w[i] == "keep") { a.Keep = true; i++; }
            if (i != w.Length) return null;
            if (a.Keep && a.Want == 0) return null;   // keep what is expected to be gone: a mistake in the scenario
            return a;
        }

        /// <summary>Why "keep" is refused on this copy, or null: only the host keeps a buff (a joined copy's buffs are the
        /// host's, and their end is set to the host's by MatchBuffs and buffends).</summary>
        public static string KeepRefused(bool client)
        {
            return client ? "fail: 'keep' is the host's: a joined copy's buffs follow the host's (run it with H)" : null;
        }

        /// <summary>A buff's time left as the answer says it: "permanent", "kept (permanent)" or "N s left".</summary>
        public static string Left(bool permanent, double secondsLeft, bool keptNow)
        {
            if (keptNow) return "kept (permanent)";
            if (permanent) return "permanent";
            if (double.IsNaN(secondsLeft) || secondsLeft < 0) secondsLeft = 0;
            return secondsLeft.ToString("0.0", CultureInfo.InvariantCulture) + " s left";
        }
    }
}
