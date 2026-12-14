// K: the real book (Quests\Server\EngineQuestBook.cs), the engine behind IQuestBook, with no game: the starter set's three
// quests are run whole through the same interface QuestServer calls, with this file standing in for the client's answers
// (the "taken" of a hand-in, the acknowledgement of a reward) and for the server's kill credit.
using System;
using System.Collections.Generic;
using System.Linq;
using QuestMod.Offline.Engine;
using QuestMod.Quests;
using QuestMod.Quests.Engine;
using QuestMod.Quests.Server;
using DialogEntry = QuestMod.Quests.DialogEntry;
using JournalQuest = QuestMod.Quests.JournalQuest;

namespace QuestMod.Offline
{
    internal static class BookTests
    {
        const string A = "Steam_1:100", B = "Steam_2:200";
        const string News = "meadowstead_herald_news", Boars = "meadowstead_huntmaster_boars", Hides = "meadowstead_tanner_hides";

        static QuestJournal Journal(IQuestBook book, string player)
        {
            string json = book.JournalJson(player);
            return json != null && QuestJson.TryParseJournal(json, out QuestJournal j, out _) ? j : null;
        }

        static QuestDialog Dialog(IQuestBook book, string player)
        {
            string json = book.DialogJson(player);
            return json != null && QuestJson.TryParseDialog(json, out QuestDialog d, out _) ? d : null;
        }

        static string State(QuestDialog d, string quest)
        {
            if (d != null)
                foreach (DialogEntry e in d.Entries)
                    if (e.QuestId == quest) return e.State;
            return "absent";
        }

        static string Lines(Grant g) => string.Join("+", g.Lines.Select(l => l.Kind + ":" + l.Name + "x" + l.Count));

