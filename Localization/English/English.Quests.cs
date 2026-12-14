using System.Collections.Generic;

namespace QuestMod
{
    internal static partial class QEnglish
    {
        // The quest dialog, the quest journal and the pinned-quest readout (Quests/*.cs): the mod's own words AROUND the quests only.
        // A quest's title, text, objectives, rewards' names, a giver's name and lines come from the quest source (a server's quest
        // data) and are shown as sent, never put through here. Nothing in this area travels between machines.
        internal static readonly Dictionary<string, string> Quests = new Dictionary<string, string>
        {
            // window titles (drawn in capitals)
            { "qst_title_quests", "Quests" },
            { "qst_title_journal", "Journal" },

            // the giver's dialog
            { "qst_greeting", "Well met, $1." },
            { "qst_tag_progress", "In progress" },
            { "qst_tag_locked", "Locked" },
            { "qst_ready_to_hand_in", "Ready to hand in" },
            { "qst_cooldown", "Available again in $1." },
            { "qst_choose_reward", "Choose your reward:" },
            { "qst_reward_pick_tip", "Choose this reward." },
            { "qst_accept", "Accept" },
            { "qst_accept_tip", "Take this quest." },
            { "qst_decline", "Decline" },
            { "qst_decline_tip", "Turn this quest down." },
            { "qst_complete", "Complete" },
            { "qst_complete_tip", "Hand the quest in and take your reward." },
            { "qst_complete_wait_tip", "Finish every objective first, then hand the quest in." },

            // the journal
            { "qst_tab_active", "Quests $1" },
            { "qst_tab_active_tip", "The quests you have taken and not yet finished." },
            { "qst_tab_finished", "Finished $1" },
            { "qst_tab_finished_tip", "The quests you have finished." },
            { "qst_pin_hint", "Tick a quest to pin it to your screen." },
            { "qst_none_active", "No quests in progress." },
            { "qst_none_finished", "Nothing finished yet." },
            { "qst_done_times", "$1  x$2" },
            { "qst_mark_ready", "ready" },
            { "qst_mark_gone", "gone" },
            { "qst_tick_pin_tip", "Pin this quest to your screen." },
            { "qst_tick_unpin_tip", "Take this quest off your screen." },
            { "qst_find_work", "Speak with the people of the land to find work." },
            { "qst_pick", "Pick a quest to read it." },
            { "qst_tag_gone", "No longer available" },
            { "qst_tag_pinned", "Pinned" },
            { "qst_given_by", "Given by $1" },
            { "qst_given_by_town", "Given by $1 ($2)" },
            { "qst_given_by_unknown", "Giver unknown" },
            { "qst_hand_in_to", "Hand in to $1" },
            { "qst_hand_in_to_hint", "Hand in to $1 ($2)" },
            { "qst_time_left", "Time left: $1" },
            { "qst_reward_line", "Reward: $1" },
            { "qst_pin", "Pin to screen" },
            { "qst_pin_tip", "Show this quest on your screen." },
            { "qst_unpin", "Unpin" },
            { "qst_unpin_tip", "Take this quest off your screen." },
            { "qst_abandon", "Abandon" },
            { "qst_abandon_tip", "Give this quest up. You are asked to click again to be sure." },
            { "qst_abandon_again", "Click again to abandon" },
            { "qst_abandon_again_tip", "Click once more to give this quest up." },

            // the journal's footer: $1 is the keys that close it, from the player's settings ("J, L or Esc")
            { "qst_journal_footer", "$1 closes · drag by any empty part to move" },
            { "qst_keys_or", "$1 or $2" },

            // messages at the top left of the screen
            { "qst_no_journal", "No quest journal yet - the world may have quests switched off." },

            // the pinned-quest readout on the HUD
            { "qst_track_ready_to", "Ready - hand in to $1" },

            // lengths of time ("1 h 5 min")
            { "qst_dur_h", "$1 h" },
            { "qst_dur_h_min", "$1 h $2 min" },
            { "qst_dur_min", "$1 min" },
            { "qst_dur_min_s", "$1 min $2 s" },
            { "qst_dur_s", "$1 s" },

            // a reward as a phrase (the item or skill name inside it is the quest's)
            { "qst_reward_item", "$1 $2" },
            { "qst_reward_an_item", "an item" },
            { "qst_reward_skill_xp", "$1 experience" },
            { "qst_reward_xp", "experience" },
            { "qst_reward_random", "one of $1" },
            { "qst_reward_surprise", "a surprise" },
            { "qst_reward_choose", "your choice of $1" },
            { "qst_reward_choice", "a choice" },
            { "qst_reward_something", "something" },
            { "qst_reward_chance", "$1 ($2%)" },
            { "qst_credit", "Quest by $1" },

            // the player's own pack, as the quest system touches it (Quests/Client/PlayerPack.cs): why a hand-in or a reward cannot be done.
            // $1.. are filled in by the code: how many and which item (the item's name is the game's own, in the player's language).
            { "qst_pack_none", "Your pack cannot be reached right now." },
            { "qst_pack_no_player", "You have no character yet." },
            { "qst_pack_unknown_item", "This game does not know the item \"$1\"." },
            { "qst_pack_missing", "You have $1 $2, and $3 are needed." },
            { "qst_pack_full", "Your pack is full: there is no room for $1." },
            { "qst_pack_bad_grant", "This reward could not be read, so it was not given." },
            { "qst_pack_changed", "Your pack changed while it was being checked. Try again." },
        };
    }
}
