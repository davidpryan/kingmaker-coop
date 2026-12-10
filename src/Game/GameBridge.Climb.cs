using System;
using System.Collections.Generic;
using System.Reflection;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.ElementsSystem;
using Kingmaker.View.MapObjects;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "climb" bot words (scene scan row 2, switch "listteleport"; the rule is Hostlist.FollowedTypes
    // in src/Hostlist.cs). Bot actions only: no hooks, no messages. Checked in the 2.1.7b IL (nothing here has run in the
    // game): InteractionSkillCheck has public ActionsHolder CheckPassedActions / CheckFailedActions, private
    // BlueprintReference m_TeleportOnSuccess / m_TeleportOnFail (the built-in teleport) and private FakeType
    // m_FakeResult (None 0, FakeSuccess 1, FakeFailure 2), which the private GetEnsureSuccess() turns into the forced
    // result of the roll, so a bot can make the check fail on the host without touching the party's skills.
    //   climb-go [metres]              host: the party a few metres from the nearest skill-check object whose fail
    //                                  list teleports the party (TeleportParty) or that has a built-in fail teleport;
    //                                  one whose fail list the joined copy follows without a save is preferred
    //   climb-fake fail|pass|off       host: that object's forced result (the game's own m_FakeResult)
    //   climb-use <member>             this copy: the member uses the nearest such object (within 40 m) with the game's
    //                                  own UnitInteractWithObject order (a joined copy's use goes to the host)
    //   climb-state                    this copy: the object's tag, whether it is used up, and the fail list's types
    public partial class GameBridge
    {
#if !COOP_STUBS
        static readonly FieldInfo ClimbFakeField = typeof(InteractionSkillCheck).GetField("m_FakeResult", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo ClimbFailTeleportField = typeof(InteractionSkillCheck).GetField("m_TeleportOnFail", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo ClimbPassTeleportField = typeof(InteractionSkillCheck).GetField("m_TeleportOnSuccess", BindingFlags.Instance | BindingFlags.NonPublic);

        static bool ClimbHasRef(FieldInfo f, InteractionSkillCheck c)
        {
            if (f == null) return false;
            object r = f.GetValue(c);
            if (r == null) return false;
            PropertyInfo guid = r.GetType().GetProperty("AssetGuid") ?? r.GetType().GetProperty("Guid");
            object g = guid != null ? guid.GetValue(r, null) : null;
            return g == null || !string.IsNullOrEmpty(g.ToString());
        }

        static string ClimbKind(InteractionSkillCheck c)
        {
            var types = new HashSet<string>();
            if (c.CheckFailedActions != null) HostlistTypes(c.CheckFailedActions.Actions, types, 0);
            bool listTeleport = types.Contains("TeleportParty"), builtIn = ClimbHasRef(ClimbFailTeleportField, c);
            if (!listTeleport && !builtIn) return null;
            return (listTeleport ? "fail list [" + string.Join(",", Hostlist.Clean(types).ToArray()) + "]" : "") + (builtIn ? (listTeleport ? " + " : "") + "built-in fail teleport" : "")
                + (ClimbHasRef(ClimbPassTeleportField, c) ? ", built-in pass teleport" : "");
        }

        /// <summary>True when the object's fail list teleports the party and holds nothing else that needs the host's save
        /// with "listteleport" on (q886: every climb in AbandonedKeepOutdoor also plays the DamageAfterFall cutscene, so
        /// its fail always asks for the save and teleports-followed stays 0).</summary>
        static bool ClimbFollowed(InteractionSkillCheck c)
        {
            var types = new HashSet<string>();
            if (c.CheckFailedActions != null) HostlistTypes(c.CheckFailedActions.Actions, types, 0);
            return types.Contains("TeleportParty") && !Hostlist.NeedsSave(types, true);
        }

        /// <summary>The nearest object with a fail teleport within max; one whose fail list is followed without a save
        /// (<see cref="ClimbFollowed"/>) wins over a nearer one whose list needs the save.</summary>
        static InteractionSkillCheck ClimbNearest(UnityEngine.Vector3 from, float max)
        {
            InteractionSkillCheck best = null;
            float bestDistance = max;
            bool bestFollowed = false;
            foreach (InteractionSkillCheck c in UnityEngine.Object.FindObjectsOfType<InteractionSkillCheck>())
            {
                if (c == null || !c.isActiveAndEnabled || c.MapObject == null || ClimbKind(c) == null) continue;
                float d = UnityEngine.Vector3.Distance(c.transform.position, from);
                bool followed = ClimbFollowed(c);
                if (d > max || (bestFollowed && !followed)) continue;
                if ((followed && !bestFollowed) || d <= bestDistance) { best = c; bestDistance = d; bestFollowed = followed; }
            }
            return best;
        }

        string ClimbBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || !w[0].StartsWith("climb-")) return null;
            if (!InGame) return "fail: not in a game";
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            Game game = Game.Instance;
            UnitEntityData main = game.Player.MainCharacter.Value;
            if (w[0] == "climb-go")
            {
                if (session.Mode == SessionMode.Client) return "fail: only the host moves the party this way";
                float gap = 3f;
                if (w.Length > 1) float.TryParse(w[1], System.Globalization.NumberStyles.Float, invariant, out gap);
                InteractionSkillCheck c = ClimbNearest(main.Position, float.MaxValue);
                if (c == null) return "skip: no skill-check object with a fail teleport in this area";
                UnityEngine.Vector3 at = c.transform.position;
                UnityEngine.Vector3 away = main.Position - at; away.y = 0;
                away = away.sqrMagnitude < 0.01f ? new UnityEngine.Vector3(1, 0, 0) : away.normalized;
                int n = 0;
                foreach (UnitEntityData member in RealControllable(game.Player))
                {
                    UnityEngine.Vector3 side = new UnityEngine.Vector3(-away.z, 0, away.x) * (n - 1) * 1.5f;
                    member.CombatState.PreventAttacksOfOpporunityNextFrame = true;
                    member.Position = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(at + away * gap + side, 1.5f);
                    n++;
                }
                return "ok: party moved " + gap.ToString("0", invariant) + " m from '" + c.MapObject.name + "' " + InteractionTag(c) + " (" + c.Skill + " DC " + c.DC + "; " + ClimbKind(c)
                    + (ClimbFollowed(c) ? "" : "; its fail list needs the host's save even with 'listteleport' (no followed object in this area)") + ")";
            }
            InteractionSkillCheck near = ClimbNearest(main.Position, 40f);
            if (near == null) return "skip: no skill-check object with a fail teleport within 40 m";
            if (w[0] == "climb-fake")
            {
                if (session.Mode == SessionMode.Client) return "fail: only the host's roll counts";
                if (ClimbFakeField == null) return "fail: InteractionSkillCheck.m_FakeResult not found";
                int value = w.Length > 1 && w[1] == "fail" ? 2 : w.Length > 1 && w[1] == "pass" ? 1 : 0;
                ClimbFakeField.SetValue(near, Enum.ToObject(ClimbFakeField.FieldType, value));
                return "ok: '" + near.MapObject.name + "' will " + (value == 2 ? "fail" : value == 1 ? "pass" : "roll") + " on the host";
            }
            if (w[0] == "climb-use")
            {
                UnitEntityData unit = BotUnit(w.Length > 1 ? w[1] : "0");
                if (unit == null) return "fail: no party member '" + (w.Length > 1 ? w[1] : "0") + "' here";
                unit.Commands.Run(new Kingmaker.UnitLogic.Commands.UnitInteractWithObject(near));
                return "ok: " + unit.CharacterName + " ordered to use '" + near.MapObject.name + "' " + InteractionTag(near);
            }
            if (w[0] == "climb-state")
            {
                var data = near.Data as SkillCheckData;
                return "ok: object " + InteractionTag(near) + " used " + (data != null && data.AlreadyUsed ? "yes" : "no") + " passed " + (data != null && data.CheckPassed ? "yes" : "no") + "; " + ClimbKind(near);
            }
            return null;
        }
#else
        string ClimbBotAction(string[] w, Session session) { return null; }
#endif
    }
}
