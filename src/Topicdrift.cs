using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace KingmakerCoop
{
    /// <summary>
    /// Guard rail (docs/sync-lessons.md, lesson 1): every game-message topic says how a difference between the host and a
    /// joined copy is caught once the message is lost, missed during a load, or overwritten by the copy's own game.
    /// The bug survey of PRs 640-794 found the same shape again and again: the host sent a value on change only, a joined
    /// copy missed one change (a load, a late joiner, a third or fourth player), and nothing compared it again, so the
    /// copies stayed apart until a player noticed (alignment, toggles, kingdom stats, the clock, script zones).
    ///
    /// tests/TopicdriftTest.cs finds every topic in the source (SendGame/SendGameTo/SendRequest with a literal, topic ==
    /// "...", const ...Topic = "...") and fails on one that is not declared here, so a new topic cannot be added without
    /// answering the question. For <see cref="TopicKind.State"/> and <see cref="TopicKind.Event"/> the answer is one of:
    /// <list type="bullet">
    /// <item>Checked(key): a state-check key (story.*, info.*, party.*, ...) that shows the difference;</item>
    /// <item>Resent(seconds): the sender sends the whole value again this often, so a lost change heals itself;</item>
    /// <item>Because(why): why no drift can stay (or why it is only looks);</item>
    /// <item>Gap(what): a known hole, listed by the test as follow-up work (not a failure).</item>
    /// </list>
    /// Requests, answers, notices (text on screen only) and diagnostics need no answer.
    ///
    /// Features may declare their topics beside their own rule instead of in the list below: a static field of type
    /// <see cref="TopicPart"/> in <c>partial class Topicdrift</c> (like <see cref="OwnerPart"/>), so parallel pull
    /// requests do not edit the same lines.
    /// </summary>
    public enum TopicKind { State, Event, Request, Answer, Notice, Diag }

    public sealed class TopicDecl
    {
        public readonly string Topic; public readonly TopicKind Kind; public string From;
        public string CheckKey { get; private set; }
        public double ResendSeconds { get; private set; }
        public string Why { get; private set; }
        public string GapText { get; private set; }
        public TopicDecl(string topic, TopicKind kind) { Topic = topic; Kind = kind; }
        /// <summary>A state-check key (or its prefix) that shows a difference here.</summary>
        public TopicDecl Checked(string key) { CheckKey = key; return this; }
        /// <summary>The sender sends the whole value again at least this often (seconds).</summary>
        public TopicDecl Resent(double seconds) { ResendSeconds = seconds; return this; }
        public TopicDecl Because(string why) { Why = why; return this; }
        /// <summary>A known hole: drift here is neither compared nor resent. Listed as follow-up work.</summary>
        public TopicDecl Gap(string what) { GapText = what; return this; }
        /// <summary>A topic ending in '*' covers every topic that starts with the rest.</summary>
        public bool Covers(string topic) { return Topic.EndsWith("*") ? topic.StartsWith(Topic.Substring(0, Topic.Length - 1), StringComparison.Ordinal) : topic == Topic; }
    }

    /// <summary>Topics declared by one feature, beside its rule (see <see cref="Topicdrift"/>).</summary>
    public sealed class TopicPart
    {
        public readonly string From; public readonly List<TopicDecl> Decls = new List<TopicDecl>();
        public TopicPart(string from) { From = from; }
        public TopicPart Add(params TopicDecl[] decls) { foreach (var d in decls) { d.From = From; Decls.Add(d); } return this; }
    }

    public static partial class Topicdrift
    {
        static TopicDecl T(string topic, TopicKind kind) { return new TopicDecl(topic, kind); }

        /// <summary>Every declaration, from <see cref="Core"/> and every <see cref="TopicPart"/> field of this class.</summary>
        public static List<TopicDecl> All()
        {
            var parts = typeof(Topicdrift).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(f => f.FieldType == typeof(TopicPart)).OrderBy(f => f.Name, StringComparer.Ordinal)
                .Select(f => (TopicPart)f.GetValue(null)).Where(p => p != null);
            return parts.SelectMany(p => p.Decls).ToList();
        }

        public static TopicDecl Find(string topic)
        {
            var all = All();
            return all.FirstOrDefault(d => d.Topic == topic) ?? all.FirstOrDefault(d => d.Covers(topic));
        }

        /// <summary>Topics declared twice (a merge that doubled a line, or a feature part and the core list).</summary>
        public static List<string> Duplicates()
        {
            return All().GroupBy(d => d.Topic, StringComparer.Ordinal).Where(g => g.Count() > 1)
                .Select(g => g.Key + " (" + string.Join(", ", g.Select(d => d.From).ToArray()) + ")").ToList();
        }

        /// <summary>Declarations that break the rule: a state or event topic with no way named to catch drift.</summary>
        public static List<string> Problems() { return Problems(All()); }

        public static List<string> Problems(IEnumerable<TopicDecl> decls)
        {
            var bad = new List<string>();
            foreach (var d in decls)
            {
                if (string.IsNullOrEmpty(d.Topic)) { bad.Add("an empty topic (" + d.From + ")"); continue; }
                if (d.Why != null && d.Why.Trim().Length < 12) bad.Add(d.Topic + ": Because(...) needs a real reason");
                if (d.GapText != null && d.GapText.Trim().Length < 12) bad.Add(d.Topic + ": Gap(...) needs to say what can drift");
                if (d.ResendSeconds < 0) bad.Add(d.Topic + ": Resent(" + d.ResendSeconds + ") is negative");
                if (d.Kind != TopicKind.State && d.Kind != TopicKind.Event) continue;
                if (d.CheckKey == null && d.ResendSeconds <= 0 && d.Why == null && d.GapText == null)
                    bad.Add(d.Topic + " (" + d.Kind + "): say how drift is caught - Checked(state-check key), Resent(seconds), Because(why none can stay) or Gap(what) (docs/sync-lessons.md, lesson 1)");
            }
            return bad;
        }

        /// <summary>The known holes (Gap), "topic: what".</summary>
        public static List<string> Gaps() { return All().Where(d => d.GapText != null).Select(d => d.Topic + ": " + d.GapText).ToList(); }

        /// <summary>
        /// Topics named in C# source text: SendGame/SendGameTo/SendBulk/SendBulkTo/SendGameBulk/SendRequest with a literal
        /// topic, topic == "x", const ...Topic = "x". Fourth review pass: the bulk lane was not scanned, so large state
        /// messages (stash.contents) could go undeclared and the guard rail could not fail for them. Handlers' case labels
        /// are not scanned: the soak's and the repair's case labels are not topics.
        /// </summary>
        public static readonly Regex SourceTopic = new Regex(
            @"(?:\bSend(?:Game)?(?:Bulk)?(?:To)?\((?:[^,()""]+,\s*)?""(?<t>[a-z][a-z0-9_.-]*)""|SendRequest\(""(?<t>[a-z][a-z0-9_.-]*)""|topic\s*[!=]=\s*""(?<t>[a-z][a-z0-9_.-]*)""|const\s+string\s+\w*Topic\w*\s*=\s*""(?<t>[a-z][a-z0-9_.-]*)"")",
            RegexOptions.Compiled);

        public static IEnumerable<string> TopicsIn(string source)
        {
            foreach (Match m in SourceTopic.Matches(source ?? "")) yield return m.Groups["t"].Value;
        }

        /// <summary>The topics of the core list (most of them were declared at once on 2026-12-08 from a sweep of every handler).</summary>
        static readonly TopicPart Core = new TopicPart("src/Topicdrift.cs").Add(
            T("alignsync", TopicKind.State).Resent(20),
            T("area.list", TopicKind.State).Resent(1).Checked("info.areas"),
            T("botspawn", TopicKind.Diag),
            T("botspawn.state", TopicKind.Diag),
            T("box.answer", TopicKind.Event).Checked("story.flags"),
            T("box.ask", TopicKind.Request),
            T("buff.params", TopicKind.State).Because("sent once per copied buff and again on change, all again on join and load; a buff whose numbers differ shows only in the state hash"),
            T("camp.answer", TopicKind.Answer),
            T("camp.ask", TopicKind.Request),
            T("camp.encounter", TopicKind.Notice),
            T("camp.end", TopicKind.Notice),
            T("camp.phase", TopicKind.Notice),
            T("camp.roles", TopicKind.Notice),
            T("camp.start", TopicKind.Notice),
            T("camp.units", TopicKind.Event).Checked("info.units.onlyHost").Because("units on the host only are found by the one-sided check (switch onesided): catch-up, then the host's save"),
            T("cast.fizzle", TopicKind.Event).Because("with switch castwait a joined player's own cast's effects wait for the host's verdict (went/lost) on host.decide, so a late fizzle no longer lets the spell land; casts the host runs first reach a joined copy after the fizzle"),
            T("castfix.ask", TopicKind.Request),
            T("castfix.state", TopicKind.Answer).Checked("info.party.<who>.res"),
            T("clickhost.arrived", TopicKind.Event).Because("a joined character reached an object; the host runs the interaction and its outcome comes back as local.objects or a save"),
            T("clog.batch", TopicKind.Notice),
            T("confusion.round", TopicKind.State).Resent(3),
            T("cutscene.end", TopicKind.Event).Checked("story.flags"),
            T("cutscene.start", TopicKind.Event).Checked("story.flags"),
            T("dialog.answer", TopicKind.Event).Checked("info.dialog."),
            T("dialog.answered", TopicKind.Answer),
            T("dialog.ask", TopicKind.Request).Resent(15),
            T("dialog.check", TopicKind.Event).Checked("story.flags").Because("the check's branch shows in flags and quests afterwards"),
            T("dialog.end", TopicKind.Event).Checked("story.flags").Because("a conversation still open here is closed by the next dialog.start or the host's save"),
            T("dialog.hand", TopicKind.Notice),
            T("dialog.speaker", TopicKind.State).Because("who may pick answers in this conversation; a copy that missed it gets refused clicks, the host's pick still decides"),
            T("dialog.start", TopicKind.Event).Checked("story.flags"),
            T("dialog.suggested", TopicKind.Notice),
            T("dlcsave.dlc", TopicKind.State).Because("DLC lists compared at join for warnings; writes no game state"),
            T("entity.table", TopicKind.State).Resent(30).Because("who controls which unit; refreshed periodically"),
            T("equip.wearer", TopicKind.Notice),
            T("exit", TopicKind.Request),
            T("exit.answer", TopicKind.Answer),
            T("feedback.refused", TopicKind.Answer),
            T("game", TopicKind.Diag),
            T("host.decide", TopicKind.Event).Because("the host's rolls; a copy that misses one waits, then rolls its own (Decisions); outcomes are compared by the features that use them"),
            T("hostturns.end", TopicKind.Notice),
            T("hostturns.kept", TopicKind.Answer),
            T("inspect.known", TopicKind.State).Resent(30),
            T("item.copied", TopicKind.Answer),
            T("item.copy", TopicKind.Request),
            T("item.use", TopicKind.Request).Resent(20),
            T("itemstate.ask", TopicKind.Request),
            T("itemstate.list", TopicKind.State).Resent(30),
            T("lanes.loadpause", TopicKind.Notice),
            T("leave.alive", TopicKind.Diag),
            T("levelup", TopicKind.Request).Checked("story.levels"),
            T("levelup.done", TopicKind.Answer).Checked("story.levels"),
            T("life.door", TopicKind.State).Resent(10),
            T("local.ask", TopicKind.Request),
            T("local.hostlist", TopicKind.Event).Checked("info.units.onlyHost").Because("names effects only the host's save brings and asks for it at a quiet moment; objects it hid or showed come with local.objects, units it spawned show as one-sided"),
            T("local.ident", TopicKind.State).Checked("items.state"),
            T("local.interact", TopicKind.Request),
            T("local.objects", TopicKind.State).Checked("info.objects.state").Because("a diff on the ordered channel, the whole list on each joined copy's ask when it arrives in an area, and the joined copy applies the host's whole list again every 15 s (Backstop in GameBridge.Local.cs)"),
            T("log.mark", TopicKind.Diag),
            T("loot.all", TopicKind.Answer),   // fourth review pass: bulk-lane topics were not scanned
            T("loot.ask", TopicKind.Request),
            T("loot.closed", TopicKind.Request),
            T("loot.contents", TopicKind.Answer),
            T("lootwin.ask", TopicKind.Request),
            T("lootwin.bags", TopicKind.Answer),
            T("lootwin.bag", TopicKind.State).Because("a dropped bag's contents for the loot window; the items themselves are compared under items.state"),
            T("lootwin.gone", TopicKind.Event).Because("a joined copy asks for the area's whole bag list every 60 s; a bag here that a complete list lacks is removed (src/Lootsweep.cs)"),
            T("map.answer", TopicKind.Answer),
            T("map.encounter", TopicKind.Event).Checked("info.units.onlyHost").Because("the arena's enemies missing here show as one-sided units; the map state comes with the host's save"),
            T("map.state", TopicKind.State).Checked("story.map"),
            T("map.travel", TopicKind.Request),
            T("merc.answer", TopicKind.Answer),
            T("merc.ask", TopicKind.Request),
            T("merc.turn", TopicKind.Notice),
            T("mirror.state", TopicKind.State).Resent(5),
            T("parts.ask", TopicKind.Request),
            T("parts.enter", TopicKind.Event).Checked("areapart"),
            T("party.note", TopicKind.Notice),
            T("party.xp", TopicKind.State).Resent(15),
            T("pause.auto", TopicKind.Notice),
            T("pause.hold", TopicKind.Notice),
            T("pit.roll", TopicKind.Event).Because("pit results on the host decision channel; the unit's place comes with the snapshots"),
            T("players.party", TopicKind.State).Checked("story.party"),
            T("players.party.answer", TopicKind.Answer).Checked("story.party"),
            T("players.party.done", TopicKind.Answer).Checked("story.party"),
            T("players.stealth", TopicKind.Request).Checked("info.party.<who>.stealth"),
            T("players.weaponset", TopicKind.State).Resent(30),
            T("playreport.ask", TopicKind.Diag),
            T("playreport.none", TopicKind.Diag),
            T("playreport.part", TopicKind.Diag),
            T("playreport.want", TopicKind.Diag),
            T("portraits.have", TopicKind.State).Because("which custom portraits a copy has; looks only"),
            T("portraits.need", TopicKind.Request),
            T("precheck.info", TopicKind.Diag),
            T("prone.state", TopicKind.State).Resent(0.5),
            T("rec.d", TopicKind.State).Because("the entity table as records, acknowledged and resent until acknowledged (Recordstream)"),
            T("recover.ask", TopicKind.Request),
            T("repair.ask", TopicKind.Request).Checked("story."),
            T("req.ack", TopicKind.Answer),
            T("req.held", TopicKind.Answer),
            T("rested", TopicKind.Event).Checked("info.party.<who>.res"),
            T("rng.gens", TopicKind.Diag),
            T("rng.window", TopicKind.Diag),
            T("save.failed", TopicKind.Answer),
            T("save.got", TopicKind.Answer),
            T("save.notsent", TopicKind.Diag),
            T("savedelta.have", TopicKind.Answer),
            T("scene.step", TopicKind.Event).Checked("story.flags"),
            T("scenes.set", TopicKind.State).Resent(30).Checked("info.scenes"),
            T("script.roll", TopicKind.Event).Checked("story.flags"),
            T("script.units", TopicKind.Event).Checked("info.units.onlyHost").Because("units on the host only are found by the one-sided check (switch onesided): catch-up, then the host's save"),
            T("session.joinask", TopicKind.Request),
            T("session.mixedversions", TopicKind.Diag),
            T("session.switches", TopicKind.State).Because("switches compared at join and on change; a MustMatch switch that differs is reported"),
            T("snap.ack", TopicKind.Answer),
            T("spellprep.book", TopicKind.Request).Checked("info.party.<who>.slots"),
            T("spellprep.result", TopicKind.State).Checked("info.party.<who>.slots"),
            T("spellprep.seen", TopicKind.Answer),
            T("standin", TopicKind.Request),
            T("standin.note", TopicKind.Notice),
            T("stash.answer", TopicKind.Answer),
            T("stash.contents", TopicKind.State).Because("a container's contents after it changed on the host; a joined copy asks for a container's contents again whenever its loot window opens (loot.ask) and for every container of an area on arrival (loot.all)"),
            T("stash.from", TopicKind.Request),
            T("stash.put", TopicKind.Request),
            T("statehash.*", TopicKind.Diag),
            T("stats.abil", TopicKind.State).Resent(15),
            T("stealth.state", TopicKind.State).Resent(1).Checked("info.party.<who>.stealth"),
            T("summon", TopicKind.Event).Checked("info.units.onlyHost").Because("a summon missing here is a one-sided unit; a late one is paired by blueprint within 20 m"),
            T("tbmore.delay", TopicKind.Request),
            T("toggles.set", TopicKind.Request),
            T("toggles.state", TopicKind.State).Resent(30),
            T("trade", TopicKind.Request),
            T("traps.fired", TopicKind.Notice),
            T("travel.note", TopicKind.Notice),
            T("trigger.fired", TopicKind.Event).Because("the old topic, only logged: firings travel on host.decide (domain trigger), held while this copy loads or is in another area; only firings from before a load of the host's save are dropped, and that save holds their outcome"),
            T("turns.setting", TopicKind.State).Because("turn-based option compared at join and on change; a difference is warned about"),
            T("vendor.ask", TopicKind.Request),
            T("vendor.done", TopicKind.Answer),
            T("vendor.refused", TopicKind.Answer),
            T("vendor.stock", TopicKind.Answer),
            T("vendorprice.note", TopicKind.Diag),
            T("weather", TopicKind.State).Resent(20).Checked("info.weather")
        );
    }
}
