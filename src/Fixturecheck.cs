using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// The rules behind the test bot's <c>fixture-check ...</c> (any copy) and <c>fixture-preset ...</c> (host): whether a loaded
    /// fixture is the point it claims to be. A fixture made by a recipe (tests/scenarios/build-*.txt) is synthetic, so the
    /// recipe ends with a check of the chapter, the area, the DLC campaign, quests, objectives, flags, kingdom and party, and
    /// the check scenarios (tests/scenarios/check-*.txt) load the fixture with its "# fixture:" header and run the same check on
    /// every copy. Game-free: parsing, number forms and the comparison. The game side reads the facts
    /// (src/Game/GameBridge.BotFixtureEdit.cs) only for the names a line asks about.
    ///
    /// Line: <c>fixture-check &lt;what&gt; &lt;value&gt; [&lt;what&gt; &lt;value&gt; ...]</c>, every pair must hold:
    ///   chapter N        1..9: any part of chapter N (code N1..N9); 11..99: that code exactly
    ///   area PART        the loaded area's blueprint name holds PART (any case); "area =NAME": is NAME (any case)
    ///   dlc NAME         the campaign the game was started as: none, Varnhold, Endless (Player.StartPreset.DlcCampaign)
    ///   kingdom yes|no   a kingdom is founded
    ///   kingdom-day N    N exactly, N+ at least
    ///   party N          that many characters in the party (N exactly, N+ at least)
    ///   companion PART   a party member's blueprint name holds PART
    ///   quest NAME STATE none|started|completed|failed
    ///   objective NAME STATE   none|started|completed|failed (NAME may be Quest/Objective, see Fixtureedit.ResolveObjective)
    ///   flag NAME VALUE  a number, "set" (unlocked, any value) or "unset"
    /// </summary>
    public static class Fixturecheck
    {
        public enum What { Chapter, Area, Dlc, Kingdom, KingdomDay, Party, Companion, Quest, Objective, Flag }

        public class Expect
        {
            public What What;
            public string Name;       // area/companion part, quest/objective/flag name, dlc name
            public string State;      // quest/objective state, flag "set"/"unset", kingdom yes/no
            public int Number;        // chapter, day, party size, flag value
            public bool AtLeast;      // "N+"
            public bool Exact;        // area: the whole name ("area =Name")
            public override string ToString()
            {
                string n = Number.ToString(CultureInfo.InvariantCulture) + (AtLeast ? "+" : "");
                switch (What)
                {
                    case What.Chapter: return "chapter " + n;
                    case What.Area: return "area " + (Exact ? "=" : "") + Name;
                    case What.Dlc: return "dlc " + Name;
                    case What.Kingdom: return "kingdom " + State;
                    case What.KingdomDay: return "kingdom-day " + n;
                    case What.Party: return "party " + n;
                    case What.Companion: return "companion " + Name;
                    case What.Quest: return "quest " + Name + " " + State;
                    case What.Objective: return "objective " + Name + " " + State;
                    default: return "flag " + Name + " " + (State ?? n);
                }
            }
        }

        /// <summary>What one copy has, read by the game side. Null maps mean "not read".</summary>
        public class Facts
        {
            public int Chapter;
            public string Area = "";
            public string Dlc = "None";
            public bool Kingdom;
            public int KingdomDay;
            public List<string> Party = new List<string>();
            /// <summary>Asked name -> state word (none/started/completed/failed), or "?: why" when the name did not resolve.</summary>
            public Dictionary<string, string> Quests = new Dictionary<string, string>();
            public Dictionary<string, string> Objectives = new Dictionary<string, string>();
            /// <summary>Asked name -> value (null when the flag is not unlocked); a missing key means the name did not resolve.</summary>
            public Dictionary<string, int?> Flags = new Dictionary<string, int?>();
            /// <summary>Asked name -> why it could not be read (no such name, several names).</summary>
            public Dictionary<string, string> Unread = new Dictionary<string, string>();
        }

        public static readonly string[] States = { "none", "started", "completed", "failed" };
        public static readonly string[] DlcNames = { "none", "varnhold", "endless" };
        public const string Usage = "fixture-check chapter N | area PART | dlc none|Varnhold|Endless | kingdom yes|no | kingdom-day N[+] | party N[+] | companion PART | quest NAME STATE | objective NAME STATE | flag NAME N|set|unset  (STATE none|started|completed|failed; pairs may repeat)";

        static bool Num(string s, out int n, out bool atLeast)
        {
            atLeast = s != null && s.EndsWith("+", StringComparison.Ordinal);
            string t = atLeast ? s.Substring(0, s.Length - 1) : s;
            return int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out n);
        }

        /// <summary>Reads the words of a "fixture-check" line (w[0] is "fixture-check"). Null with <paramref name="error"/> set.</summary>
        public static List<Expect> Parse(string[] w, out string error)
        {
            error = null;
            if (w == null || w.Length < 3) { error = "usage: " + Usage; return null; }
            var list = new List<Expect>();
            int i = 1;
            while (i < w.Length)
            {
                string k = w[i];
                string v = i + 1 < w.Length ? w[i + 1] : null;
                if (v == null) { error = "'" + k + "' needs a value; usage: " + Usage; return null; }
                int n; bool plus;
                switch (k)
                {
                    case "chapter":
                        if (!Num(v, out n, out plus) || plus || n < 1 || n > 99 || n == 10) { error = "chapter 1..9 (any part) or a code 11..99"; return null; }
                        list.Add(new Expect { What = What.Chapter, Number = n }); i += 2; break;
                    case "area":
                    case "companion":
                    {
                        // "area =Name": the whole name, not a part (the fixture manifest, src/FixtureManifest.cs: "JamandisMansion"
                        // is also a part of "JamandisMansionThroneroom")
                        bool exact = k == "area" && v.Length > 1 && v[0] == '=';
                        string name = exact ? v.Substring(1) : v;
                        if (!Fixtureedit.NameOk(name)) { error = k + " needs a name part (letters, digits, _ - .), or for area =the whole name"; return null; }
                        list.Add(new Expect { What = k == "area" ? What.Area : What.Companion, Name = name, Exact = exact }); i += 2; break;
                    }
                    case "dlc":
                        if (Array.IndexOf(DlcNames, v.ToLowerInvariant()) < 0) { error = "dlc none|Varnhold|Endless"; return null; }
                        list.Add(new Expect { What = What.Dlc, Name = v.ToLowerInvariant() }); i += 2; break;
                    case "kingdom":
                        if (v != "yes" && v != "no") { error = "kingdom yes|no"; return null; }
                        list.Add(new Expect { What = What.Kingdom, State = v }); i += 2; break;
                    case "kingdom-day":
                    case "party":
                        if (!Num(v, out n, out plus) || n > Fixtureedit.MaxDay) { error = k + " N or N+ (at least N)"; return null; }
                        list.Add(new Expect { What = k == "party" ? What.Party : What.KingdomDay, Number = n, AtLeast = plus }); i += 2; break;
                    case "quest":
                    case "objective":
                    {
                        string s = i + 2 < w.Length ? w[i + 2] : null;
                        if (!Fixtureedit.NameOk(v, k == "objective") || s == null || Array.IndexOf(States, s) < 0) { error = k + " NAME none|started|completed|failed"; return null; }
                        list.Add(new Expect { What = k == "quest" ? What.Quest : What.Objective, Name = v, State = s }); i += 3; break;
                    }
                    case "flag":
                    {
                        string s = i + 2 < w.Length ? w[i + 2] : null;
                        if (!Fixtureedit.NameOk(v) || s == null) { error = "flag NAME N|set|unset"; return null; }
                        if (s == "set" || s == "unset") list.Add(new Expect { What = What.Flag, Name = v, State = s });
                        else if (int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n)) list.Add(new Expect { What = What.Flag, Name = v, Number = n });
                        else { error = "flag NAME N|set|unset"; return null; }
                        i += 3; break;
                    }
                    default:
                        error = "unknown check '" + k + "'; usage: " + Usage; return null;
                }
            }
            return list;
        }

        static bool NumberHolds(int have, Expect e) { return e.AtLeast ? have >= e.Number : have == e.Number; }

        /// <summary>True when the chapter code <paramref name="code"/> is what <paramref name="wanted"/> asks: 1..9 any part, else exact.</summary>
        public static bool ChapterHolds(int code, int wanted) { return wanted < 10 ? code / 10 == wanted : code == wanted; }

        /// <summary>
        /// Null when every expectation holds; otherwise one text naming each that does not, with what this copy has.
        /// A name the game could not resolve is a failure (a recipe must name things exactly).
        /// </summary>
        public static string Mismatches(IEnumerable<Expect> expects, Facts f)
        {
            var bad = new List<string>();
            foreach (var e in expects)
            {
                string have = null;
                bool ok;
                string why;
                if (e.Name != null && f.Unread.TryGetValue(e.Name, out why)) { bad.Add(e + " (" + why + ")"); continue; }
                switch (e.What)
                {
                    case What.Chapter: ok = ChapterHolds(f.Chapter, e.Number); have = "chapter " + f.Chapter; break;
                    case What.Area: ok = e.Exact ? string.Equals(f.Area ?? "", e.Name, StringComparison.OrdinalIgnoreCase) : (f.Area ?? "").IndexOf(e.Name, StringComparison.OrdinalIgnoreCase) >= 0; have = "area " + f.Area; break;
                    case What.Dlc: ok = string.Equals(f.Dlc ?? "None", e.Name, StringComparison.OrdinalIgnoreCase); have = "dlc " + f.Dlc; break;
                    case What.Kingdom: ok = f.Kingdom == (e.State == "yes"); have = "kingdom " + (f.Kingdom ? "yes" : "no"); break;
                    case What.KingdomDay: ok = f.Kingdom && NumberHolds(f.KingdomDay, e); have = f.Kingdom ? "kingdom day " + f.KingdomDay : "no kingdom"; break;
                    case What.Party: ok = NumberHolds(f.Party.Count, e); have = "party " + f.Party.Count; break;
                    case What.Companion: ok = f.Party.Any(p => p != null && p.IndexOf(e.Name, StringComparison.OrdinalIgnoreCase) >= 0); have = "party " + string.Join(",", f.Party.ToArray()); break;
                    case What.Quest:
                    case What.Objective:
                    {
                        var map = e.What == What.Quest ? f.Quests : f.Objectives;
                        string s;
                        if (!map.TryGetValue(e.Name, out s)) { ok = false; have = "not read"; break; }
                        ok = s == e.State; have = s; break;
                    }
                    default:
                    {
                        int? v;
                        if (!f.Flags.TryGetValue(e.Name, out v)) { ok = false; have = "not read"; break; }
                        if (e.State == "set") ok = v.HasValue;
                        else if (e.State == "unset") ok = !v.HasValue;
                        else ok = v.HasValue && v.Value == e.Number;
                        have = v.HasValue ? "value " + v.Value.ToString(CultureInfo.InvariantCulture) : "unset";
                        break;
                    }
                }
                if (!ok) bad.Add(e + " (has " + have + ")");
            }
            return bad.Count == 0 ? null : string.Join("; ", bad.ToArray());
        }

        /// <summary>The bot's answer: "ok: fixture holds N checks (chapter 51, area X)" or "fail: ..." naming each mismatch.</summary>
        public static string Answer(List<Expect> expects, Facts f)
        {
            string bad = Mismatches(expects, f);
            string where = "chapter " + f.Chapter + ", area " + f.Area + ", dlc " + f.Dlc;
            return bad == null ? "ok: fixture holds all " + expects.Count + " checks (" + where + ")" : "fail: fixture does not hold: " + bad + " [" + where + "]";
        }

        /// <summary>The kinds of name the game side must read for these expectations.</summary>
        public static IEnumerable<string> NamesOf(IEnumerable<Expect> expects, What what)
        {
            return expects.Where(e => e.What == what && e.Name != null).Select(e => e.Name).Distinct(StringComparer.Ordinal);
        }
    }
}
