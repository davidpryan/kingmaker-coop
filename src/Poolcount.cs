using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// The test bot's summon-pool counting ("pool-state &lt;pool&gt; [expect &lt;n&gt;]", "kill-pool &lt;pools&gt; [with-hidden]";
    /// game parts GameBridge.Poolsync.cs and GameBridge.BotTiming.cs), free of game types.
    ///
    /// PC job 2026-12-16-rerun-round9 hour-of-rage-late(-4): after "H pool-summon BarbarianGateDefenders neutral 1" and
    /// "H kill-pool BarbarianGateDefenders" the flag LebedaSceneShown stayed unset and no cutscene came. The area's trigger
    /// (BrevoyBorderlandsOutdoor, areas dump) is a SummonPoolTrigger with Count 0, ChangeType Descending: [IL, 2.1.7b]
    /// SummonPoolTrigger.HandleUnitRemoved runs its actions only when ISummonPool.Count equals Count after a removal, and a
    /// death removes a unit from its pools (SummonPoolsManager.HandleUnitDeath -> SummonPool.Unregister, unless the pool's
    /// DoNotRemoveDeadUnits). The same area's ActivateTrigger hides the gate's defenders (HideUnit sets IsInGame false and
    /// leaves the unit in its pool), and kill-pool killed only members in the game. So when the fixture's pool still holds
    /// hidden defenders, killing the bot's one member leaves the pool above 0 and the trigger never runs. pool-state now
    /// says how many members are in the game, hidden or dead; "expect &lt;n&gt;" fails unless the pool holds n; kill-pool's
    /// "with-hidden" also kills hidden members (put back in the game first, as the story's HideUnit Unhide would).
    /// </summary>
    public static class Poolcount
    {
        public const string WithHidden = "with-hidden";

        /// <summary>Counts of one pool's members on this copy.</summary>
        public struct Counts
        {
            public int Members, InGame, Hidden, Dead;
        }

        /// <summary>One member's state into the counts (hidden: not in the game and not dead).</summary>
        public static void Add(ref Counts c, bool inGame, bool dead)
        {
            c.Members++;
            if (dead) c.Dead++;
            else if (inGame) c.InGame++;
            else c.Hidden++;
        }

        /// <summary>The part pool-state adds after its member list: " (living in game a, hidden h, dead d)".</summary>
        public static string Detail(Counts c)
        {
            return " (living in game " + c.InGame + ", hidden " + c.Hidden + ", dead " + c.Dead + ")";
        }

        /// <summary>
        /// "pool-state &lt;pool&gt; expect &lt;n&gt;": null when there is no "expect" (a print), else the failure text when the pool does
        /// not hold n members now, or "" when it does. A bad number gives the usage as the failure.
        /// </summary>
        public static string Expect(string[] w, Counts c)
        {
            if (w == null || w.Length < 3 || w[2] != "expect") return null;
            int n;
            if (w.Length != 4 || !int.TryParse(w[3], NumberStyles.None, CultureInfo.InvariantCulture, out n)) return "pool-state <pool> expect <members>";
            if (c.Members == n) return "";
            return "wanted " + n + " member(s), the pool holds " + c.Members + Detail(c)
                + (n == 0 && c.Hidden > 0 ? "; hidden members stay in a pool (HideUnit leaves them there): 'kill-pool <pool> " + WithHidden + "'" : "")
                + (n == 0 && c.Dead > 0 ? "; dead members stay only in a pool that keeps its dead (DoNotRemoveDeadUnits)" : "");
        }

        /// <summary>kill-pool's words: the pool list and whether "with-hidden" was given (as the last word).</summary>
        public static bool StripWithHidden(ref string[] w)
        {
            if (w == null || w.Length < 3 || w[w.Length - 1] != WithHidden) return false;
            var shorter = new string[w.Length - 1];
            System.Array.Copy(w, shorter, shorter.Length);
            w = shorter;
            return true;
        }

        /// <summary>Whether kill-pool kills this member: living members in the game, and hidden living ones with "with-hidden".</summary>
        public static bool Kills(bool inGame, bool dead, bool withHidden)
        {
            return !dead && (inGame || withHidden);
        }
    }
}
