using System;
using System.Collections.Generic;
using System.Globalization;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints.Items;
using Kingmaker.Items;
#endif
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "reward" part (issue #538, switch "rewardhost", on by default, joined copy). Rule and reasons in
    // src/Rewardhost.cs. A conversation's reward (ItemGive, ItemGiveToUnit, ItemSwitch, AddPremiumReward, coins) runs on
    // every copy; the joined copy's belongings tick used to report it to the host as a pick-up, and the host took the
    // same again from its loot.
    // - A prefix and a postfix on ActionList.Run() (no parameters; the same method the "autonomy" and "healthtrig" parts
    //   hook, each with its own patch) mark the outermost action list. On a joined copy with the switch on, out of
    //   combat, the party's belongings (GetInventory: inventory counts by blueprint, sell table, gold) are measured when
    //   the outermost list starts and again when it ends; what it added goes to Session.NoteScriptedGain.
    // - A list that throws skips the postfix (Harmony): the scope is opened again on the next frame (Run is synchronous,
    //   so one scope never spans two frames).
    // - In combat nothing is measured (cost: buffs and abilities run action lists every round); a script's reward in a
    //   fight is reported as before.
    // Game members used: ActionList.Run(), Player.IsInCombat, Player.Money, Player.GainMoney(long),
    // Player.Inventory (ItemsCollection.Add(BlueprintItem, int), as Botfill), UnityEngine.Time.frameCount. Nothing run in
    // the game yet.
    //
    // Bot actions (game run checklist, scenario dialog-reward):
    //   reward [gold <n>] [item <name|guid|cheapest|dearest> [n]]   gives the party gold and items inside a scripted
    //       scope, the way a conversation's reward does (this does not run a real ActionList: the hook itself is seen
    //       only in a real conversation); remembers the party's gold and the item's count from before
    //   reward-stats [reset]   the counters; with a reward given before: on the host, fails when the party's gold or the
    //       item's count moved by anything but what was given (the doubling); on a joined copy, when it moved by more
    //       (its own run may come after the host's totals, then it moved by nothing), or when no scripted gain was noted
    public partial class GameBridge
    {
        static int _rewardDepth, _rewardFrame = -1;
        InventoryState _rewardBefore;
        // bot: what "reward" gave and the figures before it
        long _rewardBotGold, _rewardBotGoldBefore;
        string _rewardBotItem;
        int _rewardBotCount, _rewardBotCountBefore;

        static bool RewardOn { get { return FeatureSwitches.On(FeatureSwitches.RewardHost); } }

        /// <summary>Hook, prefix on ActionList.Run().</summary>
        public static void RewardScopeEnter()
        {
            int frame = UnityEngine.Time.frameCount;
            if (_rewardDepth > 0 && frame != _rewardFrame) _rewardDepth = 0;   // a list threw on an earlier frame
            if (_rewardDepth++ > 0) return;
            _rewardFrame = frame;
            GameBridge b = Main.Bridge;
            if (b != null) b.RewardBegin();
        }

        /// <summary>Hook, postfix on ActionList.Run().</summary>
        public static void RewardScopeExit()
        {
            if (_rewardDepth <= 0) return;
            if (--_rewardDepth > 0) return;
            GameBridge b = Main.Bridge;
            if (b != null) b.RewardEnd();
        }

#if !COOP_STUBS
        void RewardBegin()
        {
            _rewardBefore = null;
            if (!RewardOn) return;
            Session s = Session;
            if (s == null || s.Mode != SessionMode.Client || !s.Welcomed) return;
            Game game = Game.Instance;
            if (game == null || game.Player == null || game.Player.IsInCombat) return;
            _rewardBefore = GetInventory();
        }

        void RewardEnd()
        {
            InventoryState before = _rewardBefore;
            _rewardBefore = null;
            if (before == null) return;
            Session s = Session;
            if (s == null) return;
            InventoryState gained = Rewardhost.Gained(before, GetInventory());
            if (gained != null) s.NoteScriptedGain(gained);
        }

        /// <summary>Bot actions of this part; null when the words are not one of them.</summary>
        string RewardBotAction(string[] w, Session session)
        {
            if (w[0] == "reward-stats")
            {
                if (session == null) return "fail: no session";
                if (w.Length > 1 && w[1] == "reset") { session.Rewards.Reset(); _rewardBotItem = null; _rewardBotGold = 0; return "ok: reward counters reset"; }
                string line = session.Rewards.Line() + "; switch " + (RewardOn ? "on" : "off");
                if (_rewardBotItem == null && _rewardBotGold == 0) return "ok: " + line;
                Player player = Game.Instance.Player;
                long goldNow = player.Money;
                int countNow = 0;
                if (_rewardBotItem != null) foreach (ItemEntity item in player.Inventory.Items) if (item != null && item.Blueprint != null && item.Blueprint.AssetGuid == _rewardBotItem) countNow += item.Count;
                long goldMoved = goldNow - _rewardBotGoldBefore;
                int countMoved = countNow - _rewardBotCountBefore;
                string figures = "gold " + _rewardBotGoldBefore + " -> " + goldNow + " (gave " + _rewardBotGold + ")" + (_rewardBotItem != null ? ", item " + _rewardBotItem + " " + _rewardBotCountBefore + " -> " + countNow + " (gave " + _rewardBotCount + ")" : "");
                // Host: exactly what was given. Joined copy: the host's totals may have brought the reward before its own
                // run (then it settles back to the host's figure and moved by nothing), so at most what was given.
                bool client = session.Mode == SessionMode.Client;
                bool same = client
                    ? goldMoved >= 0 && goldMoved <= _rewardBotGold && (_rewardBotItem == null || (countMoved >= 0 && countMoved <= _rewardBotCount))
                    : goldMoved == _rewardBotGold && (_rewardBotItem == null || countMoved == _rewardBotCount);
                if (!same) return "fail: the reward did not count once: " + figures + "; " + line;
                if (client && RewardOn && session.Rewards.Noted == 0) return "fail: no scripted gain was noted here: " + figures + "; " + line;
                return "ok: the reward counted once: " + figures + "; " + line;
            }
            if (w[0] != "reward") return null;
            const string usage = "fail: reward [gold <n>] [item <name|guid|cheapest|dearest> [n]]";
            long gold = 0; BlueprintItem bp = null; int count = 0;
            var inv = CultureInfo.InvariantCulture;
            for (int i = 1; i < w.Length; i++)
            {
                if (w[i] == "gold" && i + 1 < w.Length)
                {
                    if (!long.TryParse(w[++i], NumberStyles.Integer, inv, out gold) || gold < 1 || gold > 100000) return "fail: gold must be 1 to 100000";
                }
                else if (w[i] == "item" && i + 1 < w.Length)
                {
                    string why;
                    bp = BotfillLib.Item(w[++i], out why);
                    if (bp == null) return why;
                    count = 1;
                    int parsed;
                    if (i + 1 < w.Length && int.TryParse(w[i + 1], NumberStyles.Integer, inv, out parsed))
                    {
                        if (parsed < 1 || parsed > 99) return "fail: an item count must be 1 to 99";
                        count = parsed; i++;
                    }
                }
                else return usage;
            }
            if (gold == 0 && bp == null) return usage;
            Player p = Game.Instance.Player;
            _rewardBotGold = gold; _rewardBotGoldBefore = p.Money;
            _rewardBotItem = bp != null ? bp.AssetGuid : null; _rewardBotCount = count; _rewardBotCountBefore = 0;
            if (bp != null) foreach (ItemEntity item in p.Inventory.Items) if (item != null && item.Blueprint == bp) _rewardBotCountBefore += item.Count;
            RewardScopeEnter();
            try
            {
                if (gold > 0) p.GainMoney(gold);
                if (bp != null) p.Inventory.Add(bp, count);
            }
            finally { RewardScopeExit(); }
            return "ok: gave the party " + (gold > 0 ? "gold " + gold : "") + (gold > 0 && bp != null ? " and " : "") + (bp != null ? count + " x " + bp.name : "") + " in a scripted scope (" + (session != null && session.Mode == SessionMode.Client ? "noted here: " + session.Rewards.Noted : "host: its own reward") + ")";
        }
#else
        void RewardBegin() { }
        void RewardEnd() { }
#endif
    }
}
