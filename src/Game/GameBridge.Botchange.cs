using System;
#if !COOP_STUBS
using System.Linq;
using System.Reflection;
using System.Text;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botchange" part (risk list: party and unit changes; scenarios faction-swap, companion-away,
    // energy-drain, polymorph, pet-owner). Test bot only; nothing here runs for players, sends a message of its own or
    // installs a hook. Compiled against the 2.1.7b libraries (2026-12-07), NOT RUN in the game.
    //
    // Bot actions (member = a party member, name or index):
    //   faction-set <member> enemy|player   host: UnitDescriptor.SwitchFactions to the mobs' faction (a script's "turn on the
    //                                  party") or back to the player's (both calls already used by Botspawn and Repair)
    //   control-hold <member> on|off   host: Retain/Release one hold on UnitEntityData.PreventDirectControl (the field
    //                                  Confuse.cs reads), the "can't be controlled for now" of a quest scene; "off" releases only
    //                                  the hold this action took
    //   negl-apply <member> [n] [safe|direct|temporary]   host: n (default 1) permanent negative levels on the member through
    //                                  the game's RuleDrainEnergy with a real context (as a monster's drain does); "safe" skips
    //                                  when the count would reach the member's level (that kills, and out of combat the game then
    //                                  hangs: see BotchangeNegl); "direct" is the old UnitPartNegativeLevels.Add with no context;
    //                                  "temporary" a one-hour temporary level by the same rule
    //   negl-clear <member>            host: takes back every negative level (UnitPartNegativeLevels.RemoveAll)
    //   pet-print <member>             this copy: "pet <blueprint> id <id> master <name> level <n> size <s> hp <h>/<max> at <x>,<z>"
    //                                  for every pet of the member (animal companions), or "pets 0"; for "expect-same pet"
    //   formation-set <n> | formation-print   host / this copy: Player.CurrentFormationIndex (public get/set, FormationSetCount,
    //                                  already used by Ownlayout) and the party's positions relative to the first member, rounded
    //   dlc-off <name part> | dlc-on <name part> | dlc-print   this copy: makes DlcRoot.DlcData.Enabled answer "no" for the DLC
    //                                  whose DlcType name contains the part (the private m_Enabled cache Dlcsave already reads
    //                                  by reflection, then restored by dlc-on / ResetCache), as a copy without the DLC would;
    //                                  dlc-print lists every DLC "name on|off" for "expect-same dlc"
    //                                  dlc-off also drops it from the list this copy sends the host (thread "dlcsave"), so the
    //                                  host's area scene picks (thread "scenesets") see a copy without it; dlc-on reads the list again
    //   respec-check <member> [open|refused]   joined copy: asks the mod's own hook (BeforeLevelUpWindow, the prefix on
    //                                  CharacterBuildController.HandleLevelUpStart) whether the window would open in CharBuildMode.Respec
    //                                  for this member, and what the level-up check says for it: "ok: respec window OPENS|is REFUSED ...".
    //                                  No window is drawn, nothing is changed. (Read in 2.1.7b: LevelUpState.CharBuildMode has LevelUp,
    //                                  CharGen, PreGen, Respec; RespecCompanion is the story action that starts it.)
    //   Mounts: Assembly-CSharp 2.1.7b has no rider/mount/saddle type at all (Cecil search), so there is nothing to drive.
    //   polymorph-print <member>       this copy: "poly <yes|no> size <s> str <n> hp <h>/<max>" (Body.IsPolymorphed, the check
    //                                  Players.cs already makes); for "expect-same poly"
    //
    // Game members used (all already used elsewhere in the mod except as marked): UnitDescriptor.SwitchFactions,
    // BlueprintRoot.SystemMechanics.FactionMobs, BlueprintRoot.PlayerFaction, UnitEntityData.PreventDirectControl (.Count),
    // UnitDescriptor.IsPet / Master.Value, UnitEntityData.Body.IsPolymorphed, UnitPartNegativeLevels.Count. GUESSED: CountableFlag
    // Retain()/Release(); UnitDescriptor.State.Size; Stats.Strength.ModifiedValue; Progression.CharacterLevel; Ensure&lt;T&gt;().
    public partial class GameBridge
    {
        #region botchange
#if !COOP_STUBS
        readonly System.Collections.Generic.Dictionary<string, int> _botchangeHolds = new System.Collections.Generic.Dictionary<string, int>();

        string BotchangeAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            string a = w[0];
            if (w[0] != "faction-set" && w[0] != "control-hold" && w[0] != "negl-apply" && w[0] != "negl-clear" && w[0] != "pet-print" && w[0] != "polymorph-print" && w[0] != "formation-set" && w[0] != "formation-print" && w[0] != "dlc-off" && w[0] != "dlc-on" && w[0] != "dlc-print" && w[0] != "respec-check") return null;
            if (w[0] == "formation-set" || w[0] == "formation-print" || w[0] == "dlc-off" || w[0] == "dlc-on" || w[0] == "dlc-print" || w[0] == "respec-check")
            {
                if (!InGame) return "fail: not in a game";
                try { return BotchangeOther(w, session); }
                catch (Exception ex) { return "fail: " + a + ": " + ex.GetType().Name + ": " + ex.Message; }
            }
            if (!InGame) return "fail: not in a game";
            if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
            if (w.Length < 2) return "fail: " + a + " needs a party member";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            bool changes = w[0] == "faction-set" || w[0] == "control-hold" || w[0] == "negl-apply" || w[0] == "negl-clear";
            if (changes && session.Mode == SessionMode.Client) return "fail: only the host changes this (a joined copy shows it)";
            try
            {
                switch (a)
                {
                    case "faction-set": return BotchangeFaction(unit, w);
                    case "control-hold": return BotchangeHold(unit, w);
                    case "negl-apply": return BotchangeNegl(unit, w, true);
                    case "negl-clear": return BotchangeNegl(unit, w, false);
                    case "pet-print": return BotchangePets(unit);
                    case "polymorph-print": return BotchangePoly(unit);
                    default: return null;
                }
            }
            catch (Exception ex) { return "fail: " + a + ": " + ex.GetType().Name + ": " + ex.Message; }
        }

        string BotchangeFaction(UnitEntityData unit, string[] w)
        {
            if (w.Length != 3 || (w[2] != "enemy" && w[2] != "player")) return "fail: faction-set <member> enemy|player";
            BlueprintFaction f = w[2] == "enemy" ? BlueprintRoot.Instance.SystemMechanics.FactionMobs : BlueprintRoot.Instance.PlayerFaction;
            if (f == null) return "skip: the game names no " + w[2] + " faction";
            unit.Descriptor.SwitchFactions(f, true);
            return "ok: " + unit.CharacterName + " is now in faction " + f.name + " (directly controllable " + (unit.IsDirectlyControllable ? "yes" : "no") + ")";
        }

        string BotchangeHold(UnitEntityData unit, string[] w)
        {
            if (w.Length != 3 || (w[2] != "on" && w[2] != "off")) return "fail: control-hold <member> on|off";
            if (unit.PreventDirectControl == null) return "skip: this unit has no PreventDirectControl flag";
            int held;
            _botchangeHolds.TryGetValue(unit.UniqueId, out held);
            if (w[2] == "on") { unit.PreventDirectControl.Retain(); _botchangeHolds[unit.UniqueId] = held + 1; }
            else if (held > 0) { unit.PreventDirectControl.Release(); _botchangeHolds[unit.UniqueId] = held - 1; }
            return "ok: " + unit.CharacterName + " control hold " + unit.PreventDirectControl.Count + " (this action's holds " + _botchangeHolds[unit.UniqueId] + "), directly controllable " + (unit.IsDirectlyControllable ? "yes" : "no");
        }

        // negl-apply <member> [n] [safe|direct|temporary] (2026-12-10, docs/progress/2026-12-10-negl-freeze.md):
        //   (none)     the game's own route, as ContextActionDealDamage.DrainEnergy does it: a RuleDrainEnergy (initiator and
        //              target the member, Permanent, no dice, DrainValue n, Maximize so nothing is rolled) with a real
        //              MechanicsContext as ParentContext, triggered by MechanicsContext.TriggerRule. The rule's own refusals
        //              (CommandTargetUntargetable, IsAttackingGreenNPC, story-mode immunity, TargetIsImmune) answer "skip:".
        //   safe       the same, but "skip:" when the new count would reach the member's character level. The game kills a
        //              unit at negative levels >= CharacterLevel (UnitLifeController.TickOnUnit IL_001f) and then, out of
        //              combat, UnitReturnToConsciousController.MakeUnitConscious loops for ever on PERMANENT levels >= level
        //              (IL_0110..IL_015d: RemoveTemporary(false) returns 0, never equal to the count, so it never reaches
        //              RemovePermanent and the count never drops): the host's freeze of 2026-12-08/09. Scenarios use "safe".
        //   direct     the old call, UnitPartNegativeLevels.Add(Permanent, n, null parentContext, null, Fortitude), no rule.
        //   temporary  the game's route with EnergyDrainType.Temporary for one game hour: a level that the same loop can take
        //              away (RemoveTemporary), so a death from it is stood up again instead of hanging (bisect scenario).
        string BotchangeNegl(UnitEntityData unit, string[] w, bool apply)
        {
            int n = 1;
            string mode = "";
            int at = 2;
            if (apply && w.Length > at && int.TryParse(w[at], out n)) at++; else n = 1;
            if (apply && w.Length > at && (w[at] == "safe" || w[at] == "direct" || w[at] == "temporary")) { mode = w[at]; at++; }
            if (w.Length > at || n < 1 || n > 9) return "fail: " + w[0] + " <member>" + (apply ? " [1-9] [safe|direct|temporary]" : "");
            UnitPartNegativeLevels part = apply ? unit.Ensure<UnitPartNegativeLevels>() : unit.Get<UnitPartNegativeLevels>();
            if (part == null) return apply ? "skip: no negative-levels part" : "ok: " + unit.CharacterName + " has none";
            int before = part.Count;
            // Read in 2.1.7b: Add(EnergyDrainType, int count, MechanicsContext parentContext, TimeSpan? duration, SavingThrowType); RemoveAll().
            if (apply)
            {
                if (unit.Descriptor.State.IsDead) return "skip: " + unit.CharacterName + " is dead (a dead unit takes no buff)";
                if (BlueprintRoot.Instance.SystemMechanics.NegativeLevelsBuff == null) return "skip: the game names no negative-levels buff";
                int level = unit.Descriptor.Progression != null ? unit.Descriptor.Progression.CharacterLevel : 0;
                if (mode == "safe" && before + n >= level)
                    return "skip: " + unit.CharacterName + " is level " + level + "; " + (before + n) + " negative level(s) would kill them, and out of combat the game's "
                        + "MakeUnitConscious then loops for ever on permanent levels (the host froze, 2026-12-09); pick a member of level " + (before + n + 1) + " or more";
                if (mode != "direct")
                {
                    bool temporary = mode == "temporary";
                    var context = new Kingmaker.UnitLogic.Mechanics.MechanicsContext(unit, unit.Descriptor, BlueprintRoot.Instance.SystemMechanics.NegativeLevelsBuff, null, new TargetWrapper(unit));
                    var rule = new Kingmaker.RuleSystem.Rules.RuleDrainEnergy(unit, unit,
                        temporary ? Kingmaker.RuleSystem.Rules.EnergyDrainType.Temporary : Kingmaker.RuleSystem.Rules.EnergyDrainType.Permanent,
                        temporary ? (TimeSpan?)TimeSpan.FromHours(1) : null,
                        new Kingmaker.RuleSystem.DiceFormula(0, Kingmaker.RuleSystem.DiceType.Zero), n);
                    rule.Maximize = true;   // OnTrigger IL_00db: Maximize takes Rolls * Sides (0) instead of a RuleRollDice
                    rule.ParentContext = context;
                    rule.SavingThrowType = Kingmaker.EntitySystem.Stats.SavingThrowType.Fortitude;
                    try { context.TriggerRule(rule); }
                    catch (NullReferenceException ex) { return "fail: the game's drain rule threw on " + unit.CharacterName + " (count " + before + " -> " + part.Count + "): " + ex.Message + " (an immunity or a held buff? 'protect <member> off' first)"; }
                    UnitPartNegativeLevels after = unit.Get<UnitPartNegativeLevels>();
                    int now = after != null ? after.Count : 0;
                    if (rule.TargetIsImmune || now == before)
                    {
                        Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff cheat = BlueprintRoot.Instance.Cheats != null ? BlueprintRoot.Instance.Cheats.Iddqd : null;
                        bool shield = cheat != null && unit.Descriptor.Buffs.GetBuff(cheat) != null;
                        return "skip: the game's drain rule gave " + unit.CharacterName + " no level (immune " + (rule.TargetIsImmune ? "yes" : "no") + ", story-mode immunity "
                            + (rule.StoryModeImmunity ? "yes" : "no") + ", count " + before + " -> " + now + ")" + (shield ? "; they carry the invulnerability cheat buff ('protect'): take it off them first ('protect <member> off')" : "");
                    }
                    return "ok: " + unit.CharacterName + " negative levels " + before + " -> " + now + " (" + (temporary ? "temporary, 1 h" : "permanent") + ", by the game's drain rule; level " + level + ")";
                }
                // Fortitude, not Unknown: Add logs "Saving throw type is missing" and uses Fortitude for a permanent drain anyway.
                try { part.Add(Kingmaker.RuleSystem.Rules.EnergyDrainType.Permanent, n, null, null, Kingmaker.EntitySystem.Stats.SavingThrowType.Fortitude); }
                catch (NullReferenceException)
                {
                    // PC run 2026-12-08 (reload-state:3): UpdateBuff calls RelatedBuff.CallComponents on the buff AddBuff gave
                    // back without a null check (2.1.7b IL); a refused buff (RuleApplyBuff.CanApply false: an immunity, a
                    // hold) is null there. The level's data is added after UpdateBuff, so nothing was left half-done.
                    Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff iddqd = BlueprintRoot.Instance.Cheats != null ? BlueprintRoot.Instance.Cheats.Iddqd : null;
                    bool shielded = iddqd != null && unit.Descriptor.Buffs.GetBuff(iddqd) != null;
                    return "fail: the game refused the negative-levels buff on " + unit.CharacterName + " (count " + before + " -> " + part.Count + ")"
                        + (shielded ? "; they carry the invulnerability cheat buff ('protect'): take it off them first ('protect <member> off')" : "; an immunity or a held buff?");
                }
            }
            else part.RemoveAll();
            // review 2026-12-08: "ok" only when the count moved, so energy-drain's later "expect-same negl" cannot pass on 0 = 0
            bool moved = apply ? part.Count > before : part.Count == 0;
            return (moved ? "ok: " : "fail: the count did not move: ") + unit.CharacterName + " negative levels " + before + " -> " + part.Count;
        }

        string BotchangePets(UnitEntityData owner)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            int count = 0;
            foreach (UnitEntityData u in Game.Instance.State.Units)
            {
                if (u == null || !u.IsInGame || u.Descriptor == null || !u.Descriptor.IsPet || u.Descriptor.Master.Value != owner) continue;
                count++;
                sb.Append(count > 1 ? "; " : "").Append("pet ").Append(u.Blueprint != null ? u.Blueprint.name : "?").Append(" id ").Append(u.UniqueId)
                  .Append(" master ").Append(owner.CharacterName).Append(" level ").Append(u.Descriptor.Progression != null ? u.Descriptor.Progression.CharacterLevel : -1)
                  .Append(" size ").Append(u.Descriptor.State.Size).Append(" hp ").Append((u.MaxHP - u.Damage)).Append('/').Append(u.MaxHP)
                  .Append(" at ").Append(u.Position.x.ToString("0", inv)).Append(',').Append(u.Position.z.ToString("0", inv));
            }
            return "ok: " + (count == 0 ? "pets 0" : sb.ToString());
        }


        static string BotchangeDlcNames(DlcRoot root)
        {
            var names = new System.Collections.Generic.List<string>();
            foreach (var kv in DlcsaveEntries(root)) names.Add(kv.Key);
            return string.Join(", ", names.ToArray());
        }

        string BotchangeOther(string[] w, Session session)
        {
            string a = w[0];
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            Player player = Game.Instance.Player;
            if (w[0] == "formation-set")
            {
                if (session == null || session.Mode == SessionMode.Client) return "fail: only the host sets the formation (a joined copy shows the host's)";
                int n;
                if (w.Length != 2 || !int.TryParse(w[1], out n)) return "fail: formation-set <index>";
                if (n < 0 || n >= player.FormationSetCount) return "skip: formation " + n + " does not exist (FormationSetCount " + player.FormationSetCount + ")";
                player.CurrentFormationIndex = n;
                return "ok: formation " + player.CurrentFormationIndex;
            }
            if (w[0] == "formation-print")
            {
                var party = RealControllable(player);
                var sb = new StringBuilder("ok: formation " + player.CurrentFormationIndex + " of " + player.FormationSetCount + " offsets");
                foreach (UnitEntityData u in party)
                    sb.Append(' ').Append(Math.Round(u.Position.x - party[0].Position.x).ToString("0", inv)).Append(',').Append(Math.Round(u.Position.z - party[0].Position.z).ToString("0", inv));
                return sb.ToString();
            }
            if (w[0] == "respec-check")
            {
                if (session == null || session.Mode != SessionMode.Client) return "fail: only a joined copy has the check";
                if (w.Length != 2 && (w.Length != 3 || (w[2] != "open" && w[2] != "refused"))) return "fail: respec-check <member> [open|refused]";
                UnitEntityData who = BotUnit(w[1]);
                if (who == null) return "fail: no party member '" + w[1] + "'";
                bool opens = BeforeLevelUpWindow(who.Descriptor, Kingmaker.UnitLogic.Class.LevelUp.LevelUpState.CharBuildMode.Respec);
                string levelSays = Levelcheck.Why(LevelcheckFacts(who));
                string said = "respec window " + (opens ? "OPENS" : "is REFUSED") + " for " + who.CharacterName + "; a level-up window would say: " + (levelSays ?? "open");
                if (w.Length > 2 && w[2] != (opens ? "open" : "refused")) return "fail: wanted " + w[2] + ", got " + said;
                return "ok: " + said;
            }
            DlcRoot root = BlueprintRoot.Instance != null ? BlueprintRoot.Instance.DlcSettings : null;
            if (root == null) return "skip: no DLC settings yet";
            if (w[0] == "dlc-print")
            {
                var parts = new System.Collections.Generic.List<string>();
                foreach (var kv in DlcsaveEntries(root)) parts.Add(kv.Key + " " + (kv.Value.Enabled ? "on" : "off"));
                return "ok: dlc " + string.Join(", ", parts.ToArray());
            }
            if (w.Length != 2) return "fail: " + a + " <DLC name part>";
            var hit = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, DlcRoot.DlcData>>();
            foreach (var kv in DlcsaveEntries(root)) if (kv.Key.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0) hit.Add(kv);
            if (hit.Count != 1) return "fail: " + hit.Count + " DLCs match '" + w[1] + "': " + BotchangeDlcNames(root);
            DlcRoot.DlcData data = hit[0].Value;
            if (w[0] == "dlc-on") { data.ResetCache(); DlcsaveRead(); return "ok: " + hit[0].Key + " asked again: " + (data.Enabled ? "on" : "off"); }   // re-read: the list sent to the host is this copy's again
            if (DlcsaveEnabledField == null) return "skip: DlcData has no m_Enabled field here";
            object off = DlcsaveEnabledField.FieldType == typeof(bool) ? (object)false : DlcsaveEnabledField.FieldType == typeof(bool?) ? (object)(bool?)false : null;
            if (off == null) return "skip: m_Enabled is a " + DlcsaveEnabledField.FieldType.Name + ", not a bool";
            DlcsaveEnabledField.SetValue(data, off);
            // Thread "scenesets": the list the host knows (thread "dlcsave") says so too, so the host's scene picks see a copy without it.
            // Not DlcsaveRead: it asks Steam again and would undo this. Sent by DlcsaveTick at its next frame.
            if (_dlcsaveList != null && _dlcsaveList.Remove(hit[0].Key)) _dlcsaveVersion++;
            return "ok: " + hit[0].Key + " now reads " + (data.Enabled ? "ON (the cache was not what Enabled reads)" : "off") + " on this copy";
        }

        string BotchangePoly(UnitEntityData unit)
        {
            bool poly = unit.Body != null && unit.Body.IsPolymorphed;
            return "ok: poly " + (poly ? "yes" : "no") + " size " + unit.Descriptor.State.Size + " str " + unit.Descriptor.Stats.Strength.ModifiedValue + " hp " + (unit.MaxHP - unit.Damage) + "/" + unit.MaxHP;
        }
#else
        string BotchangeAction(string[] w, Session session) { return null; }
#endif
        #endregion
    }
}
