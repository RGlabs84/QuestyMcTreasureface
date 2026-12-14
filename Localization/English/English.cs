using System.Collections.Generic;

namespace QuestMod
{
    // The English source of every word the mod shows, one dictionary per area, each in its own file beside this one
    // (English.<Area>.cs). Key names: qst_<name>, lower case letters, digits and underscores only (Valheim ends a token at a
    // space or any punctuation mark, so no apostrophes, dots or dashes). A value may hold $1, $2 ... for words put in at run
    // time (QText.L(key, a, b)). Translations/English/quests.json must say exactly the same (tools/check_translations.py).
    internal static partial class QEnglish
    {
        internal static IEnumerable<Dictionary<string, string>> Areas
        {
            get
            {
                yield return Ui;
                yield return Givers;
                yield return Quests;
                yield return Engine;
                yield return Treasure;
                yield return Board;
            }
        }

        // The words every window of the mod shares, and the pinned-quest readout's. In VikingOS these lived in its Common and
        // Hud areas; the ten translation files exported with the quest system already carried them.
        internal static readonly Dictionary<string, string> Ui = new Dictionary<string, string>
        {
            { "qst_ui_close", "Close" },
            { "qst_ui_close_tip", "Close this window. Esc does the same." },
            { "qst_ui_footer", "Esc closes · drag by any empty part to move" },
            { "qst_ui_journal_tip", "Open or close the quest journal." },
            { "qst_hud_preview_title", "Pinned quests" },
            { "qst_hud_preview_objective", "Tick a quest in the journal" },
            { "qst_hud_more", "+$1 more" },
            { "qst_hud_more_pinned", "+$1 more pinned" },
        };
    }
}
