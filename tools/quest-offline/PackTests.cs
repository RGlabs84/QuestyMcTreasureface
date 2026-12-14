// P: the player's pack, the part that decides with no game (Quests\Client\PackPlan.cs and PackGrants.cs): taking all or nothing from
// stacks, the quality a line wants, the room the reward needs, and the ledger of grants already applied. PlayerPack, which maps the real
// Inventory to the stacks used here, needs the game and is NOT run by this file.
using System;
using System.Collections.Generic;
using System.Linq;
using QuestMod.Quests.Client;
using QuestMod.Quests.Engine;

namespace QuestMod.Offline
{
    internal static class PackTests
    {
        static PackStack S(string name, int quality, int stack, int max) => new PackStack { Name = name, Quality = quality, Stack = stack, MaxStack = max };
        static PackTake Take(string name, int count, int quality = 1, bool exact = false, bool keep = false) => new PackTake { Name = name, Count = count, Quality = quality, Exact = exact, Keep = keep };
        static PackGive Give(string name, int count, int max, int quality = 1) => new PackGive { Name = name, Count = count, Quality = quality, MaxStack = max };
        static PackPlan Plan(PackStack[] pack, int slots, PackTake[] takes, PackGive[] gives = null) => PackPlanning.Plan(pack, slots, takes, gives ?? new PackGive[0]);
        static string Removals(PackPlan p) => p.Removals.Count == 0 ? "none" : string.Join("+", p.Removals.Select(r => $"#{r.Index}x{r.Amount}"));

