using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace QuestMod.Quests
{
    // WHAT THE PINNED-QUEST DISPLAY SHOWS, as plain data, and which quests are pinned. No Unity in this file, for the same reason as
    // QuestModel: the choices (which quests, in what order, how many lines, what the status line says) are testable outside the game, and
    // the readout in UI/QuestTrackerReadout.cs is left with nothing but measuring and painting.
    //
    // PINNED, NOT TRACKED. VALtimaOnline has one "tracked" quest, a thing the server remembers. The player asked for something else: tick
    // any number of quests in the journal and have them stand on the screen, see-through, where they can be dragged. That list is the
    // player's own taste about their own screen, so it lives with the client and with the CHARACTER (QuestPins), and the server's tracked
    // quest is left alone.
    internal sealed class TrackerBlock
    {
        public string Id = "";
        public string Title = "";
        public bool Ready;
        public string Status = "";                                   // "Ready - hand in to Tove the Tanner", "Time left: 9 min", or ""
        public List<QuestObjective> Objectives = new List<QuestObjective>();
        public int More;                                             // objectives that did not fit
    }

    internal static class QuestTracker
    {
        public const int MaxQuests = 8;
        public const int MaxObjectives = 4;

        // The pinned quests of the journal, in the journal's order (the order the player took them), as blocks to draw. A retired quest is
        // skipped: nothing can progress on it and the journal says so. A pin whose quest is gone from the journal draws nothing; QuestPins
        // forgets it the next time the journal is read. `more` counts pinned quests that did not fit, so the panel can say so instead of
        // quietly dropping them.
        public static List<TrackerBlock> Build(QuestJournal journal, Func<string, bool> isPinned, out int more)
        {
            var blocks = new List<TrackerBlock>();
            more = 0;
            if (journal == null || isPinned == null) return blocks;

            foreach (JournalQuest q in journal.Active)
            {
                if (q.IsRetired || !isPinned(q.Id)) continue;
                if (blocks.Count >= MaxQuests)
                {
                    more++;
                    continue;
                }

                var b = new TrackerBlock { Id = q.Id, Title = q.Title, Ready = q.IsReady };
                for (int i = 0; i < q.Objectives.Count; i++)
                {
                    if (i < MaxObjectives) b.Objectives.Add(q.Objectives[i]);
                    else b.More++;
                }

                // The mod's own words around the quest's data (the hand-in name is the other mod's); in the player's language, so the
                // blocks are rebuilt when the language changes (QuestWindows.PinnedBlocks).
                if (q.IsReady) b.Status = q.TurnInName.Length > 0 ? QuestText.Say("qst_track_ready_to", q.TurnInName) : QuestText.Say("qst_ready_to_hand_in");
                else if (q.TimeLeftS >= 0) b.Status = QuestText.Say("qst_time_left", QuestText.Duration(q.TimeLeftS));

                blocks.Add(b);
            }
            return blocks;
        }
    }

    // The set of pinned quest ids, and how it is written down. Pure: QuestPins puts it in the character.
    internal sealed class PinSet
    {
        public const int Max = 64;
        private const int MaxIdLength = 240;

        private readonly HashSet<string> _ids = new HashSet<string>(StringComparer.Ordinal);

        public int Count => _ids.Count;

        public bool Contains(string id) => id != null && _ids.Contains(id);

        // Flips one id. Returns the new state: true when it is pinned afterwards. A full set refuses a new pin and says false.
        public bool Toggle(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > MaxIdLength) return false;
            if (_ids.Remove(id)) return false;
            if (_ids.Count >= Max) return false;
            _ids.Add(id);
            return true;
        }

        // Keeps only the ids in `keep`. Returns how many were dropped. A quest that is no longer in the journal - finished, abandoned,
        // failed - is not pinned any more, so taking it again starts unpinned.
        public int Prune(IEnumerable<string> keep)
        {
            var wanted = new HashSet<string>(keep ?? new string[0], StringComparer.Ordinal);
            return _ids.RemoveWhere(id => !wanted.Contains(id));
        }

        // A JSON array of strings, in a fixed order so the same set always writes the same text.
        public string Serialize()
        {
            var list = new List<string>(_ids);
            list.Sort(StringComparer.Ordinal);
            var array = new JArray();
            foreach (string id in list) array.Add(id);
            return array.ToString(Newtonsoft.Json.Formatting.None);
        }

        // Anything that is not a JSON array of strings reads as an empty set: a character's saved data is the one place a stranger's mod, or
        // an older version of this one, may have left something behind.
        public static PinSet Parse(string text)
        {
            var set = new PinSet();
            if (string.IsNullOrWhiteSpace(text)) return set;

            try
            {
                if (!(JToken.Parse(text) is JArray array)) return set;

                foreach (JToken t in array)
                {
                    if (set._ids.Count >= Max) break;
                    if (t.Type != JTokenType.String) continue;

                    string id = (string)t;
                    if (!string.IsNullOrEmpty(id) && id.Length <= MaxIdLength) set._ids.Add(id);
                }
            }
            catch (Exception)
            {
                return new PinSet();
            }
            return set;
        }
    }
}
