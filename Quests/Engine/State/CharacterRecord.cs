// Came from VALtimaOnline, Quests/Core/State/CharacterRecord.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // WHAT THE SERVER KNOWS ABOUT ONE CHARACTER'S QUESTS. The server owns all of it (design section 6.1): the client reports what happened and draws
    // the result. A character is keyed by the platform id (verified by Steam's session ticket) plus the character's own id (Identity.cs), so a
    // client can only ever reach characters under its own account.

    // A quest the character has accepted and not finished.
    internal sealed class ActiveQuest
    {
        internal string Id;
        internal int Version;

        /// <summary>The title when it was accepted: what the journal shows if the quest later leaves the files (retired).</summary>
        internal string Title;
        internal DateTime AcceptedUtc;

        /// <summary>The id of the NPC who offered it.</summary>
        internal string GiverNpc;

        /// <summary>What to call that NPC in the journal: the name the dialog showed when the quest was taken (or, with no name, the role). Kept because the person may be gone from the
        /// directory when the journal is read (unbound, their mod not answering yet), and the journal must still say a name and never the id. Empty in a save from before (added 2026-12-14).</summary>
        internal string GiverName;

        /// <summary>Objective id to its counter. Collect objectives are not counted here: their items are taken at the turn-in.</summary>
        internal Dictionary<string, int> Objectives = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>Every objective that is counted as it happens is met: the quest can be turned in (a collect objective is checked then).</summary>
        internal bool Ready;
        internal DateTime? ExpiresUtc;

        internal int Counter(string objectiveId) => Objectives.TryGetValue(objectiveId, out int n) ? n : 0;
    }

    // A quest the character has finished at least once. Count keeps counting for `completed` requirements; NextUtc is when a repeatable quest can
    // be accepted again (real time, the user's answer Q2). Null means never again.
    internal sealed class DoneRecord
    {
        internal int Count;
        internal DateTime FirstUtc;
        internal DateTime LastUtc;
        internal DateTime? NextUtc;
    }

    internal enum GrantKind
    {
        Item,
        SkillXp,
        KeyAdd,
        KeyRemove,
        Message
    }

    // One thing a grant gives or does on the player's own game.
    internal sealed class GrantLine
    {
        internal GrantKind Kind;

        /// <summary>The item prefab, skill, key or text.</summary>
        internal string Name;
        internal int Count = 1;
        internal int Quality = 1;
        internal double Amount;

        // For a line that asks the client to HAND IN an item: keep it (only check it is there), and match the quality exactly instead of "at least".
        internal bool Keep;
        internal bool Exact;
    }

    // THE REWARD LEDGER. A completion creates a grant with an id; the server sends it again every few seconds until the client acknowledges it, and
    // the client records the applied ids in its character save, so a crash or a disconnect can neither lose a reward nor pay it twice.
    internal sealed class Grant
    {
        internal string Id;
        internal string QuestId;
        internal DateTime CreatedUtc;
        internal List<GrantLine> Lines = new List<GrantLine>();
    }

    // A next quest that is waiting for the NPC who just rewarded the player (the next-quest hand-over). A refused offer stays here until it is taken or the
    // quest stops being offerable.
    internal sealed class ChainOffer
    {
        internal string QuestId;

        /// <summary>The giver id whose NPC makes the offer (the previous quest's turn-in giver); empty: the quest's own givers.</summary>
        internal string AtGiver;
    }

    // An item hand-in that has been started and not yet confirmed (design section 8.3). Single use; the late-confirm window keeps a hand-in whose
    // confirmation was lost to a disconnect from eating the items.
    internal sealed class TurnInToken
    {
        internal string Token;
        internal string QuestId;
        internal string NpcId;
        internal DateTime IssuedUtc;
        internal int Choice;
        internal List<GrantLine> Takes = new List<GrantLine>();
    }

    internal sealed class CharacterRecord
    {
        internal string Key;
        internal string Name = "";
        internal DateTime FirstSeenUtc;
        internal DateTime LastSeenUtc;

        internal readonly Dictionary<string, ActiveQuest> Active = new Dictionary<string, ActiveQuest>(StringComparer.Ordinal);
        internal readonly Dictionary<string, DoneRecord> Done = new Dictionary<string, DoneRecord>(StringComparer.Ordinal);
        internal readonly HashSet<string> Flags = new HashSet<string>(StringComparer.Ordinal);
        internal readonly Dictionary<string, Grant> Grants = new Dictionary<string, Grant>(StringComparer.Ordinal);
        internal readonly List<ChainOffer> ChainOffers = new List<ChainOffer>();
        internal int GrantSeq;
        internal TurnInToken TurnIn;
        internal string Tracked;

        // ---- not saved: what `vq status <player>` shows ----------------------------------------------------------------------------------
        internal readonly Dictionary<string, int> Anomalies = new Dictionary<string, int>(StringComparer.Ordinal);
        internal readonly Queue<DateTime> RecentKills = new Queue<DateTime>();

        internal CharacterRecord(string key)
        {
            Key = key;
        }

        internal bool IsActive(string questId) => Active.ContainsKey(questId);

        internal bool HasCompleted(string questId) => Done.TryGetValue(questId, out DoneRecord d) && d.Count > 0;

        internal DoneRecord DoneOf(string questId) => Done.TryGetValue(questId, out DoneRecord d) ? d : null;

        internal void NoteAnomaly(string what)
        {
            Anomalies.TryGetValue(what, out int n);
            Anomalies[what] = n + 1;
        }

        internal ChainOffer FindOffer(string questId)
        {
            foreach (ChainOffer o in ChainOffers)
                if (o.QuestId == questId) return o;
            return null;
        }
    }
}
