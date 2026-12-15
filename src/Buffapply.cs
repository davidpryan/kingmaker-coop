namespace KingmakerCoop
{
    /// <summary>
    /// The words of the test bot's "buff-apply &lt;unit&gt; &lt;blueprint name&gt; [dc &lt;n&gt;]" (game part:
    /// src/Game/GameBridge.Botcurse.cs). Game-free.
    ///
    /// PC rerun 2026-12-15 (qf8c76c511001) ch5-dominate-owned: "buff-list 1 Dominate -> ok: Valerie buffs DominatePersonBuff"
    /// at 05:46:31, then 23 s later "buff-drop 1 Dominate -> skip: Valerie has no buff named like 'Dominate'" and 10 steps
    /// after it skipped. DominatePersonBuff (c0f4e1c2..., blueprint dump 2026-12-08) has AddFactContextActions whose NewRound
    /// runs a Will save and ContextActionRemoveSelf when it passes [data]. A buff given by the plain AddBuff(blueprint,
    /// caster, duration) gets AbilityParams.Empty, DC 11 [IL 2.1.7b, see GameBridge.Buffparams.cs], so the member threw it off
    /// at the first round or two. "dc &lt;n&gt;" adds the buff under a context whose DC is n instead; a natural 20 still passes
    /// a save (RuleSavingThrow.IsSuccessRoll returns true for d20 == 20 before the DC [IL 2.1.7b]), so even dc 99 ends such a
    /// buff in 1 of 20 rounds.
    /// </summary>
    public static class Buffapply
    {
        public struct Words
        {
            public string Name;
            public int Dc;        // 0: the game's default (DC 11)
            public string Error;
        }

        public const string Usage = "fail: buff-apply <unit> <blueprint name> [dc <1-99>]";

        /// <summary>w[0] "buff-apply", w[1] the unit, w[2] the blueprint name, then "dc n".</summary>
        public static Words Read(string[] w)
        {
            var r = new Words();
            if (w == null || w.Length < 3) { r.Error = Usage; return r; }
            r.Name = w[2];
            for (int i = 3; i < w.Length; i++)
            {
                int dc;
                if (w[i] == "dc" && i + 1 < w.Length && int.TryParse(w[i + 1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out dc) && dc >= 1 && dc <= 99) { r.Dc = dc; i++; }
                else { r.Error = Usage + " (does not know '" + w[i] + "')"; return r; }
            }
            return r;
        }
    }
}
