// Came from VALtimaOnline, Quests/Core/Rules/RewardResolver.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // TURNS A QUEST'S REWARD DEFINITIONS INTO A FIXED LIST. Chances and random picks are settled HERE, on the server, so the grant that is sent to
    // the client (and sent again until acknowledged) is the same list every time, and a client cannot re-roll. `choose_one` is the player's pick at
    // the turn-in; `random_one` is the server's, by weight.
    internal sealed class ResolvedRewards
    {
        internal readonly List<GrantLine> Lines = new List<GrantLine>();

        /// <summary>Server-side flags to set (a `flag:` reward).</summary>
        internal readonly List<string> Flags = new List<string>();

        internal bool HasItems
        {
            get
            {
                foreach (GrantLine l in Lines)
                    if (l.Kind == GrantKind.Item) return true;
                return false;
            }
        }
    }

    internal static class RewardResolver
    {
        // The number of choices the player must pick between, or 0 when there is no `choose_one` at the top level.
        internal static int ChoiceCount(QuestDef quest)
        {
            foreach (RewardDef r in quest.Rewards)
                if (r.Kind == RewardKind.ChooseOne) return r.Options.Count;
            return 0;
        }

        internal static ResolvedRewards Resolve(IEnumerable<RewardDef> rewards, IRandom rng, int choice)
        {
            var result = new ResolvedRewards();
            foreach (RewardDef r in rewards) Add(r, rng, choice, result);
            return result;
        }

        private static void Add(RewardDef r, IRandom rng, int choice, ResolvedRewards into)
        {
            if (r.Chance < 100 && rng.NextDouble() * 100.0 >= r.Chance) return;
            switch (r.Kind)
            {
                case RewardKind.Item:
                    into.Lines.Add(new GrantLine { Kind = GrantKind.Item, Name = r.Prefab, Count = Math.Max(1, r.Count), Quality = Math.Max(1, r.Quality) });
                    break;
                case RewardKind.SkillXp:
                    into.Lines.Add(new GrantLine { Kind = GrantKind.SkillXp, Name = r.Skill, Amount = r.Amount });
                    break;
                case RewardKind.Flag:
                    if (!into.Flags.Contains(r.Name)) into.Flags.Add(r.Name);
                    break;
                case RewardKind.PlayerKey:
                    into.Lines.Add(new GrantLine { Kind = GrantKind.KeyAdd, Name = r.Name });
                    break;
                case RewardKind.RandomOne:
                    RewardDef picked = PickWeighted(r.Options, rng);
                    if (picked != null) AddUnchanced(picked, rng, choice, into);
                    break;
                case RewardKind.ChooseOne:
                    if (choice >= 0 && choice < r.Options.Count) AddUnchanced(r.Options[choice], rng, choice, into);
                    break;
                // skill_boost: not given in this build (the validator warns)
            }
        }

        // A chosen or picked entry is given as it is: its own chance was part of the pick, not a second roll.
        private static void AddUnchanced(RewardDef r, IRandom rng, int choice, ResolvedRewards into)
        {
            if (r.Chance >= 100)
            {
                Add(r, rng, choice, into);
                return;
            }
            var copy = (RewardDef)CloneWithFullChance(r);
            Add(copy, rng, choice, into);
        }

        private static RewardDef CloneWithFullChance(RewardDef r)
        {
            return new RewardDef
            {
                Kind = r.Kind,
                Pos = r.Pos,
                Prefab = r.Prefab,
                Count = r.Count,
                Quality = r.Quality,
                Skill = r.Skill,
                Amount = r.Amount,
                Percent = r.Percent,
                Minutes = r.Minutes,
                Name = r.Name,
                Label = r.Label,
                Options = r.Options,
                Chance = 100,
                Weight = r.Weight
            };
        }

        private static RewardDef PickWeighted(List<RewardDef> options, IRandom rng)
        {
            double total = 0;
            foreach (RewardDef o in options) total += Math.Max(0, o.Weight);
            if (total <= 0 || options.Count == 0) return options.Count > 0 ? options[rng.Next(options.Count)] : null;
            double roll = rng.NextDouble() * total;
            foreach (RewardDef o in options)
            {
                roll -= Math.Max(0, o.Weight);
                if (roll < 0) return o;
            }
            return options[options.Count - 1];
        }
    }
}
