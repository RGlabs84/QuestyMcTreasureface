using System.Collections.Generic;

namespace QuestMod
{
    internal static partial class QEnglish
    {
        // What a quest giver shows under its name and after the use key (QuestingQuestAPI.HoverLine and UseVerb), for a person or a marked object that has
        // something for the local player. The three states and who may see them: docs\PEONS-MARKER-NOTE.md. Admin and log lines (quest_sets, the sets
        // file's messages) are not here: they are English on purpose.
        internal static readonly Dictionary<string, string> Givers = new Dictionary<string, string>
        {
            { "qst_giver_hover_offer", "Has work for you" },
            { "qst_giver_hover_ready", "Quest ready to hand in" },
            { "qst_giver_hover_progress", "Your quest is under way" },
            { "qst_giver_hover_talk", "Your quest sent you here" },
            { "qst_giver_verb_quests", "Quests" },
            { "qst_giver_verb_handin", "Hand in" },
        };
    }
}
