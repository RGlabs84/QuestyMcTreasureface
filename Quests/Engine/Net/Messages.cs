// Came from VALtimaOnline, Quests/Core/Net/Messages.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // THE STATE THE SERVER SENDS (design section 8.2). These are plain data: the server builds them from a character's record, the Protocol class
    // writes and reads them, and the client turns them, with the synced catalog, into the facade's JSON (Api/JournalJson.cs, DialogJson.cs). The
    // client never sees quest definitions it should not (a secret quest's texts arrive with its offer), and never decides eligibility.

    // One line of a giver's dialog.
    internal static class EntryState
    {
        internal const string Offer = "offer";
        internal const string Progress = "progress";
        internal const string Report = "report";
        internal const string Locked = "locked";
        internal const string Cooldown = "cooldown";
    }

    internal sealed class DialogEntry
    {
        internal string QuestId;
        internal string State;
        internal string Reason;
        internal int SecondsLeft;

        /// <summary>The player picks one reward at the turn-in: how many there are to pick from (0: no choice).</summary>
        internal int Choices;

        /// <summary>Only for a secret quest, whose text is not in the synced catalog.</summary>
        internal string Title;
        internal string Text;
    }

    internal sealed class DialogState
    {
        internal string NpcId = "";
        internal string NpcName = "";
        internal string NpcRole = "";
        internal string NpcTown = "";
        internal string NothingText = "";
        internal readonly List<DialogEntry> Entries = new List<DialogEntry>();
    }

    internal static class JournalStates
    {
        internal const string Active = "active";
        internal const string Ready = "ready";
        internal const string Retired = "retired";
    }

    internal sealed class JournalQuest
    {
        internal string Id;
        internal int Version;
        internal string State = JournalStates.Active;

        /// <summary>The title when it was accepted: all a retired quest has.</summary>
        internal string Title = "";
        internal string GiverNpc = "";
        internal string GiverName = "";
        internal string TurnInName = "";
        internal string TurnInHint = "";

        /// <summary>Seconds left on a time limit, or -1 when there is none.</summary>
        internal int TimeLeftSeconds = -1;
        internal readonly List<KeyValuePair<string, int>> Objectives = new List<KeyValuePair<string, int>>();
    }

    internal sealed class JournalDone
    {
        internal string Id;
        internal int Times;

        /// <summary>Seconds until a repeatable quest can be taken again, or -1.</summary>
        internal int CooldownSeconds = -1;
    }

    internal sealed class JournalState
    {
        internal string CatalogRev = "";
        internal string Tracked = "";
        internal int MaxActive = 10;
        internal readonly List<JournalQuest> Active = new List<JournalQuest>();
        internal readonly List<JournalDone> Done = new List<JournalDone>();
    }

    // Something worth telling the player. The server sends the facts; the client words them with its own language (a creature's name, the quest's
    // title) so a notice reads the same as everything else in the player's game.
    internal static class NoticeKind
    {
        internal const string Accepted = "accepted";
        internal const string Progress = "progress";
        internal const string Ready = "ready";
        internal const string Completed = "completed";
        internal const string Failed = "failed";
        internal const string Abandoned = "abandoned";
        internal const string Info = "info";
        internal const string Admin = "admin";
        internal const string Reward = "reward";
    }

    internal sealed class Notice
    {
        internal string Kind = NoticeKind.Info;
        internal string QuestId = "";
        internal string ObjectiveId = "";
        internal int Have;
        internal int Need;
        internal string Text = "";
    }

    // The client is asked to hand items in (and to check it has room for the reward): step two of the two-step turn-in.
    internal sealed class TakeRequest
    {
        internal string Token;
        internal string QuestId;
        internal string NpcId;
        internal readonly List<GrantLine> Takes = new List<GrantLine>();

        /// <summary>The items the reward may include, for the client's room check (the worst case: every item a random pick could give).</summary>
        internal readonly List<GrantLine> MayGive = new List<GrantLine>();
    }

    // What an operation on a character did. The server turns it into messages: notices, a fresh journal, grants, a take request, a dialog refresh.
    internal sealed class Outcome
    {
        internal bool Ok = true;
        internal string Denied = "";
        internal readonly List<Notice> Notices = new List<Notice>();
        internal bool JournalChanged;
        internal bool GrantsChanged;
        internal bool RefreshDialog;
        internal TakeRequest Take;
        internal readonly List<string> AckedIds = new List<string>();
        internal readonly List<string> Log = new List<string>();

        internal static Outcome Deny(string reason) => new Outcome { Ok = false, Denied = reason };

        internal void Say(string kind, string questId, string text)
        {
            Notices.Add(new Notice { Kind = kind, QuestId = questId ?? "", Text = text ?? "" });
        }

        internal void Merge(Outcome other)
        {
            if (other == null) return;
            Notices.AddRange(other.Notices);
            JournalChanged |= other.JournalChanged;
            GrantsChanged |= other.GrantsChanged;
            RefreshDialog |= other.RefreshDialog;
            if (other.Take != null) Take = other.Take;
            AckedIds.AddRange(other.AckedIds);
            Log.AddRange(other.Log);
        }
    }
}
