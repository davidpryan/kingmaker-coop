namespace KingmakerCoop
{
    /// <summary>
    /// Which protection the test bot's "area-immortal &lt;unit&gt; [damage] [off]" puts on a unit (game part:
    /// src/Game/GameBridge.Arearound.cs). Game-free.
    ///
    /// PC rerun 2026-12-14 (qa31ee7f21019) buffparams: "Kobold Sentinel has 0 buff(s) from HoldPerson here [alive, hp 18 ...]"
    /// with DC 60. The plain word puts the game's invulnerability cheat buff on the unit (BlueprintRoot.Cheats.Iddqd). In the
    /// 2.1.7b data the only cheat immortality buff is CheatImmortalityBuff (c3d503cf...): Fake_TraderImmortality (clears every
    /// RuleCalculateDamage bundle) plus BuffDescriptorImmunity for SpellDescriptor 570425600 = Poison | Paralysis | Death,
    /// AddConditionImmunity Paralyzed and Petrified, and immunity to drain [data: bpdump abilities.jsonl; enum read from
    /// Assembly-CSharp]. HoldPersonBuff carries MindAffecting | Compulsion | Paralysis | MovementImpairing, so it can never
    /// land on a unit the bot made immortal: roundsave, timed-buff-clock and buffparams test nothing while they do, and
    /// savedie's Phantasmal Killer (Death) is refused the same way. That Cheats.Iddqd is that buff is a guess (the only one).
    /// "damage" uses TestImmortalityBuff instead: Fake_TraderImmortality and nothing else [data], so the party's hits do
    /// nothing and every spell still lands. "off" takes either one off.
    /// </summary>
    public static class Immortalpick
    {
        /// <summary>TestImmortalityBuff (BlueprintBuff, 2.1.7b): its only component is Fake_TraderImmortality.</summary>
        public const string DamageOnlyBuff = "4ab24e52d768a9243938a462c9f38b15";

        public enum Kind { Cheat, DamageOnly }

        public struct Pick
        {
            public Kind Kind;
            public bool Off;
            public string Error;
        }

        /// <summary>Reads the words after the unit word: "damage" and/or "off", in any order.</summary>
        public static Pick Read(string[] w)
        {
            var p = new Pick { Kind = Kind.Cheat };
            for (int i = 2; w != null && i < w.Length; i++)
            {
                if (w[i] == "off") p.Off = true;
                else if (w[i] == "damage") p.Kind = Kind.DamageOnly;
                else { p.Error = "fail: area-immortal <spawned|spawned-prev|member> [damage] [off] does not know '" + w[i] + "'"; break; }
            }
            return p;
        }

        /// <summary>
        /// The answer when the unit word names no unit here. PC rerun 2026-12-15 (qf8c76c511001) pit: "always H area-immortal
        /// spawned off -> fail: no unit 'spawned' here (... not in this area's units, destroyed or never made)" after the
        /// scenario's own kill-enemy had destroyed the spawn. Taking the protection off a spawn this copy made that is gone
        /// now has nothing left to do: it passes (a put-back line must not fail on the unit it already cleaned up). Putting
        /// it on, a party-member word that names nobody, or no spawn on record at all still fail.
        /// </summary>
        public static string Missing(Pick p, string which, bool spawnOnRecord, string why)
        {
            bool spawnWord = which == "spawned" || which == "spawned-prev";
            if (p.Off && spawnWord && spawnOnRecord) return "ok: nothing to take off: " + why;
            return "fail: " + why;
        }

        /// <summary>What the answer calls the protection.</summary>
        public static string Describe(Kind k)
        {
            return k == Kind.DamageOnly ? "no damage (TestImmortalityBuff; spells still land)" : "the invulnerability cheat (also immune to Poison, Paralysis, Death)";
        }
    }
}
