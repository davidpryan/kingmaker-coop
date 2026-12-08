using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop.Net;
using UnityEngine;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Class.LevelUp;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: issue #312, switch "mercask" (opt-in, both copies). A joined player makes a mercenary of their
    // own: the hire's character window opens on that player's copy, its finished plan goes to the host as a request,
    // and the host makes the unit, pays, hands it over and sends its save. The rules are in src/Mercask.cs. Hooks: the
    // hire (Player.CreateCustomCompanion, the players part: OnCreateCustomCompanion asks MercOnHire first) and the
    // window's "done" (CharacterBuildController.Commit, MercCommitPrefix). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        readonly Mercask.HireBook _mercBook = new Mercask.HireBook();   // host: hires booked for joined players
        readonly Mercask.ClientSide _mercClient = new Mercask.ClientSide();   // joined copy: turn, window, request
        int _mercAskFrom = -1;        // host: the joined player whose conversation answer is being run now (dialog.ask)
        int _mercLastChooser = -1;    // host: who chose the last conversation answer (-1: the host, or none)
        bool _mercBusy;

        bool MercOn { get { return FeatureSwitches.On(FeatureSwitches.MercAsk); } }

        /// <summary>Host, from OnDialogAnswer: the answer about to run was chosen by _mercAskFrom (-1: here).</summary>
        void MercNoteAnswer() { _mercLastChooser = _mercAskFrom; }

        /// <summary>A load replaced this copy's game, or the session ended: nothing open, booked or out any more.</summary>
        void MercReset(bool sessionEnded)
        {
            _mercClient.Reset();
            _mercLastChooser = -1;
            if (sessionEnded) _mercBook.Clear();
        }

        bool MercMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic == "merc.turn")
            {
                if (Session.Mode == SessionMode.Client && _mercClient.OnTurn(v, Session.LocalId, Time.realtimeSinceStartup))
                    Log("Mercenary: the host gave this copy the hire (" + (Value(v, Mercask.FreeField) == "1" ? "free" : "paid by the host") + "); the character window opens here");
                return true;
            }
            if (topic == "merc.answer")
            {
                if (Session.Mode != SessionMode.Client || !Partyask.ForMe(v, Session.LocalId)) return true;
                string line = _mercClient.OnAnswer(v);
                if (line.Length > 0) { Log("Mercenary: " + line); LocalRefuseShow("mercenary", line, LocalRefusals.DefaultSeconds, false); }
                return true;
            }
            if (topic == "merc.ask")
            {
                if (Session.Mode == SessionMode.Host) MercAsked(v, fromPlayer);
                return true;
            }
            return false;
        }

        void MercAnswer(int player, Dictionary<string, string> ask, string why, string unitId)
        {
            var a = Mercask.MakeAnswer(ask, why, unitId);
            a[Partyask.ForField] = player.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Session.SendGameTo(player, "merc.answer", a);
        }

        /// <summary>The joined player's id for a bot name ("any": the first joined player), or -1.</summary>
        int MercPlayerByName(string name)
        {
            foreach (PlayerInfo p in Session.Players)
                if (p.Id != Session.HostId && (name == "any" || string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))) return p.Id;
            return -1;
        }

        bool MercPresent(int id)
        {
            foreach (PlayerInfo p in Session.Players) if (p.Id == id) return true;
            return false;
        }