        internal static void Run(Action<bool, string, string, string> check)
        {
            const string Wood = "$item_wood", Stone = "$item_stone", Arrow = "$item_arrow", Sword = "$item_sword";

            // ---- all or nothing -----------------------------------------------------------------------------------------------------
            PackStack[] pack = { S(Wood, 1, 10, 50), S(Stone, 1, 2, 50) };
            PackPlan ok = Plan(pack, 30, new[] { Take(Wood, 5), Take(Stone, 2) });
            check(ok.Ok && Removals(ok) == "#0x5+#1x2", "P1", "a hand-in whose lines are all met is planned, naming the stack and the amount to take from each", $"ok {ok.Ok}, takes {Removals(ok)}");

            PackPlan oneShort = Plan(pack, 30, new[] { Take(Wood, 5), Take(Stone, 3) });
            check(!oneShort.Ok && oneShort.Problem == PackProblem.Missing && oneShort.Name == Stone && oneShort.Have == 2 && oneShort.Need == 3 && oneShort.Removals.Count == 0,
                "P2", "one line short means nothing is taken, not even the lines that were met", $"problem {oneShort.Problem} on {oneShort.Name} ({oneShort.Have} of {oneShort.Need}), takes {Removals(oneShort)}");

            PackPlan absent = Plan(pack, 30, new[] { Take(Arrow, 1) });
            check(!absent.Ok && absent.Have == 0 && absent.Need == 1, "P3", "an item the pack does not hold at all is a refusal with none of it", $"{absent.Problem}, {absent.Have} of {absent.Need}");

            PackPlan twice = Plan(new[] { S(Wood, 1, 6, 50) }, 30, new[] { Take(Wood, 5), Take(Wood, 5) });
            check(!twice.Ok && twice.Have == 1 && twice.Need == 5 && twice.Removals.Count == 0,
                "P4", "two lines for the same item are met by different items: six wood cannot pay two lines of five", $"{twice.Problem}, {twice.Have} of {twice.Need} left for the second line");

            PackPlan nothing = Plan(pack, 30, new PackTake[0]);
            check(nothing.Ok && nothing.Removals.Count == 0, "P5", "no lines and no reward is an empty plan that is fine", $"ok {nothing.Ok}, takes {Removals(nothing)}");

            // ---- spread over several stacks -----------------------------------------------------------------------------------------
            PackStack[] stacks = { S(Wood, 1, 3, 50), S(Stone, 1, 9, 50), S(Wood, 1, 4, 50), S(Wood, 1, 5, 50) };
            PackPlan spread = Plan(stacks, 30, new[] { Take(Wood, 10) });
            check(spread.Ok && Removals(spread) == "#0x3+#2x4+#3x3" && spread.Removals.Sum(r => r.Amount) == 10,
                "P6", "a take larger than any one stack is spread over the stacks in the order given and adds up to the count", $"takes {Removals(spread)}");
            check(!Plan(stacks, 30, new[] { Take(Wood, 13) }).Ok && Plan(stacks, 30, new[] { Take(Wood, 12) }).Ok,
                "P7", "all the stacks of an item count together: 12 wood in three stacks is enough for 12 and not for 13", "12 ok, 13 refused");

            // ---- Keep ---------------------------------------------------------------------------------------------------------------
            PackPlan kept = Plan(pack, 30, new[] { Take(Wood, 4, keep: true) });
            check(kept.Ok && kept.Removals.Count == 0, "P8", "a Keep line is only checked: the item is there and nothing is taken", $"ok {kept.Ok}, takes {Removals(kept)}");
            PackPlan keptShort = Plan(pack, 30, new[] { Take(Wood, 11, keep: true) });
            check(!keptShort.Ok && keptShort.Have == 10 && keptShort.Need == 11, "P9", "a Keep line the pack cannot meet refuses the whole hand-in", $"{keptShort.Problem}, {keptShort.Have} of {keptShort.Need}");
            PackPlan keptAfter = Plan(pack, 30, new[] { Take(Wood, 8), Take(Wood, 4, keep: true) });
            check(!keptAfter.Ok && keptAfter.Have == 2 && keptAfter.Removals.Count == 0, "P10", "an item a hand-in must keep is never one the same hand-in takes: 8 taken from 10 leaves too few to keep 4", $"{keptAfter.Problem}, {keptAfter.Have} of {keptAfter.Need} left");
            PackPlan keptAndTaken = Plan(pack, 30, new[] { Take(Wood, 4, keep: true), Take(Stone, 2) });
            check(keptAndTaken.Ok && Removals(keptAndTaken) == "#1x2", "P11", "a Keep line and a taking line side by side: only the taking line leaves the pack", $"takes {Removals(keptAndTaken)}");

            // ---- quality: at least, or exactly -------------------------------------------------------------------------------------
            PackStack[] quality = { S(Sword, 1, 1, 1), S(Wood, 1, 5, 50), S(Wood, 2, 5, 50), S(Wood, 3, 5, 50) };
            check(PackPlanning.Count(quality, Wood, 1, false) == 15 && PackPlanning.Count(quality, Wood, 2, false) == 10 && PackPlanning.Count(quality, Wood, 3, false) == 5 && PackPlanning.Count(quality, Wood, 4, false) == 0,
                "P12", "'at least' counts the stacks of that quality and above", $"q1+ {PackPlanning.Count(quality, Wood, 1, false)}, q2+ {PackPlanning.Count(quality, Wood, 2, false)}, q3+ {PackPlanning.Count(quality, Wood, 3, false)}, q4+ {PackPlanning.Count(quality, Wood, 4, false)}");
            check(PackPlanning.Count(quality, Wood, 1, true) == 5 && PackPlanning.Count(quality, Wood, 2, true) == 5 && PackPlanning.Count(quality, Wood, 4, true) == 0,
                "P13", "'exactly' counts only the stacks of that quality", $"q1 {PackPlanning.Count(quality, Wood, 1, true)}, q2 {PackPlanning.Count(quality, Wood, 2, true)}, q4 {PackPlanning.Count(quality, Wood, 4, true)}");
            PackPlan atLeast = Plan(quality, 30, new[] { Take(Wood, 10, 2) });
            PackPlan atLeastShort = Plan(quality, 30, new[] { Take(Wood, 11, 2) });
            check(atLeast.Ok && Removals(atLeast) == "#2x5+#3x5" && !atLeastShort.Ok && atLeastShort.Have == 10,
                "P14", "an 'at least 2' take never touches the quality 1 stack and takes the qualifying ones; 11 are not there", $"takes {Removals(atLeast)}; 11: {atLeastShort.Problem} with {atLeastShort.Have}");
            PackPlan exact = Plan(quality, 30, new[] { Take(Wood, 5, 2, exact: true) });
            PackPlan exactShort = Plan(quality, 30, new[] { Take(Wood, 6, 2, exact: true) });
            check(exact.Ok && Removals(exact) == "#2x5" && !exactShort.Ok && exactShort.Have == 5,
                "P15", "an 'exactly 2' take takes only quality 2: five are there, six are not (the quality 3 stack does not make up the difference)", $"takes {Removals(exact)}; 6: {exactShort.Problem} with {exactShort.Have}");

            // ---- the room the reward needs -------------------------------------------------------------------------------------------
            PackStack[] full = { S(Stone, 1, 1, 50), S(Wood, 1, 10, 50), S(Arrow, 1, 90, 100), S(Sword, 1, 1, 1) };
            PackPlan noRoom = Plan(full, 4, new PackTake[0], new[] { Give(Sword, 1, 1) });
            check(!noRoom.Ok && noRoom.Problem == PackProblem.NoRoom && noRoom.Name == Sword && noRoom.Removals.Count == 0,
                "P16", "a full pack (4 stacks in 4 slots) has no room for a reward that needs a new slot", $"{noRoom.Problem} on {noRoom.Name}");
            PackPlan freed = Plan(full, 4, new[] { Take(Stone, 1) }, new[] { Give(Sword, 1, 1) });
            check(freed.Ok && Removals(freed) == "#0x1", "P17", "handing in the last of an item frees its slot, and the reward fits there", $"ok {freed.Ok}, takes {Removals(freed)}");
            PackPlan stillFull = Plan(full, 4, new[] { Take(Stone, 1) }, new[] { Give(Sword, 2, 1) });
            check(!stillFull.Ok && stillFull.Problem == PackProblem.NoRoom && stillFull.Removals.Count == 0, "P18", "a refusal for room takes nothing, even from lines that were met", $"{stillFull.Problem}, takes {Removals(stillFull)}");

            PackPlan joins = Plan(full, 4, new PackTake[0], new[] { Give(Arrow, 10, 100) });
            PackPlan overflows = Plan(full, 4, new PackTake[0], new[] { Give(Arrow, 11, 100) });
            check(joins.Ok && !overflows.Ok && overflows.Problem == PackProblem.NoRoom,
                "P19", "a reward joins the stack it can: 10 arrows fit on a stack of 90 of 100, 11 need a slot the pack does not have", $"10: {joins.Ok}, 11: {overflows.Problem}");
            PackPlan otherQuality = Plan(full, 4, new PackTake[0], new[] { Give(Arrow, 1, 100, 2) });
            check(!otherQuality.Ok && otherQuality.Problem == PackProblem.NoRoom, "P20", "an item of another quality never joins a stack: one quality 2 arrow needs its own slot", $"{otherQuality.Problem}");
            PackPlan maxOne = Plan(new[] { S(Sword, 1, 1, 1), S(Stone, 1, 1, 50) }, 3, new PackTake[0], new[] { Give(Sword, 2, 1) });
            check(!maxOne.Ok && maxOne.Need == 2 && Plan(new[] { S(Sword, 1, 1, 1), S(Stone, 1, 1, 50) }, 4, new PackTake[0], new[] { Give(Sword, 2, 1) }).Ok,
                "P21", "an item that does not stack takes one slot each: two swords need two free slots, and 1 is not enough", $"1 free: {maxOne.Problem}, 2 free: ok");

            PackStack[] twoFree = { S(Stone, 1, 1, 50), S(Wood, 1, 1, 50) };
            PackPlan hundred = Plan(twoFree, 3, new PackTake[0], new[] { Give(Arrow, 100, 50) });
            PackPlan hundredRoom = Plan(twoFree, 4, new PackTake[0], new[] { Give(Arrow, 100, 50) });
            check(!hundred.Ok && hundred.Problem == PackProblem.NoRoom && hundred.Need == 100 && hundredRoom.Ok,
                "P22", "the worst case counts whole stacks: 100 arrows with a maximum stack of 50 need two slots, and one free slot refuses it", $"1 free: {hundred.Problem}, 2 free: {hundredRoom.Ok}");
            PackPlan twoLines = Plan(twoFree, 3, new PackTake[0], new[] { Give(Arrow, 1, 50), Give(Sword, 1, 1) });
            check(!twoLines.Ok && twoLines.Name == Sword, "P23", "reward lines are counted together: two lines that need a slot each do not fit in one free slot, and the second is named", $"{twoLines.Problem} on {twoLines.Name}");
            PackPlan sameLine = Plan(twoFree, 3, new PackTake[0], new[] { Give(Arrow, 20, 50), Give(Arrow, 30, 50) });
            check(sameLine.Ok, "P24", "two reward lines for the same item share the stack the first one made", "20 + 30 arrows in one new slot: ok");

            // ---- the reason a player reads ---------------------------------------------------------------------------------------------
            string Label(string n) => n.Replace("$item_", "").ToUpperInvariant();
            check(oneShort.ReasonKey == "qst_pack_missing" && string.Join("|", oneShort.ReasonWords(Label)) == "2|STONE|3" && noRoom.ReasonKey == "qst_pack_full" && string.Join("|", noRoom.ReasonWords(Label)) == "SWORD" && ok.ReasonKey == "",
                "P25", "a refusal names its 9L token and the words for it, with the item's name in the player's language", $"{oneShort.ReasonKey} [{string.Join("|", oneShort.ReasonWords(Label))}], {noRoom.ReasonKey} [{string.Join("|", noRoom.ReasonWords(Label))}]");
            string[] keys = { "qst_pack_none", "qst_pack_no_player", "qst_pack_unknown_item", "qst_pack_missing", "qst_pack_full", "qst_pack_bad_grant", "qst_pack_changed" };
            bool allKeys = keys.All(k => QuestMod.QText.English.ContainsKey(k));
            check(allKeys && QuestMod.QText.En("qst_pack_missing", 2, "Stone", 3) == "You have 2 Stone, and 3 are needed." && QuestMod.QText.En("qst_pack_full", "Sword") == "Your pack is full: there is no room for Sword.",
                "P26", "every reason of the pack is an English token, and the two with words read as sentences", $"{keys.Count(k => QuestMod.QText.English.ContainsKey(k))} of {keys.Length} tokens, '{QuestMod.QText.En("qst_pack_missing", 2, "Stone", 3)}'");

            // ---- grants applied once ---------------------------------------------------------------------------------------------------
            var ledger = new ClientLedger();
            int applied = 0;
            Func<bool> pay = () => { applied++; return true; };
            GrantResult first = PackGrants.Once(ledger, PackGrants.ScopedId(7, "g-000001"), pay);
            GrantResult second = PackGrants.Once(ledger, PackGrants.ScopedId(7, "g-000001"), pay);
            check(first == GrantResult.Applied && second == GrantResult.Repeat && applied == 1, "P27", "a grant sent twice is applied once: the second time does nothing and says it is already done", $"{first}, {second}, applied {applied} time(s)");

            string saved = ledger.Serialize();
            var reread = ClientLedger.Parse(saved);
            int again = 0;
            GrantResult afterReload = PackGrants.Once(reread, PackGrants.ScopedId(7, "g-000001"), () => { again++; return true; });
            check(afterReload == GrantResult.Repeat && again == 0, "P28", "the ids survive the character's save: the text read back still knows the grant", $"'{saved}' -> {afterReload}");

            int tries = 0;
            GrantResult notReady = PackGrants.Once(ledger, PackGrants.ScopedId(7, "g-000002"), () => { tries++; return false; });
            GrantResult threw = PackGrants.Once(ledger, PackGrants.ScopedId(7, "g-000002"), () => throw new InvalidOperationException("no player"));
            GrantResult retry = PackGrants.Once(ledger, PackGrants.ScopedId(7, "g-000002"), pay);
            check(notReady == GrantResult.NotNow && threw == GrantResult.NotNow && retry == GrantResult.Applied && applied == 2,
                "P29", "a grant that could not be applied (not ready, or it threw) is not recorded, so the server's next send applies it", $"{notReady}, {threw}, then {retry}");

            int never = 0;
            GrantResult noId = PackGrants.Once(ledger, PackGrants.ScopedId(7, ""), () => { never++; return true; });
            check(noId == GrantResult.NotNow && never == 0 && PackGrants.ScopedId(7, null) == "", "P30", "a grant with no id is never applied: there would be no way to know it was done", $"{noId}, applied {never} time(s)");

            check(PackGrants.ScopedId(1, "g-000001") != PackGrants.ScopedId(2, "g-000001") && PackGrants.Once(ledger, PackGrants.ScopedId(8, "g-000001"), pay) == GrantResult.Applied && !PackGrants.ScopedId(7, "a,b").Contains(","),
                "P31", "the same id from another world is a different grant (every world numbers from 1), and a comma in an id cannot split it in two", $"{PackGrants.ScopedId(1, "g-000001")} vs {PackGrants.ScopedId(2, "g-000001")}");

            // ---- the bound -------------------------------------------------------------------------------------------------------------
            var big = new ClientLedger();
            int total = ClientLedger.MaxIds + 5;
            for (int i = 1; i <= total; i++) PackGrants.Once(big, PackGrants.ScopedId(7, "g-" + i.ToString("D6")), () => true);
            var bigRead = ClientLedger.Parse(big.Serialize());
            bool keepsNewest = Enumerable.Range(6, ClientLedger.MaxIds).All(i => big.Has(PackGrants.ScopedId(7, "g-" + i.ToString("D6"))));
            bool forgotOldest = Enumerable.Range(1, 5).All(i => !big.Has(PackGrants.ScopedId(7, "g-" + i.ToString("D6"))));
            check(big.Count == ClientLedger.MaxIds && keepsNewest && forgotOldest && bigRead.Count == ClientLedger.MaxIds && bigRead.Has(PackGrants.ScopedId(7, "g-" + total.ToString("D6"))),
                "P32", "the ledger keeps the newest 500 ids and forgets the oldest, in memory and as saved text", $"{total} applied, {big.Count} kept, oldest 5 forgotten {forgotOldest}, newest kept {keepsNewest}, {bigRead.Count} read back");
            check(ClientLedger.MaxIds >= 2 * GrantLedger.MaxUnacked, "P33", "the ledger keeps more than twice the grants the server holds unacknowledged, so an id it forgot is one the server dropped long ago", $"{ClientLedger.MaxIds} kept, the server holds at most {GrantLedger.MaxUnacked}");
            check(PackGrants.DataKey == "questmod.grants.applied" && !PackGrants.DataKey.Contains("valtima"), "P34", "the ids are kept under this mod's own key in the character, not the old mod's", PackGrants.DataKey);
        }
    }
}
