using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "partyxp" part (issue #432, switch "partyxp"). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // A joined copy used to take only the main character's experience from the host (InventoryState.Xp) and add the
    // difference to every party member (ApplyInventory). Members do not all gain the same on the host: GainPartyExperience
    // shares 6 x gained among the living active party (all characters get the plain amount when the "only active
    // companions" setting is off, or in the capital), AdvanceExperienceTo tops up one character, and the experience-rate
    // setting scales both. So a character could end with another figure on the joined copy (game run 0.8.8, levelup-owner:
    // 15000 on the host, 21000 on the joined copy). Rules in src/Partyxp.cs.
    //
    // Host: once a second, every character's own experience (Player.AllCharacters, pets left out) by host unit id, topic
    // "party.xp", only what changed, each again every Abil.ResendSeconds (AbilTable). Joined copy: writes each figure in
    // place with the property's private setter (the one ApplyInventory already used), up or down; while the host's lines
    // come (Partyxp.HostSends) ApplyInventory no longer spreads the main character's difference. Catch-up packages carry
    // "xp:<unit>" too. State check: party.<who>.xp (report-only while the switch is off).
    // Belongings sharing off ("Share inventory, gold, experience and equipment live"): nothing is sent or set, as before.
    //
    // Game members used (2.1.7b, read with reflection and the IL of Player.GainPartyExperience,
    // UnitProgressionData.GainExperience / AdvanceExperienceTo): Player.AllCharacters, UnitDescriptor.IsPet,
    // UnitProgressionData.Experience (public get, private set: set_Experience only writes the field). No hook.
    public partial class GameBridge
    {
        readonly AbilTable _partyxpSent = new AbilTable();   // the "last line sent per unit" table of thread "abil", reused
        readonly Dictionary<string, string> _partyxpWanted = new Dictionary<string, string>();
        float _partyxpAt = -100f;
        int _partyxpArrivals = -1;   // host: Session.Arrivals at the last full send (lesson 8)
        double _partyxpHeardAt = -1;
        int _partyxpMessages, _partyxpSet;
        readonly Xphold _xphold = new Xphold();   // joined copy: the host's last figures, a gain made here on its own is put back (src/Xphold.cs)

        static bool PartyxpOn { get { return FeatureSwitches.On(FeatureSwitches.PartyXp); } }

        /// <summary>ApplyInventory (joined copy): may the main character's difference still be added to every member?</summary>
        bool PartyxpSpreadMain { get { return Partyxp.SpreadMainDifference(PartyxpOn, _partyxpHeardAt, Time.realtimeSinceStartup); } }

        void PartyxpTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline)
            {
                if (_partyxpSent.Count > 0) _partyxpSent.Forget();
                _partyxpWanted.Clear(); _partyxpHeardAt = -1; _hostXp.Clear(); _xphold.Forget();
                return;
            }
            float now = Time.realtimeSinceStartup;
            if (now - _partyxpAt < (float)Partyxp.TickSeconds) return;
            _partyxpAt = now;
#if !COOP_STUBS
            if (!InGame || !session.SyncBelongings) return;
            if (session.Mode == SessionMode.Host)
            {
                if (session.PlayerCount < 2) { if (_partyxpSent.Count > 0) _partyxpSent.Forget(); return; }
                if (session.ResendPoint != _partyxpArrivals) { _partyxpArrivals = session.ResendPoint; _partyxpSent.Forget(); }   // lesson 8: a third or fourth player gets every line at once
                var here = new HashSet<string>();
                Dictionary<string, string> send = null;
                foreach (UnitEntityData unit in RealAll(Game.Instance.Player))
                {
                    if (unit == null || unit.Descriptor == null || unit.Descriptor.IsPet || unit.Descriptor.Progression == null) continue;
                    string id = HostId(unit), line = Partyxp.Line(unit.Descriptor.Progression.Experience);
                    here.Add(id);
                    if (!_partyxpSent.Due(id, line, true, now)) continue;
                    if (send == null) send = new Dictionary<string, string>();
                    send[id] = line;
                }
                _partyxpSent.Trim(here);
                if (send == null) return;
                session.SendGame("party.xp", send);   // Partyxp.Topic (a literal for the wiring check)
                if (_partyxpMessages++ == 0) Log("Co-op: each character's experience is sent to the other players (first: " + send.Count + " character(s))");
                return;
            }
            if (session.Mode != SessionMode.Client || !session.Welcomed) return;
            if (!PartyxpOn) { _partyxpWanted.Clear(); return; }
            if (_partyxpWanted.Count > 0) PartyxpApply(_partyxpWanted, "the host's");
            _partyxpWanted.Clear();
            XpholdTick(now);
#endif
        }

        bool PartyxpMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "party.xp") return false;   // Partyxp.Topic
            if (Session == null || Session.Mode != SessionMode.Client || v == null) return true;
            if (_partyxpHeardAt < 0) Log("Co-op: the host sends each character's experience" + (PartyxpOn ? "; it is set here per character from now on" : " (switched off here: the main character's difference is spread over the party as before)"));
            _partyxpHeardAt = Time.realtimeSinceStartup;
            _partyxpMessages++;
            foreach (var kv in v) { _partyxpWanted[kv.Key] = kv.Value ?? ""; _xphold.Heard(kv.Key, kv.Value, Time.realtimeSinceStartup); }
            LevelcheckNoteXp(v);   // #430 step 3: the host's figures for the level-up check
            _partyxpAt = -100f;   // set them at the next tick
            return true;
        }