#if !COOP_STUBS
        /// <summary>
        /// From OnCreateCustomCompanion (prefix on Player.CreateCustomCompanion). Returns null when "mercask" has nothing
        /// to say (the old rule applies), else whether the game may go on here. Host: a hire whose answer a joined player
        /// chose is booked for that player and not opened here. Joined copy: the window opens when the host gave the turn.
        /// </summary>
        bool? MercOnHire(Action successCallback, int? xp, bool importable)
        {
            if (!MercOn || ApplyingRemote || !Mirroring) return null;
            if (Session.Mode == SessionMode.Host)
            {
                int who = Mercask.Chooser(_mercLastChooser, DlgspeakerOn && _dlgspeaker.Open ? _dlgspeaker.Speaker : -1, Session.HostId, MercPresent);   // D6: the conversation's speaker
                if (who == Session.HostId) return null;
                bool free = MercFree(successCallback);
                _mercBook.Book(who, Time.realtimeSinceStartup, free, successCallback, xp, importable);
                Session.SendGame("merc.turn", Mercask.MakeTurn(who, free));
                string line = Mercask.HostTurnLine(Session.PlayerName(who));
                Log("Mercenary: " + line);
                LocalRefuseShow("mercenary", line, LocalRefusals.DefaultSeconds, false);
                return false;
            }
            if (Session.Mode == SessionMode.Client && IsWelcomedClient)
            {
                if (_mercClient.MayOpen(Time.realtimeSinceStartup)) { Log("Mercenary: the character window opens here; its choices go to the host when it is done"); return true; }
                Log("Mercenary: " + Mercask.ClientNotYoursLine());
                LocalRefuseShow("mercenary", Mercask.ClientNotYoursLine());
                return false;
            }
            return null;
        }

        /// <summary>Whether the hire's game action is ForFree: the success callback's closure holds the action (found by type, not by field name).</summary>
        static bool MercFree(Action callback)
        {
            object target = callback != null ? callback.Target : null;
            if (target == null) return false;
            foreach (System.Reflection.FieldInfo f in target.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            {
                var action = f.GetValue(target) as Kingmaker.Designers.EventConditionActionSystem.Actions.CreateCustomCompanion;
                if (action != null) return action.ForFree;
            }
            return false;
        }

        static readonly System.Reflection.MethodInfo MercHideAnswer = HookcheckTry(() => typeof(Kingmaker.UI.LevelUp.CharacterBuildController).GetMethod("OnHideDialogAnswer",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic));   // the window's own "close without finishing": null-safe (hookcheck)
        static readonly System.Reflection.MethodInfo MercAddAction = HookcheckTry(() => typeof(LevelUpController).GetMethod("AddAction",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic));   // AddAction(ILevelUpAction action, bool ignoreOrder): null-safe (hookcheck)
        static readonly System.Reflection.MethodInfo MercEnsure = ImportableCompanionType == null ? null
            : HookcheckTry(() => typeof(UnitEntityData).GetMethod("Ensure", Type.EmptyTypes).MakeGenericMethod(ImportableCompanionType));   // null-safe (hookcheck)

        /// <summary>
        /// Hook, prefix on CharacterBuildController.Commit() (the window's "done"). On a joined copy with the hire's window
        /// open: the plan, look and birthday go to the host, and the window closes the way the game's own "close" does
        /// (OnHideDialogAnswer(Yes)), so nothing is made or paid here and no follow-up level-up window opens (the window's
        /// Commit would open one for the unit, whose experience is past level 1). False skips Commit.
        /// </summary>
        public bool BeforeCharBuildCommit(Kingmaker.UI.LevelUp.CharacterBuildController window)
        {
            if (!MercOn || ApplyingRemote || !IsWelcomedClient || window == null) return true;
            LevelUpController lc = window.LevelUpController;
            if (lc == null || lc.State == null || lc.State.Mode != LevelUpState.CharBuildMode.CharGen || lc.Unit == null || !UnitHelper.IsCustomCompanion(lc.Unit)) return true;
            if (!_mercClient.TakeCommit(Time.realtimeSinceStartup)) return true;   // not the hire's window this copy opened: the old rules
            if (MercHideAnswer == null) { Log("Mercenary: the window's close method was not found in this game version; left to the game (the state check settles it)"); return true; }
            Kingmaker.UnitLogic.LevelPlanData plan = lc.GetPlan();
            string json = SerializePlan(plan);
            if (json == null) return true;
            string name = "";
            foreach (Kingmaker.UnitLogic.Class.LevelUp.Actions.ILevelUpAction a in plan.Actions)
            {
                var n = a as Kingmaker.UnitLogic.Class.LevelUp.Actions.SelectName;
                if (n != null) name = n.Name ?? "";
            }
            string doll = lc.Doll != null ? MercWrite(lc.Doll.CreateData(), typeof(DollData)) : null;
            var v = new Dictionary<string, string>
            {
                { Mercask.NameField, name }, { Mercask.PlanField, json }, { "level", plan.Level.ToString() },
                { Mercask.DayField, lc.BirthDay.ToString() }, { Mercask.MonthField, lc.BirthMonth.ToString() },
            };
            if (doll != null) v[Mercask.DollField] = doll;
            MercHideAnswer.Invoke(window, new object[] { Kingmaker.UI.DialogMessageBoxBase.BoxButton.Yes });
            _mercClient.Sent(name);
            SendRequest("merc.ask", Mercask.RequestKey, Mercask.WhatLine(name), Mercask.AnswerSeconds, v);
            Log("Mercenary " + name + ": " + plan.Actions.Length + " choice(s), " + json.Length + " bytes of plan" + (doll != null ? ", " + doll.Length + " of look" : ", no look") + "; asking the host to make it");
            LocalRefuseShow("mercenary", Hostask.AskedLine(Mercask.WhatLine(name)), LocalRefusals.DefaultSeconds, false);
            return false;
        }

        /// <summary>Host: a joined player's finished mercenary. Checked, made the way Player.CreateImportedCompanion makes a unit, paid, handed over.</summary>
        void MercAsked(Dictionary<string, string> v, int fromPlayer)
        {
            string name = Value(v, Mercask.NameField);
            float now = Time.realtimeSinceStartup;
            Mercask.Hire hire = _mercBook.Waiting(fromPlayer, now);
            Kingmaker.UnitLogic.LevelPlanData plan = InGame ? DeserializePlan(Value(v, Mercask.PlanField)) : null;
            var f = new Mercask.Facts { InGame = InGame, HireWaiting = hire != null, Busy = _mercBusy, Name = name, PlanRead = plan != null };
            if (InGame)
            {
                Player player = Game.Instance.Player;
                var window = Game.Instance.UI.CharacterBuildController;
                f.InCombat = player.IsInCombat;
                f.HostWindowOpen = window != null && window.IsShow;
                f.Money = player.Money; f.Cost = player.GetCustomCompanionCost();
                f.Free = hire != null && hire.Free;
                if (plan != null) { f.PlanLevel = plan.Level; f.PlanActions = plan.Actions.Length; }
            }
            string why = Mercask.Decide(f);
            string unitId = null;
            if (why == null)
            {
                _mercBusy = true;
                try { why = MercMake(hire, plan, Value(v, Mercask.DollField), Value(v, Mercask.DayField), Value(v, Mercask.MonthField), fromPlayer, out unitId); }
                catch (Exception ex) { why = "the game failed to make it on the host (" + ex.GetType().Name + ")"; Log("Mercenary " + name + " for " + Session.PlayerName(fromPlayer) + " failed: " + ex); }
                finally { _mercBusy = false; }
            }
            Log("Mercenary " + name + " from " + Session.PlayerName(fromPlayer) + ": " + (why == null ? "made, " + unitId : "refused, " + why));
            MercAnswer(fromPlayer, v, why, unitId);
            if (why != null) return;
            _mercBook.Done(fromPlayer);
            string line = Mercask.HostMadeLine(name, Session.PlayerName(fromPlayer));
            LocalRefuseShow("mercenary", line, LocalRefusals.DefaultSeconds, false);
            Session.RequestHandoff(line);   // every copy gets the new character with the host's save
        }

        /// <summary>
        /// Host: makes the unit. As Player.CreateCustomCompanion (vacuum unit, CanRemoveFromParty, experience, importable
        /// part, DropLevelPlans), then as Player.CreateImportedCompanion (LevelUpController in CharGen mode, here without
        /// the static instance, the plan's actions, Commit). Every action is tried on the preview first; when the game does
        /// not take all of them the controller is cancelled and nothing is added anywhere (the vacuum unit is left alone,
        /// as when a player closes the game's window). The look is set on the unit before Commit, whose SetupNewCharacher
        /// then builds the view with it; the hire's success callback (gold, OnCreate) runs after, as the game's window does.
        /// </summary>
        string MercMake(Mercask.Hire hire, Kingmaker.UnitLogic.LevelPlanData plan, string dollJson, string day, string month, int fromPlayer, out string unitId)
        {
            unitId = null;
            if (MercAddAction == null) return "the host's mod cannot replay character choices in this game version";
            Player player = Game.Instance.Player;
            int xp = hire.Xp ?? BlueprintRoot.Instance.Progression.XPTable.GetBonus(player.MainCharacter.Value.Descriptor.Progression.CharacterLevel);
            UnitEntityData unit = Game.Instance.CreateUnitVacuum(BlueprintRoot.Instance.CustomCompanion, null);
            unit.Descriptor.State.CanRemoveFromParty = true;
            unit.Descriptor.Progression.AdvanceExperienceTo(xp, false);
            if (hire.Importable && MercEnsure != null) MercEnsure.Invoke(unit, null);
            unit.Descriptor.Progression.DropLevelPlans();
            var doll = string.IsNullOrEmpty(dollJson) ? null : MercRead(dollJson, typeof(DollData)) as DollData;

            ApplyingRemote = true;
            try
            {
                LevelUpController lc = LevelUpController.StartWithoutAssigningStaticInstance(unit.Descriptor, false, null, null, LevelUpState.CharBuildMode.CharGen);
                int taken = 0;
                using (lc.ApplyingPlanScope())
                    foreach (Kingmaker.UnitLogic.Class.LevelUp.Actions.ILevelUpAction action in plan.Actions)
                        if (action != null && (bool)MercAddAction.Invoke(lc, new object[] { action, true })) taken++;
                string why = Mercask.Check(taken, plan.Actions.Length, lc.Preview != null ? lc.Preview.Progression.CharacterLevel : 0);
                if (why != null) { lc.Cancel(); return why; }
                int d, m;
                if (int.TryParse(day, out d)) lc.BirthDay = d;
                if (int.TryParse(month, out m)) lc.BirthMonth = m;
                if (doll != null)
                {
                    lc.Doll = null;   // SetupNewCharacher would set the look from the controller's own (default) DollState
                    unit.Descriptor.Doll = doll;
                    unit.Descriptor.LeftHandedOverride = doll.LeftHanded;
                }
                lc.Commit();   // ApplyLevelup on the unit, then SetupNewCharacher: gear, birthday, the reserve (RemoteCompanions)
            }
            finally { ApplyingRemote = false; }
            if (unit.Descriptor.Progression.CharacterLevel != 1) return "the game did not make a level 1 character on the host";

            Action callback = hire.Callback as Action;
            if (callback != null) callback();   // the hire's own: SpendMoney(cost) unless ForFree, then its OnCreate actions
            else if (!hire.Free) player.SpendMoney(player.GetCustomCompanionCost());
            unitId = HostId(unit);
            Session.Assign(unitId, fromPlayer);
            return null;
        }

        string MercWrite(object value, Type type)
        {
            try
            {
                var serializer = Newtonsoft.Json.JsonSerializer.Create(Kingmaker.EntitySystem.Persistence.JsonUtility.DefaultJsonSettings.DefaultSettings);
                using (var writer = new StringWriter(System.Globalization.CultureInfo.InvariantCulture)) { serializer.Serialize(writer, value, type); return writer.ToString(); }
            }
            catch (Exception ex) { Log("Mercenary: could not write the look: " + ex.Message); return null; }
        }

        object MercRead(string json, Type type)
        {
            try
            {
                var serializer = Newtonsoft.Json.JsonSerializer.Create(Kingmaker.EntitySystem.Persistence.JsonUtility.DefaultJsonSettings.DefaultSettings);
                return serializer.Deserialize(new Newtonsoft.Json.JsonTextReader(new StringReader(json)), type);
            }
            catch (Exception ex) { Log("Mercenary: could not read the look: " + ex.Message); return null; }
        }

        /// <summary>
        /// Bot actions (#312): "merc-turn &lt;player|any&gt; [free]" (host: book a hire for a joined player, as a conversation
        /// answer of theirs would; there is no game callback then, so the host pays the cost itself unless free),
        /// "merc-fill [name]" (joined copy: fills the open character window with fixed simple choices: first race, male,
        /// first portrait and voice, true neutral, fighter or the first class, the class's default build, then presses
        /// the window's done), "merc-state" (both: the hire, window and request on this copy).
        /// </summary>
        string BotMercAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "merc-turn" && w[0] != "merc-fill" && w[0] != "merc-state")) return null;
            if (w[0] == "merc-state")
                return "ok: mercask " + (MercOn ? "on" : "off") + ", hires booked " + _mercBook.Count + ", window open " + _mercClient.WindowOpen + ", asked " + _mercClient.Asked + (_mercClient.Asked ? " (" + _mercClient.AskedName + ")" : "");
            if (!MercOn) return "skip: the switch mercask is off here";
            if (w[0] == "merc-turn")
            {
                if (session == null || session.Mode != SessionMode.Host) return "fail: merc-turn is for the host";
                bool free;
                string who0 = Mercask.TurnName(w, out free);   // run A: the name may have spaces
                int who = MercPlayerByName(who0);
                if (who < 0) return "fail: no joined player '" + who0 + "'";
                _mercBook.Book(who, Time.realtimeSinceStartup, free, null, null, false);
                Session.SendGame("merc.turn", Mercask.MakeTurn(who, free));
                Log("Bot: merc-turn: hire booked for " + Session.PlayerName(who) + (free ? " (free)" : ""));
                return "ok: hire booked for " + Session.PlayerName(who) + (free ? " (free)" : " (paid by the host: " + Game.Instance.Player.GetCustomCompanionCost() + " of " + Game.Instance.Player.Money + ")");
            }
            // merc-fill
            var window = Game.Instance.UI.CharacterBuildController;
            LevelUpController lc = window != null && window.IsShow ? window.LevelUpController : null;
            if (lc == null || lc.State == null || lc.State.Mode != LevelUpState.CharBuildMode.CharGen) return "skip: no character-creation window is open here";
            string name = w.Length > 1 ? string.Join(" ", w, 1, w.Length - 1) : "Botmerc";
            var progression = BlueprintRoot.Instance.Progression;
            var chargen = BlueprintRoot.Instance.CharGen;
            var steps = new List<string>();
            if (progression.CharacterRaces.Length > 0) steps.Add("race " + lc.SelectRace(progression.CharacterRaces[0]));
            steps.Add("gender " + lc.SelectGender(Gender.Male));
            if (chargen.Portraits.Length > 0) steps.Add("portrait " + lc.SelectPortrait(chargen.Portraits[0]));
            if (chargen.MaleVoices.Length > 0) steps.Add("voice " + lc.SelectVoice(chargen.MaleVoices[0]));
            steps.Add("name " + lc.SelectName(name));
            steps.Add("alignment " + lc.SelectAlignment(Kingmaker.Enums.Alignment.TrueNeutral));
            Kingmaker.Blueprints.Classes.BlueprintCharacterClass cls = null;   // a loop, not a lambda: no game type in GameBridge's lambdas (tools/coretypes)
            foreach (Kingmaker.Blueprints.Classes.BlueprintCharacterClass c in progression.CharacterClasses)
                if (c != null && (cls == null || c.name == "FighterClass")) { cls = c; if (c.name == "FighterClass") break; }
            if (cls != null) steps.Add("class " + cls.name + " " + lc.SelectClass(cls, true));
            steps.Add("default build " + lc.SelectDefaultClassBuild());
            int actions = lc.LevelUpActions.Count;
            window.Commit();   // the window's own done: the mercask hook sends it (or the game makes it here when the hook does not take it)
            return "ok: window filled (" + string.Join(", ", steps.ToArray()) + "; " + actions + " choice(s)) and done pressed; asked " + _mercClient.Asked;
        }
#else
        bool? MercOnHire(Action successCallback, int? xp, bool importable) { return null; }
        void MercAsked(Dictionary<string, string> v, int fromPlayer) { }
        string BotMercAction(string[] w, Session session) { return null; }
#endif
    }
}
