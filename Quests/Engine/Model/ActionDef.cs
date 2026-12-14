// Came from VALtimaOnline, Quests/Core/Model/ActionDef.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // A side effect on a quest's lifecycle (on_accept, on_complete, on_abandon, on_fail, on_death). The server runs the ones that change
    // state (flags, quests) itself; the ones that show something or touch the player (message, player keys, items) travel to the client in
    // the grant, so they are applied once like a reward.
    internal enum ActionKind
    {
        Message,
        Notice,
        AddPin,
        Ping,
        GiveQuest,
        SetFlag,
        ClearFlag,
        PlayerKeyAdd,
        PlayerKeyRemove,
        GiveItem,
        TakeItem,
        CompleteQuest,
        AbandonQuest,
        Spawn,
        Teleport
    }

    internal sealed class ActionDef
    {
        internal ActionKind Kind;
        internal SourcePos Pos;

        /// <summary>The text of a message or notice; or the name of a flag or key; or a quest id (give_quest, complete_quest, abandon_quest).</summary>
        internal string Text;

        internal bool Force;

        // GiveItem, TakeItem, Spawn
        internal string Prefab;
        internal int Count = 1;
        internal int Stars;

        // AddPin, Ping, Spawn, Teleport
        internal string Place;
        internal double? AtX;
        internal double? AtZ;
        internal string Label;

        // Actions the engine runs in this build; the others parse and are ignored with a warning.
        internal bool IsActive
        {
            get
            {
                switch (Kind)
                {
                    case ActionKind.Message:
                    case ActionKind.Notice:
                    case ActionKind.GiveQuest:
                    case ActionKind.SetFlag:
                    case ActionKind.ClearFlag:
                    case ActionKind.PlayerKeyAdd:
                    case ActionKind.PlayerKeyRemove:
                    case ActionKind.GiveItem:
                    case ActionKind.CompleteQuest:
                    case ActionKind.AbandonQuest:
                        return true;
                    default:
                        return false;
                }
            }
        }

        internal static string KindName(ActionKind kind)
        {
            switch (kind)
            {
                case ActionKind.AddPin: return "add_pin";
                case ActionKind.GiveQuest: return "give_quest";
                case ActionKind.SetFlag: return "set_flag";
                case ActionKind.ClearFlag: return "clear_flag";
                case ActionKind.PlayerKeyAdd: return "player_key_add";
                case ActionKind.PlayerKeyRemove: return "player_key_remove";
                case ActionKind.GiveItem: return "give_item";
                case ActionKind.TakeItem: return "take_item";
                case ActionKind.CompleteQuest: return "complete_quest";
                case ActionKind.AbandonQuest: return "abandon_quest";
                default: return kind.ToString().ToLowerInvariant();
            }
        }

        internal static bool TryParseKind(string name, out ActionKind kind)
        {
            switch ((name ?? "").Trim().ToLowerInvariant())
            {
                case "message": kind = ActionKind.Message; return true;
                case "notice": kind = ActionKind.Notice; return true;
                case "add_pin": kind = ActionKind.AddPin; return true;
                case "ping": kind = ActionKind.Ping; return true;
                case "give_quest": kind = ActionKind.GiveQuest; return true;
                case "set_flag": kind = ActionKind.SetFlag; return true;
                case "clear_flag": kind = ActionKind.ClearFlag; return true;
                case "player_key_add": kind = ActionKind.PlayerKeyAdd; return true;
                case "player_key_remove": kind = ActionKind.PlayerKeyRemove; return true;
                case "give_item": kind = ActionKind.GiveItem; return true;
                case "take_item": kind = ActionKind.TakeItem; return true;
                case "complete_quest": kind = ActionKind.CompleteQuest; return true;
                case "abandon_quest": kind = ActionKind.AbandonQuest; return true;
                case "spawn": kind = ActionKind.Spawn; return true;
                case "teleport": kind = ActionKind.Teleport; return true;
                default: kind = ActionKind.Message; return false;
            }
        }
    }
}
