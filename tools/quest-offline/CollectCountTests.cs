// W: what the player carries, written into the documents on the client (Quests\CollectCounts.cs, 2026-12-14). A collect objective is settled at the
// turn-in, so the server writes no count for it; the client counts its own pack and fills have and done before the windows, the pinned panel and
// the API read the document. Display and the Complete button only: the server still decides at the hand-in (two-step take, tests K15-K16).
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using QuestMod.Offline.Engine;
using QuestMod.Quests;
using QuestMod.Quests.Client;
using QuestMod.Quests.Engine;
using QuestMod.Quests.Server;
using DialogEntry = QuestMod.Quests.DialogEntry;
using JournalQuest = QuestMod.Quests.JournalQuest;
using QuestText = QuestMod.Quests.QuestText;

namespace QuestMod.Offline
{
    internal static class CollectCountTests
    {
        // A pack with named stacks (prefab, quality, stack), counting by the same rule the real pack uses (PackPlanning.Count).
        sealed class FakePack : IQuestPack
        {
            internal readonly List<PackStack> Stacks = new List<PackStack>();
            internal int Asked;
            internal FakePack Add(string prefab, int quality, int stack) { Stacks.Add(new PackStack { Name = prefab, Quality = quality, Stack = stack, MaxStack = 100 }); return this; }
            public int Count(string prefab, int quality, bool exact) { Asked++; return PackPlanning.Count(Stacks, prefab, quality, exact); }
            public bool TryTake(IList<GrantLine> takes, IList<GrantLine> mayGive, out string reason) { reason = "no"; return false; }
            public bool Apply(Grant grant, out string reason) { reason = "no"; return false; }
            public bool WasApplied(string grantId) => false;
        }

        const string Hides = "meadowstead_tanner_hides";

        static QuestDialog ReadDialog(string json) => QuestJson.TryParseDialog(json, out QuestDialog d, out _) ? d : null;
        static QuestJournal ReadJournal(string json) => QuestJson.TryParseJournal(json, out QuestJournal j, out _) ? j : null;

        // The server's documents for a hides quest, in the real book: accepted at the tanner, so his dialog says "report" and the journal says "ready".
        static void ServerDocs(string questJson, out string dialog, out string journal)
        {
            LoadResult loaded = questJson == null ? Fixtures.LoadShipped() : Fixtures.Load(questJson);
            var store = new QuestStore { World = "TestWorld", WorldUid = 1 };
            NpcInfo n = Fixtures.Tanner;
            store.BoundGivers[n.Id] = new BoundGiver { NpcId = n.Id, Role = n.Role, Town = n.Town, Name = n.Name, X = n.X, Y = n.Y, Z = n.Z };
            var book = new EngineQuestBook(loaded.Catalog, store, new FakeClock(), new ScriptedRandom(0.0));
            const string player = "Steam_1:100";
            book.OpenDialog(player, n.Id);
            book.Accept(player, Hides);
            dialog = book.DialogJson(player);
            journal = book.JournalJson(player);
        }

