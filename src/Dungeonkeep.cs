using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace KingmakerCoop
{
    /// <summary>
    /// COVERAGE row R9 (docs/risks/blueprint-scan-random.md, "Dungeon DLC's own random source"; switch "dungeonkeep"),
    /// free of game types. Research: docs/research/dungeon-random.md.
    ///
    /// A Beneath the Stolen Lands stage is made on the first load of its area, on whichever copy loads it
    /// (Game.OnAreaLoaded -> DungeonStageInitializer.HandleAreaLoaded, only while PlayerDungeonState.StageArea is not the
    /// loaded area): the rooms, packs and chest loot from DungeonRandom seeded by the saved PlayerDungeonState.m_Seed and
    /// the stage number, and on top of that the traps, their DCs, the secret doors, shrines and chests from
    /// UnityEngine.Random (not seeded), spawned with new Guids. Two copies that each make a stage therefore never have
    /// the same one, even with the same seed. The mod keeps it to the host: a joined copy leaves the stairs to the host
    /// (scripttravel) and loads the host's save made in the loading screen after the stage was made (travelsave); that
    /// save carries the seed, the stage number, StageArea and the spawned objects, so the joined copy makes none.
    /// The one way left in which a joined copy made a stage itself: the host's game could not save on arrival, and the
    /// joined copy followed by its own area change (travelfollow). <see cref="Follow"/> says when it must not.
    /// </summary>
    public static class Dungeonkeep
    {
        /// <summary>What FollowHost does with an area change into <paramref name="intoStage"/> (a dungeon stage area or
        /// not); <paramref name="madeHere"/>: this copy's PlayerDungeonState.StageArea is that area already (the stage is
        /// in this copy's state from an earlier host save, so loading it makes nothing new).</summary>
        public enum Decision { Follow, Refuse, FollowOwnStage }

        /// <summary>Review 2026-12-08: the DLC uses the same area for more than one stage, so StageArea alone does not say
        /// the stage in this copy's state is the host's. Made here only when StageArea is that area AND this copy's stage
        /// number is the host's (sent with the travel note, <see cref="IDungeonStageGame"/>); a host stage that is not
        /// known (-1: an older host, or the host is not in a stage) is never taken as made here.</summary>
        public static bool MadeHere(bool stageAreaIsThis, int hereStage, int hostStage)
        {
#if COOP_MUT
            if (Mut.On("dungeonkeep_area_only")) return stageAreaIsThis;
#endif
            return stageAreaIsThis && hostStage >= 0 && hereStage == hostStage;
        }

        /// <summary>A game that knows the dungeon stage: the host sends its stage with the travel note, a joined copy is
        /// told the host's before it follows. Optional: a game without it sends nothing and gets -1.</summary>
        public interface IDungeonStageGame
        {
            /// <summary>This copy's PlayerDungeonState.Stage while it is in a dungeon stage area; -1 elsewhere.</summary>
            int DungeonStage { get; }
            /// <summary>Set by the session just before FollowHost: the host's stage from the travel note, -1 when none came.</summary>
            int HostDungeonStage { get; set; }
        }

        /// <summary>The travel note's "stage" value: a whole number 0 or more, else -1.</summary>
        public static int ParseStage(string v)
        {
            int n;
            return !string.IsNullOrEmpty(v) && v.Length <= 6 && int.TryParse(v, System.Globalization.NumberStyles.None, CultureInfo.InvariantCulture, out n) ? n : -1;
        }

        public static Decision Follow(bool intoStage, bool madeHere, bool on)
        {
            if (!intoStage || madeHere) return Decision.Follow;
#if COOP_MUT
            if (Mut.On("dungeonkeep_follows_when_on")) return Decision.Follow;
#endif
            return on ? Decision.Refuse : Decision.FollowOwnStage;
        }

        /// <summary>The line for the log (and, for a refusal, the reason FollowHost gives); null for a plain follow.</summary>
        public static string Line(Decision d, string area)
        {
            area = string.IsNullOrEmpty(area) ? "the next stage" : area;
            if (d == Decision.Refuse)
                return "not following into the dungeon stage " + area + " by this copy's own area change: the stage is made on its first load with this copy's own random numbers (traps, chests, secret doors, loot), so it would not be the host's; waiting for the host's save";
            if (d == Decision.FollowOwnStage)
                return "following into the dungeon stage " + area + " by this copy's own area change makes this copy's own version of the stage (switch dungeonkeep off); the host's save replaces it when it comes";
            return null;
        }

        // ------------------------------------------------------------------ the bot's fingerprint of a stage

        /// <summary>A unit of the stage (not the party's): its id and blueprint.</summary>
        public static string UnitLine(string id, string blueprint) { return "u " + (id ?? "") + " " + (blueprint ?? ""); }

        /// <summary>A map object: its id and whether it is in the game (the initializer hides the trap places and secret
        /// doors it did not pick).</summary>
        public static string ObjectLine(string id, bool inGame) { return "o " + (id ?? "") + " " + (inGame ? "1" : "0"); }

        /// <summary>A trap: id, blueprint, disable DC and perception DC (both rolled by the initializer).</summary>
        public static string TrapLine(string id, string blueprint, int disableDc, int? perceptionDc)
        {
            return "t " + (id ?? "") + " " + (blueprint ?? "") + " " + disableDc.ToString(CultureInfo.InvariantCulture) + " "
                + (perceptionDc.HasValue ? perceptionDc.Value.ToString(CultureInfo.InvariantCulture) : "-");
        }

        /// <summary>A loot container: its id and its items as blueprint x count, in a fixed order.</summary>
        public static string LootLine(string id, IEnumerable<KeyValuePair<string, int>> items)
        {
            var sum = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var kv in items ?? Enumerable.Empty<KeyValuePair<string, int>>())
            {
                string k = kv.Key ?? "";
                int n;
                sum.TryGetValue(k, out n);
                sum[k] = n + kv.Value;
            }
            return "l " + (id ?? "") + " " + string.Join(",", sum.Select(kv => kv.Key + "x" + kv.Value.ToString(CultureInfo.InvariantCulture)).ToArray());
        }

        /// <summary>FNV-1a (32 bit) over the lines sorted by ordinal, each ended by a line break; 8 hex digits. The same
        /// lines in any order give the same value.</summary>
        public static string Hash(IEnumerable<string> lines)
        {
            List<string> sorted = (lines ?? Enumerable.Empty<string>()).Select(l => l ?? "").ToList();
            sorted.Sort(StringComparer.Ordinal);
            uint h = 2166136261;
            foreach (string l in sorted)
                foreach (byte b in Encoding.UTF8.GetBytes(l + "\n")) { h ^= b; h *= 16777619; }
            return h.ToString("x8", CultureInfo.InvariantCulture);
        }

        /// <summary>The bot's answer: "stage N area A seed S units n objects n traps n loot n fp XXXXXXXX ..." The words
        /// after "fp" and "stage" are what a scenario compares between the copies (expect-same fp / stage). The seed is
        /// "none" while this copy has made no stage (reading the game's Seed would make one).</summary>
        public static string Fingerprint(int stage, string area, int? seed, List<string> units, List<string> objects, List<string> traps, List<string> loot)
        {
            units = units ?? new List<string>(); objects = objects ?? new List<string>(); traps = traps ?? new List<string>(); loot = loot ?? new List<string>();
            var all = new List<string>();
            all.Add("s " + stage.ToString(CultureInfo.InvariantCulture) + " " + (area ?? "") + " " + (seed.HasValue ? seed.Value.ToString(CultureInfo.InvariantCulture) : "none"));
            all.AddRange(units); all.AddRange(objects); all.AddRange(traps); all.AddRange(loot);
            return "stage " + stage.ToString(CultureInfo.InvariantCulture) + " area " + (string.IsNullOrEmpty(area) ? "-" : area)
                + " seed " + (seed.HasValue ? seed.Value.ToString(CultureInfo.InvariantCulture) : "none")
                + " units " + units.Count + " (" + Hash(units) + ") objects " + objects.Count + " (" + Hash(objects) + ") traps " + traps.Count + " (" + Hash(traps) + ") loot " + loot.Count + " (" + Hash(loot) + ")"
                + " fp " + Hash(all);
        }
    }
}
