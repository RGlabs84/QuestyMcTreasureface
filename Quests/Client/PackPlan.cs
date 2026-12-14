// Ported from VALtimaOnline: Quests/Game/QuestInventory.cs (the checking half) and Quests/Core/Rules/PackPlanner.cs.
// Changed: plain inventory only (no backpacks, so no PackStack.Elsewhere); the plan names WHICH stacks to take from, so the
// pack code removes exactly what was checked; a take line is checked against what the lines before it left (two lines for
// the same item cannot both be met by the same wood); the reason is a 9L token and its words, not an English sentence.
using System;
using System.Collections.Generic;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Client
{
    // WHAT A HAND-IN WILL DO TO THE PACK, decided with no game: plain data in, a plan out. PlayerPack (the thin half) turns the
    // game's Inventory into the stacks below and carries the plan out; nothing here knows Unity or Valheim, so the rules are
    // checked offline (tools/quest-offline/PackTests.cs).
    //
    // The stacking rules are Valheim's own (libs-Tools Decompiled_1.0.32 assembly_valheim/Inventory.cs): an item joins a stack
    // only if it has the same name and the same quality (FindFreeStackItem, :543) and that stack is below its maximum; every
    // stack uses one slot (CanAddItem, :93, counts width * height - stacks); an item with a maximum stack of 1 never stacks.
    internal enum PackProblem
    {
        None,

        /// <summary>The pack holds fewer of an item than a line asks for.</summary>
        Missing,

        /// <summary>The items are all there, but the worst case of the reward does not fit once they are gone.</summary>
        NoRoom
    }

    /// <summary>Take this many from the stack at this place in the list the plan was made from.</summary>
    internal struct PackRemoval
    {
        internal int Index;
        internal int Amount;
    }

    internal sealed class PackPlan
    {
        internal PackProblem Problem;

        /// <summary>The item the plan stopped at (the name the stacks and lines were given with), with how many the pack holds and
        /// how many were asked for. For NoRoom, Have is 0 and Need the count of the reward line that did not fit.</summary>
        internal string Name = "";
        internal int Have;
        internal int Need;

        /// <summary>Empty when the plan is not Ok, and for a hand-in that only checks.</summary>
        internal readonly List<PackRemoval> Removals = new List<PackRemoval>();

        internal bool Ok => Problem == PackProblem.None;

        // The 9L token that says why (QText.L in the game). "$1 $2 $3" are the words ReasonWords returns, in that order.
        //   qst_pack_missing  "You have $1 $2, and $3 are needed."     $1 have, $2 item name, $3 needed
        //   qst_pack_full     "Your pack is full: there is no room for $1."   $1 item name
        internal string ReasonKey => Problem == PackProblem.Missing ? "qst_pack_missing" : Problem == PackProblem.NoRoom ? "qst_pack_full" : "";

        /// <summary>The words that fill the reason's $1.., with the item's name turned into the player's language by `label`.</summary>
        internal object[] ReasonWords(Func<string, string> label)
        {
            string what = label != null ? label(Name) : Name;
            if (Problem == PackProblem.Missing) return new object[] { Have, what, Need };
            if (Problem == PackProblem.NoRoom) return new object[] { what };
            return new object[0];
        }
    }

    internal static class PackPlanning
    {
        /// <summary>How many of an item the pack holds at this quality ("at least", or exactly when `exact`).</summary>
        internal static int Count(IList<PackStack> pack, string name, int quality, bool exact)
        {
            int n = 0;
            foreach (PackStack s in pack)
                if (s.Stack > 0 && Fits(s, name, quality, exact)) n += s.Stack;
            return n;
        }

        // Every take line is met or nothing is taken. The order:
        //   1. the lines that take, one after the other, each from what the lines before it left, in the order the stacks are given;
        //   2. the lines that only check (Keep), against what is left after step 1 (an item a hand-in must keep is never one it takes);
        //   3. the worst case of the reward, against the slots and the stack room the pack has after step 1.
        // `pack` is in the order the items should be taken from. `totalSlots` is the pack's width times its height.
        internal static PackPlan Plan(IList<PackStack> pack, int totalSlots, IList<PackTake> takes, IList<PackGive> gives)
        {
            var plan = new PackPlan();
            var left = new int[pack.Count];
            for (int i = 0; i < pack.Count; i++) left[i] = Math.Max(0, pack[i].Stack);
            var taken = new int[pack.Count];

            if (takes != null)
            {
                foreach (PackTake t in takes)
                {
                    if (t == null || t.Keep || t.Count <= 0) continue;
                    int have = HaveLeft(pack, left, t);
                    if (have < t.Count) return Fail(plan, PackProblem.Missing, t.Name, have, t.Count);
                    int remaining = t.Count;
                    for (int i = 0; i < pack.Count && remaining > 0; i++)
                    {
                        if (left[i] <= 0 || !Fits(pack[i], t.Name, t.Quality, t.Exact)) continue;
                        int n = Math.Min(left[i], remaining);
                        left[i] -= n;
                        taken[i] += n;
                        remaining -= n;
                    }
                }
                foreach (PackTake t in takes)
                {
                    if (t == null || !t.Keep || t.Count <= 0) continue;
                    int have = HaveLeft(pack, left, t);
                    if (have < t.Count) return Fail(plan, PackProblem.Missing, t.Name, have, t.Count);
                }
            }

            // what the pack looks like once the items are gone: only stacks with something in them, each with its room
            var stacks = new List<PackStack>();
            for (int i = 0; i < pack.Count; i++)
            {
                if (left[i] <= 0) continue;
                PackStack s = pack[i];
                s.Stack = left[i];
                stacks.Add(s);
            }

            int free = totalSlots - stacks.Count;
            if (gives != null)
            {
                foreach (PackGive g in gives)
                {
                    if (g == null || g.Count <= 0) continue;
                    int max = Math.Max(1, g.MaxStack);
                    int remaining = g.Count;
                    for (int i = 0; i < stacks.Count && remaining > 0; i++)
                    {
                        PackStack s = stacks[i];
                        int cap = Math.Max(s.MaxStack, 1);
                        if (cap <= 1 || s.Name != g.Name || s.Quality != g.Quality || s.Stack >= cap) continue;
                        int n = Math.Min(cap - s.Stack, remaining);
                        s.Stack += n;
                        remaining -= n;
                        stacks[i] = s;
                    }
                    int newStacks = max <= 1 ? remaining : (remaining + max - 1) / max;
                    if (newStacks > free) return Fail(plan, PackProblem.NoRoom, g.Name, 0, g.Count);
                    free -= newStacks;
                    for (int i = 0; i < newStacks; i++)
                    {
                        int n = Math.Min(max, remaining);
                        stacks.Add(new PackStack { Name = g.Name, Quality = g.Quality, Stack = n, MaxStack = max });
                        remaining -= n;
                    }
                }
            }

            for (int i = 0; i < pack.Count; i++)
                if (taken[i] > 0) plan.Removals.Add(new PackRemoval { Index = i, Amount = taken[i] });
            return plan;
        }

        private static PackPlan Fail(PackPlan plan, PackProblem problem, string name, int have, int need)
        {
            plan.Problem = problem;
            plan.Name = name ?? "";
            plan.Have = have;
            plan.Need = need;
            plan.Removals.Clear();
            return plan;
        }

        private static int HaveLeft(IList<PackStack> pack, int[] left, PackTake t)
        {
            int have = 0;
            for (int i = 0; i < pack.Count; i++)
                if (left[i] > 0 && Fits(pack[i], t.Name, t.Quality, t.Exact)) have += left[i];
            return have;
        }

        private static bool Fits(PackStack s, string name, int quality, bool exact) => s.Name == name && (exact ? s.Quality == quality : s.Quality >= quality);
    }
}
