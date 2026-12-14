// Came from VALtimaOnline, tools/VALtima.Quests.Tests/ServerTests.cs.
// Changed: namespaces; each method is a [Case] (EngineTests.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using QuestMod.Quests.Engine;

namespace QuestMod.Offline.Engine
{
    // What the server decides about reports before the rules see them (rate, repeats, distance), where an NPC is, and which marker an NPC shows.
    internal static class ServerTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 10, 6, 12, 0, 0, DateTimeKind.Utc);

        [Case]
        private static void Rates()
        {
            T.Section("a believable kill rate");
            var limiter = new KillRateLimiter(5, 10);
            var c = new CharacterRecord("k");
            for (int i = 0; i < 5; i++) T.Check(limiter.Allow(c, T0.AddSeconds(i)), "kill " + (i + 1) + " of 5 in ten seconds is fine");
            T.Check(!limiter.Allow(c, T0.AddSeconds(5)), "the sixth in ten seconds is refused");
            T.Check(!limiter.Allow(c, T0.AddSeconds(9)), "still refused at nine seconds");
            T.Check(limiter.Allow(c, T0.AddSeconds(10.5)), "and allowed once the oldest has left the window");
            T.Check(new KillRateLimiter(5, 10).Allow(new CharacterRecord("z"), T0), "a fresh character starts with room");
            var other = new CharacterRecord("o");
            T.Check(limiter.Allow(other, T0), "each character has their own window");
            var none = new KillRateLimiter(0, 10);
            T.Check(!none.Allow(new CharacterRecord("n"), T0), "a limit of 0 refuses everything");
        }

        [Case]
        private static void Repeats()
        {
            T.Section("a creature dies once");
            var dedupe = new KillDeduper(60);
            T.Check(dedupe.First(10, 20, T0), "the first report of a creature counts");
            T.Check(!dedupe.First(10, 20, T0.AddSeconds(5)), "the same creature again does not");
            T.Check(dedupe.First(10, 21, T0.AddSeconds(5)), "another creature does");
            T.Check(dedupe.First(11, 20, T0.AddSeconds(5)), "another session's creature with the same number does too");
            T.Check(dedupe.First(10, 20, T0.AddSeconds(61)), "an id seen over a minute ago is forgotten (ids are not reused that fast, and the table must not grow)");
            T.Check(dedupe.First(-5, uint.MaxValue, T0.AddSeconds(200)), "negative users and the largest ids are fine");
            T.Check(dedupe.Count <= 3, "old entries are swept: " + dedupe.Count + " kept");
        }

        [Case]
        private static void Distances()
        {
            T.Section("close enough to talk");
            var npc = new Position(100, 30, 100);
            T.Check(Proximity.Within(new Position(105, 30, 100), npc, 10), "5 m away is within 10");
            T.Check(Proximity.Within(new Position(110, 30, 100), npc, 10), "exactly 10 m is within");
            T.Check(!Proximity.Within(new Position(111, 30, 100), npc, 10), "11 m is not");
            T.Check(Proximity.Within(new Position(100, 60, 100), npc, 10), "height is ignored: the first floor of a house");
            T.Check(Proximity.Within(new Position(107, 30, 107), npc, 10), "diagonals count by true distance (9.9 m)");
            T.Check(!Proximity.Within(new Position(108, 30, 108), npc, 10), "11.3 m diagonal is out");
        }

        [Case]
        private static void Directory()
        {
            T.Section("where the NPCs are");
            var store = new QuestStore();
            store.BoundGivers["bound.one"] = new BoundGiver { NpcId = "bound.one", Role = "Smith", Town = "oakridge", Name = "Old Smith", X = 5, Y = 6, Z = 7 };
            var dir = new NpcDirectory(store);
            T.Check(!dir.HasCompiled, "no NPC module: no compiled list");
            T.Eq(dir.Find("bound.one").Name, "Old Smith", "a bound giver is found by its id");
            T.Eq(dir.Find("BOUND.ONE").Role, "Smith", "regardless of case");
            T.Check(dir.Find("nobody") == null && dir.Find(null) == null && dir.Find("") == null, "an unknown or empty id is not found");
            T.Eq(dir.NameOf("bound.one"), "Old Smith", "its name");
            T.Eq(dir.NameOf("nobody"), "nobody", "an unknown id is its own name");

            dir.Compiled = () => new[] { Fixtures.Herald, Fixtures.Huntmaster, new NpcInfo { Id = "bound.one", Name = "Compiled Wins" } };
            T.Check(dir.HasCompiled, "a compiled list");
            T.Eq(dir.Find("bound.one").Name, "Compiled Wins", "the NPC module's entry wins over a bound one with the same id");
            T.Eq(dir.All().Count(), 3, "all: the compiled ones, and a bound one only once");
            T.Eq(dir.All().Count(n => n.Id == "bound.one"), 1, "even when both name it");

            Position? p = dir.PositionOf(Fixtures.Herald);
            T.Check(p != null && p.Value.X == 100 && p.Value.Z == 100, "an NPC's compiled place");
            dir.LivePosition = id => id == "meadowstead.herald" ? new Position(103, 30, 98) : (Position?)null;
            T.Eq(dir.PositionOf(Fixtures.Herald).Value.X, 103f, "its live place when it exists in the world");
            T.Eq(dir.PositionOf(Fixtures.Huntmaster).Value.X, 140f, "and the compiled one when it does not");
            dir.LivePosition = id => throw new InvalidOperationException("the NPC module broke");
            T.Eq(dir.PositionOf(Fixtures.Herald).Value.X, 100f, "a live lookup that throws falls back to the compiled place");
            T.Check(dir.PositionOf(new NpcInfo { Id = "x", HasPosition = false }) == null, "an NPC with no place known has none");
            T.Check(dir.PositionOf(null) == null, "nor does null");

            var bound = new NpcDirectory(store) { BoundPosition = b => new Position(50, 0, 50) };
            T.Eq(bound.PositionOf(bound.Find("bound.one")).Value.X, 50f, "a bound giver is where its object is now");
            var unloaded = new NpcDirectory(store);
            T.Eq(unloaded.PositionOf(unloaded.Find("bound.one")).Value.Z, 7f, "and where it was bound when the object is not loaded");
        }

        [Case]
        private static void Markers()
        {
            T.Section("the marker an NPC shows");
            World w = World.Shipped();
            CharacterRecord p = w.Player();
            NpcInfo[] npcs = { Fixtures.Herald, Fixtures.Huntmaster, Fixtures.Tanner, Fixtures.OtherTanner, new NpcInfo { Id = "plain.npc", Role = "Peasant", Town = "meadowstead" } };
            string M(CharacterRecord c) => string.Join(",", w.Engine.MarkersFor(c, npcs, w.Facts).Select(m => m.NpcId + "=" + m.Marker));

            T.Eq(M(p), "meadowstead.herald=offer,meadowstead.tanner=offer", "a newcomer: the herald and the tanner have something");
            w.Engine.Accept(p, "meadowstead_herald_news", Fixtures.Herald, w.Facts);
            T.Eq(M(p), "meadowstead.herald=progress,meadowstead.huntmaster=progress,meadowstead.tanner=offer", "after accepting: in progress at the herald and at the one who takes it in");
            w.Engine.Talk(p, Fixtures.Huntmaster, w.Facts);
            T.Eq(M(p), "meadowstead.herald=progress,meadowstead.huntmaster=ready,meadowstead.tanner=offer", "ready to hand in at the Huntmaster");
            w.Engine.Accept(p, "meadowstead_tanner_hides", Fixtures.Tanner, w.Facts);
            T.Check(M(p).Contains("meadowstead.tanner=ready"), "a collect-only quest is ready at its giver");
            T.Check(!M(p).Contains("oakridge") && !M(p).Contains("plain.npc"), "an NPC that no giver binds shows nothing");

            w.Engine.AdminComplete(p, "meadowstead_herald_news", w.Facts);
            T.Check(M(p).Contains("meadowstead.huntmaster=offer"), "the next quest waiting at the Huntmaster shows as an offer");
        }

        [Case]
        private static void Dump()
        {
            T.Section("vq dump");
            var c = new CharacterRecord("Steam_1:1") { Name = "Dumped" };
            c.Flags.Add("f");
            c.Done["q"] = new DoneRecord { Count = 2, FirstUtc = T0, LastUtc = T0 };
            JObject o = JObject.Parse(StoreJson.DumpCharacter(c));
            T.Check((string)o["name"] == "Dumped" && (int)o["done"]["q"]["count"] == 2 && o["flags"].Count() == 1, "one character's record as JSON");
        }

        private static PackStack S(string name, int stack, int max = 20, int quality = 1) => new PackStack { Name = name, Stack = stack, MaxStack = max, Quality = quality };

        [Case]
        private static void Packs()
        {
            T.Section("does the reward fit the pack");
            PackTake Take(string name, int n, bool keep = false, int q = 1, bool exact = false) => new PackTake { Name = name, Count = n, Keep = keep, Quality = q, Exact = exact };
            PackGive Give(string name, int n, int max = 999, int q = 1) => new PackGive { Name = name, Count = n, MaxStack = max, Quality = q };
            var none = new List<PackTake>();
            var noGives = new List<PackGive>();

            PackFit f = PackPlanner.Check(new[] { S("hide", 3) }, 4, new[] { Take("hide", 5) }, noGives);
            T.Check(!f.Ok && f.MissingName == "hide" && f.Have == 3 && f.Need == 5, "too few of what is asked for: says which, and how many there are");
            T.Check(PackPlanner.Check(new[] { S("hide", 3), S("hide", 4) }, 4, new[] { Take("hide", 7) }, noGives).Ok, "stacks add up");
            T.Check(PackPlanner.Check(new PackStack[0], 4, none, new[] { Give("coin", 40) }).Ok, "an empty pack takes a reward");
            f = PackPlanner.Check(new[] { S("a", 1), S("b", 1), S("c", 1), S("d", 1) }, 4, none, new[] { Give("coin", 1) });
            T.Check(!f.Ok && f.NoRoom && f.MissingName == "coin", "a full pack has no room: the 'your backpack is full' refusal");
            T.Check(PackPlanner.Check(new[] { S("a", 1), S("b", 1), S("c", 1), S("coin", 10, 999) }, 4, none, new[] { Give("coin", 40) }).Ok, "a full pack still takes coins that join a stack it already has");
            T.Check(!PackPlanner.Check(new[] { S("a", 1), S("b", 1), S("c", 1), S("coin", 995, 999) }, 4, none, new[] { Give("coin", 40) }).Ok, "but not past the stack's maximum");

            // taking the items frees their slots
            PackStack[] full = { S("hide", 5), S("b", 1), S("c", 1), S("d", 1) };
            T.Check(PackPlanner.Check(full, 4, new[] { Take("hide", 5) }, new[] { Give("coin", 40) }).Ok, "a pack full of the very items handed in has room for the reward once they are gone");
            T.Check(!PackPlanner.Check(full, 4, new[] { Take("hide", 4) }, new[] { Give("coin", 40) }).Ok, "but not when part of the stack stays behind");
            T.Check(!PackPlanner.Check(full, 4, new[] { Take("hide", 5, keep: true) }, new[] { Give("coin", 40) }).Ok, "and not when the items are only checked (keep)");

            // the order the pack is walked in
            PackStack[] two = { S("hide", 3), S("x", 1), S("hide", 3), S("y", 1) };
            T.Check(PackPlanner.Check(two, 4, new[] { Take("hide", 3) }, new[] { Give("coin", 1) }).Ok, "taking three empties the first stack: a slot is free");
            T.Check(!PackPlanner.Check(two, 4, new[] { Take("hide", 2) }, new[] { Give("coin", 1) }).Ok, "taking two leaves part of the first stack: no slot is freed");
            T.Check(PackPlanner.Check(two, 4, new[] { Take("hide", 4) }, new[] { Give("coin", 1) }).Ok, "taking four empties the first and eats into the second: one slot is free");

            // carried backpacks (PackReach, 2026-10-18): their items can be handed in, but they are not room for the reward
            PackStack Bp(string name, int stack, int max = 20) { PackStack b = S(name, stack, max); b.Elsewhere = true; return b; }
            T.Check(PackPlanner.Check(new[] { S("hide", 2), Bp("hide", 3) }, 4, new[] { Take("hide", 5) }, noGives).Ok, "hides in a backpack count toward the hand-in");
            f = PackPlanner.Check(new[] { S("a", 1), S("b", 1), S("c", 1), S("d", 1), Bp("hide", 5) }, 4, new[] { Take("hide", 5) }, new[] { Give("coin", 1) });
            T.Check(!f.Ok && f.NoRoom, "emptying a backpack's stack frees no inventory slot");
            T.Check(PackPlanner.Check(new[] { Bp("x", 1), Bp("y", 1), Bp("z", 1), Bp("w", 1) }, 4, none, new[] { Give("coin", 40) }).Ok, "a full backpack takes no inventory slot");
            T.Check(!PackPlanner.Check(new[] { S("a", 1), S("b", 1), S("c", 1), S("d", 1), Bp("coin", 10, 999) }, 4, none, new[] { Give("coin", 40) }).Ok, "a reward never joins a stack in a backpack");

            // quality
            PackStack[] q = { S("sword", 1, 1, 1), S("sword", 1, 1, 3) };
            T.Check(PackPlanner.Check(q, 4, new[] { Take("sword", 1, q: 3) }, noGives).Ok, "at least quality 3: the quality-3 sword counts");
            T.Check(!PackPlanner.Check(q, 4, new[] { Take("sword", 2, q: 3) }, noGives).Ok, "and the quality-1 one does not");
            T.Check(PackPlanner.Check(q, 4, new[] { Take("sword", 1, q: 1, exact: true) }, noGives).Ok, "exactly quality 1");
            T.Check(!PackPlanner.Check(q, 4, new[] { Take("sword", 2, q: 1, exact: true) }, noGives).Ok, "exactly quality 1 does not take the quality-3 sword");
            PackStack[] coins = { S("coin", 10, 999, 1), S("a", 1), S("b", 1), S("c", 1) };
            T.Check(!PackPlanner.Check(coins, 4, none, new[] { Give("coin", 5, 999, 2) }).Ok, "a different quality does not stack: it needs a slot");

            // several rewards share the free slots
            T.Check(PackPlanner.Check(new PackStack[0], 2, none, new[] { Give("coin", 5), Give("wood", 5) }).Ok, "two rewards, two free slots");
            T.Check(!PackPlanner.Check(new PackStack[0], 2, none, new[] { Give("coin", 5), Give("wood", 5), Give("stone", 5) }).Ok, "three rewards, two slots");
            T.Check(PackPlanner.Check(new PackStack[0], 3, none, new[] { Give("arrow", 45, 20) }).Ok, "45 arrows at 20 a stack need three slots, and there are three");
            T.Check(!PackPlanner.Check(new PackStack[0], 2, none, new[] { Give("arrow", 45, 20) }).Ok, "and not two");
            T.Check(PackPlanner.Check(new[] { S("arrow", 10, 20) }, 1, none, new[] { Give("arrow", 10, 20) }).Ok, "ten more arrows join the ten in the only slot");
            T.Check(PackPlanner.Check(new PackStack[0], 1, none, new[] { Give("axe", 1, 1) }).Ok && !PackPlanner.Check(new PackStack[0], 1, none, new[] { Give("axe", 2, 1) }).Ok, "an item that does not stack takes a slot each");
        }
    }
}
