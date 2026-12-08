using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using KingmakerCoop.Net;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Achievements;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Kingdom;
using Kingmaker.Kingdom.Tasks;
using Kingmaker.UnitLogic;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botrisk" part (docs/risks/COVERAGE.md, rows left uncovered by the late-chapter, wiki and
    // game-data-scan sweeps). Test bot only: nothing here runs for players, sends a message or installs a hook. WRITTEN
    // IN A CLOUD CONTAINER and compiled against the 2.1.7b dlls there (tools/build-mcs.sh); NEVER RUN IN THE GAME.
    //
    //   kingdom-finish [part]       host: finishes the open event (the first one, or the one whose name has `part`) with
    //                               the game's own roll (Resolve with no margin: d20 + advisor bonus against the DC, as
    //                               an event finishing on its day does), and says the result. The roll is the host's;
    //                               a joined copy must show the same finished event, build points and stats afterwards.
    //                               (kingdom-resolve is the shortcut that skips the roll with a given margin.)
    //   resources <unit>            THIS copy: the unit's ability resources, "blueprint=amount/max", sorted. Charges of
    //                               healing touch, lay on hands and the like are among them.
    //   resource-spend <unit> [part] host: spends one charge of the first resource that has one left (whose name has
    //                               `part`, when given) and says which.
    //   pet-state <unit>            THIS copy: the unit's pet, whether it is dead, its hit points.
    //   pet-kill <unit>             host: kills the unit's pet (damage past its hit points); "skip:" when it has none.
    //   achievements-state [mark]   THIS copy: how many achievements exist and how many are unlocked; "mark" keeps the
    //                               unlocked set, and a later call without it names the ones unlocked since the mark.
    //
    // Game members used (2.1.7b, read in the IL): UnitDescriptor.Resources (UnitAbilityResourceCollection.PersistantResources,
    // UnitAbilityResource.Blueprint/.Amount/.GetMaxAmount(UnitDescriptor)), UnitDescriptor.Pet (UnitEntityData),
    // UnitEntityData.Damage/.HPLeft, UnitState.IsDead, Player.Achievements (AchievementsManager: IEnumerable<AchievementEntity>),
    // AchievementEntity.Data.AchievementName/.IsUnlocked, KingdomEvent.Resolve(KingdomTaskEvent, int?, AlignmentMaskType?).
    public partial class GameBridge
    {
#if !COOP_STUBS
        HashSet<string> _botriskAchMark;

        /// <summary>Bot actions of this part; null when the words are not one of them.</summary>
        string BotriskAction(string[] w, Session session)
        {
            switch (w[0])
            {
                case "kingdom-finish": case "resources": case "resource-spend": case "pet-state": case "pet-kill": case "achievements-state":
                    break;
                default: return null;
            }
            try
            {
                switch (w[0])
                {
                    case "kingdom-finish": return BotriskFinish(w.Length > 1 ? w[1] : null, session);
                    case "achievements-state": return BotriskAchievements(w.Length > 1 && w[1] == "mark");
                    default: return BotriskUnitAction(w, session);
                }
            }
            catch (Exception ex)
            {
                Log("Co-op: test bot: " + w[0] + " threw " + ex);
                return "fail: " + w[0] + " threw " + ex.GetType().Name + ": " + ex.Message;
            }
        }

        string BotriskFinish(string part, Session session)
        {
            string no = BotKingdomHostCheck(session, "kingdom-finish");
            if (no != null) return no;
            string why;
            KingdomEvent e = BotKingdomPick(part, out why);
            if (e == null) return "skip: " + why;
            KingdomState k = KingdomState.Instance;
            string line = BotKingdomEventLine(e);
            int bp0 = k.BuildPoints;
            KingdomTaskEvent task = e.AssociatedTask;
            e.Resolve(task != null && task.AssignedLeader != null ? task : null, (int?)null, null);   // no margin: the game rolls
            new KingdomTimelineManager().CleanUp();
            if (k.UIView != null) k.UIView.Update(true);
            Session.MarkStoryChanged();
            string said = "rolled " + line + "; finished " + e.IsFinished + "; build points " + bp0 + " -> " + k.BuildPoints;
            Log("Co-op: test bot: kingdom event " + said);
            return (e.IsFinished ? "ok: " : "fail: not finished: ") + said;
        }

        string BotriskUnitAction(string[] w, Session session)
        {
            if (w.Length < 2) return "fail: " + w[0] + " <unit>";
            if (!InGame) return "fail: not in a game";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            bool host = session != null && session.Mode == SessionMode.Host;
            switch (w[0])
            {
                case "resources": return BotriskResources(unit);
                case "pet-state": return BotriskPet(unit);
                case "resource-spend":
                    if (!host) return "fail: resource-spend is for the host";
                    return BotriskSpend(unit, w.Length > 2 ? w[2] : null);
                default:
                    if (!host) return "fail: pet-kill is for the host";
                    return BotriskPetKill(unit);
            }
        }

        static string BotriskResourceLine(UnitEntityData unit)
        {
            var parts = new List<string>();
            foreach (UnitAbilityResource r in unit.Descriptor.Resources.PersistantResources)
                parts.Add((r.Blueprint != null ? r.Blueprint.name : "?") + "=" + r.Amount + "/" + r.GetMaxAmount(unit.Descriptor));
            parts.Sort(StringComparer.Ordinal);
            return parts.Count == 0 ? "none" : string.Join(" ", parts.ToArray());
        }

        string BotriskResources(UnitEntityData unit)
        {
            return "ok: " + unit.CharacterName + " resources " + BotriskResourceLine(unit);
        }

        string BotriskSpend(UnitEntityData unit, string part)
        {
            foreach (UnitAbilityResource r in unit.Descriptor.Resources.PersistantResources)
            {
                if (r.Blueprint == null || r.Amount < 1 || r.GetMaxAmount(unit.Descriptor) < 1) continue;
                if (part != null && r.Blueprint.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) continue;
                int before = r.Amount;
                r.Amount = before - 1;
                Session.MarkStoryChanged();
                return "ok: " + unit.CharacterName + " spent one " + r.Blueprint.name + " (" + before + " -> " + r.Amount + "/" + r.GetMaxAmount(unit.Descriptor) + ")";
            }
            return "skip: " + unit.CharacterName + " has no resource with a charge left" + (part != null ? " named like '" + part + "'" : "") + " (" + BotriskResourceLine(unit) + ")";
        }

        string BotriskPet(UnitEntityData unit)
        {
            UnitEntityData pet = unit.Descriptor.Pet;
            if (pet == null) return "ok: " + unit.CharacterName + " has no pet";
            return "ok: " + unit.CharacterName + " pet " + pet.CharacterName + " dead " + pet.Descriptor.State.IsDead + " hp " + pet.HPLeft + "/" + pet.MaxHP;
        }

        string BotriskPetKill(UnitEntityData unit)
        {
            UnitEntityData pet = unit.Descriptor.Pet;
            if (pet == null) return "skip: " + unit.CharacterName + " has no pet";
            if (pet.Descriptor.State.IsDead) return "skip: " + pet.CharacterName + " is dead already";
            pet.Damage = pet.Damage + Math.Max(0, pet.HPLeft) + 50;   // as the bot's clean-up kills a unit
            Session.MarkStoryChanged();
            return "ok: " + pet.CharacterName + " (pet of " + unit.CharacterName + ") given lethal damage; dead " + pet.Descriptor.State.IsDead;
        }

        string BotriskAchievements(bool mark)
        {
            AchievementsManager m = Game.Instance.Player.Achievements;
            if (m == null) return "skip: this copy has no achievements manager";
            int total = 0;
            var unlocked = new List<string>();
            foreach (AchievementEntity a in m)
            {
                total++;
                if (a.IsUnlocked) unlocked.Add(a.Data != null ? a.Data.name : "?");
            }
            unlocked.Sort(StringComparer.Ordinal);
            if (mark)
            {
                _botriskAchMark = new HashSet<string>(unlocked);
                return "ok: " + unlocked.Count + " of " + total + " achievements unlocked on this copy (marked)";
            }
            if (_botriskAchMark == null) return "ok: " + unlocked.Count + " of " + total + " achievements unlocked on this copy: " + string.Join(", ", unlocked.ToArray());
            var fresh = new List<string>();
            foreach (string n in unlocked) if (!_botriskAchMark.Contains(n)) fresh.Add(n);
            return "ok: " + unlocked.Count + " of " + total + " unlocked on this copy; " + fresh.Count + " since the mark" + (fresh.Count > 0 ? ": " + string.Join(", ", fresh.ToArray()) : "");
        }
#endif
    }
}
