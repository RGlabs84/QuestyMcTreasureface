// Came from VALtimaOnline, Quests/Core/Rules/PackPlanner.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // WILL THE PLAYER'S PACK TAKE THE REWARD. The claim is refused when the reward does not fit ("your backpack is full"; the user's call D6),
    // so the hand-in checks, BEFORE anything leaves the pack, that the items asked for are there and that the reward fits once they are gone. The
    // check is done on the player's own game, from a snapshot of the pack, by the same stacking rules Valheim's Inventory.AddItem follows: an item
    // stacks only with the same item of the same quality, every stack takes one slot, and a stack holds at most the item's maximum.
    internal struct PackStack
    {
        internal string Name;
        internal int Quality;
        internal int Stack;
        internal int MaxStack;

        /// <summary>In a carried backpack: it can be handed in, but a reward never lands there, so it is not room.</summary>
        internal bool Elsewhere;
    }

    internal sealed class PackTake
    {
        internal string Name;
        internal int Count;

        /// <summary>The quality wanted: at least this, or exactly this when Exact.</summary>
        internal int Quality = 1;
        internal bool Exact;

        /// <summary>Only check that the items are there; do not take them.</summary>
        internal bool Keep;
    }

    internal sealed class PackGive
    {
        internal string Name;
        internal int Count;
        internal int Quality = 1;
        internal int MaxStack = 1;
    }

    internal sealed class PackFit
    {
        internal bool Ok;

        /// <summary>The item the pack lacks, with how many it has and how many were asked for.</summary>
        internal string MissingName;
        internal int Have;
        internal int Need;

        /// <summary>The items asked for are all there, but the reward does not fit once they are taken.</summary>
        internal bool NoRoom;
    }

    internal static class PackPlanner
    {
        internal static PackFit Check(IList<PackStack> pack, int totalSlots, IList<PackTake> takes, IList<PackGive> gives)
        {
            var stacks = new List<PackStack>(pack);

            foreach (PackTake t in takes)
            {
                int have = 0;
                foreach (PackStack s in stacks)
                    if (Matches(s, t)) have += s.Stack;
                if (have < t.Count) return new PackFit { MissingName = t.Name, Have = have, Need = t.Count };
            }

            // taken in pack order, the way Inventory.RemoveItem walks it
            foreach (PackTake t in takes)
            {
                if (t.Keep) continue;
                int remaining = t.Count;
                for (int i = 0; i < stacks.Count && remaining > 0; i++)
                {
                    PackStack s = stacks[i];
                    if (!Matches(s, t)) continue;
                    int n = Math.Min(s.Stack, remaining);
                    s.Stack -= n;
                    remaining -= n;
                    stacks[i] = s;
                }
                stacks.RemoveAll(s => s.Stack <= 0);
            }

            stacks.RemoveAll(s => s.Elsewhere);   // what is left in the backpacks is neither a slot nor stack space of the inventory
            int free = totalSlots - stacks.Count;
            foreach (PackGive g in gives)
            {
                int max = Math.Max(1, g.MaxStack);
                int remaining = g.Count;
                for (int i = 0; i < stacks.Count && remaining > 0; i++)
                {
                    PackStack s = stacks[i];
                    if (s.Name != g.Name || s.Quality != g.Quality || s.Stack >= Math.Max(s.MaxStack, 1)) continue;
                    int n = Math.Min(Math.Max(s.MaxStack, 1) - s.Stack, remaining);
                    s.Stack += n;
                    remaining -= n;
                    stacks[i] = s;
                }
                int newStacks = (remaining + max - 1) / max;
                if (newStacks > free) return new PackFit { NoRoom = true, MissingName = g.Name, Need = g.Count };
                free -= newStacks;
                for (int i = 0; i < newStacks; i++)
                {
                    int n = Math.Min(max, remaining);
                    stacks.Add(new PackStack { Name = g.Name, Quality = g.Quality, Stack = n, MaxStack = max });
                    remaining -= n;
                }
            }
            return new PackFit { Ok = true };
        }

        private static bool Matches(PackStack s, PackTake t) => s.Name == t.Name && (t.Exact ? s.Quality == t.Quality : s.Quality >= t.Quality);
    }
}
