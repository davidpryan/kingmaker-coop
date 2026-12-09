using System;
using System.Collections.Generic;
#if !COOP_STUBS
using System.Linq;
using Kingmaker;
using Kingmaker.Controllers.Rest;
using Kingmaker.Controllers.Rest.State;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Parts;
using KingmakerCoop.Net;
using CultureInfo = System.Globalization.CultureInfo;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botrest" part. Test bot only: nothing here runs for players, sends a message or installs a
    // hook. Actions for the camp / rest / time / weather / fatigue / encumbrance scenarios of docs/risks/wiki-systems.md
    // (sections 3, 4, 5, 6, 11); game-free words in src/Botrest.cs. Kept in its own file so other bot parts do not collide.
    //
    //   rest-state                    any copy: "rations N day D hour H weather W meals M weary Y load L" (see Botrest.Line).
    //                                 rations: count of party-inventory items whose blueprint is BlueprintRoot.RestItem (as the game counts); day/hour:
    //                                 Player.GameTime; weather: Player.Weather.CurrentWeather; meals: party buffs whose name looks
    //                                 like a camp meal (Botrest.IsMealBuff) with whole hours left; weary: UnitPartWeariness stacks and
    //                                 fatigue hours per member (as book-state); load: weight of the party inventory in whole pounds,
    //                                 "?" never now. For "expect-same <word>".
    //   camp-role <hunter|cook|builder|special|guard [watch 1-3]> <member> [off]
    //                                 host: puts the member on (or with "off", off) that camp job in CampingState, as a click in
    //                                 the camp screen would. Takes effect for the next camp. A guard needs a watch (default 1).
    //   fatigue-set <member> <hours> [stacks]
    //                                 host: UnitPartWeariness.FatigueHours (and WearinessStacks) of that member, to have a
    //                                 fatigued character to rest; 0 clears. Forward-only story state: test copies only.
    //
    // Game members used (2.1.7b; GUESSED = not yet confirmed by a run or the compiler): Game.Player.Camping (CampingState) with
    // public fields Hunters, Cookers, Builders, Special (ReactiveCollection of UnitReference, used as IList) and GetGuards(int)
    // (List<UnitReference>) as src/Game/GameBridge.BotMap.cs reads them; Player.Inventory.Items (ItemEntity: Blueprint.name, Count);
    // GUESSED: ItemEntity.Weight (float, whole stack; used directly, so a build error names it); Player.Weather.CurrentWeather;
    // Buff: Blueprint.name, IsPermanent, TimeLeft (as src/Game/GameBridge.Buffends.cs); UnitEntityData.Get<UnitPartWeariness>()
    // with WearinessStacks and FatigueHours (read in GameBridge.Botscene.cs; GUESSED here: both are settable).
    public partial class GameBridge
    {
#if !COOP_STUBS
        string BotrestAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "rest-state" && w[0] != "camp-role" && w[0] != "fatigue-set")) return null;
            if (!InGame) return "fail: not in a game";
            try
            {
                if (w[0] == "rest-state") return BotrestState();
                if (session == null || session.Mode != SessionMode.Host) return "fail: " + w[0] + " is for the host";
                return w[0] == "camp-role" ? BotrestRole(w) : BotrestFatigue(w);
            }
            catch (Exception ex) { return "fail: " + w[0] + ": " + ex.Message; }
        }

        string BotrestState()
        {
            Game game = Game.Instance;
            int rations = 0; double load = 0;
            // The game's own count (CampingRationsCalculator.HaveRationsCount, IL 2026-12-08) is the items whose blueprint is
            // BlueprintRoot.RestItem. The name test before it ("ration" in the name) also counted every Restoration potion,
            // scroll and wand, and no item blueprint is named "ration".
            var restItem = game.BlueprintRoot.RestItem;
            foreach (var item in game.Player.Inventory.Items)
            {
                if (item == null || item.Blueprint == null) continue;
                if (restItem != null && item.Blueprint == restItem) rations += item.Count;
                load += item.TotalWeight;   // the whole stack
            }
            var members = new List<string>(); var buffs = new List<string>(); var left = new List<double>();
            var weary = new List<KeyValuePair<string, float>>(); var stacks = new List<int>();
            foreach (UnitEntityData u in game.Player.Party)
            {
                if (u == null) continue;
                foreach (Buff b in u.Buffs)
                {
                    if (b == null || b.Blueprint == null) continue;
                    members.Add(u.CharacterName); buffs.Add(b.Blueprint.name); left.Add(b.IsPermanent ? -1 : b.TimeLeft.TotalHours);
                }
                UnitPartWeariness part = u.Get<UnitPartWeariness>();
                weary.Add(new KeyValuePair<string, float>(u.CharacterName, part != null ? part.FatigueHours : 0f));
                stacks.Add(part != null ? part.WearinessStacks : 0);
            }
            TimeSpan t = game.Player.GameTime;
            string weather = game.Player.Weather != null ? WeatherFollow.Name((int)game.Player.Weather.CurrentWeather) : "?";
            string line = Botrest.Line(rations, (int)Math.Floor(t.TotalDays), t.Hours, weather, Botrest.Meals(members, buffs, left), Scenepick.Weary(weary, stacks), load);
            Log("Bot rest-state: " + line);
            return "ok: " + line;
        }

        string BotrestRole(string[] w)
        {
            string role = w.Length > 1 ? Botrest.Role(w[1]) : null;
            if (role == null || w.Length < 3) return "fail: camp-role <hunter|cook|builder|special|guard [watch 1-3]> <member> [off]";
            int watch = 1, at = 2;
            if (role == "guard" && w.Length > 3 && w[2] == "watch") { if (!int.TryParse(w[3], out watch)) return "fail: watch is 1 to " + CampingState.GuardSlots; at = 4; }
            if (w.Length <= at) return "fail: camp-role needs a member";
            UnitEntityData unit = BotUnit(w[at]);
            if (unit == null) return "fail: no party member '" + w[at] + "'";
            bool off = w.Contains("off");
            CampingState camping = Game.Instance.Player.Camping;
            if (camping == null) return "fail: no camping state";
            UnitReference r = unit;
            System.Collections.IList list;
            if (role == "guard")
            {
                if (watch < 1 || watch > CampingState.GuardSlots) return "fail: watch is 1 to " + CampingState.GuardSlots;
                list = camping.GetGuards(watch - 1);
            }
            else
            {
                string field = role == "hunter" ? "Hunters" : role == "cook" ? "Cookers" : role == "builder" ? "Builders" : "Special";
                var fi = typeof(CampingState).GetField(field, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                list = fi != null ? fi.GetValue(camping) as System.Collections.IList : null;
            }
            if (list == null) return "fail: the game's camping state has no list for '" + role + "' here";
            bool has = list.Contains(r);
            if (off) { if (has) list.Remove(r); }
            else if (!has) list.Add(r);
            return "ok: " + unit.CharacterName + (off ? " no longer " : " is now ") + role + (role == "guard" ? " on watch " + watch : "") + " (applies to the next camp; camp-jobs shows it)";
        }

        string BotrestFatigue(string[] w)
        {
            double hours; int stacks = -1;
            if (w.Length < 3 || !double.TryParse(w[2], System.Globalization.NumberStyles.Float, CultureInfo.InvariantCulture, out hours) || hours < 0 || hours > 1000) return "fail: fatigue-set <member> <hours 0-1000> [stacks]";
            if (w.Length > 3 && !int.TryParse(w[3], out stacks)) return "fail: stacks is a whole number";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            UnitPartWeariness part = unit.Get<UnitPartWeariness>();
            if (part == null) return "skip: " + unit.CharacterName + " has no weariness part (nothing to set)";
            part.AddWearinessHours(part.FatigueHours - (float)hours);   // FatigueHours = FatigueHoursPeriod - m_ExtraWearinessHours (IL), read-only: this leaves it at 'hours' (it was the opposite sign: 12 asked gave 58, PC 2026-12-09)
            if (stacks >= 0) typeof(UnitPartWeariness).GetProperty("WearinessStacks").SetValue(part, stacks, null);   // private setter
            return "ok: " + unit.CharacterName + " fatigue hours " + hours.ToString("0.#", CultureInfo.InvariantCulture) + (stacks >= 0 ? ", stacks " + stacks : "") + " on this copy (a rest should clear it)";
        }
#else
        string BotrestAction(string[] w, Session session) { return null; }
#endif
    }
}
