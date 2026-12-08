using System;
using System.Collections.Generic;
using KingmakerCoop.Net;
using UnityEngine;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Alignments;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "alignsync" part (switch "alignsync", both copies; rule in src/Alignsync.cs). Game run
    // 2026-12-08, scenario align-shift: the host's main character was shifted to ChaoticEvil and the joined copy stayed
    // TrueNeutral, so the party's alignment was never carried over.
    //
    // Host: once a second, the main character's UnitAlignment.Vector, topic "alignsync" (x, y), on a change, when a player
    // joins and every 20 s. Joined copy: when its own main character's vector differs, it writes the host's vector with
    // the property's private setter and calls the public UpdateValue(), then, only when the named alignment changed,
    // raises IAlignmentChangeHandler.HandleAlignmentChange(unit, new, previous) itself.
    //
    // Why this way (IL of Assembly-CSharp 2.1.7b, 2026-12-08): set_Vector is a compiler-made private setter that only
    // writes the backing field. UpdateValue() (public) only works the named alignment out of the vector into m_Value and
    // raises nothing. Shift(...) adds to the vector and then runs OnChanged, which raises IAlignmentShiftHandler (the only
    // game listener besides the logs is GentlePersuasionConditioning: it gives reward or punishment buffs, a consequence
    // the host already had and sends as buffs), IAlignmentChangeHandler when the named alignment changed, and appends a
    // history record. Set(Alignment) snaps the vector to the alignment's own point and clears the history. So neither is
    // used: the shift's consequences are not run a second time here and the history stays as it was. The change notice
    // is raised because its listeners only recompute state that follows from the alignment (ForbidSpellbookOnAlignment
    // Deviation bars or frees a spellbook from the current value, AddFeatureOnAlignment adds or removes its feature) and
    // the combat log line; without it a cleric or paladin who fell on the host would keep casting here.
    // GUESSED (not run in the game): that the joined copy's Player.MainCharacter is the same character as the host's (same
    // save), and that raising the change notice outside OnChanged is harmless.
    //
    // Bot action:
    //   alignsync [expect-host]   this copy's main character's alignment and vector, and what the host sent; expect-host
    //                             (joined copy): fail unless this copy's vector is the host's
    public partial class GameBridge
    {
        readonly Alignsync _alignsync = new Alignsync();
        float _alignsyncAt = -100f;

        static bool AlignsyncOn { get { return FeatureSwitches.On(FeatureSwitches.AlignSync); } }

#if !COOP_STUBS
        static readonly System.Reflection.MethodInfo AlignVectorSetter = HookcheckSetter(() => typeof(UnitAlignment).GetProperty("Vector"));   // null-safe (hookcheck)

        static UnitAlignment AlignsyncMain()
        {
            if (Game.Instance == null || Game.Instance.Player == null) return null;
            UnitEntityData me = Game.Instance.Player.MainCharacter.Value;
            return me != null && me.Descriptor != null ? me.Descriptor.Alignment : null;
        }
#endif

        void AlignsyncTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline) { if (_alignsync.Known || _alignsync.Sent > 0) _alignsync.Reset(); return; }
            float now = Time.realtimeSinceStartup;
            if (now - _alignsyncAt < (float)Alignsync.TickSeconds) return;
            _alignsyncAt = now;
#if !COOP_STUBS
            if (!InGame || !AlignsyncOn) return;
            UnitAlignment alignment = AlignsyncMain();
            if (alignment == null) return;
            Vector2 here = alignment.Vector;
            if (session.Mode == SessionMode.Host)
            {
                Dictionary<string, string> msg = _alignsync.HostTick(now, here.x, here.y, session.PlayerCount, session.Arrivals);
                if (msg != null && session.PlayerCount > 1) session.SendGame("alignsync", msg);   // Alignsync.Topic (a literal for the wiring check)
                return;
            }
            if (!session.Welcomed) return;
            double x, y;
            if (!_alignsync.ClientTick(here.x, here.y, out x, out y)) return;
            AlignsyncWrite(alignment, (float)x, (float)y);
#endif
        }

        bool AlignsyncMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "alignsync") return false;   // Alignsync.Topic
            if (Session == null || Session.Mode != SessionMode.Client) return true;
            if (!_alignsync.OnMessage(v)) Once("alignsync-bad", "Co-op: the host's alignment message could not be read; this copy's alignment is left alone");
            _alignsyncAt = -100f;   // write it at the next tick
            return true;
        }

#if !COOP_STUBS
        void AlignsyncWrite(UnitAlignment alignment, float x, float y)
        {
            if (AlignVectorSetter == null) { Once("alignsync-setter", "Co-op: the alignment cannot be written in this game build; the host's alignment is not copied"); return; }
            Kingmaker.Enums.Alignment before = alignment.Value;
            Vector2 was = alignment.Vector;
            try
            {
                AlignVectorSetter.Invoke(alignment, new object[] { new Vector2(x, y) });
                alignment.UpdateValue();
            }
            catch (Exception ex) { Once("alignsync-set", "Co-op: the alignment could not be written: " + ex.Message); return; }
            Kingmaker.Enums.Alignment after = alignment.Value;
            Log("Co-op: alignment set to the host's: " + before + " -> " + after + " (" + was.x.ToString("0.###") + ":" + was.y.ToString("0.###") + " -> " + x.ToString("0.###") + ":" + y.ToString("0.###") + ")");
            if (after == before) return;
            UnitEntityData unit = Game.Instance.Player.MainCharacter.Value;
            bool wasRemote = ApplyingRemote;
            ApplyingRemote = true;
            try { Kingmaker.PubSubSystem.EventBus.RaiseEvent<Kingmaker.PubSubSystem.IAlignmentChangeHandler>(h => h.HandleAlignmentChange(unit, after, before)); }   // captures locals: no cached delegate (coretypes)
            catch (Exception ex) { Once("alignsync-event", "Co-op: the alignment-change notice failed after copying the host's alignment: " + ex.Message); }
            finally { ApplyingRemote = wasRemote; }
        }
#endif

        string AlignsyncBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "alignsync") return null;
#if COOP_STUBS
            return "skip: no game";
#else
            if (!InGame) return "fail: not in the game";
            UnitAlignment alignment = AlignsyncMain();
            if (alignment == null) return "skip: no main character alignment here";
            Vector2 v = alignment.Vector;
            string text = "alignsync " + alignment.Value + " " + Alignsync.Number(v.x) + ":" + Alignsync.Number(v.y)
                + (session != null && session.Mode == SessionMode.Client
                    ? (_alignsync.Known ? "; the host sent " + Alignsync.Number(_alignsync.HostX) + ":" + Alignsync.Number(_alignsync.HostY) + " (" + _alignsync.Received + " message(s), written here " + _alignsync.Writes + " time(s))" : "; nothing from the host yet")
                    : session != null && session.Mode == SessionMode.Host ? "; sent " + _alignsync.Sent + " time(s)" : "")
                + "; switch " + (AlignsyncOn ? "on" : "off");
            if (w.Length > 1 && w[1] == "expect-host")
            {
                if (session == null || session.Mode != SessionMode.Client) return "fail: expect-host is for a joined copy; " + text;
                if (!_alignsync.Known) return "fail: nothing from the host yet; " + text;
                return (!Alignsync.Differs(v.x, v.y, _alignsync.HostX, _alignsync.HostY) ? "ok: " : "fail: this copy does not have the host's alignment; ") + text;
            }
            return "ok: " + text;
#endif
        }
    }
}
