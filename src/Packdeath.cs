using System.Collections.Generic;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The pack-death hook (src/Game/GameBridge.Packdeath.cs) belongs to the switch "packdeath" (see OwnerPart).</summary>
        static readonly OwnerPart PackdeathOwners = new OwnerPart(FeatureSwitches.PackDeath, "src/Packdeath.cs")
            .Patches("PackdeathPrefix", "PackdeathPostfix");
    }

    /// <summary>
    /// Beneath the Stolen Lands, a dungeon pack's death (switch "packdeath"), free of game types. Research:
    /// docs/research/dungeon-random.md ("not part of stage making") and docs/research/dungeon-dlc-systems.md (sections 2, 4).
    ///
    /// When a dungeon unit becomes finally dead, its UnitPartEndlessDungeon.HandleUnitBecameFinallyDead (2.1.7b, [IL])
    /// runs on every copy that sees the death (a joined copy sees it from the host's death correction):
    ///   - ExtendVendorTableOnDeath: PlayerDungeonState.AddItemsToVendors adds one item to each dungeon vendor table and
    ///     raises the two saved counts (seeded, but each copy adds on its own: one missed or doubled death and the
    ///     tables and counts part for good);
    ///   - OpenPortalOnDeath: the final boss portal is spawned (DungeonStageInitializer.SpawnSpecialObject);
    ///   - the pack's last death: each BlueprintGenericPackLoot entry of the pack's room type is spawned when
    ///     UnityEngine.Random.value is under its chance (unseeded): chests, the elite pack's rest icon. Every spawned map
    ///     object gets Guid.NewGuid() as its id.
    /// So each copy got its own loot, its own rest icon and portal with ids the host does not know (or none, where the
    /// host has one), and the host's clicks on them found nothing on the joined copy.
    ///
    /// With the switch on: a joined copy (one whose outcomes the host decides) skips the method; the host runs it and,
    /// when it changed anything another copy must have (an object spawned, a vendor slot added), asks for a save for
    /// everyone, which the session sends at the next quiet moment (after the fight). Off: every copy runs its own, as before.
    /// </summary>
    public static class Packdeath
    {
        public enum Decision { Run, Skip }

        /// <summary>A copy's choice for one call of HandleUnitBecameFinallyDead. <paramref name="joined"/>: this copy's
        /// outcomes are the host's (any joined copy, whichever player); <paramref name="ownDeath"/>: the dead unit is the
        /// part's own unit (the game calls every part's handler for every death; for another unit's it does nothing).</summary>
        public static Decision Decide(bool joined, bool ownDeath, bool on)
        {
            if (!ownDeath || !joined) return Decision.Run;
#if COOP_MUT
            if (Mut.On("packdeath_joined_runs")) return Decision.Run;
#endif
            return on ? Decision.Skip : Decision.Run;
        }

        /// <summary>Host, after the game's method ran for its own unit: whether the others need the host's save, and why
        /// (null when nothing changed that they must share). <paramref name="objectsBefore"/>/<paramref name="objectsAfter"/>:
        /// the area's map objects around the call; <paramref name="vendorSlot"/>: ExtendVendorTableOnDeath was set;
        /// <paramref name="otherCopies"/>: someone is joined.</summary>
        public static string SaveReason(bool on, bool otherCopies, int objectsBefore, int objectsAfter, bool vendorSlot, string unitName)
        {
            if (!on || !otherCopies) return null;
            int spawned = objectsAfter - objectsBefore;
#if COOP_MUT
            if (Mut.On("packdeath_vendor_ignored")) vendorSlot = false;
#endif
            if (spawned <= 0 && !vendorSlot) return null;
            var what = new List<string>();
            if (spawned > 0) what.Add(spawned == 1 ? "1 object (loot, rest icon or portal)" : spawned + " objects (loot, rest icon or portal)");
            if (vendorSlot) what.Add("a vendor slot");
            return "a dungeon pack was defeated (" + (string.IsNullOrEmpty(unitName) ? "?" : unitName) + "): " + string.Join(" and ", what.ToArray());
        }

        /// <summary>The joined copy's log line when it leaves a pack's death to the host.</summary>
        public static string SkipLine(string unitName, bool vendorSlot, bool portal)
        {
            return "Co-op: the death of dungeon unit " + (string.IsNullOrEmpty(unitName) ? "?" : unitName) + " is left to the host"
                + (vendorSlot ? " (vendor slot" + (portal ? ", portal)" : ")") : portal ? " (portal)" : "")
                + ": its loot, rest icon, portal and vendor slots come with the host's save";
        }

        /// <summary>The state-check key of the dungeon state (fourth review pass O2, sync lesson 1).</summary>
        public const string DungeonKey = "story.dungeon";

        /// <summary>
        /// The value of <see cref="DungeonKey"/>: stage, delve, boon and both vendor counts, or null (no key) when no delve
        /// has begun (stage and delve 0), so a save without the DLC adds nothing. A joined copy skips the pack's own death
        /// and gets the vendor slots and the rest with the host's save, which was its only way to get them; a save that
        /// did not come (turned off, refused, a hand-over running) left the joined copy behind for the whole delve. As a
        /// story key, a difference that lasts brings the host's save.
        /// </summary>
        public static string DungeonValue(int stage, int delve, string boon, int mainVendorExtra, int divineVendorExtra)
        {
            if (stage <= 0 && delve <= 0) return null;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            return stage.ToString(ci) + ":" + delve.ToString(ci) + ":" + (boon ?? "") + ":" + mainVendorExtra.ToString(ci) + ":" + divineVendorExtra.ToString(ci);
        }

        /// <summary>Bot word "packdeath-stats": the counts on this copy.</summary>
        public static string Stats(int skipped, int ran, int savesAsked)
        {
            return "skipped " + skipped + " ran " + ran + " saves-asked " + savesAsked;
        }
    }
}