        // The shipped starter quests with the hides objective's quality rule changed (key "quality" = exactly, "min_quality" = at least), for 5 hides.
        static string HidesWith(string key, int value)
        {
            string text = System.IO.File.ReadAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "Engine", "fixtures", "meadowstead", "first-steps.json"), System.Text.Encoding.UTF8);
            JObject root = JObject.Parse(text);
            foreach (JToken q in root.DescendantsAndSelf().OfType<JObject>().Where(o => (string)o["id"] == Hides))
                ((JObject)q["objectives"][0]["collect"])[key] = value;
            return root.ToString(Newtonsoft.Json.Formatting.None);
        }

        static DialogEntry Entry(QuestDialog d) => d?.Entries.FirstOrDefault(e => e.QuestId == Hides);

        internal static void Run(Action<bool, string, string, string> check)
        {
            ServerDocs(null, out string dialog, out string journal);
            QuestDialog raw = ReadDialog(dialog);
            DialogEntry rawEntry = Entry(raw);
            JObject rawObjective = (JObject)JObject.Parse(dialog)["entries"].First(e => (string)e["quest"] == Hides)["objectives"][0];

            // W1: the server's own document still has no count (it cannot know), and now says WHAT to count.
            check(rawEntry != null && rawEntry.State == "report" && rawEntry.Objectives.Count == 1 && rawEntry.Objectives[0].Have == 0 && !rawEntry.Objectives[0].Done && !rawEntry.AllObjectivesDone
                  && (string)rawObjective["item"] == "DeerHide" && (int)rawObjective["quality"] == 1 && rawObjective["exact"] == null && (int)rawObjective["need"] == 5,
                "W1", "the server's collect objective carries the item and the quality rule to count, and still no count of its own (0 of 5, not done: the pack is the client's)",
                rawEntry == null ? "no entry" : $"state {rawEntry.State}, {QuestText.Count(rawEntry.Objectives[0])}, done {rawEntry.Objectives[0].Done}, all done {rawEntry.AllObjectivesDone}; objective {rawObjective.ToString(Newtonsoft.Json.Formatting.None)}");

            // W2: five hides in the pack: 5 of 5, done, and the dialog entry's Complete button is enabled (AllObjectivesDone is what QuestWindows.LayEntry tests).
            var five = new FakePack().Add("DeerHide", 1, 5);
            QuestDialog d5 = ReadDialog(CollectCounts.Fill(dialog, five.Count));
            DialogEntry e5 = Entry(d5);
            check(e5 != null && e5.Objectives[0].Have == 5 && e5.Objectives[0].Need == 5 && e5.Objectives[0].Done && QuestText.Count(e5.Objectives[0]) == "5/5" && e5.AllObjectivesDone,
                "W2", "with five hides in the pack the objective reads 5/5 and done, and the entry's Complete button is enabled (AllObjectivesDone)",
                e5 == null ? "no entry" : $"{QuestText.Count(e5.Objectives[0])}, done {e5.Objectives[0].Done}, all done {e5.AllObjectivesDone}");

            // W3: four hides: 4 of 5, not done, button shut.
            var four = new FakePack().Add("DeerHide", 1, 4);
            DialogEntry e4 = Entry(ReadDialog(CollectCounts.Fill(dialog, four.Count)));
            check(e4 != null && e4.Objectives[0].Have == 4 && !e4.Objectives[0].Done && QuestText.Count(e4.Objectives[0]) == "4/5" && !e4.AllObjectivesDone,
                "W3", "with four hides it reads 4/5, not done, and the Complete button stays shut",
                e4 == null ? "no entry" : $"{QuestText.Count(e4.Objectives[0])}, done {e4.Objectives[0].Done}, all done {e4.AllObjectivesDone}");

            // W4: more than asked: have never passes need; two stacks add up; another item does not count.
            var many = new FakePack().Add("DeerHide", 1, 3).Add("DeerHide", 1, 4).Add("Wood", 1, 50);
            var other = new FakePack().Add("Wood", 1, 50).Add("LeatherScraps", 1, 9);
            DialogEntry e9 = Entry(ReadDialog(CollectCounts.Fill(dialog, many.Count)));
            DialogEntry e0 = Entry(ReadDialog(CollectCounts.Fill(dialog, other.Count)));
            check(e9.Objectives[0].Have == 5 && e9.Objectives[0].Done && e0.Objectives[0].Have == 0 && !e0.Objectives[0].Done,
                "W4", "seven hides in two stacks read 5/5 (never past need), and a pack with other items only reads 0/5",
                $"7 hides: {QuestText.Count(e9.Objectives[0])} done {e9.Objectives[0].Done}; other items: {QuestText.Count(e0.Objectives[0])} done {e0.Objectives[0].Done}");

            // W5: the quality rule travels with the document. Stacks: 5 at quality 1, 3 at quality 2, 4 at quality 3.
            ServerDocs(HidesWith("quality", 2), out string exactDialog, out _);
            ServerDocs(HidesWith("min_quality", 2), out string atLeastDialog, out _);
            JObject exactO = (JObject)JObject.Parse(exactDialog)["entries"].First(e => (string)e["quest"] == Hides)["objectives"][0];
            JObject leastO = (JObject)JObject.Parse(atLeastDialog)["entries"].First(e => (string)e["quest"] == Hides)["objectives"][0];
            var mixed = new FakePack().Add("DeerHide", 1, 5).Add("DeerHide", 2, 3).Add("DeerHide", 3, 4);
            DialogEntry ex = Entry(ReadDialog(CollectCounts.Fill(exactDialog, mixed.Count)));
            DialogEntry al = Entry(ReadDialog(CollectCounts.Fill(atLeastDialog, mixed.Count)));
            check((int)exactO["quality"] == 2 && (bool)exactO["exact"] && (int)leastO["quality"] == 2 && leastO["exact"] == null
                  && ex.Objectives[0].Have == 3 && !ex.Objectives[0].Done && al.Objectives[0].Have == 5 && al.Objectives[0].Done,
                "W5", "quality: 'exactly 2' counts only the three quality-2 stacks (3/5, not done); 'at least 2' counts quality 2 and 3 together (7, shown 5/5, done)",
                $"exact: {exactO.ToString(Newtonsoft.Json.Formatting.None)} -> {QuestText.Count(ex.Objectives[0])} done {ex.Objectives[0].Done}; at least: {leastO.ToString(Newtonsoft.Json.Formatting.None)} -> {QuestText.Count(al.Objectives[0])} done {al.Objectives[0].Done}");

            // W6: the server's own counters are left alone: a kill at 2 of 5, a talk step done, a talk step not done, and a kill that carries a hostile "item".
            const string mixedDoc = "{\"v\":1,\"entries\":[{\"quest\":\"q\",\"state\":\"report\",\"objectives\":["
                + "{\"id\":\"k\",\"kind\":\"kill\",\"label\":\"Boar\",\"have\":2,\"need\":5,\"done\":false,\"item\":\"DeerHide\"},"
                + "{\"id\":\"t1\",\"kind\":\"talk\",\"label\":\"A\",\"have\":1,\"need\":1,\"done\":true},"
                + "{\"id\":\"t2\",\"kind\":\"talk\",\"label\":\"B\",\"have\":0,\"need\":1,\"done\":false},"
                + "{\"id\":\"c\",\"kind\":\"collect\",\"label\":\"Hide\",\"have\":0,\"need\":5,\"done\":false,\"item\":\"DeerHide\",\"quality\":1}]}]}";
            JArray before = (JArray)JObject.Parse(mixedDoc)["entries"][0]["objectives"], after = (JArray)JObject.Parse(CollectCounts.Fill(mixedDoc, five.Count))["entries"][0]["objectives"];
            bool untouched = Enumerable.Range(0, 3).All(i => JToken.DeepEquals(before[i], after[i]));
            DialogEntry mixedEntry = ReadDialog(CollectCounts.Fill(mixedDoc, five.Count)).Entries[0];
            check(untouched && (int)after[3]["have"] == 5 && (bool)after[3]["done"] && !mixedEntry.AllObjectivesDone,
                "W6", "a kill and two talk steps (even one with an 'item' field) keep exactly what the server wrote; only the collect step changes; the entry is not done while the kill and a talk step are not",
                $"kill {QuestText.Count(mixedEntry.Objectives[0])} done {mixedEntry.Objectives[0].Done}, talk {mixedEntry.Objectives[1].Done}/{mixedEntry.Objectives[2].Done}, collect {QuestText.Count(mixedEntry.Objectives[3])} done {mixedEntry.Objectives[3].Done}; three untouched {untouched}");

            // W7: nothing to count -> the very same string, and the pack is never asked. Also an older server's document (no "item") and plain garbage.
            var asked = new FakePack().Add("DeerHide", 1, 5);
            string noCollect = "{\"v\":1,\"entries\":[{\"quest\":\"q\",\"state\":\"offer\",\"objectives\":[{\"id\":\"k\",\"kind\":\"kill\",\"have\":0,\"need\":5,\"done\":false}]}]}";
            string oldServer = "{\"v\":1,\"entries\":[{\"quest\":\"q\",\"state\":\"report\",\"objectives\":[{\"id\":\"c\",\"kind\":\"collect\",\"label\":\"Hide\",\"have\":0,\"need\":5,\"done\":false}]}]}";
            string junk = "this is {not json \"collect\"";
            check(ReferenceEquals(CollectCounts.Fill(noCollect, asked.Count), noCollect) && ReferenceEquals(CollectCounts.Fill(oldServer, asked.Count), oldServer)
                  && ReferenceEquals(CollectCounts.Fill(junk, asked.Count), junk) && CollectCounts.Fill(null, asked.Count) == null && CollectCounts.Fill("", asked.Count) == "" && asked.Asked == 0,
                "W7", "a document with no collect objective, one from an older server (no item to count) and one that is not JSON come back as the same string; the pack is never asked",
                $"pack asked {asked.Asked} time(s)");

            // W8: the journal and the pinned panel: the active quest's collect step is counted; the pinned block shows 5/5.
            ServerDocs(null, out _, out string journalDoc);
            QuestJournal jRaw = ReadJournal(journalDoc);
            QuestJournal j5 = ReadJournal(CollectCounts.Fill(journalDoc, five.Count));
            JournalQuest jq = j5?.Find(Hides);
            List<TrackerBlock> blocks = QuestTracker.Build(j5, id => id == Hides, out _);
            check(jRaw?.Find(Hides) != null && jRaw.Find(Hides).Objectives[0].Have == 0 && jq != null && jq.Objectives[0].Have == 5 && jq.Objectives[0].Done
                  && blocks.Count == 1 && QuestText.Count(blocks[0].Objectives[0]) == "5/5" && blocks[0].Objectives[0].Done,
                "W8", "the journal's collect step and the pinned panel's block read 5/5 and done with five hides (the server's journal read 0/5)",
                $"server's journal {QuestText.Count(jRaw.Find(Hides).Objectives[0])}; counted {(jq == null ? "no quest" : QuestText.Count(jq.Objectives[0]))}; pinned {(blocks.Count == 1 ? QuestText.Count(blocks[0].Objectives[0]) : "no block")}");

            // W9: the cache: one count per server document within the age, a new count after it, a new count for a new document; a pack that throws leaves the server's text.
            var p = new FakePack().Add("DeerHide", 1, 5);
            var cache = new CountedDocument();
            string a1 = cache.Get(dialog, p.Count, 1000, 250), a2 = cache.Get(dialog, p.Count, 1100, 250);
            int afterTwo = p.Asked;
            p.Stacks.Clear();
            p.Add("DeerHide", 1, 2);
            string a3 = cache.Get(dialog, p.Count, 1300, 250), a4 = cache.Get(ServerDocsAgain(dialog), p.Count, 1310, 250);
            DialogEntry e3 = Entry(ReadDialog(a3));
            string thrown = CollectCounts.Fill(dialog, (pf, q, x) => throw new InvalidOperationException("no inventory"));
            check(ReferenceEquals(a1, a2) && afterTwo == 1 && Entry(ReadDialog(a1)).Objectives[0].Have == 5 && e3.Objectives[0].Have == 2 && Entry(ReadDialog(a4)).Objectives[0].Have == 2 && ReferenceEquals(thrown, dialog) && cache.Get(null, p.Count, 0, 250) == null,
                "W9", "the counted copy is reused within its age (one pack walk for two reads), counted again once the pack may have changed (5 -> 2 hides) and for a new server document; a pack that fails leaves the server's own text",
                $"pack asked {afterTwo} time(s) for two reads; later read {QuestText.Count(e3.Objectives[0])}");

            // ---- READY FOLLOWS THE COUNT (2026-12-14, the second fix): the server settles a collect step at the hand-in, so it calls a collect-only quest ready the moment it
            // is taken. With real counts on the screen "2/5" beside "Ready - hand in" is a lie, so the client also judges the state from the counts it filled.
            ServerDocs(null, out string dialogDoc, out string journalDocR);
            var two = new FakePack().Add("DeerHide", 1, 2);
            var none = new FakePack();

            // W10: two hides of five: the dialog's entry is in progress (no Complete button, the "In progress" tag) and the journal's quest is active (no "ready" tag, no "Ready - hand in"
            // line on the pinned panel); the server's own documents said report and ready.
            DialogEntry eShort = Entry(ReadDialog(CollectCounts.Fill(dialogDoc, two.Count)));
            JournalQuest jShort = ReadJournal(CollectCounts.Fill(journalDocR, two.Count))?.Find(Hides);
            QuestJournal jShortAll = ReadJournal(CollectCounts.Fill(journalDocR, two.Count));
            List<TrackerBlock> shortBlocks = QuestTracker.Build(jShortAll, id => id == Hides, out _);
            string readyTo = QuestText.Say("qst_track_ready_to", jShort?.TurnInName ?? ""), readyPlain = QuestText.Say("qst_ready_to_hand_in");
            bool shortBlockQuiet = shortBlocks.Count == 1 && !shortBlocks[0].Ready && shortBlocks[0].Status != readyTo && shortBlocks[0].Status != readyPlain;
            check(rawEntry.State == "report" && ReadJournal(journalDocR).Find(Hides).IsReady
                  && eShort != null && eShort.State == "progress" && !eShort.AllObjectivesDone && jShort != null && jShort.State == "active" && !jShort.IsReady && shortBlockQuiet,
                "W10", "with two hides of five the dialog's entry is 'progress' (the server said 'report') and the journal's quest is 'active' (the server said 'ready'): no ready tag, no Complete button, no 'Ready' line on the pinned panel",
                $"server: {rawEntry.State} / {ReadJournal(journalDocR).Find(Hides).State}; counted: {eShort?.State} / {jShort?.State}, {(eShort == null ? "" : QuestText.Count(eShort.Objectives[0]))}; pinned ready {(shortBlocks.Count == 1 ? shortBlocks[0].Ready.ToString() : "no block")} status '{(shortBlocks.Count == 1 ? shortBlocks[0].Status : "")}'");

            // W11: it follows the pack both ways: no hides is still progress, five is ready again at once (report / ready), and the cached copy flips when the pack does (2 -> 5 hides).
            DialogEntry eNone = Entry(ReadDialog(CollectCounts.Fill(dialogDoc, none.Count)));
            DialogEntry eFull = Entry(ReadDialog(CollectCounts.Fill(dialogDoc, five.Count)));
            JournalQuest jFull = ReadJournal(CollectCounts.Fill(journalDocR, five.Count))?.Find(Hides);
            var flipPack = new FakePack().Add("DeerHide", 1, 2);
            var flipCache = new CountedDocument();
            string f1 = flipCache.Get(journalDocR, flipPack.Count, 1000, 250);
            flipPack.Add("DeerHide", 1, 3);
            string f2 = flipCache.Get(journalDocR, flipPack.Count, 1400, 250);
            check(eNone != null && eNone.State == "progress" && eFull != null && eFull.State == "report" && eFull.AllObjectivesDone && jFull != null && jFull.State == "ready"
                  && ReadJournal(f1).Find(Hides).State == "active" && ReadJournal(f2).Find(Hides).State == "ready",
                "W11", "ready follows the pack both ways: no hides is 'progress', five is 'report' / 'ready' again, and the cached journal flips from 'active' to 'ready' when the missing three hides arrive",
                $"none: {eNone?.State}; five: {eFull?.State} / {jFull?.State}; cached: {ReadJournal(f1).Find(Hides).State} then {ReadJournal(f2).Find(Hides).State}");

            // W12: only a judgement the client can make is made. Two collect steps with one short: progress. A server that said 'progress' (a kill step short) stays progress with a full pack
            // (never promoted: the server decides when a quest is ready). A document with no item to count (an older server) keeps its 'report'. An offer, a locked and a cooldown entry keep their state
            // whatever the pack holds. A quest of the journal that the server calls active stays active.
            const string twoSteps = "{\"v\":1,\"entries\":["
                + "{\"quest\":\"two\",\"state\":\"report\",\"objectives\":[{\"id\":\"a\",\"kind\":\"collect\",\"have\":0,\"need\":5,\"done\":false,\"item\":\"DeerHide\",\"quality\":1},{\"id\":\"b\",\"kind\":\"collect\",\"have\":0,\"need\":2,\"done\":false,\"item\":\"Flint\",\"quality\":1}]},"
                + "{\"quest\":\"kill\",\"state\":\"progress\",\"objectives\":[{\"id\":\"k\",\"kind\":\"kill\",\"have\":1,\"need\":5,\"done\":false},{\"id\":\"c\",\"kind\":\"collect\",\"have\":0,\"need\":5,\"done\":false,\"item\":\"DeerHide\",\"quality\":1}]},"
                + "{\"quest\":\"old\",\"state\":\"report\",\"objectives\":[{\"id\":\"c\",\"kind\":\"collect\",\"have\":0,\"need\":5,\"done\":false}]},"
                + "{\"quest\":\"off\",\"state\":\"offer\",\"objectives\":[{\"id\":\"c\",\"kind\":\"collect\",\"have\":0,\"need\":5,\"done\":false,\"item\":\"DeerHide\",\"quality\":1}]},"
                + "{\"quest\":\"lock\",\"state\":\"locked\",\"reason\":\"r\"},{\"quest\":\"cool\",\"state\":\"cooldown\",\"timeLeftS\":5}]}";
            var hidesOnly = new FakePack().Add("DeerHide", 1, 9).Add("Flint", 1, 1);
            QuestDialog twoDoc = ReadDialog(CollectCounts.Fill(twoSteps, hidesOnly.Count));
            string States() => string.Join(",", twoDoc.Entries.Select(e => e.QuestId + "=" + e.State));
            const string journalSteps = "{\"v\":1,\"maxActive\":10,\"tracked\":null,\"active\":["
                + "{\"id\":\"k\",\"title\":\"K\",\"state\":\"active\",\"objectives\":[{\"id\":\"k\",\"kind\":\"kill\",\"have\":1,\"need\":5,\"done\":false},{\"id\":\"c\",\"kind\":\"collect\",\"have\":0,\"need\":5,\"done\":false,\"item\":\"DeerHide\",\"quality\":1}]},"
                + "{\"id\":\"r\",\"title\":\"R\",\"state\":\"retired\",\"objectives\":[{\"id\":\"c\",\"kind\":\"collect\",\"have\":0,\"need\":5,\"done\":false,\"item\":\"DeerHide\",\"quality\":1}]}],\"done\":[]}";
            QuestJournal jSteps = ReadJournal(CollectCounts.Fill(journalSteps, none.Count));
            check(twoDoc != null && States() == "two=progress,kill=progress,old=report,off=offer,lock=locked,cool=cooldown" && jSteps != null && jSteps.Find("k").State == "active" && jSteps.Find("r").State == "retired",
                "W12", "only a counted step moves a state: two collect steps with one short is 'progress'; a quest the server calls progress stays progress with a full pack; an older server's document, an offer, a locked and a cooldown entry, an active and a retired journal quest keep what the server wrote",
                twoDoc == null ? "no dialog" : States() + "; journal " + (jSteps == null ? "none" : jSteps.Find("k").State + "/" + jSteps.Find("r").State));
        }

        // A server document that arrives again is a new string with the same text: counted again at once.
        static string ServerDocsAgain(string dialog) => new string(dialog.ToCharArray());
    }
}
