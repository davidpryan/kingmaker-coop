using System;

namespace KingmakerCoop
{
    // Thread "dialogcue" (switch "dialogcue", both copies): a conversation step whose next cue is picked at random
    // (CueSelection with Strategy Random: UnityEngine.Random.Range over the cues that can show) takes the host's pick. The
    // joined copy starts the same conversation itself and used to pick its own cue; a different cue then made the
    // host's next answer not fit ("dialog.answer" check, OutOfStep, the host's save loaded). The host sends the cue it
    // picked on the host-decisions channel (src/Decisions.cs, domain "dcue"); the joined copy uses it when it is there
    // and otherwise picks its own and tells the store. A CueSelection has no name, so the subject is made from its first
    // cue's guid and its cue count; the occurrence keeps repeated runs apart. No game types here.
    public static class Dialogcue
    {
        public const string Domain = "dcue";

        /// <summary>"&lt;first cue guid&gt;x&lt;cue count&gt;": the same on both copies for the same selection.</summary>
        public static string Subject(string firstCueGuid, int count)
        {
            string s = (string.IsNullOrEmpty(firstCueGuid) ? "none" : firstCueGuid) + "x" + count;
            return s.Length > Decisions.MaxSubject ? null : s;
        }

        /// <summary>The cue to run on a joined copy: the host's guid when this copy has that cue among those that can show.</summary>
        public static int IndexOf(string[] showableGuids, string hostGuid)
        {
            if (showableGuids == null || string.IsNullOrEmpty(hostGuid)) return -1;
            for (int i = 0; i < showableGuids.Length; i++) if (string.Equals(showableGuids[i], hostGuid, StringComparison.Ordinal)) return i;
            return -1;
        }
    }
}
