using System.Collections.Generic;

namespace QuestMod
{
    internal static partial class QEnglish
    {
        // The treasure maps' words (Quests/Treasure/*): the seven map names and what a map says, the biome names, and every line the server shows a player. The server never
        // sends a sentence: it sends one of these TOKENS (and up to two words for it), and the client draws it in its own language (Quests/Treasure/TreasureClient.cs).
        // $1, $2 are words put in at run time: a map's name (itself a token, drawn first), a biome's name, a level.
        internal static readonly Dictionary<string, string> Treasure = new Dictionary<string, string>
        {
            // the seven maps, named for the land they lead into (our own names, 2026-12-13: the owner's d05 took out the borrowed ones), and what any of them says
            { "qst_tr_map_0", "Meadows Treasure Map" },
            { "qst_tr_map_1", "Black Forest Treasure Map" },
            { "qst_tr_map_2", "Swamp Treasure Map" },
            { "qst_tr_map_3", "Mountain Treasure Map" },
            { "qst_tr_map_4", "Plains Treasure Map" },
            { "qst_tr_map_5", "Mistlands Treasure Map" },
            { "qst_tr_map_6", "Far Lands Treasure Map" },
            { "qst_tr_map_desc", "A map drawn on a hide, for treasure buried somewhere in the world. Use it to read it: the spot is marked on your map. Dig there with a pickaxe or a hoe." },
            { "qst_tr_tip", "Treasure: $1, level $2" },
            { "qst_tr_chest_name", "Treasure Chest" },

            // the biome of each level
            { "qst_tr_biome_0", "Meadows" },
            { "qst_tr_biome_1", "Black Forest" },
            { "qst_tr_biome_2", "Swamp" },
            { "qst_tr_biome_3", "Mountain" },
            { "qst_tr_biome_4", "Plains" },
            { "qst_tr_biome_5", "Mistlands" },
            { "qst_tr_biome_6", "Ashlands" },

            // reading a map and digging
            { "qst_tr_read_shown", "The treasure is marked on your map. Take a pickaxe or a hoe and dig there." },
            { "qst_tr_blank", "This map is blank: this server has no treasure drawn for you on it." },
            { "qst_tr_off", "Treasure maps are not in use on this server." },
            { "qst_tr_no_active", "Use a treasure map first, then dig where it marks the spot." },
            { "qst_tr_dig_begin", "You begin to dig for treasure." },
            { "qst_tr_too_far", "You are too far from the spot to dig for the treasure." },
            { "qst_tr_close_miss", "You dig and dig but no treasure seems to be here." },
            { "qst_tr_on_top", "The chest can't be dug up because you are standing on top of it." },
            { "qst_tr_moved", "You cannot move around while digging up treasure. You will need to start digging anew." },
            { "qst_tr_blocked", "You have found the treasure chest but something is keeping it from being dug up." },
            { "qst_tr_found", "The treasure for this map has already been found." },
            { "qst_tr_chest_up", "You dug up a buried chest!" },

            // the chest
            { "qst_tr_not_yours", "You did not discover this chest!" },
            { "qst_tr_guarded", "You must first kill the guardians before you may open this chest." },
            { "qst_tr_gone", "That chest is gone." },
            { "qst_tr_chest_far", "You are too far from the chest." },
            { "qst_tr_opened", "You take the treasure from the chest." },
            { "qst_tr_busy", "The treasure cannot be handed to you right now. Try again in a moment." },

            // a map found ($1 is the map's name)
            { "qst_tr_got_map", "You find $1." },
        };
    }
}
