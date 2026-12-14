using System.Collections.Generic;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Server
{
    // WHAT THE SERVER KNOWS ABOUT QUESTS, behind one interface: the quests there are and each player's state in them.
    //
    // HARD RULE 3. A book lives on the server and nowhere else. It is the only thing that may say a quest was taken, moved
    // on, finished or paid. Every method that changes something is a DECISION: it answers true when it did the thing and
    // false when it refused, and a refusal is silent towards the client (the documents simply do not change).
    //
    // `player` is the key QuestServer made from the CONNECTION (QuestServer.PlayerKeyOf), never an id a packet carried.
    //
    // There is one book today, TestQuestBook, and it is a test fixture. What a real book is (quest files an admin writes,
    // quests made from the world, VALtimaOnline's engine brought over) is the owner's open question q02 and q03.
    internal interface IQuestBook
    {
        string Name { get; }
        int QuestCount { get; }

        // The two documents for one player, in the facade's version 1 (QuestModel.cs reads them). DialogJson is null when no
        // giver is talking to that player.
        string JournalJson(string player);
        string DialogJson(string player);

        bool OpenDialog(string player, string giverId);
        bool CloseDialog(string player);
        bool Accept(string player, string questId);
        bool Decline(string player, string questId);
        bool Abandon(string player, string questId);
        bool TurnIn(string player, string questId, int rewardChoice);
        bool Track(string player, string questId, bool on);

        // THE TWO-STEP HAND-IN AND THE NUMBERED REWARDS (protocol 2). A book that moves no items answers with nothing and refuses.
        //
        // The take request the server is waiting on this player to answer, or null. The channel sends it, and sends it again
        // every few seconds until the client answers or the book stops offering it.
        TakeRequest PendingTake(string player);

        // The client's answer to a take request (its claim: see QuestRules.Taken). True when the quest was finished by it.
        bool Taken(string player, string token, bool ok, string reason);

        // The rewards this player has not yet said it applied, oldest first. The channel sends them again until acknowledged.
        List<Grant> UnackedGrants(string player);

        // The client says it applied these rewards. Returns how many left the ledger.
        int Ack(string player, IEnumerable<string> ids);

        // The player left: anything held only while they are connected (an open dialog) goes.
        void Forget(string player);
    }
}
