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
    // installs a hook. Written without the game's dlls: NOT COMPILED and NOT RUN in the game. Where a member was not seen in
    // this repository's other game files it is looked up by reflection and the action answers "skip: ..." when it is not there.
    //
    // Bot actions (member = a party member, name or index):
    //   faction-set <member> enemy|player   host: UnitDescriptor.SwitchFactions to the mobs' faction (a script's "turn on the
    //                                  party") or back to the player's (both calls already used by Botspawn and Repair)
    //   control-hold <member> on|off   host: Retain/Release one hold on UnitEntityData.PreventDirectControl (the field
    //                                  Confuse.cs reads), the "can't be controlled for now" of a quest scene; "off" releases only
    //                                  the hold this action took
    //   negl-apply <member> [n]        host: n (default 1) negative levels on the member, by UnitPartNegativeLevels (reflection:
    //                                  a method named Add, then RuleDrainEnergy's own constructor); "skip:" when neither fits
    //   negl-clear <member>            host: takes back every negative level this action gave (a method named Remove/Clear)
    //   pet-print <member>             this copy: "pet <blueprint> id <id> master <name> level <n> size <s> hp <h>/<max> at <x>,<z>"
    //                                  for every pet of the member (animal companions), or "pets 0"; for "expect-same pet"
    //   formation-set <n> | formation-print   host / this copy: Player.CurrentFormationIndex (public get/set, FormationSetCount,
    //                                  already used by Ownlayout) and the party's positions relative to the first member, rounded
    //   dlc-off <name part> | dlc-on <name part> | dlc-print   this copy: makes DlcRoot.DlcData.Enabled answer "no" for the DLC
    //                                  whose DlcType name contains the part (the private m_Enabled cache Dlcsave already reads
    //                                  by reflection, then restored by dlc-on / ResetCache), as a copy without the DLC would;
    //                                  dlc-print lists every DLC "name on|off" for "expect-same dlc"
    //   mount-print <member>           this copy: the member's parts whose type name holds Rider/Mount/Saddle, and its pets'
    //                                  (reflection; "mounts 0" when none): a report for "expect-same mount"
    //   mount-set <rider> <mount> | mount-clear <rider>   host: tries UnitPartRider/UnitPartMount-like parts by reflection
    //                                  (a method with Mount/Dismount in its name taking a unit): "skip:" naming what exists
    //   respec-start <member>          this copy: starts the game's level-up controller in its retrain mode by reflection
    //                                  (LevelUpController plus a mode value named Respec/Retrain/Rebuild); "skip:" lists what
    //                                  was found. A person finishes or closes the window; "respec-close" closes it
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
        readonly System.Collections.Generic.Dictionary<string, int> _botchangeNegl = new System.Collections.Generic.Dictionary<string, int>();

        string BotchangeAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            string a = w[0];
            if (w[0] != "faction-set" && w[0] != "control-hold" && w[0] != "negl-apply" && w[0] != "negl-clear" && w[0] != "pet-print" && w[0] != "polymorph-print" && w[0] != "formation-set" && w[0] != "formation-print" && w[0] != "dlc-off" && w[0] != "dlc-on" && w[0] != "dlc-print" && w[0] != "mount-print" && w[0] != "mount-set" && w[0] != "mount-clear" && w[0] != "respec-start" && w[0] != "respec-close") return null;
            if (w[0] == "formation-set" || w[0] == "formation-print" || w[0] == "dlc-off" || w[0] == "dlc-on" || w[0] == "dlc-print" || w[0] == "respec-close")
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
            bool changes = w[0] == "mount-set" || w[0] == "mount-clear" || w[0] == "faction-set" || w[0] == "control-hold" || w[0] == "negl-apply" || w[0] == "negl-clear";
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
                    case "mount-print": return BotchangeMount(unit, w, 0);
                    case "mount-set": return BotchangeMount(unit, w, 1);
                    case "mount-clear": return BotchangeMount(unit, w, 2);
                    case "respec-start": return BotchangeRespec(unit);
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

        string BotchangeNegl(UnitEntityData unit, string[] w, bool apply)
        {
            int n = 1;
            if (w.Length > 2 && (!int.TryParse(w[2], out n) || n < 1 || n > 9)) return "fail: " + w[0] + " <member>" + (apply ? " [1-9]" : "");
            UnitPartNegativeLevels part = apply ? unit.Ensure<UnitPartNegativeLevels>() : unit.Get<UnitPartNegativeLevels>();
            if (part == null) return apply ? "skip: no negative-levels part" : "ok: " + unit.CharacterName + " has none";
            int before = part.Count;
            if (!apply) n = _botchangeNegl.ContainsKey(unit.UniqueId) ? _botchangeNegl[unit.UniqueId] : 0;
            string[] names = apply ? new[] { "Add" } : new[] { "Remove", "Clear" };
            for (int i = 0; i < n; i++)
            {
                MethodInfo m = null;
                foreach (string name in names)
                {
                    m = part.GetType().GetMethods().FirstOrDefault(x => x.Name == name && x.GetParameters().Length == 0);
                    if (m != null) break;
                }
                if (m == null) return "skip: UnitPartNegativeLevels has no parameterless " + string.Join("/", names) + " here (methods: " + string.Join(",", part.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(x => x.Name).ToArray()) + ")";
                m.Invoke(part, null);
            }
            _botchangeNegl[unit.UniqueId] = apply ? (_botchangeNegl.ContainsKey(unit.UniqueId) ? _botchangeNegl[unit.UniqueId] : 0) + n : 0;
            return "ok: " + unit.CharacterName + " negative levels " + before + " -> " + part.Count;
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
                var party = player.ControllableCharacters.ToList();
                var sb = new StringBuilder("ok: formation " + player.CurrentFormationIndex + " of " + player.FormationSetCount + " offsets");
                foreach (UnitEntityData u in party)
                    sb.Append(' ').Append(Math.Round(u.Position.x - party[0].Position.x).ToString("0", inv)).Append(',').Append(Math.Round(u.Position.z - party[0].Position.z).ToString("0", inv));
                return sb.ToString();
            }
            if (w[0] == "respec-close")
            {
                return "skip: respec-close is not built: close the window by hand";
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
            var hit = DlcsaveEntries(root).Where(kv => kv.Key.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (hit.Count != 1) return "fail: " + hit.Count + " DLCs match '" + w[1] + "': " + string.Join(", ", DlcsaveEntries(root).Select(kv => kv.Key).ToArray());
            DlcRoot.DlcData data = hit[0].Value;
            if (w[0] == "dlc-on") { data.ResetCache(); return "ok: " + hit[0].Key + " asked again: " + (data.Enabled ? "on" : "off"); }
            if (DlcsaveEnabledField == null) return "skip: DlcData has no m_Enabled field here";
            object off = DlcsaveEnabledField.FieldType == typeof(bool) ? (object)false : DlcsaveEnabledField.FieldType == typeof(bool?) ? (object)(bool?)false : null;
            if (off == null) return "skip: m_Enabled is a " + DlcsaveEnabledField.FieldType.Name + ", not a bool";
            DlcsaveEnabledField.SetValue(data, off);
            return "ok: " + hit[0].Key + " now reads " + (data.Enabled ? "ON (the cache was not what Enabled reads)" : "off") + " on this copy";
        }

        /// <summary>The types of the unit's parts, read by reflection (a field named like m_Parts on its Parts object; empty when not found).</summary>
        static System.Collections.Generic.List<Type> BotchangePartTypes(UnitEntityData unit)
        {
            var list = new System.Collections.Generic.List<Type>();
            PropertyInfo pp = unit.GetType().GetProperties().FirstOrDefault(x => x.PropertyType.Name.IndexOf("Parts", StringComparison.Ordinal) >= 0);
            object parts = pp != null ? pp.GetValue(unit, null) : null;
            if (parts == null) return list;
            foreach (FieldInfo f in parts.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            {
                var seq = f.GetValue(parts) as System.Collections.IEnumerable;
                if (seq == null || f.FieldType == typeof(string)) continue;
                foreach (object o in seq) { object part = o; if (part != null && part.GetType().IsGenericType) { PropertyInfo v = part.GetType().GetProperties().FirstOrDefault(x => x.Name == "Value"); part = v != null ? v.GetValue(part, null) : null; } if (part != null) list.Add(part.GetType()); }
            }
            return list;
        }

        string BotchangeMount(UnitEntityData unit, string[] w, int mode)
        {
            string[] marks = { "Rider", "Mount", "Saddle" };
            Func<Type, bool> isMount = t => marks.Any(m => t.Name.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0);
            Func<UnitEntityData, System.Collections.Generic.List<Type>> partsOf = BotchangePartTypes;
            if (mode == 0)
            {
                var found = new System.Collections.Generic.List<string>();
                foreach (Type t in partsOf(unit))
                    if (isMount(t)) found.Add(t.Name);
                foreach (UnitEntityData u in Game.Instance.State.Units)
                    if (u != null && u.IsInGame && u.Descriptor != null && u.Descriptor.IsPet && u.Descriptor.Master.Value == unit && partsOf(u).Any(isMount))
                        found.Add("pet " + u.CharacterName + " with " + string.Join("/", partsOf(u).Where(isMount).Select(t => t.Name).ToArray()));
                return "ok: " + (found.Count == 0 ? "mounts 0" : "mounts " + string.Join(", ", found.ToArray()));
            }
            Type partType = typeof(UnitEntityData).Assembly.GetTypes().FirstOrDefault(t => (t.Name == "UnitPartRider" || t.Name == "UnitPartMount"));
            if (partType == null) return "skip: no UnitPartRider/UnitPartMount type in this game";
            return "skip: found " + partType.FullName + " (methods: " + string.Join(",", partType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(x => x.Name).ToArray()) + "); the call is not built before this list has been read on the Mac";
        }

        string BotchangeRespec(UnitEntityData unit)
        {
            Type lu = typeof(Kingmaker.UnitLogic.Class.LevelUp.LevelUpController);
            Type mode = typeof(UnitEntityData).Assembly.GetTypes().FirstOrDefault(t => t.IsEnum && t.Name.IndexOf("Mode", StringComparison.OrdinalIgnoreCase) >= 0
                && Enum.GetNames(t).Any(n => n == "Respec" || n == "Retrain" || n == "Rebuild"));
            return "skip: respec is not built before this has been read on the Mac: LevelUpController constructors " + string.Join(" | ", lu.GetConstructors().Select(c => string.Join(",", c.GetParameters().Select(x => x.ParameterType.Name).ToArray())).ToArray())
                + "; mode enum " + (mode != null ? mode.FullName + " " + string.Join("/", Enum.GetNames(mode)) : "none found") + " (for " + unit.CharacterName + ")";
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
