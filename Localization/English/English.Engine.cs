using System.Collections.Generic;

namespace QuestMod
{
    internal static partial class QEnglish
    {
        // The quest ENGINE's own phrases (Quests/Engine/**): why a request was refused, why a quest is locked, what a giver with nothing to
        // offer says, a notice. The engine runs on the server, which does not know the player's language, so it sends these as TOKENS
        // ("qst_eng_wait|d3725", the format and its rules are in Quests/Engine/Api/EngineText.cs) and the CLIENT draws them here, in its
        // own language. $1, $2 are the token's arguments: a quest's title or a name (the author's own words, shown as sent), a number, a
        // length of time (already worded), or another phrase of this area. Quotation marks around a title are part of the phrase.
        internal static readonly Dictionary<string, string> Engine = new Dictionary<string, string>
        {
            // a giver with nothing to offer, and a quest the files no longer hold
            { "qst_eng_nothing", "I have nothing for you at the moment." },
            { "qst_eng_retired", "This quest is no longer available. You can abandon it." },

            // why a request was refused
            { "qst_eng_not_available", "That quest is not available right now." },
            { "qst_eng_have_it", "You already have that quest." },
            { "qst_eng_ask_giver", "Ask the one who offers it." },
            { "qst_eng_not_giver", "That is not who offers this." },
            { "qst_eng_wait", "You must wait $1 before taking that again." },
            { "qst_eng_done_already", "You have already done that." },
            { "qst_eng_not_yet", "You cannot take that yet." },
            { "qst_eng_too_many_one", "You already have $1 quest in progress." },
            { "qst_eng_too_many", "You already have $1 quests in progress." },
            { "qst_eng_not_on", "You are not on that quest." },
            { "qst_eng_not_takes_in", "That is not who takes this in." },
            { "qst_eng_unfinished", "You have not finished everything yet." },
            { "qst_eng_choose_first", "Choose your reward first." },
            { "qst_eng_handin_invalid", "That hand-in is not valid any more." },
            { "qst_eng_handin_late", "That hand-in took too long and was cancelled." },
            { "qst_eng_handin_failed", "You could not hand that in." },
            { "qst_eng_no_longer_on", "You are no longer on that quest." },

            // a quest in the player's journal changed in the quest files ($1 is its title)
            { "qst_eng_changed_restart", "\"$1\" has changed and starts again." },
            { "qst_eng_changed_complete", "\"$1\" has changed and is counted as finished." },
            { "qst_eng_changed_removed", "\"$1\" has changed and was removed from your journal." },

            // why a quest is locked: what it requires ($1 is a quest's title, a name, a number, or a tier)
            { "qst_eng_req_any_none", "Requires one of several things" },
            { "qst_eng_req_any", "Requires one of: $1" },
            { "qst_eng_list", "$1; $2" },
            { "qst_eng_req_finished", "Requires finishing \"$1\"" },
            { "qst_eng_req_not_finished", "You have already finished \"$1\"" },
            { "qst_eng_req_active", "Requires \"$1\" to be in progress" },
            { "qst_eng_req_not_active", "\"$1\" is in progress" },
            { "qst_eng_req_cooldown", "Requires \"$1\" to be waiting to repeat" },
            { "qst_eng_req_not_cooldown", "\"$1\" is still waiting to repeat" },
            { "qst_eng_req_objs_done", "Requires the objectives of \"$1\" to be done" },
            { "qst_eng_req_not_objs_done", "The objectives of \"$1\" are already done" },
            { "qst_eng_req", "Requires $1" },
            { "qst_eng_req_no_flag", "Not for those who are $1" },
            { "qst_eng_req_no_world", "Not while $1" },
            { "qst_eng_req_no_player", "Not for those with $1" },
            { "qst_eng_req_tier", "Requires $1 $2" },
            { "qst_eng_req_skill", "Requires $1 $2" },
            { "qst_eng_skill_too_high", "$1 is too high for this" },
            { "qst_eng_req_items", "Requires $1 $2" },
            { "qst_eng_no_item", "Not while carrying $1" },
            { "qst_eng_req_season", "Only in $1" },
            { "qst_eng_not_checkable", "Cannot be checked yet" },
            { "qst_eng_req_unknown", "Unknown requirement" },

            // the ten tiers of a skill, from level 30 in steps of ten
            { "qst_eng_tier_0", "Thrall" },
            { "qst_eng_tier_1", "Freedman" },
            { "qst_eng_tier_2", "Karl" },
            { "qst_eng_tier_3", "Bondi" },
            { "qst_eng_tier_4", "Drengr" },
            { "qst_eng_tier_5", "Huscarl" },
            { "qst_eng_tier_6", "Hersir" },
            { "qst_eng_tier_7", "Thane" },
            { "qst_eng_tier_8", "Jarl" },
            { "qst_eng_tier_9", "Einherjar" },

            // a notice: $1 is a quest's title or an objective's label, $2 and $3 as said
            { "qst_eng_n_accepted", "Quest accepted: $1" },
            { "qst_eng_n_accepted_by", "Quest accepted: $1 (by $2)" },
            { "qst_eng_n_progress", "$1: $2/$3" },
            { "qst_eng_n_done", "$1: done" },
            { "qst_eng_n_ready", "$1: ready to hand in" },
            { "qst_eng_n_ready_to", "$1: ready to hand in to $2" },
            { "qst_eng_n_completed", "Quest complete: $1" },
            { "qst_eng_n_failed", "Quest failed: $1" },
            { "qst_eng_n_abandoned", "Quest abandoned: $1" },
        };
    }
}
