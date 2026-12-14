using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Server
{
    // THE THREE TABLES OTHER MODS REGISTER INTO, together: the people who can give quests, the quests other mods bring and the areas that map quest sets. One of each per process
    // (QuestingQuestAPI's server members land here, whatever world is or is not running); a session takes the hub it is opened with. Tests make their own.
    internal sealed class GiverHub
    {
        internal static readonly GiverHub Instance = new GiverHub(GiverRegistry.Instance, OutsideQuestRegistry.Instance, AreaRegistry.Instance);

        internal readonly GiverRegistry Givers;
        internal readonly OutsideQuestRegistry Outside;
        internal readonly AreaRegistry Areas;

        internal GiverHub(GiverRegistry givers, OutsideQuestRegistry outside, AreaRegistry areas = null)
        {
            Givers = givers ?? new GiverRegistry();
            Outside = outside ?? new OutsideQuestRegistry();
            Areas = areas ?? new AreaRegistry();
        }
    }

    // THE PURE HALVES OF TWO CHORES THE SERVER DOES FROM ITS UPDATE, so the offline rig runs them as they are; GiverGame brings the game's facts (which peer is which).
    internal static class GiverChores
    {
        /// <summary>Raises what the book decided since the last call, in order, each naming the player by the server's own peer id. An event for a player who is not
        /// connected any more is dropped (nobody to name). Bounded per call. Returns how many were raised.</summary>
        internal static int RaiseEvents(Queue<QuestEvent> events, Func<string, long> peerUidOf, Action<string, long, string> raise, int max = 200)
        {
            int raised = 0;
            while (events.Count > 0 && max-- > 0)
            {
                QuestEvent e = events.Dequeue();
                long uid = peerUidOf(e.Player);
                if (uid == 0) continue;
                raise(e.Kind, uid, e.QuestId);
                raised++;
            }
            return raised;
        }

        /// <summary>QuestingQuestAPI.ReportProgress on the server: the player is named by the server's own peer id and resolved through the server's own table, the owner must
        /// have registered quests, and the book checks that the quest is that owner's, that the player has it, and that the task is an outside one. True only when the count moved.</summary>
        internal static bool Report(EngineQuestBook book, OutsideQuestRegistry registry, Func<long, string> keyOfPeerUid, string owner, long peerUid, string questId, string taskId, int amount)
        {
            if (book == null || registry == null || !registry.Has(owner)) return false;
            string key = keyOfPeerUid(peerUid);
            return key != null && book.ReportOutside(owner, key, questId, taskId, amount);
        }
    }
}
