using System;

namespace KingmakerCoop
{
    /// <summary>
    /// The host's book of client pick-ups for the test bot (issue #190). Free of game types.
    ///
    /// A take is "short" when the host found fewer items in its loot than the client took. Two kinds:
    ///  - refused: the client named the container and the host's copy of it did not hold the items, so the host
    ///    refused them (part "lootwin"). A scenario may ask for exactly that (lootwin-phantom-take); once its
    ///    `lootwin-expect-refused` step has passed, those takes are "asked for" and no fault.
    ///  - any other short take, and a refusal no scenario asked for: a fault (`loot-stats` fails).
    /// `loot-stats reset` and `fresh-counters` start a new book and never fail for what the old one held: a fault is
    /// reported by the scenario it happened in, not by the next one.
    /// </summary>
    public sealed class LootTakeBook
    {
        public int Takes, ItemsAsked, ItemsFound, Short, Refused, AskedFor;

        /// <param name="refusedItems">How many of the asked items the named-container rule refused in this take.</param>
        public void Note(int asked, int found, int refusedItems)
        {
            Takes++; ItemsAsked += asked; ItemsFound += found;
            if (found >= asked) return;
            Short++;
#if COOP_MUT
            if (Mut.On("lootbook_any_refusal")) { if (refusedItems > 0) Refused++; return; }
#endif
            if (refusedItems >= asked - found) Refused++;
        }

        /// <summary>A scenario's check that the host refused takes has passed: the refusals so far were asked for. Returns how many that adds.</summary>
        public int AcceptRefusals()
        {
            int added = Refused - AskedFor;
            AskedFor = Refused;
            return added;
        }

        /// <summary>Short takes no scenario asked for.</summary>
        public int Faults { get { return Short - AskedFor; } }

        public void Reset() { Takes = ItemsAsked = ItemsFound = Short = Refused = AskedFor = 0; }

        public string Line()
        {
            return "takes " + Takes + " (" + ItemsFound + " of " + ItemsAsked + " item(s) found, " + Short + " short"
                + (Short > 0 ? ": " + Refused + " refused by the host's container rule, " + AskedFor + " of them asked for by a scenario, " + Faults + " not asked for" : "") + ")";
        }

        /// <summary>The answer of `loot-stats [reset]`. <paramref name="line"/> is the whole counter line (it ends with Line()).
        /// Only the host fails, only without reset, only for short takes no scenario asked for.</summary>
        public string Answer(string line, bool host, bool reset)
        {
            int faults = host ? Faults : 0;
#if COOP_MUT
            if (Mut.On("lootbook_client_fails")) faults = Faults;
#endif
            string answer;
            if (reset)
                answer = "ok: counters reset" + (faults > 0 ? "; before the reset " + faults + " pick-up(s) had found fewer items than taken without a scenario asking for it (a fault of the steps before, not of this one): " : "; before: ") + line;
            else
                answer = (faults > 0 ? "fail: a client's pick-up found fewer items in the host's loot than it took (" + faults + " take(s), not refusals a scenario asked for); " : "ok: ") + line;
            if (reset) Reset();
            return answer;
        }
    }
}
