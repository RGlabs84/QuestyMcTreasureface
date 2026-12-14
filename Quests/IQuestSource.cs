using System;
using System.Collections.Generic;

namespace QuestMod.Quests
{
    // WHERE THE WINDOWS GET THEIR QUESTS, behind one interface.
    //
    // The windows (QuestWindows) draw two JSON documents and send the player's clicks back. Until 2026-12-13 they did both
    // straight through ValtimaQuestBridge, the bridge to the VALtimaOnline mod, in 30 places. VALtimaOnline is dead, so the
    // windows speak to this interface. The bridge was its second implementation until the owner's answer q11 ("remove it once
    // the mod's own quests work") was carried out on 2026-12-13: it is deleted, and there is one source:
    //
    //   ServerQuestSource   the mod's own channel to the server it is connected to (or to itself, in a single-player or hosted
    //                       world). The server decides everything: the real book (quest files) or, switched on by the
    //                       server-owned setting "Test Quests", the in-memory test book (Server/TestQuestBook.cs).
    //
    // The interface stays an interface (and Acquire, Release, HeldBy and the source's journal key stay on it) because a later
    // source may have windows of its own; the one source there is answers them all with "nothing".
    //
    // THE CONTRACT every source keeps, which is the one the VALtima facade set (documents of version 1; QuestModel.cs reads them):
    //   - a source NEVER decides: a command returns true when the request was SENT, and the answer is a changed document;
    //   - nothing here may throw into the game: a source guards its own calls and answers false, null or nothing;
    //   - the documents are somebody else's text: the reader caps and cleans them, the windows turn rich text off.
    internal interface IQuestSource
    {
        // For the log and the console check: "the server".
        string Name { get; }

        // This source can serve quests in the world the player is in, right now. False is the normal answer almost always:
        // no world, a server without the mod, no quests on the server. Why it is false: Problem.
        bool Available { get; }
        string Problem { get; }

        // The journal for this character has arrived.
        bool Ready { get; }

        // The two documents, or null (no journal yet; no giver talking). Ask when something changed or on a timer, not every frame.
        string JournalJson();
        string DialogJson();

        // The player's requests. True when SENT.
        bool OpenDialog(string giverId);
        bool CloseDialog();
        bool Accept(string questId);
        bool Decline(string questId);
        bool Abandon(string questId);
        bool TurnIn(string questId, int rewardChoice);
        bool Track(string questId, bool on);

        // Taking and giving back the right to draw the quest windows. A source with plain windows of its own
        // hides them while the claim is held; a source without any just says yes. HeldBy names who has it when Acquire says no.
        bool Acquire();
        void Release();
        string HeldBy { get; }

        // A journal key that belongs to the source itself, beside the mod's own (the removed VALtimaOnline bridge had one). None: false and null.
        bool SourceJournalKeyPressed();
        string SourceJournalKeyText();

        // Each Update, while a world is running.
        void Tick();

        // The world ended.
        void Reset();

        // A document changed; the dialog changed (the giver's id, or null when it closed); the source's own journal key was pressed.
        event Action Changed;
        event Action<string> DialogChanged;
        event Action JournalRequested;

        string Describe();
    }

    // The sources there are, in the order they are asked, and the one in use: the first that is Available.
    internal static class QuestSources
    {
        private static readonly List<IQuestSource> All = new List<IQuestSource>();

        // The mod's own channel is the only source (the VALtimaOnline bridge was removed on 2026-12-13, owner's answer q11).
        internal static readonly ServerQuestSource Server = new ServerQuestSource();

        static QuestSources()
        {
            All.Add(Server);
        }

        public static IEnumerable<IQuestSource> Every => All;

        public static IQuestSource Current
        {
            get
            {
                foreach (IQuestSource s in All)
                {
                    try
                    {
                        if (s.Available) return s;
                    }
                    catch (Exception)
                    {
                    }
                }
                return null;
            }
        }

        public static void Tick()
        {
            foreach (IQuestSource s in All)
            {
                try
                {
                    s.Tick();
                }
                catch (Exception ex)
                {
                    Plugin.Log?.LogWarning($"quests: the quest source '{s.Name}' failed in its tick (non-fatal). Reason: {ex.Message}");
                }
            }
        }

        public static void Reset()
        {
            foreach (IQuestSource s in All)
            {
                try
                {
                    s.Reset();
                }
                catch (Exception)
                {
                }
            }
        }

        public static string Describe()
        {
            var parts = new List<string>();
            foreach (IQuestSource s in All) parts.Add(s.Name + ": " + s.Describe());
            return string.Join("; ", parts);
        }
    }
}
