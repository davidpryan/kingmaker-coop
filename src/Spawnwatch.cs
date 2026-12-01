using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Test bot: where a unit made by `spawn` is on each copy, and which unit blueprints `spawn vendor` should not
    /// take (issue #179). Free of game types.
    ///
    /// What the game does (read from 2.1.7b's code, see NOTES): a unit made by the entity creator is put on a list
    /// and enters the area only when the creator's own tick runs. That tick is part of the normal, dialog, cutscene,
    /// rest, map and kingdom modes, and NOT of the pause mode. So a unit spawned while the game is paused is "made"
    /// but not in the area until the game is unpaused; a lookup among the area's units does not find it.
    /// </summary>
    public static class Spawnwatch
    {
        public const string None = "none";        // nothing spawned on this copy (or the area was left)
        public const string Waiting = "waiting";  // made, on the game's list of units still to enter the area
        public const string Here = "here";        // in the area and in the game
        public const string Hidden = "hidden";    // in the area, switched out of the game (IsInGame false)
        public const string Gone = "gone";        // destroyed, or neither in the area nor waiting to enter

        public static string State(bool made, bool waiting, bool inArea, bool inGame, bool destroyed)
        {
            if (!made) return None;
            if (destroyed) return Gone;
#if COOP_MUT
            if (Mut.On("spawnwatch_waiting_in_area") && waiting) return Waiting;
#endif
            if (waiting && !inArea) return Waiting;
            if (!inArea) return Gone;
            return inGame ? Here : Hidden;
        }

        /// <summary>One sentence for a person: what the state means on this copy.</summary>
        public static string Explain(string state, string unit, bool paused, string mode, bool destroyed)
        {
            switch (state)
            {
                case None: return "nothing was spawned on this copy in this area";
                case Waiting:
                    return unit + " is made but has not entered the area: the game adds new units only on a tick of an unpaused mode"
                        + (paused ? ", and the game is paused (mode " + mode + "); unpause and it enters" : " (mode " + mode + " now); it enters on the next such tick");
                case Here: return unit + " is in the area and in the game";
                case Hidden: return unit + " is in the area but not in the game (the game or one of the unit's own components switched it out: IsInGame is false)";
                case Gone:
                    return unit + (destroyed ? " was destroyed by the game (its own components, its brain, or a clean-up)" : " is neither in the area nor waiting to enter it");
                default: return unit + ": state " + state;
            }
        }

        /// <summary>
        /// Part "enternow" (#235): whether a joined copy should add the units it made for the host to its area itself,
        /// now. Only while paused (an unpaused game adds them on its next tick anyway), never during a loading
        /// screen, and only with the switch on.
        /// </summary>
        public static bool EnterNowDue(int waiting, bool paused, bool loading, bool switchOn)
        {
#if COOP_MUT
            if (Mut.On("spawnwatch_enternow_unpaused")) return waiting > 0 && !loading && switchOn;
#endif
            return waiting > 0 && paused && !loading && switchOn;
        }

        /// <summary>The log line after such an attempt. entered: names now in the area; left: how many still wait.</summary>
        public static string EnterNowLine(IList<string> entered, int left, string mode)
        {
            string who = entered == null || entered.Count == 0 ? "" : string.Join(", ", entered.Take(4).ToArray()) + (entered.Count > 4 ? " and " + (entered.Count - 4) + " more" : "");
            if (who != "" && left == 0) return "the host's " + who + " added to the area while this game is paused (mode " + mode + "); the game itself adds new units only when unpaused";
            if (who != "") return "the host's " + who + " added to the area while this game is paused (mode " + mode + "); " + left + " other unit(s) made for the host still wait and enter when unpaused";
            return left + " unit(s) made for the host could not be added while this game is paused (mode " + mode + "); they enter when it is unpaused";
        }

        static bool Present(string state) { return state == Here || state == Waiting; }
        static bool Missing(string state) { return state == Gone || state == Hidden; }

        /// <summary>
        /// The answer of the bot's `spawn-check`: this copy's state and what the other copies last reported.
        /// "fail" when the unit is missing on a copy (naming whether that is one copy only), or when one copy has it in
        /// the area while another still waits; "skip" when every copy waits (paused); "ok" when all have it.
        /// The answer always holds "state &lt;word&gt;" (for expect-same state).
        /// </summary>
        public static string Check(string me, string own, string ownWhy, IEnumerable<KeyValuePair<string, string>> others)
        {
            var all = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(me, own) };
            if (others != null) all.AddRange(others.Where(kv => kv.Value != null && kv.Value != ""));
            string list = string.Join(", ", all.Select(kv => kv.Value + " on " + kv.Key).ToArray());
            string tail = "; " + ownWhy + (all.Count == 1 ? "; no report from another copy yet" : "");
            string head = "state " + own + ": ";
            if (own == None && all.Count == 1) return "fail: " + head + ownWhy;
            bool anyMissing = all.Any(kv => Missing(kv.Value) || kv.Value == None), anyPresent = all.Any(kv => Present(kv.Value));
#if COOP_MUT
            if (!Mut.On("spawnwatch_onecopy_ok"))
#endif
            if (anyMissing && anyPresent) return "fail: " + head + "the spawned unit is on one copy only (" + list + ")" + tail;
            if (anyMissing) return "fail: " + head + "the spawned unit is gone on every copy (" + list + ")" + tail;
            bool anyWaiting = all.Any(kv => kv.Value == Waiting), anyHere = all.Any(kv => kv.Value == Here);
            if (anyWaiting && anyHere) return "fail: " + head + "the spawned unit entered the area on one copy and still waits on another (" + list + "): a pause reached the waiting copy before its game had added the unit (the copies may both be paused now)" + tail;
            if (anyWaiting) return "skip: " + head + "the spawned unit has not entered the area on any copy (" + list + ")" + tail;
            return "ok: " + head + list;
        }

        /// <summary>The line a copy logs when its spawned unit changes state; null when nothing is worth a line.</summary>
        public static string Change(string before, string now, string unit, string why, float secondsSinceMade)
        {
            if (before == now || now == None) return null;
            string age = secondsSinceMade.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s after it was made";
            if (Missing(now)) return "the spawned unit " + unit + " disappeared on this copy " + age + " (was " + (before == "" ? "new" : before) + ", now " + now + "): " + why;
            if (now == Here && before == Waiting) return "the spawned unit " + unit + " entered the area " + age;
            if (now == Here && Missing(before)) return "the spawned unit " + unit + " is back in the game " + age;
            return null;
        }

        // ---------------------------------------------------------------- which blueprint `spawn vendor` takes

        // Component types (by class name) that can take a unit out of the game or tie it to a place in the story.
        // Each name is a type of 2.1.7b; whether a given blueprint carries one is only known in the game.
        static readonly string[] Risky =
        {
            "DualCompanionComponent", "LockedCompanionComponent", "CompanionImmortality", "AddPet", "AddAmbushBehaviour",
            "DropLootAndDestroyOnDeactivate", "BuffOnEntityCreated", "Fake_TraderImmortality", "FakeTraderAcidFlask",
            "LifeGuard", "Fake_SecondTroll", "Fake_TrollDeath", "SummonedUnitBuff",
        };
        static readonly string[] RiskyBrain = { "BlueprintAiRunAway" };
        static readonly string[] Plain = { "AddVendorItems", "AddSharedVendor", "ChangeVendorPrices" };

        /// <summary>Why a unit blueprint is a poor choice for a test unit that must stay; null when nothing speaks against it.</summary>
        public static string Unsuitable(IEnumerable<string> components, IEnumerable<string> brainActions, bool hasBody)
        {
            if (!hasBody) return "it has no model to show";
            string c = (components ?? new string[0]).FirstOrDefault(n => Risky.Contains(n));
            if (c != null) return "it carries " + c + " (can remove, hide or replace the unit)";
            string a = (brainActions ?? new string[0]).FirstOrDefault(n => RiskyBrain.Contains(n));
            if (a != null) return "its brain has " + a + " (the unit runs to an exit and is destroyed)";
            return null;
        }

        /// <summary>Lower is plainer: how many components the blueprint (and its facts) carries beyond the vendor ones.</summary>
        public static int Extras(IEnumerable<string> components)
        {
            return (components ?? new string[0]).Count(n => !Plain.Contains(n));
        }

        /// <summary>Order for `spawn vendor`: suitable before unsuitable, fewer extra components first, then name, then guid.</summary>
        public static int Compare(bool suitableA, int extrasA, string nameA, string guidA, bool suitableB, int extrasB, string nameB, string guidB)
        {
            if (suitableA != suitableB) return suitableA ? -1 : 1;
            if (extrasA != extrasB) return extrasA.CompareTo(extrasB);
            int c = string.CompareOrdinal(nameA, nameB);
            return c != 0 ? c : string.CompareOrdinal(guidA, guidB);
        }
    }
}
