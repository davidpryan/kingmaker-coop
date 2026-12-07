using System;
#if !COOP_STUBS
using System.Linq;
using System.Reflection;
using System.Text;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Root;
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
            if (a != "faction-set" && a != "control-hold" && a != "negl-apply" && a != "negl-clear" && a != "pet-print" && a != "polymorph-print") return null;
            if (!InGame) return "fail: not in a game";
            if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
            if (w.Length < 2) return "fail: " + a + " needs a party member";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            bool changes = a == "faction-set" || a == "control-hold" || a == "negl-apply" || a == "negl-clear";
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
