using System;
using System.Collections.Generic;

namespace QuestMod.Quests
{
    // WHICH QUESTS THE PLAYER HAS PINNED TO THE SCREEN, kept with the character.
    //
    // The list is stored in Player.m_customData, so it is saved with
    // the character file, follows the character from world to world, and is nobody else's business: it never reaches a server. It is read
    // when the character changes and written the moment it changes (a dictionary write; the file is saved when the game saves the character).
    //
    // The set itself and its text format are PinSet (QuestTracker.cs), which is pure and tested outside the game.
    internal static class QuestPins
    {
        // Neutral on purpose: it does not carry the mod's name, so a rename loses nobody's pins. (In VikingOS the same
        // list was kept under "vikingos.quest.pins"; that key is VikingOS's and is not read here.)
        public const string DataKey = "questmod.quest.pins";

        private static PinSet _set = new PinSet();
        private static long _loadedFor;

        public static bool IsPinned(string questId) => _set.Contains(questId);

        public static int Count => _set.Count;

        // Called every Update while the quest windows are active. Loads the pins of whichever character is playing, once; true on the call
        // that did.
        public static bool Sync(Player me)
        {
            if (me == null) return false;

            long id = me.GetPlayerID();
            if (id == 0 || id == _loadedFor) return false;

            me.m_customData.TryGetValue(DataKey, out string saved);
            _set = PinSet.Parse(saved);
            _loadedFor = id;
            return true;
        }

        // Pins the quest, or unpins it. Returns whether it is pinned afterwards.
        public static bool Toggle(string questId)
        {
            bool now = _set.Toggle(questId);
            Save();
            return now;
        }

        // Forgets pins of quests the journal no longer holds. Called after each journal is read.
        public static void Prune(QuestJournal journal)
        {
            if (journal == null) return;

            var ids = new List<string>(journal.Active.Count);
            foreach (JournalQuest q in journal.Active) ids.Add(q.Id);

            if (_set.Prune(ids) > 0) Save();
        }

        // The world ended, or the quest windows stopped. The saved text stays in the character; only the copy in memory goes.
        public static void Reset()
        {
            _set = new PinSet();
            _loadedFor = 0;
        }

        private static void Save()
        {
            Player me = Player.m_localPlayer;
            if (me == null || _loadedFor == 0 || me.GetPlayerID() != _loadedFor) return;

            try
            {
                if (_set.Count == 0) me.m_customData.Remove(DataKey);
                else me.m_customData[DataKey] = _set.Serialize();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"quests: could not save the pinned quests (non-fatal, they stay pinned until you leave). Reason: {ex.Message}");
            }
        }
    }
}
