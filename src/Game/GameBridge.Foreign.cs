using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    // Part of GameBridge: the "foreign" part (issue #44). Other Unity Mod Manager mods patch game methods too. When
    // one patches a method the co-op mod hooks, its prefix can skip the game's method while co-op's patches still
    // run, and its transpiler changes the method without the game build check seeing it. Harmony knows every owner
    // of every patch, so "Check before playing" lists them. Report only: nothing is patched, unpatched or blocked
    // (the test bot's "foreign-fake" aside, which adds and removes one do-nothing patch on a test copy).
    // The rules and the wording are game-free (ForeignRules in src/Hookcheck.cs); the Harmony calls are in Main.cs.
    public partial class GameBridge
    {
        /// <summary>
        /// From Main: for one hooked original, the patches Harmony has on it as { kind, owner } pairs
        /// (kind "prefix", "postfix" or "transpiler"), every owner included. Null when it cannot be asked.
        /// </summary>
        public static Func<System.Reflection.MethodBase, List<string[]>> ForeignPatchInfo;
        /// <summary>From Main: this mod's own Harmony id.</summary>
        public static string ForeignOwnId = "";
        /// <summary>From Main (test bot): add (true) or remove (false) a do-nothing postfix under ForeignRules.FakeOwner on this original.</summary>
        public static Func<System.Reflection.MethodBase, bool, string> ForeignFake;

        sealed class ForeignSite { public System.Reflection.MethodBase Original; public string Label; public bool Core; }
        static readonly List<ForeignSite> _foreignSites = new List<ForeignSite>();
        string _foreignLogged = "";

        /// <summary>Main's Hook(), after patching: remembers the original, its label and whether a core patch sits on it.</summary>
        public static void ForeignNote(System.Reflection.MethodBase original, string label, string prefix, string postfix)
        {
            try
            {
                if (original == null) return;
                bool core = HookOwners.HookOwner(prefix, postfix) == HookOwners.Core;
                lock (_foreignSites)
                {
                    ForeignSite site = _foreignSites.FirstOrDefault(s => s.Original == original);
                    if (site == null) _foreignSites.Add(new ForeignSite { Original = original, Label = label ?? "", Core = core });
                    else if (core) site.Core = true;   // several hooks on one method: core if any of them is
                }
            }
            catch (Exception) { }
        }

        /// <summary>Other mods' patches on the methods this mod hooks, as they are now (mods loaded later are seen too).</summary>
        public static List<ForeignPatch> ForeignPatches()
        {
            var found = new List<ForeignPatch>();
            Func<System.Reflection.MethodBase, List<string[]>> ask = ForeignPatchInfo;
            if (ask == null) return null;
            List<ForeignSite> sites;
            lock (_foreignSites) sites = _foreignSites.ToList();
            foreach (ForeignSite site in sites)
            {
                List<string[]> patches;
                try { patches = ask(site.Original); } catch (Exception) { continue; }
                if (patches == null) continue;
                string method = (site.Original.DeclaringType != null ? site.Original.DeclaringType.Name + "." : "") + site.Original.Name;
                foreach (string[] p in patches)
                {
                    if (p == null || p.Length < 2 || string.IsNullOrEmpty(p[1]) || p[1] == ForeignOwnId) continue;
                    found.Add(new ForeignPatch { Owner = p[1], Kind = p[0], Method = method, Label = site.Label, Core = site.Core });
                }
            }
            return found;
        }

        /// <summary>From PrecheckFacts: the "foreign" facts, and one log line when the list changed.</summary>
        void ForeignFacts(Dictionary<string, string> v)
        {
            try
            {
                List<ForeignPatch> found = ForeignPatches();
                if (found == null) return;   // not asked: no fact, no line
                ForeignRules.ToFacts(found, v);
                string now = ForeignRules.LogLine(found);
                if (now != _foreignLogged) { _foreignLogged = now; Log("Co-op: " + now); }
            }
            catch (Exception ex) { Once("foreign-facts", "Co-op: could not list other mods' patches on the co-op hooks: " + ex.Message); }
        }

        /// <summary>
        /// Bot, test copies only: "foreign-fake on" puts a do-nothing postfix under another Harmony id on one method the
        /// co-op mod hooks (a non-core one when there is one), "foreign-fake off" removes it; "foreign-list" gives the
        /// current list and "foreign-expect [!]<words>" checks it. After "on", "precheck" lists coop-test-foreign.
        /// </summary>
        string BotForeign(string[] w)
        {
            if (w == null || w.Length == 0 || (w[0] != "foreign-fake" && w[0] != "foreign-list" && w[0] != "foreign-expect")) return null;
            if (w[0] == "foreign-expect")
            {
                // "foreign-expect <words>": the current list names them; "foreign-expect !<words>": it does not.
                List<ForeignPatch> now = ForeignPatches();
                if (now == null) return "skip: this build cannot ask Harmony";
                string want = string.Join(" ", w.Skip(1).ToArray()).Trim(), line = ForeignRules.LogLine(now);
                bool not = want.StartsWith("!", StringComparison.Ordinal);
                if (not) want = want.Substring(1).Trim();
                if (want == "") return "fail: foreign-expect <words> or !<words>";
                bool has = line.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0;
                return (has != not ? "ok: " : "fail: expected " + (not ? "no " : "") + want + "; got ") + line;
            }
            if (w[0] == "foreign-list")
            {
                List<ForeignPatch> found = ForeignPatches();
                return found == null ? "skip: this build cannot ask Harmony" : "ok: " + ForeignRules.LogLine(found);
            }
            bool on = w.Length < 2 || w[1] != "off";
            if (ForeignFake == null) return "skip: this build cannot add a test patch";
            ForeignSite site;
            lock (_foreignSites) site = _foreignSites.FirstOrDefault(s => !s.Core) ?? _foreignSites.FirstOrDefault();
            if (site == null) return "fail: no co-op hook is installed";
            string problem;
            try { problem = ForeignFake(site.Original, on); } catch (Exception ex) { problem = ex.GetType().Name + ": " + ex.Message; }
            if (!string.IsNullOrEmpty(problem)) return "fail: " + problem;
            return "ok: test patch " + (on ? "added to " : "removed from ") + (site.Original.DeclaringType != null ? site.Original.DeclaringType.Name + "." : "") + site.Original.Name + " (" + site.Label + ")";
        }
    }
}
