// Came from VALtimaOnline, Quests/Core/Model/RewardDef.cs.
// Changed: namespace only.
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // What completing a quest gives. Applied once per completion through the grant ledger (State/GrantLedger.cs): the server resolves chances
    // and random picks first, so a grant is a fixed list that can be sent again until the client acknowledges it.
    internal enum RewardKind
    {
        Item,
        SkillXp,
        SkillBoost,
        Flag,
        PlayerKey,
        RandomOne,
        ChooseOne
    }

    internal sealed class RewardDef
    {
        internal RewardKind Kind;
        internal SourcePos Pos;

        // Item (coins: N is an Item of the prefab "Coins")
        internal string Prefab;
        internal int Count = 1;
        internal int Quality = 1;

        // SkillXp, SkillBoost
        internal string Skill;
        internal double Amount;
        internal double Percent;
        internal int Minutes;

        // Flag, PlayerKey
        internal string Name;

        /// <summary>
        /// The words a player reads for this reward when it is one of the options of a `choose_one` (`label:`). An item option is named by its item and
        /// a skill option by its skill; a flag has no name of its own, so a choice between flags (a side to take) needs a label. Without one the flag's
        /// own name is shown, its underscores as spaces.
        /// </summary>
        internal string Label;

        // RandomOne, ChooseOne
        internal List<RewardDef> Options = new List<RewardDef>();

        /// <summary>Any entry: the chance (percent) that it is given at all. 100 = always.</summary>
        internal double Chance = 100;

        /// <summary>Inside RandomOne: this entry's share.</summary>
        internal double Weight = 1;

        /// <summary>The shipped prefab for "coins: N". Valheim's coin item.</summary>
        internal const string CoinsPrefab = "Coins";

        internal bool HasItems()
        {
            if (Kind == RewardKind.Item) return true;
            foreach (RewardDef o in Options)
                if (o.HasItems()) return true;
            return false;
        }
    }
}
