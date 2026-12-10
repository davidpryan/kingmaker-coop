// Thread "preflight": the game-free half of tools/preflight. Reads scenario lines the way src/TestBot.cs does (always,
// retry N, H / C / C1-C3 / C*, {var}, may-cancel) and sorts the bot's answer into a finding or not. Tested by
// `tools/preflight/run.sh --selftest` (no game files needed).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

static class PreflightLines
{
    public sealed class Step
    {
        public string Role;      // "H" or "C" (any joined copy)
        public string[] Words;   // the words the game part gets: verb first
        public string Text;      // the line as written
    }

    /// <summary>A scenario line as the bot would hand it to the game part, or null when it never reaches the game part
    /// (comments, headers, wait, expect-*, include, a $template line of the fuzzer, a line with only a role).</summary>
    public static Step Parse(string line)
    {
        string t = (line ?? "").Trim();
        if (t.Length == 0 || t[0] == '#') return null;
        var w = t.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        if (w.Count > 0 && w[0] == "always") w.RemoveAt(0);
        if (w.Count > 1 && w[0] == "retry") w.RemoveRange(0, 2);
        if (w.Count < 2 || t.Contains("$")) return null;
        string role;
        if (w[0] == "H") role = "H";
        else if (w[0] == "C" || w[0] == "C*" || Regex.IsMatch(w[0], "^C[1-3]$")) role = "C";
        else return null;
        var words = w.Skip(1).Select(Fill).ToList();
        if (words.Count > 1 && words[words.Count - 1] == "may-cancel") words.RemoveAt(words.Count - 1);
        if (BotOwn.Contains(words[0])) return null;
        return new Step { Role = role, Words = words.ToArray(), Text = t };
    }

    /// <summary>Steps src/TestBot.cs answers itself (or on the joined copy's bot) before the game part sees them.</summary>
    public static readonly HashSet<string> BotOwn = new HashSet<string>(StringComparer.Ordinal)
    {
        "assign", "pick", "owner-is", "handoff", "cleanup", "rejoin", "soak-drop", "turn-end", "turn-check", "turn-load", "turn-owners",
    };

    /// <summary>{name} is a party index after "pick"; {name.owner} H or C; {name.name} a member's name.</summary>
    public static string Fill(string word)
    {
        return Regex.Replace(word, @"\{([^}]*)\}", m => m.Groups[1].Value.EndsWith(".owner") ? "H" : m.Groups[1].Value.EndsWith(".name") ? "Amiri" : "0");
    }

    /// <summary>
    /// A finding when the answer says the line itself is wrong, whatever the game's state: the verb's own grammar
    /// ("fail: usage clock-ahead &lt;1-3000 seconds&gt;", "fail: crowd-spawn &lt;n 1-200&gt; [..]"), a word it does not know,
    /// an unknown action, or a step for the wrong side. Null for anything that needs the game to judge (state checks,
    /// "not in a game", the backup-save guard).
    /// </summary>
    public static string Finding(string verb, string answer)
    {
        if (answer == null || !answer.StartsWith("fail", StringComparison.Ordinal)) return null;
        string a = Regex.Replace(answer, @"^fail:\s*", "");
        if (a.Contains("first `H backup-save")) return null;   // the story guard: a state rule, met in a real run
        string v = Regex.Escape(verb);
        if (Regex.IsMatch(a, @"^(usage:?\s+)?" + v + @"(\s+(<|\[|\w+\|)|\s*$|:\s*(<|\[))")) return "usage";
        if (Regex.IsMatch(a, @"^usage\b")) return "usage";
        if (a.Contains("does not know the word") || a.Contains("needs a value") || Regex.IsMatch(a, @"^unknown [\w-]+ ?action '")) return "words";
        if (Regex.IsMatch(a, @"^" + v + @" is for (the host|a joined)")) return "side";
        return null;
    }
}
