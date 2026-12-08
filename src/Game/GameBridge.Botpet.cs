using System;
#if !COOP_STUBS
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botpet" part (risk list: wiki 9/F addendum, animal companions grow with their owner, upgrades
    // at owner levels 4 and 7 change size and stats, carry weight; walkthrough-early item 5 addendum, "animal companions
    // stayed petrified after rest"; scenario pet-growth). Test bot only; nothing here runs for players, sends a message of
    // its own or installs a hook. Compiled against the 2.1.7b libraries (2026-12-08), NOT RUN in the game.
    //
    // Bot actions (owner = a party member with an animal companion, name or index):
    //   pet-stats <owner>              this copy, read-only: for every pet of the owner its blueprint, level, size, Str/Dex/Con,
    //                                  carrying capacity and encumbrance, conditions; then the party's carrying capacity (which
    //                                  adds each pet's, 2.1.7b IL: EncumbranceHelper.GetPartyCarryingCapacity). One word each for
    //                                  "expect-same": petsig (level, size, stats, capacity), petcond (conditions), partycarry.
    //                                  No hit points or position: they differ by a frame between copies (pet-print has them).
    //   pet-buff <owner> <buff guid|exact name> [off]   host: adds the buff to the owner's pet as BuffCollection.AddBuff does
    //                                  (no caster context; e.g. PetrifiedBuff before a rest), or with "off" removes every
    //                                  instance of it (Buff.Remove), for an "always" cleanup line
    //
    // Game members used (read in Assembly-CSharp 2.1.7b with Cecil, 2026-12-08): UnitDescriptor.Pet (get), IsPet, Master,
    // Progression.CharacterLevel, State.Size, State.HasCondition(UnitCondition), State.IsDead, Stats.Strength/Dexterity/
    // Constitution (public fields, ModifiableValueAttributeStat) .ModifiedValue, EncumbranceHelper.GetCarryingCapacity(UnitDescriptor)
    // and GetPartyCarryingCapacity(IEnumerable<UnitReference>; null = the player's Party, pets added), CarryingCapacity.Light/
    // Medium/Heavy/CurrentWeight/GetEncumbrance(), EncumbranceHelper.GetPartyEncumbrance(null), BuffCollection.AddBuff(BlueprintBuff,
    // UnitEntityData, TimeSpan?) (as buff-add), BuffCollection.Enumerable, Buff.Remove(), ResourcesLibrary.TryGetBlueprint/GetBlueprints.
    // GUESSED: that a pet is found as its owner's UnitDescriptor.Pet on both copies after a level-up (pet-print looks it up by
    // Master instead; both are printed when they disagree).
    public partial class GameBridge
    {
        #region botpet
#if !COOP_STUBS
        string BotpetAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "pet-stats" && w[0] != "pet-buff")) return null;
            if (!InGame) return "fail: not in a game";
            if (w.Length < 2) return "fail: " + w[0] + " needs the owner (a party member)";
            UnitEntityData owner = BotUnit(w[1]);
            if (owner == null) return "fail: no party member '" + w[1] + "'";
            try
            {
                if (w[0] == "pet-stats") return BotpetStats(owner);
                if (session == null || session.Mode == SessionMode.Client) return "fail: pet-buff is for the host (the joined copy gets the host's buffs)";
                return BotpetBuff(owner, w);
            }
            catch (Exception ex) { return "fail: " + w[0] + ": " + ex.GetType().Name + ": " + ex.Message; }
        }

        static List<UnitEntityData> BotpetPets(UnitEntityData owner)
        {
            var pets = new List<UnitEntityData>();
            foreach (UnitEntityData u in Game.Instance.State.Units)
                if (u != null && u.IsInGame && u.Descriptor != null && u.Descriptor.IsPet && u.Descriptor.Master.Value == owner) pets.Add(u);
            UnitEntityData direct = owner.Descriptor.Pet;
            if (direct != null && !pets.Contains(direct)) pets.Add(direct);
            return pets.OrderBy(u => u.UniqueId, StringComparer.Ordinal).ToList();
        }

        static string BotpetConditions(UnitEntityData u)
        {
            var names = new List<string>();
            if (u.Descriptor.State.IsDead) names.Add("dead");
            foreach (UnitCondition c in Enum.GetValues(typeof(UnitCondition)))
                if (u.Descriptor.State.HasCondition(c)) names.Add(c.ToString());
            names.Sort(StringComparer.Ordinal);
            return names.Count == 0 ? "none" : string.Join(",", names.ToArray());
        }

        string BotpetStats(UnitEntityData owner)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            List<UnitEntityData> pets = BotpetPets(owner);
            var sig = new List<string>();
            var cond = new List<string>();
            var text = new List<string>();
            foreach (UnitEntityData u in pets)
            {
                UnitDescriptor d = u.Descriptor;
                int level = d.Progression != null ? d.Progression.CharacterLevel : -1;
                int str = d.Stats.Strength.ModifiedValue, dex = d.Stats.Dexterity.ModifiedValue, con = d.Stats.Constitution.ModifiedValue;
                EncumbranceHelper.CarryingCapacity cap = EncumbranceHelper.GetCarryingCapacity(d);
                string bp = u.Blueprint != null ? u.Blueprint.name : "?";
                sig.Add(bp + "/L" + level + "/" + d.State.Size + "/S" + str + "D" + dex + "C" + con + "/cap" + cap.Light + "-" + cap.Medium + "-" + cap.Heavy + "/" + cap.GetEncumbrance());
                string c = BotpetConditions(u);
                cond.Add(c);
                text.Add(bp + " (" + u.CharacterName + ", master " + (d.Master.Value != null ? d.Master.Value.CharacterName : "none") + ", owner's Pet " + (owner.Descriptor.Pet == u ? "yes" : "no")
                    + ") level " + level + " size " + d.State.Size + " str " + str + " dex " + dex + " con " + con
                    + " carries " + cap.CurrentWeight.ToString("0.#", inv) + " of " + cap.Light + "/" + cap.Medium + "/" + cap.Heavy + " (" + cap.GetEncumbrance() + ") conditions " + c);
            }
            EncumbranceHelper.CarryingCapacity party = EncumbranceHelper.GetPartyCarryingCapacity(null);
            string partySig = party.Light + "-" + party.Medium + "-" + party.Heavy + "/" + EncumbranceHelper.GetPartyEncumbrance(null);
            return "ok: pets " + pets.Count + " petsig " + (sig.Count == 0 ? "none" : string.Join("+", sig.ToArray()))
                + " petcond " + (cond.Count == 0 ? "none" : string.Join("+", cond.ToArray()))
                + " partycarry " + partySig + " (party weight " + party.CurrentWeight.ToString("0.#", inv) + ")"
                + (text.Count == 0 ? "" : " | " + string.Join(" | ", text.ToArray()));
        }

        string BotpetBuff(UnitEntityData owner, string[] w)
        {
            const string usage = "fail: pet-buff <owner> <buff guid|exact name> [off]";
            if (w.Length != 3 && (w.Length != 4 || w[3] != "off")) return usage;
            List<UnitEntityData> pets = BotpetPets(owner);
            if (pets.Count == 0) return "skip: " + owner.CharacterName + " has no pet here";
            BlueprintBuff bp = null;
            if (w[2].Length == 32 && w[2].All(Uri.IsHexDigit)) bp = ResourcesLibrary.TryGetBlueprint<BlueprintBuff>(w[2].ToLowerInvariant());
            else bp = ResourcesLibrary.GetBlueprints<BlueprintBuff>().FirstOrDefault(c => c != null && string.Equals(c.name, w[2], StringComparison.OrdinalIgnoreCase));
            if (bp == null) return "fail: no buff blueprint '" + w[2] + "' (give the exact name or the guid)";
            UnitEntityData pet = pets[0];
            int before = pet.Descriptor.Buffs.Enumerable.Count(b => b != null && b.Blueprint == bp);
            if (w.Length == 4) foreach (Buff b in pet.Descriptor.Buffs.Enumerable.Where(b => b != null && b.Blueprint == bp).ToList()) b.Remove();
            else pet.Descriptor.Buffs.AddBuff(bp, pet, (TimeSpan?)null);
            int after = pet.Descriptor.Buffs.Enumerable.Count(b => b != null && b.Blueprint == bp);
            return "ok: " + owner.CharacterName + "'s pet " + pet.CharacterName + " " + bp.name + " instances " + before + " -> " + after + ", conditions " + BotpetConditions(pet);
        }
#else
        string BotpetAction(string[] w, Session session) { return null; }
#endif
        #endregion
    }
}
