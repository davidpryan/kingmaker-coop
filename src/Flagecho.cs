using System.Collections.Generic;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The IncrementFlagValue hook (src/Main.cs, src/Game/GameBridge.Flagecho.cs) belongs to the switch "flagecho".</summary>
        static readonly OwnerPart FlagechoOwners = new OwnerPart(FeatureSwitches.FlagEcho, "src/Flagecho.cs")
            .Patches("FlagIncrementPrefix");
    }

    /// <summary>
    /// Switch "flagecho", joined copy only, free of game types. PC run q886 (2026-12-09, deadline-ladder-ch3 in
    /// VarnholdStockade): a scripted counter flag was counted twice on the joined copy. The area's
    /// EvaluatedUnitCombatTrigger runs "IncrementFlagValue AlarmFlag +1; if AlarmFlag == 1 close the door; if == 2 spawn more
    /// spriggans" [data, areas.jsonl VarnholdStockade]. That trigger fires on every copy whose unit goes into combat
    /// (docs/research/scripted-actions.md), and the joined copy's units go into combat when the host's snapshot says so,
    /// a moment after the host's own flag change has already been copied here. So the host went 0 -> 1 (door), the joined
    /// copy took the host's 1 and then added its own 1 -> 2 and spawned six CR7_SprigganRogueRanged the host never had
    /// (units.oneSided host=0 here=6, for good: nothing pairs them).
    /// IncrementFlagValue.RunAction (2.1.7b IL): unlock the flag if it is locked, then Value = Value + this.Value.GetValue().
    /// The rule: when the host's flag copy RAISES a flag here, the raise is kept for <see cref="WindowSeconds"/> as an echo
    /// still owed by this copy's own trigger; a local increment of that flag that fits inside what is owed is taken as the
    /// same event and not run (the value already is the host's; the rest of the action list then reads the host's value).
    /// An increment that is not owed (this copy's trigger came first, or no copy raised the flag) runs as before, and the
    /// host's next flag copy then finds the value equal. Whatever is not taken runs out after the window. Flags still
    /// converge by the flag copy either way; this only stops one copy's own side effects of a value the host never had.
    /// </summary>
    public sealed class Flagecho
    {
        /// <summary>How long a raise copied from the host waits for this copy's own increment of the same flag.</summary>
        public const double WindowSeconds = 10;

        struct Owed { public int Amount; public double At; }
        readonly Dictionary<string, Owed> _owed = new Dictionary<string, Owed>();

        public int Taken, Ran;

        /// <summary>The host's flag copy set <paramref name="flag"/> from <paramref name="from"/> to <paramref name="to"/> here (a locked flag counts as 0).</summary>
        public void NoteHostCopy(string flag, int from, int to, double now)
        {
            if (string.IsNullOrEmpty(flag)) return;
            Owed o;
            bool had = _owed.TryGetValue(flag, out o) && now - o.At <= WindowSeconds;
            if (to <= from)
            {
                // the host lowered or reset it: nothing older is owed any more
                _owed.Remove(flag);
                return;
            }
            int amount = (had ? o.Amount : 0) + (to - from);
#if COOP_MUT
            if (Mut.On("flagecho_raise_not_added")) amount = to - from;
#endif
            _owed[flag] = new Owed { Amount = amount, At = now };
        }

        /// <summary>
        /// This copy's own IncrementFlagValue of <paramref name="flag"/> by <paramref name="by"/> is about to run: true when it
        /// is the echo of a raise the host's copy already brought (skip it), false when it should run.
        /// </summary>
        public bool TakeLocal(string flag, int by, double now)
        {
            Owed o;
            if (string.IsNullOrEmpty(flag) || by <= 0 || !_owed.TryGetValue(flag, out o)) { Ran++; return false; }
            if (now - o.At > WindowSeconds) { _owed.Remove(flag); Ran++; return false; }
            if (by > o.Amount) { Ran++; return false; }
            o.Amount -= by;
#if COOP_MUT
            if (Mut.On("flagecho_owed_kept")) o.Amount += by;
#endif
            if (o.Amount <= 0) _owed.Remove(flag); else _owed[flag] = o;
            Taken++;
            return true;
        }

        /// <summary>Everything owed is dropped (a save was loaded here: its flags are the host's as a whole).</summary>
        public void Clear() { _owed.Clear(); }

        /// <summary>The log line for a skipped increment.</summary>
        public static string Line(string flagName, int by, int value)
        {
            return "Co-op: flag " + (flagName ?? "?") + " +" + by + " not counted here: the host's copy already brought it (value " + value + "; switch flagecho)";
        }
    }
}
