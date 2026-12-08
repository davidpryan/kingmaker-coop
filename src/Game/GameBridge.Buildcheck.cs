using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "buildcheck" part (weak spots 6, 7 and 14 of 2026-12-08; switch "buildcheck", report
    // only). The texts are made by the game-free src/Buildcheck.cs (keys and formats there).
    //
    // Game members used (2.1.7b, read in the cloud from the project's copy of Assembly-CSharp.dll by reflection;
    // nothing here has run in the game):
    // - UnitDescriptor.Progression (UnitProgressionData): Race (BlueprintRace), Classes (List<ClassData>: CharacterClass,
    //   Level, Archetypes), Features (FeatureCollection, .Enumerable of Feature: Blueprint, GetRank()).
    // - UnitDescriptor.Stats (CharacterStats): Strength ... Charisma (ModifiableValueAttributeStat) and the eleven
    //   Skill* fields (ModifiableValueSkill), each .BaseValue.
    // - UnitDescriptor.TemporaryHP, .DamageNonLethal (public get), .Encumbrance (enum), .State.HasCondition(UnitCondition).
    // - UnitBody.EquipmentWeight (float), UnitEntityData.Get<UnitPartWeariness>() (.WearinessStacks, .FatigueHours).
    // - Player.Camping (CampingState: UseRationsFromStash, CookingRecipe), Player.Encumbrance.
    // GUESSED: that a skill's BaseValue is its ranks (the class-skill bonus and the attribute are modifiers); that a
    // feature's GetRank() is the same on both copies for the same picks.
    // Cost: one pass over each member's features and the 17 stats per state check (every 5 s); conditions are read
    // as ints so no field of GameBridge names a game enum (tools/coretypes).
    public partial class GameBridge
    {
#if !COOP_STUBS
        static int[] _buildcheckConds;   // the Watched conditions this game has, as UnitCondition ints

        static int[] BuildcheckConditions()
        {
            if (_buildcheckConds != null) return _buildcheckConds;
            var list = new List<int>();
            foreach (string name in Buildcheck.Watched)
            {
                try { list.Add((int)Enum.Parse(typeof(UnitCondition), name)); }
                catch (ArgumentException) { }   // not in this game version: left out
            }
            return _buildcheckConds = list.ToArray();
        }

        /// <summary>True while this copy has a level-up of the unit waiting for the host's answer (see LevelUpsAwaitingHost).</summary>
        bool BuildcheckLevelUpPending(UnitEntityData unit)
        {
            if (_levelUpsAwaitingHost.Count == 0) return false;
            float now = UnityEngine.Time.realtimeSinceStartup;
            foreach (PendingLevelUp p in _levelUpsAwaitingHost.Values)
                if (p.Deadline > now && p.Name == unit.CharacterName) return true;
            return false;
        }

        Buildcheck.Member BuildcheckMember(UnitEntityData unit)
        {
            UnitDescriptor d = unit.Descriptor;
            var m = new Buildcheck.Member { LevelUpPending = BuildcheckLevelUpPending(unit), IsDead = d.State.IsDead };
            UnitProgressionData progression = d.Progression;
            m.Race = progression.Race != null ? progression.Race.name : "";
            m.Classes = new List<Buildcheck.ClassEntry>();
            foreach (ClassData c in progression.Classes)
            {
                if (c == null) continue;
                var arch = new List<string>();
                if (c.Archetypes != null) foreach (var a in c.Archetypes) if (a != null) arch.Add(a.name);
                m.Classes.Add(new Buildcheck.ClassEntry { Name = c.CharacterClass != null ? c.CharacterClass.name : "", Level = c.Level, Archetypes = arch });
            }
            CharacterStats s = d.Stats;
            m.Stats = new[] { s.Strength.BaseValue, s.Dexterity.BaseValue, s.Constitution.BaseValue, s.Intelligence.BaseValue, s.Wisdom.BaseValue, s.Charisma.BaseValue };
            m.Skills = new Dictionary<string, int>
            {
                { "Athletics", s.SkillAthletics.BaseValue }, { "Mobility", s.SkillMobility.BaseValue }, { "Thievery", s.SkillThievery.BaseValue },
                { "Stealth", s.SkillStealth.BaseValue }, { "Arcana", s.SkillKnowledgeArcana.BaseValue }, { "World", s.SkillKnowledgeWorld.BaseValue },
                { "Nature", s.SkillLoreNature.BaseValue }, { "Religion", s.SkillLoreReligion.BaseValue }, { "Perception", s.SkillPerception.BaseValue },
                { "Persuasion", s.SkillPersuasion.BaseValue }, { "UMD", s.SkillUseMagicDevice.BaseValue },
            };
            m.Feats = new List<Buildcheck.FeatEntry>();
            foreach (Feature f in progression.Features.Enumerable)
                if (f != null && f.Blueprint != null) m.Feats.Add(new Buildcheck.FeatEntry { Name = f.Blueprint.name, Rank = f.GetRank() });
            m.TempHp = d.TemporaryHP;
            m.NonLethal = d.DamageNonLethal;
            m.Conditions = new List<string>();
            foreach (int c in BuildcheckConditions())
                if (d.State.HasCondition((UnitCondition)c)) m.Conditions.Add(((UnitCondition)c).ToString());
            m.CarryWeight = unit.Body != null ? unit.Body.EquipmentWeight : 0;
            m.Encumbrance = d.Encumbrance.ToString();
            var weary = unit.Get<Kingmaker.UnitLogic.Parts.UnitPartWeariness>();
            if (weary != null) { m.WearyStacks = weary.WearinessStacks; m.FatigueHours = weary.FatigueHours; }
            return m;
        }

        /// <summary>The state summary's buildcheck keys (see src/Buildcheck.cs). Nothing when the switch is off.</summary>
        void BuildcheckDigestKeys(Dictionary<string, string> d)
        {
            if (!FeatureSwitches.On(FeatureSwitches.BuildCheck)) return;
            foreach (KeyValuePair<string, UnitEntityData> member in CastcheckParty())
            {
                try { Buildcheck.Keys(d, member.Key, BuildcheckMember(member.Value)); }
                catch (Exception ex) { Once("buildcheck-member", "Co-op: a party member's build, conditions or load could not be read for the state check: " + ex.Message); }
            }
            try
            {
                Player player = Game.Instance.Player;
                var camping = player.Camping;
                d[Buildcheck.CampKey] = Buildcheck.Camp(camping != null && camping.UseRationsFromStash,
                    camping != null && camping.CookingRecipe != null ? camping.CookingRecipe.name : "", player.Encumbrance.ToString());
            }
            catch (Exception ex) { Once("buildcheck-camp", "Co-op: the camp settings could not be read for the state check: " + ex.Message); }
        }

        /// <summary>Test bot: "build-print &lt;member&gt;" (ok: the member's values as one word each, for expect-same; see Buildcheck.Line).</summary>
        string BuildcheckBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "build-print") return null;
            if (!InGame) return "fail: not in a game";
            if (w.Length < 2) return "fail: build-print needs a party member";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member " + w[1];
            return "ok: " + Buildcheck.Line(BuildcheckMember(unit));
        }
#else
        void BuildcheckDigestKeys(Dictionary<string, string> d) { }
        string BuildcheckBotAction(string[] w, Session session) { return null; }
#endif
    }
}