#if !COOP_STUBS
        /// <summary>Joined copy: write each named character's experience (host unit id = figure). Returns how many changed.</summary>
        int PartyxpApply(Dictionary<string, string> wanted, string whose)
        {
            int changed = 0;
            if (ExperienceSetter == null) { Once("partyxp-setter", "Co-op: experience cannot be written in this game build; each character's experience is not copied"); return 0; }
            foreach (var kv in wanted)
            {
                UnitEntityData unit = FindCharacter(kv.Key);
                if (unit == null || unit.Descriptor == null || unit.Descriptor.IsPet || unit.Descriptor.Progression == null) continue;
                UnitProgressionData progression = unit.Descriptor.Progression;
                int before = progression.Experience;
                int want = Partyxp.Wanted(before, kv.Value);
                if (want < 0) { if (!Partyxp.TryParse(kv.Value, out want)) Once("partyxp-bad", "Co-op: an experience figure from the host could not be read ('" + kv.Value + "'; said once)"); continue; }
                try { ExperienceSetter.Invoke(progression, new object[] { want }); }
                catch (Exception ex) { Once("partyxp-set", "Co-op: experience could not be written: " + ex.Message); continue; }
                changed++; _partyxpSet++;
                Log("Experience: " + unit.CharacterName + " set to " + whose + " " + want + " (was " + before + ")");
            }
            return changed;
        }

        /// <summary>Joined copy (src/Xphold.cs): a character whose experience left the host's last figure here (a conversation's
        /// GainExp played after the host's new figure was written) is put back to it after Xphold.GraceSeconds.</summary>
        void XpholdTick(float now)
        {
            Dictionary<string, string> back = null;
            foreach (string id in _xphold.Ids)
            {
                UnitEntityData unit = FindCharacter(id);
                if (unit == null || unit.Descriptor == null || unit.Descriptor.IsPet || unit.Descriptor.Progression == null) continue;
                int want = _xphold.Wanted(id, unit.Descriptor.Progression.Experience, now);
                if (want < 0) continue;
                if (back == null) back = new Dictionary<string, string>();
                back[id] = Partyxp.Line(want);
            }
            if (back != null) PartyxpApply(back, "the host's last");   // logs "Experience: <name> set to the host's last <n> (was <m>)"
        }

        /// <summary>Catch-up package (host): every character's own experience as "xp:&lt;host unit id&gt;".</summary>
        void PartyxpCatchUp(Dictionary<string, string> p)
        {
            if (Session == null || !Session.SyncBelongings) return;
            foreach (UnitEntityData unit in RealAll(Game.Instance.Player))
                if (unit != null && unit.Descriptor != null && !unit.Descriptor.IsPet && unit.Descriptor.Progression != null)
                    p[Partyxp.CatchUpPrefix + HostId(unit)] = Partyxp.Line(unit.Descriptor.Progression.Experience);
        }

        /// <summary>Catch-up package (joined copy): set the characters' experience before the inventory, so the main
        /// character already matches there and nothing is spread. Null when the package has none or the switch is off.</summary>
        string PartyxpFromCatchUp(Dictionary<string, string> p)
        {
            if (!PartyxpOn) return null;
            Dictionary<string, string> wanted = null;
            foreach (var kv in p)
                if (kv.Key.StartsWith(Partyxp.CatchUpPrefix, StringComparison.Ordinal))
                {
                    if (wanted == null) wanted = new Dictionary<string, string>();
                    wanted[kv.Key.Substring(Partyxp.CatchUpPrefix.Length)] = kv.Value;
                }
            if (wanted == null) return null;
            return "experience of " + PartyxpApply(wanted, "the host's") + " of " + wanted.Count + " character(s)";
        }
#endif
    }
}
