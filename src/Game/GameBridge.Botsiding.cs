using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botsiding" part (docs/risks/COVERAGE.md item 6, "Siding choice in Chase my Shadow is
    // unread"). Test bot only, READ-ONLY. Written 2026-12-08 in a cloud container; NEVER RUN IN THE GAME.
    //
    //   siding-state [part|part]   THIS copy: one line of single words for `expect-same`:
    //        "ok: flags <name=v,...> party <Name:faction:hostile,...> hostile <n> enneo <n>"
    //        - flags: unlocked story flags holding Side (so PlayerChoseJaethalSide, PlayerChoseEnneoSide, SidedWith*),
    //          JaethalQ3 or Enneo (or the parts given); sorted. These two PlayerChose*Side flags are in the game's
    //          blueprint list; WHICH conversation sets them is not read (the quest page is a stub), so a run must
    //          show it.
    //        `siding-state needchoice` answers "skip: PlayerChoseJaethalSide and PlayerChoseEnneoSide are both none" at once when
    //          neither flag is unlocked (the save is from before the choice), else "ok: choice <flag=v,...>"; a scenario uses it
    //          as its first step so a save without the choice ends the scenario in a second, not after its waits.
    //        - party: each party character's faction blueprint name and whether the game counts it hostile to the
    //          player (UnitEntityData.IsPlayersEnemy), so a member who turned on the party shows up;
    //          enneo: living units in this area whose character or blueprint name holds "Enneo".
    //
    // Game members used (all already used elsewhere in the mod): Player.UnlockableFlags.UnlockedFlags, Player.Party,
    // UnitEntityData.Descriptor.Faction (BlueprintFaction.name), IsPlayersEnemy, IsInGame, Descriptor.State.IsDead,
    // Blueprint.name, CharacterName, Game.State.Units. GUESSED: the flag names listed (from the blueprint name list,
    // not from reading the dialogue that sets them).
    public partial class GameBridge
    {
#if !COOP_STUBS
        string BotSidingAction(string[] w)
        {
            if (w.Length == 0 || w[0] != "siding-state") return null;
            try
            {
                var inv = CultureInfo.InvariantCulture;
                if (w.Length > 1 && w[1] == "needchoice")
                {
                    var chosen = new List<string>();
                    foreach (var kv in Game.Instance.Player.UnlockableFlags.UnlockedFlags)
                        if (kv.Key != null && (kv.Key.name == "PlayerChoseJaethalSide" || kv.Key.name == "PlayerChoseEnneoSide")) chosen.Add(kv.Key.name + "=" + kv.Value.ToString(inv));
                    if (chosen.Count == 0) return "skip: PlayerChoseJaethalSide and PlayerChoseEnneoSide are both none (this save is from before the choice)";
                    chosen.Sort(StringComparer.Ordinal);
                    return "ok: choice " + string.Join(",", chosen.ToArray());
                }
                string[] parts = w.Length > 1 ? string.Join(" ", w.Skip(1).ToArray()).Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray()
                                              : new[] { "Side", "JaethalQ3", "Enneo" };
                var flags = new List<string>();
                foreach (var kv in Game.Instance.Player.UnlockableFlags.UnlockedFlags)
                {
                    if (kv.Key == null) continue;
                    bool hit = false;
                    foreach (string p in parts) if (kv.Key.name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) hit = true;
                    if (hit) flags.Add(kv.Key.name.Replace(' ', '_') + "=" + kv.Value.ToString(inv));
                }
                flags.Sort(StringComparer.Ordinal);
                var party = new List<string>();
                int hostile = 0;
                foreach (UnitEntityData u in Game.Instance.Player.Party)
                {
                    if (u == null) continue;
                    bool h = u.IsPlayersEnemy;
                    if (h) hostile++;
                    party.Add(u.CharacterName.Replace(' ', '_') + ":" + (u.Descriptor.Faction != null ? u.Descriptor.Faction.name : "none") + ":" + (h ? "hostile" : "ok"));
                }
                party.Sort(StringComparer.Ordinal);
                int enneo = 0;
                foreach (UnitEntityData u in Game.Instance.State.Units)
                {
                    if (u == null || !u.IsInGame || u.Descriptor.State.IsDead) continue;
                    if ((u.Blueprint != null && u.Blueprint.name.IndexOf("Enneo", StringComparison.OrdinalIgnoreCase) >= 0)
                        || (u.CharacterName != null && u.CharacterName.IndexOf("Enneo", StringComparison.OrdinalIgnoreCase) >= 0)) enneo++;
                }
                return "ok: flags " + (flags.Count == 0 ? "none" : string.Join(",", flags.Take(40).ToArray())) + " party " + (party.Count == 0 ? "none" : string.Join(",", party.ToArray()))
                    + " hostile " + hostile + " enneo " + enneo;
            }
            catch (Exception ex)
            {
                Log("Co-op: test bot: siding-state threw " + ex);
                return "fail: siding-state threw " + ex.GetType().Name + ": " + ex.Message;
            }
        }
#else
        string BotSidingAction(string[] w) { return null; }
#endif
    }
}
