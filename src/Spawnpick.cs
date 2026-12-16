namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The spawner hooks (src/Game/GameBridge.Spawnpick.cs) belong to the switch "spawnpicks" (see OwnerPart).</summary>
        static readonly OwnerPart SpawnpickOwners = new OwnerPart(FeatureSwitches.SpawnPicks, "src/Spawnpick.cs")
            .Patches("SpawnpickSpawnPrefix", "SpawnpickSpawnPostfix");
    }

    /// <summary>
    /// Scene scan row 3 (docs/risks/scene-scan.md, switch "spawnpicks"), free of game types. A level's UnitSpawner runs
    /// its own SpawnActions right after it made its unit (2.1.7b IL: UnitSpawner.Spawn, under a SpawnedUnitData context).
    /// In LostlarnKeep_Level1/2 those lists hold a RandomAction that puts one of the illusion shapes on the new unit
    /// (RichMan1..6_IllusionShape*, RichWoman1..6_IllusionShape*); 31 such spawners make the later FakeMaegarGroup waves
    /// and 20 of them share one name. A scripted roll outside an area round was paired with the host's by the element's
    /// name in the area and a count of its runs ("scriptrolls", src/Scriptroll.cs), and every spawner with that list
    /// shares the element, so a wave whose spawners ran in another order on a joined copy took each other's picks: the
    /// units looked different and could carry different buffs.
    /// Now a roll inside a spawner's SpawnActions is keyed by that spawner too (its scene id, the same on every copy:
    /// it comes from the level, not from a roll), and counted per spawner, so the order of the wave no longer matters.
    /// A subject that would be too long falls back to the old count. Off: the old count for everything.
    /// </summary>
    public static class Spawnpick
    {
        public const string Marker = "#sp:";

        /// <summary>The subject of a roll inside a spawner's actions: the plain subject (Scriptroll.KeyIn) plus the
        /// spawner's id, or null when there is no spawner id or the result would be too long.</summary>
        /// <summary>
        /// The bot's "spawnpick-run &lt;part&gt;": true when the part is in the spawner's own name or in one of its parents' names
        /// (<paramref name="path"/> "Spawners/ThirdPart/FakeMaegarGroup_ActualCR13_/Varn_SatyrMiniboss", parents first), any case.
        /// PC run 2026-12-16 (hollow68) lostlarn-illusion: "spawnpick-run FakeMaegar -> skip: no spawner named like 'FakeMaegar'":
        /// the 15 wave spawners in LostlarnKeep_Level2 are named after their units (Varn_SatyrMiniboss, Female_Satyr); only their
        /// parent group is FakeMaegarGroup_ActualCR13_ (scene tour). The bot compared the spawner's own name only.
        /// </summary>
        public static bool PathMatches(string path, string part)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(part)) return false;
            return path.IndexOf(part, System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string Subject(string plain, string spawnerId)
        {
            if (string.IsNullOrEmpty(plain) || string.IsNullOrEmpty(spawnerId)) return null;
            string s = plain + Marker + spawnerId.Replace("|", "_");
            return s.Length > Decisions.MaxSubject ? null : s;
        }

        /// <summary>The spawner id in a subject made by <see cref="Subject"/>, or null.</summary>
        public static string SpawnerOf(string subject)
        {
            if (subject == null) return null;
            int at = subject.LastIndexOf(Marker, System.StringComparison.Ordinal);
            return at < 0 ? null : subject.Substring(at + Marker.Length);
        }
    }
}
