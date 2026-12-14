// Came from VALtimaOnline, Quests/Core/State/PendingHandIn.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // THE CLIENT'S MEMORY OF A HAND-IN NOBODY HAS ANSWERED YET. When the server asks for the items of a hand-in, the client takes them out of the pack
    // and, before it tells the server, writes "<token>|<quest id>" into the character's own save (Player.m_customData, key valtima.q1.pending). If the
    // connection dies between the two, the next join finds the note and sends the token again: the server completes the quest within its grace window
    // and refuses after it, and either answer ends the note. This decides what a journal that has just arrived means for the note.
    internal enum PendingAction
    {
        /// <summary>Nothing to do: the answer is still on its way, or there is no note.</summary>
        None,

        /// <summary>Send the saved token to the server again.</summary>
        Resend,

        /// <summary>The note is spent (the quest is no longer on the list, or the text is unreadable): delete it.</summary>
        Clear
    }

    internal static class PendingHandIn
    {
        internal static string Format(string token, string questId) => token + "|" + questId;

        // False for an empty or garbled note (no token).
        internal static bool TryParse(string saved, out string token, out string questId)
        {
            token = "";
            questId = "";
            if (string.IsNullOrEmpty(saved)) return false;
            string[] parts = saved.Split('|');
            token = parts[0];
            questId = parts.Length > 1 ? parts[1] : "";
            return token.Length > 0;
        }

        // A journal has arrived. `saved` is the note ("" for none), `activeQuestIds` the quests the server says the player is on, `sentThisSession`
        // the token this game already sent (or "" for none).
        //  - the quest is not on the list: the hand-in went through (or the quest was dropped), so nothing is left to confirm. This is also what
        //    happens after every ordinary hand-in, when the server's journal arrives behind the confirmation: it must not be answered by sending
        //    the token again, which the server would refuse with a message the player never earned;
        //  - the token was sent in this very session and the quest is still on the list: the server has not answered yet, wait;
        //  - otherwise the note is from an earlier session and the quest is still open: send it again.
        internal static PendingAction Decide(string saved, IEnumerable<string> activeQuestIds, string sentThisSession)
        {
            if (string.IsNullOrEmpty(saved)) return PendingAction.None;
            if (!TryParse(saved, out string token, out string questId)) return PendingAction.Clear;

            if (questId.Length > 0)
            {
                bool active = false;
                if (activeQuestIds != null)
                    foreach (string id in activeQuestIds)
                        if (string.Equals(id, questId, StringComparison.Ordinal)) { active = true; break; }
                if (!active) return PendingAction.Clear;
            }
            return string.Equals(token, sentThisSession, StringComparison.Ordinal) ? PendingAction.None : PendingAction.Resend;
        }
    }
}
