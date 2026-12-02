using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #386 (switch "healthtrig", opt-in), free of game types. The game's health and damage triggers
    /// (UnitHealthTrigger, EvaluatedUnitHealthTrigger, DamageTypeTrigger, and DamageToMapObjectTrigger through
    /// InvisibleKittenComponent) listen to IDamageHandler.HandleDamageDealt, raised only inside RuleDealDamage.OnTrigger,
    /// which a joined copy whose host decides outcomes skips. Their action lists therefore never run there.
    /// The host decides: when one of these handlers runs its Actions on the host, the host sends "trigger.fired" naming
    /// the component (kind, the fact's blueprint guid, the component's index and name in the fact, the fact's owner unit
    /// if any, and the damaged unit for the log). A joined copy finds the same component among its own IDamageHandler
    /// subscribers and runs its Actions once, the way the game would have (in the component's own context). Nothing is
    /// re-evaluated there: the host's hit points, damage and dice made the decision once.
    /// With the switch off the joined copy only logs each firing once ("ran on the host, not here").
    /// </summary>
    public static class Healthtrig
    {
        public const string Topic = "trigger.fired";
        public const string Unit = "unit", EvaluatedUnit = "evunit", DamageType = "dmgtype", MapObject = "mapobj";

        public struct Fired
        {
            public string Kind, FactGuid, FactName, ComponentName, OwnerId, TargetId;
            public int Index;
        }

        public static bool KnownKind(string kind) { return kind == Unit || kind == EvaluatedUnit || kind == DamageType || kind == MapObject; }

        /// <summary>The game's class name for a kind (for the log).</summary>
        public static string ClassOf(string kind)
        {
            switch (kind)
            {
                case Unit: return "UnitHealthTrigger";
                case EvaluatedUnit: return "EvaluatedUnitHealthTrigger";
                case DamageType: return "DamageTypeTrigger";
                case MapObject: return "DamageToMapObjectTrigger";
                default: return "?";
            }
        }

        public static Dictionary<string, string> Encode(Fired f)
        {
            return new Dictionary<string, string>
            {
                { "kind", f.Kind ?? "" }, { "fact", f.FactGuid ?? "" }, { "factname", f.FactName ?? "" },
                { "index", f.Index.ToString(CultureInfo.InvariantCulture) }, { "comp", f.ComponentName ?? "" },
                { "owner", f.OwnerId ?? "" }, { "target", f.TargetId ?? "" },
            };
        }

        public static bool Decode(Dictionary<string, string> v, out Fired f)
        {
            f = default(Fired);
            if (v == null) return false;
            string kind, fact, index, s;
            int i;
            if (!v.TryGetValue("kind", out kind) || !KnownKind(kind)) return false;
            if (!v.TryGetValue("fact", out fact) || string.IsNullOrEmpty(fact)) return false;
            if (!v.TryGetValue("index", out index) || !int.TryParse(index, NumberStyles.Integer, CultureInfo.InvariantCulture, out i) || i < 0 || i > 10000) return false;
            f.Kind = kind; f.FactGuid = fact; f.Index = i;
            f.FactName = v.TryGetValue("factname", out s) ? s : "";
            f.ComponentName = v.TryGetValue("comp", out s) ? s : "";
            f.OwnerId = v.TryGetValue("owner", out s) && s.Length > 0 ? s : null;
            f.TargetId = v.TryGetValue("target", out s) && s.Length > 0 ? s : null;
            return true;
        }

        /// <summary>One component of one fact (and owner): the key the once-only log lines use.</summary>
        public static string Key(Fired f) { return f.Kind + "|" + f.FactGuid + "|" + f.Index + "|" + (f.OwnerId ?? ""); }

        /// <summary>A line for the log: "UnitHealthTrigger #2 of AreaFoo (fact guid) [owner x]".</summary>
        public static string Describe(Fired f)
        {
            return ClassOf(f.Kind) + " #" + f.Index + (string.IsNullOrEmpty(f.ComponentName) ? "" : " '" + f.ComponentName + "'") + " of "
                + (string.IsNullOrEmpty(f.FactName) ? "" : f.FactName + " ") + "(" + f.FactGuid + ")" + (f.OwnerId != null ? " on unit " + f.OwnerId : "");
        }

        /// <summary>
        /// Joined copy: whether a local candidate is the host's component. The kind, fact blueprint and index in the fact
        /// must be equal; the component's name too when both have one; the owner when the host named one (a fact on a unit:
        /// the same blueprint can sit on several units).
        /// </summary>
        public static bool Matches(Fired f, string kind, string factGuid, int index, string componentName, string localOwnerHostId)
        {
            if (kind != f.Kind || factGuid != f.FactGuid || index != f.Index) return false;
            if (!string.IsNullOrEmpty(f.ComponentName) && !string.IsNullOrEmpty(componentName) && componentName != f.ComponentName) return false;
            if (f.OwnerId != null && f.OwnerId != localOwnerHostId) return false;
            return true;
        }
    }
}
