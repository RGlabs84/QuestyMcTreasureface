// Came from VALtimaOnline, Quests/Core/Api/NoticeText.cs.
// Changed: namespace; and (2026-12-13, 9L) the player-visible English is engine tokens now (EngineText, Localization/English/English.Engine.cs).
using System;
using ViewText = QuestMod.Quests.QuestText;   // the windows' words (the engine has its own class called QuestText)
using System.Collections.Generic;
using System.Globalization;

namespace QuestMod.Quests.Engine
{
    // WHAT A NOTICE SAYS. The server sends the facts (which quest, which objective, how far); this words them in the player's language with the
    // synced catalog's titles and the client's own names for creatures and items. Our own words.
    // Since 9L (milestone 2, slice 3) the words around the facts are tokens (qst_eng_n_*, Localization/English/English.Engine.cs); a notice's own
    // text (an Info notice from the engine, or an author's message) goes through EngineText.Resolve, which leaves plain text as it is.
    internal static class NoticeText
    {
        internal static string Format(Notice n, ClientCatalog cat, ILabeler lab)
        {
            ClientQuest q = cat.Find(n.QuestId);
            string title = q != null ? q.Title : n.QuestId;
            switch (n.Kind)
            {
                case NoticeKind.Accepted:
                    // the one place every skin shows: the author's name rides on the notice of a quest that names one
                    return q != null && q.Credit.Length > 0 ? ViewText.Say("qst_eng_n_accepted_by", title, q.Credit) : ViewText.Say("qst_eng_n_accepted", title);
                case NoticeKind.Progress:
                {
                    ClientObjective o = q?.FindObjective(n.ObjectiveId);
                    string label = o != null ? ApiJson.Label(o, lab) : n.ObjectiveId;
                    return ViewText.Say("qst_eng_n_progress", label, n.Have, n.Need);
                }
                case NoticeKind.Ready:
                    if (q != null && q.AutoComplete) return ViewText.Say("qst_eng_n_done", title);
                    return q != null && !string.IsNullOrEmpty(q.TurnInName) ? ViewText.Say("qst_eng_n_ready_to", title, q.TurnInName) : ViewText.Say("qst_eng_n_ready", title);
                case NoticeKind.Completed:
                    return ViewText.Say("qst_eng_n_completed", title);
                case NoticeKind.Failed:
                    return ViewText.Say("qst_eng_n_failed", title);
                case NoticeKind.Abandoned:
                    return ViewText.Say("qst_eng_n_abandoned", title);
                default:
                    return EngineText.Resolve(n.Text ?? "");
            }
        }
    }
}