        internal static void Run(Action<bool, string, string, string> check)
        {
            LoadResult loaded = Fixtures.LoadShipped();
            var store = new QuestStore { World = "TestWorld", WorldUid = 1 };
            foreach (NpcInfo n in new[] { Fixtures.Herald, Fixtures.Huntmaster, Fixtures.Tanner })
                store.BoundGivers[n.Id] = new BoundGiver { NpcId = n.Id, Role = n.Role, Town = n.Town, Name = n.Name, X = n.X, Y = n.Y, Z = n.Z };
            var clock = new FakeClock();
            var book = new EngineQuestBook(loaded.Catalog, store, clock, new ScriptedRandom(0.0));
            IQuestBook b = book;
            string herald = Fixtures.Herald.Id, huntmaster = Fixtures.Huntmaster.Id, tanner = Fixtures.Tanner.Id;

            check(b.QuestCount == 3 && b.Name == "quest files", "K1", "the book holds the starter set read from its JSON file", $"{b.QuestCount} quests, '{b.Name}'");

            bool noGiver = !b.OpenDialog(A, "nobody.here");
            check(noGiver && b.DialogJson(A) == null && book.LastDenial(A) != "", "K2", "a giver the server does not know opens no dialog",
                $"refused {noGiver}, dialog {(b.DialogJson(A) == null ? "none" : "sent")}, why '{book.LastDenial(A)}'");

            bool opened = b.OpenDialog(A, herald);
            QuestDialog d = Dialog(b, A);
            check(opened && d != null && State(d, News) == "offer" && State(d, Boars) == "absent", "K3",
                "the herald's dialog is a document the mod's reader takes, with his quest on offer and no other giver's quest in it",
                d == null ? "the reader refused the document" : $"news {State(d, News)}, boars {State(d, Boars)}, {d.Entries.Count} entr(ies), npc '{d.NpcName}'");

            bool strayAccept = b.Accept(B, News);
            QuestJournal jb = Journal(b, B);
            check(!strayAccept && jb != null && jb.Active.Count == 0, "K4", "a player who is not talking to the giver cannot take his quest",
                $"accepted {strayAccept}, B's active {jb?.Active.Count}, why '{book.LastDenial(B)}'");

            bool took = b.Accept(A, News), again = b.Accept(A, News);
            QuestJournal ja = Journal(b, A);
            check(took && !again && ja != null && ja.Active.Count == 1 && ja.Find(News) != null && !ja.Find(News).IsReady, "K5",
                "accepting puts the quest in the journal, in progress, once", $"first {took}, second {again}, active {ja?.Active.Count}, state {ja?.Find(News)?.State}");

            bool wrongPlace = b.TurnIn(A, News, 0);
            check(!wrongPlace && book.PendingTake(A) == null && Journal(b, A).Active.Count == 1, "K6", "a hand-in at the wrong giver, before the task is done, is refused",
                $"handed in {wrongPlace}, why '{book.LastDenial(A)}'");

            b.CloseDialog(A);
            b.OpenDialog(A, huntmaster);
            ja = Journal(b, A);
            check(ja.Find(News) != null && ja.Find(News).IsReady && State(Dialog(b, A), News) == "report", "K7",
                "speaking with the one the quest names finishes its talk task: ready in the journal, a report in his dialog",
                $"journal {ja.Find(News)?.State}, dialog {State(Dialog(b, A), News)}");

            bool asked = b.TurnIn(A, News, 0);
            TakeRequest take = book.PendingTake(A);
            ja = Journal(b, A);
            check(asked && take != null && take.QuestId == News && take.Takes.Count == 0 && take.MayGive.Any(l => l.Name == "Coins")
                  && ja.Active.Count == 1 && ja.Done.Count == 0 && book.UnackedGrants(A).Count == 0, "K8",
                "a hand-in whose reward holds items is NOT finished at once: the server asks the client first, and nothing is paid yet",
                take == null ? $"no take request (handed in {asked}, why '{book.LastDenial(A)}')" : $"token issued, takes {take.Takes.Count}, may give {string.Join(",", take.MayGive.Select(l => l.Name + "x" + l.Count))}, active {ja.Active.Count}, done {ja.Done.Count}");
            string token = take?.Token ?? "";

            bool forged = book.Taken(A, "not-the-token", true, "");
            bool stolen = book.Taken(B, token, true, "");
            check(!forged && !stolen && book.PendingTake(A) != null && Journal(b, A).Done.Count == 0 && book.UnackedGrants(A).Count == 0 && book.UnackedGrants(B).Count == 0, "K9",
                "a made-up token, and the right token from ANOTHER player, finish nothing and pay nobody",
                $"made-up {forged}, another player's {stolen}, A done {Journal(b, A).Done.Count}, grants A {book.UnackedGrants(A).Count} B {book.UnackedGrants(B).Count}");

            bool finished = book.Taken(A, token, true, "");
            bool replay = book.Taken(A, token, true, "");
            ja = Journal(b, A);
            List<Grant> grants = book.UnackedGrants(A);
            check(finished && !replay && ja.Active.Count == 0 && ja.Done.Count == 1 && ja.Done[0].Id == News && grants.Count == 1 && book.PendingTake(A) == null, "K10",
                "the server's own token, answered once, finishes the quest and makes ONE numbered reward; the same token again does nothing",
                $"first {finished}, replay {replay}, done {ja.Done.Count}, grants {grants.Count}{(grants.Count > 0 ? " (" + grants[0].Id + " " + Lines(grants[0]) + ")" : "")}");

            int unknown = book.Ack(A, new[] { "g-999999" });
            int theirs = book.Ack(B, grants.Select(g => g.Id));
            bool stillThere = book.UnackedGrants(A).Count == 1;
            int acked = book.Ack(A, grants.Select(g => g.Id));
            int twice = book.Ack(A, grants.Select(g => g.Id));
            check(unknown == 0 && theirs == 0 && stillThere && acked == 1 && twice == 0 && book.UnackedGrants(A).Count == 0, "K11",
                "a reward stays owed until ITS player acknowledges it, and an acknowledgement twice is harmless",
                $"unknown id {unknown}, another player {theirs}, own {acked}, again {twice}, left {book.UnackedGrants(A).Count}");

            d = Dialog(b, A);
            bool tookBoars = b.Accept(A, Boars);
            check(State(d, Boars) == "offer" && tookBoars, "K12", "the finished quest unlocks the next one at the same giver", $"boars {State(d, Boars)}, accepted {tookBoars}");

            for (int i = 0; i < 4; i++) book.CreditKill(A, "Boar", 0);
            book.CreditKill(B, "Boar", 0);
            book.CreditKill(A, "Neck", 0);
            bool early = Journal(b, A).Find(Boars).IsReady;
            int have4 = Journal(b, A).Find(Boars).Objectives[0].Have;
            book.CreditKill(A, "Boar", 0);
            JournalQuest boars = Journal(b, A).Find(Boars);
            check(!early && have4 == 4 && boars.IsReady && boars.Objectives[0].Have == 5 && Journal(b, B).Active.Count == 0, "K13",
                "kills the server credits count for that player's quest alone, and only the creature asked for",
                $"after 4 boars, another player's boar and a neck: {have4} of 5, ready {early}; after the fifth: {boars.Objectives[0].Have} of 5, ready {boars.IsReady}");

            b.TurnIn(A, Boars, 0);
            TakeRequest t2 = book.PendingTake(A);
            bool paid = t2 != null && book.Taken(A, t2.Token, true, "");
            grants = book.UnackedGrants(A);
            d = Dialog(b, A);
            DialogEntry cd = d.Entries.FirstOrDefault(e => e.QuestId == Boars);
            bool tooSoon = b.Accept(A, Boars);
            clock.Advance(30 * 60 + 1);
            string later = State(Dialog(b, A), Boars);
            check(paid && grants.Count == 1 && cd != null && cd.State == "cooldown" && cd.TimeLeftS > 0 && !tooSoon && later == "offer", "K14",
                "a repeatable quest pays, waits out its time on the SERVER's clock, and is offered again after it",
                $"paid {paid} ({(grants.Count > 0 ? Lines(grants[0]) : "no grant")}), then {cd?.State} {cd?.TimeLeftS} s, accept refused {!tooSoon}, 30 min later {later}");
            book.Ack(A, grants.Select(g => g.Id));

            b.CloseDialog(A);
            b.OpenDialog(A, tanner);
            bool tookHides = b.Accept(A, Hides);
            bool askedHides = b.TurnIn(A, Hides, 0);
            TakeRequest t3 = book.PendingTake(A);
            string hidesToken = t3?.Token ?? "";
            bool couldNot = book.Taken(A, hidesToken, false, "no hides");
            JournalQuest hides = Journal(b, A).Find(Hides);
            check(tookHides && askedHides && t3 != null && t3.Takes.Count == 1 && t3.Takes[0].Name == "DeerHide" && t3.Takes[0].Count == 5
                  && !couldNot && hides != null && book.UnackedGrants(A).Count == 0, "K15",
                "a collect quest asks the client to hand over the items; when the client cannot, the quest stays and nothing is paid",
                t3 == null ? $"no take request (accepted {tookHides}, handed in {askedHides}, why '{book.LastDenial(A)}')"
                           : $"asked for {string.Join(",", t3.Takes.Select(l => l.Name + "x" + l.Count))}; answered 'could not': finished {couldNot}, still in the journal {hides != null}, grants {book.UnackedGrants(A).Count}");

            bool oldToken = book.Taken(A, hidesToken, true, "");
            b.TurnIn(A, Hides, 0);
            TakeRequest t4 = book.PendingTake(A);
            string newToken = t4?.Token ?? "";
            b.Forget(A);
            bool gone = b.DialogJson(A) == null && book.PendingTake(A) == null;
            bool late = book.Taken(A, newToken, true, "");
            ja = Journal(b, A);
            grants = book.UnackedGrants(A);
            check(!oldToken && newToken != "" && newToken != hidesToken && gone && late && ja.Find(Hides) == null && ja.Done.Any(q => q.Id == Hides) && grants.Count == 1, "K16",
                "a spent token is dead, each hand-in gets a new one, and a 'taken' that arrives after a disconnect still counts (the items are already gone)",
                $"old token {oldToken}, new token differs {newToken != hidesToken}, forgotten {gone}, late answer {late}, done {ja.Done.Count}, grants {grants.Count}{(grants.Count > 0 ? " (" + Lines(grants[0]) + ")" : "")}");

            b.OpenDialog(A, tanner);
            b.TurnIn(A, Hides, 0);
            bool nothingToHandIn = book.PendingTake(A) == null;
            b.Accept(A, Hides);
            string cooling = State(Dialog(b, A), Hides);
            clock.Advance(601);
            b.Accept(B, Hides);
            check(nothingToHandIn && cooling == "cooldown" && Journal(b, A).Active.Count == 0 && Journal(b, B).Active.Count == 0 && store.Characters.Count == 2, "K17",
                "a finished quest cannot be handed in or taken again inside its wait, and the two players' records never mixed",
                $"hand-in again asked nothing {nothingToHandIn}, state {cooling}, A active {Journal(b, A).Active.Count}, B active {Journal(b, B).Active.Count}, {store.Characters.Count} records");

            var slow = new EngineQuestBook(loaded.Catalog, new QuestStore { World = "TestWorld", WorldUid = 1 }, clock, new ScriptedRandom(0.0));
            foreach (NpcInfo n in new[] { Fixtures.Herald, Fixtures.Huntmaster })
                slow.Store.BoundGivers[n.Id] = new BoundGiver { NpcId = n.Id, Role = n.Role, Town = n.Town, Name = n.Name };
            IQuestBook s = slow;
            s.OpenDialog(A, herald); s.Accept(A, News); s.CloseDialog(A); s.OpenDialog(A, huntmaster); s.TurnIn(A, News, 0);
            string staleToken = slow.PendingTake(A)?.Token ?? "";
            clock.Advance(601);
            bool tooLate = slow.Taken(A, staleToken, true, "");
            check(staleToken != "" && !tooLate && Journal(s, A).Find(News) != null && slow.UnackedGrants(A).Count == 0 && slow.PendingTake(A) == null, "K18",
                "a 'taken' that arrives after the token's ten minutes finishes nothing and pays nothing",
                $"answered after 601 s: finished {tooLate}, still in the journal {Journal(s, A).Find(News) != null}, grants {slow.UnackedGrants(A).Count}, why '{slow.LastDenial(A)}'");

            // K19: the token does not come from the engine's dice or the clock. Two books made in the same tick, on the same frozen
            // clock and the same scripted dice, must still issue different tokens for the same hand-in.
            var tokens = new List<string>();
            for (int i = 0; i < 2; i++)
            {
                var twin = new EngineQuestBook(loaded.Catalog, new QuestStore { World = "TestWorld", WorldUid = 1 }, clock, new ScriptedRandom(0.0));
                foreach (NpcInfo n in new[] { Fixtures.Herald, Fixtures.Huntmaster })
                    twin.Store.BoundGivers[n.Id] = new BoundGiver { NpcId = n.Id, Role = n.Role, Town = n.Town, Name = n.Name };
                IQuestBook t = twin;
                t.OpenDialog(A, herald); t.Accept(A, News); t.CloseDialog(A); t.OpenDialog(A, huntmaster); t.TurnIn(A, News, 0);
                tokens.Add(twin.PendingTake(A)?.Token ?? "");
            }
            check(tokens[0].Length == 34 && tokens[1].Length == 34 && tokens[0] != tokens[1], "K19",
                "two books made in the same tick, with the same clock and the same dice, issue different hand-in tokens (16 bytes from the system's cryptographic generator)",
                $"lengths {tokens[0].Length} and {tokens[1].Length}, different {tokens[0] != tokens[1]}");
        }
    }
}
