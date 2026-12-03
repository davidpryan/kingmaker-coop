using System.Collections.Generic;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the joined copy's requests to the host (#430, src/Hostask.cs). Game-facing code lives in
    // src/Game/ and src/Main.cs. Step 2 (the party screen, GameBridge.Players.cs) and step 4 (the actions that were
    // already blocked and sent: item use, copy, camp, exit, world-map click, skill-check object, conversation answer)
    // share this table. The host's side is Session.AckRequest (req.ack after its handler has run). No hook.
    public partial class GameBridge
    {
        readonly Hostask _requests = new Hostask();   // #430: the joined copy's requests that wait for the host
        bool _requestsLive;   // a session has used _requests; cleared when it ends

        /// <summary>
        /// #430 step 4: a joined copy's request that is blocked here and sent to the host (item use, copy, camp, exit,
        /// world-map click, skill-check object, conversation answer). With "requestwait" it is tracked in Hostask: one
        /// pending per key, the host's req.ack ends it, a load drops it, and no answer in time gives one line ("the host
        /// did not answer; nothing changed here"). Otherwise, or while the same key still waits, it is sent as before.
        /// </summary>
        void SendRequest(string topic, string key, string what, double seconds, Dictionary<string, string> v)
        {
            if (Session.Mode == SessionMode.Client && FeatureSwitches.On(FeatureSwitches.RequestWait))
            {
                Dictionary<string, string> tracked = _requests.Ask(key, what, Time.realtimeSinceStartup, Session.LagAllowance(seconds, 2, 60), v);
                if (tracked != null) { v = tracked; _requestsLive = true; }
            }
            Session.SendGame(topic, v);
        }

        /// <summary>#430 step 4, joined copy: the host handled a tracked request (its own answer, if any, came first).</summary>
        void RequestAck(Dictionary<string, string> v)
        {
            if (!Partyask.ForMe(v, Session.LocalId) || Value(v, Hostask.KeyField) == "party") return;   // the party pick ends with its own answer
            _requests.OnAnswer(v);
        }

    }
}
