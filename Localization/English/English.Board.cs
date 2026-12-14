using System.Collections.Generic;

namespace QuestMod
{
    internal static partial class QEnglish
    {
        // The notice board (ASSET-001, milestone 8a): its name under the crosshair and in the hammer's build menu, its description there, and every answer
        // its two admin commands and the server give (Quests\Server\NoticeBoardNet.cs). The server answers with a token and its words; the admin's own game
        // draws them in the admin's language. The log keeps the English.
        internal static readonly Dictionary<string, string> Board = new Dictionary<string, string>
        {
            { "qst_board_name", "Notice board" },
            { "qst_board_desc", "A village notice board where quests are posted. It is a quest giver: bind it with quest_bind while looking at it. Admins only." },
            { "qst_board_placed", "Notice board placed and bound as the giver $1." },
            { "qst_board_removed", "Notice board removed (giver bindings dropped: $1)." },
            { "qst_board_not_admin", "Only an admin of this server may place or remove a notice board." },
            { "qst_board_no_book", "The quest book is not running on this server (the setting Quest Book is not Files, or the world is still loading)." },
            { "qst_board_bad_id", "$1 is not a usable giver id: lower case letters, digits, underscore, dot and minus." },
            { "qst_board_bad_place", "The place sent for the notice board is not a place in the world." },
            { "qst_board_not_registered", "This server has no notice board to place: see its log." },
            { "qst_board_unknown_object", "The server does not know that object." },
            { "qst_board_not_board", "That is not a notice board." },
            { "qst_board_unknown_request", "The server does not know the request $1." },
            { "qst_board_usage_place", "quest_board_place <giver id> [role|-] [town|-] [name...]: a notice board in front of you, facing you, bound as that giver." },
            { "qst_board_no_player", "Join a world and stand in it first." },
            { "qst_board_look", "Look at a notice board within reach first." },
            { "qst_board_sent", "Sent to the server; its answer appears here." },
            { "qst_board_not_sent", "The request could not be sent to the server." },
        };
    }
}
