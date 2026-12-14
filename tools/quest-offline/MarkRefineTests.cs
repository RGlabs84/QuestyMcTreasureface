// M: the mark over a giver follows the pack when the pack proves a "ready" mark is not ready (Quests\Client\MarkRefine.cs, 2026-12-14).
// The server settles a collect step at the hand-in, so it marks the hand-in person "ready" the moment a collect-only quest is taken. The client lowers that ONE mark (2 -> 3) when the
// counted journal proves no quest can truly make any giver ready; it never raises a mark and sends nothing. These checks drive the REAL book (its journal and its marks table, as the
// server writes them) through GiverClient and the API's MarkFor / HoverLine / UseVerb, with a pack that changes.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using QuestMod.Offline.Engine;
using QuestMod.Quests;
using QuestMod.Quests.Client;
using QuestMod.Quests.Engine;
using QuestMod.Quests.Server;

namespace QuestMod.Offline
{
    internal static class MarkRefineTests
    {
        const string Player = "Steam_1:100";

        // Two collect quests at the tanner: five hides and two pieces of wood.
        const string TwoCollects = @"{ ""format"": 1, ""defaults"": { ""town"": ""meadowstead"", ""visibility"": ""hidden"" },
  ""givers"": { ""meadowstead_tanner"": { ""name"": ""The Tanner"", ""role"": ""Tanner@meadowstead"" } },
  ""quests"": [
    { ""id"": ""m_hides"", ""title"": ""Hides"", ""giver"": ""meadowstead_tanner"", ""text"": { ""offer"": ""o"", ""progress"": ""p"", ""complete"": ""c"" },
      ""objectives"": [ { ""id"": ""hides"", ""collect"": { ""item"": ""DeerHide"", ""count"": 5 } } ] },
    { ""id"": ""m_wood"", ""title"": ""Wood"", ""giver"": ""meadowstead_tanner"", ""text"": { ""offer"": ""o"", ""progress"": ""p"", ""complete"": ""c"" },
      ""objectives"": [ { ""id"": ""wood"", ""collect"": { ""item"": ""Wood"", ""count"": 2 } } ] } ] }";

        // A pack that is a dictionary: prefab -> how many (the quality rule is not what these checks are about).
        sealed class Pack
        {
            internal readonly Dictionary<string, int> Items = new Dictionary<string, int>();
            internal int Count(string prefab, int quality, bool exact) => Items.TryGetValue(prefab, out int n) ? n : 0;
        }

        // The server's book for one player, and the client's two documents over it: the raw journal as the server writes it, the counted one as ServerQuestSource.JournalJson gives it.
        sealed class Rig
        {
            internal EngineQuestBook Book;
            internal readonly Pack Pack = new Pack();
            internal string RawJournal;

            internal static Rig Make(string questsJson)
            {
                var r = new Rig();
                LoadResult loaded = questsJson == null ? Fixtures.LoadShipped() : Fixtures.Load(questsJson);
                var store = new QuestStore { World = "TestWorld", WorldUid = 1 };
                foreach (NpcInfo n in new[] { Fixtures.Tanner, Fixtures.Herald, Fixtures.Huntmaster })
                    store.BoundGivers[n.Id] = new BoundGiver { NpcId = n.Id, Role = n.Role, Town = n.Town, Name = n.Name, X = n.X, Y = n.Y, Z = n.Z };
                r.Book = new EngineQuestBook(loaded.Catalog, store, new FakeClock(), new ScriptedRandom(0.0));
                return r;
            }

            internal void Take(NpcInfo giver, string questId)
            {
                Book.OpenDialog(Player, giver.Id);
                Book.Accept(Player, questId);
                Book.CloseDialog(Player);
            }

            // What the client holds now: the server's table (as the Marks frame carries it) and the two documents, the counted one recounted from the pack on every read.
            internal void Sync(bool withJournal = true)
            {
                GiverClient.Apply(Book.MarksFor(Player).Entries);
                RawJournal = Book.JournalJson(Player);
                if (!withJournal)
                {
                    MarkRefine.RawJournal = MarkRefine.CountedJournal = null;
                    return;
                }
                MarkRefine.RawJournal = () => RawJournal;
                MarkRefine.CountedJournal = () => CollectCounts.Fill(RawJournal, Pack.Count);
            }
        }

        static int Mark(NpcInfo n) => QuestingQuestAPI.MarkFor(n.Id);

        static void Reset()
        {
            MarkRefine.RawJournal = MarkRefine.CountedJournal = null;
            MarkRefine.Clear();
            GiverClient.Clear();
        }

        internal static void Run(Action<bool, string, string, string> check)
        {
            // offline there is no Unity player: say what a client says (as GiverTests does), or every API read answers "nothing"
            FieldInfo headless = typeof(Plugin).GetField("_headless", BindingFlags.NonPublic | BindingFlags.Static);
            object before = headless.GetValue(null);
            headless.SetValue(null, (bool?)false);
            try
            {
                RunAll(check);
            }
            finally
            {
                headless.SetValue(null, before);
                Reset();
            }
        }

        static void RunAll(Action<bool, string, string, string> check)
        {
            Reset();

            // M1: a collect quest taken at the tanner with 2 of 5 hides: the server says ready (2), the client says in progress (3), and the mark follows the pack back to ready (2) at 5.
            Rig a = Rig.Make(null);
            a.Take(Fixtures.Tanner, "meadowstead_tanner_hides");
            a.Pack.Items["DeerHide"] = 2;
            a.Sync();
            int server = GiverKind.Mark(a.Book.MarksFor(Player).Entries.First(e => e.Id == Fixtures.Tanner.Id).Kind);
            int at2 = Mark(Fixtures.Tanner);
            string hover2 = QuestingQuestAPI.HoverLine(Fixtures.Tanner.Id), verb2 = QuestingQuestAPI.UseVerb(Fixtures.Tanner.Id);
            bool work2 = QuestingQuestAPI.HasWork(Fixtures.Tanner.Id);
            a.Pack.Items["DeerHide"] = 4;
            int at4 = Mark(Fixtures.Tanner);
            a.Pack.Items["DeerHide"] = 5;
            int at5 = Mark(Fixtures.Tanner);
            string hover5 = QuestingQuestAPI.HoverLine(Fixtures.Tanner.Id), verb5 = QuestingQuestAPI.UseVerb(Fixtures.Tanner.Id);
            a.Pack.Items["DeerHide"] = 1;
            int back1 = Mark(Fixtures.Tanner);
            check(server == QuestingQuestAPI.MarkReady && at2 == QuestingQuestAPI.MarkInProgress && at4 == QuestingQuestAPI.MarkInProgress && at5 == QuestingQuestAPI.MarkReady && back1 == QuestingQuestAPI.MarkInProgress
                  && work2 && hover2 == "Your quest is under way" && verb2 == "Quests" && hover5 == "Quest ready to hand in" && verb5 == "Hand in",
                "M1", "a collect quest taken at the tanner: the server's table says ready (2); with 2 of 5 hides MarkFor says in progress (3) and the hover line and use verb are the in-progress words ('Quests', still work); 4 of 5 the same; 5 of 5 MarkFor reads 2 again with 'Hand in'; drop to 1 and it is 3 again",
                $"server {server}; hides 2 -> {at2} ('{hover2}' / '{verb2}'), 4 -> {at4}, 5 -> {at5} ('{hover5}' / '{verb5}'), 1 -> {back1}");

            // M2: the same quest plus a separate quest with an undone talk step (the herald's news): the tanner's mark stays 2 whatever the pack holds; so does the huntmaster's (the talk target).
            Rig b = Rig.Make(null);
            b.Take(Fixtures.Tanner, "meadowstead_tanner_hides");
            b.Take(Fixtures.Herald, "meadowstead_herald_news");
            b.Pack.Items["DeerHide"] = 2;
            b.Sync();
            int tannerTalk = Mark(Fixtures.Tanner), huntTalk = Mark(Fixtures.Huntmaster);
            int serverTanner = GiverKind.Mark(b.Book.MarksFor(Player).Entries.First(e => e.Id == Fixtures.Tanner.Id).Kind);
            b.Pack.Items["DeerHide"] = 5;
            int tannerFull = Mark(Fixtures.Tanner);
            check(serverTanner == 2 && tannerTalk == QuestingQuestAPI.MarkReady && huntTalk == QuestingQuestAPI.MarkReady && tannerFull == QuestingQuestAPI.MarkReady,
                "M2", "with a separate quest that has an undone talk step the tanner's mark stays ready (2) at 2 of 5 hides (the talk step makes its person ready and the journal does not say who), and so does the huntmaster's",
                $"server tanner {serverTanner}; hides 2: tanner {tannerTalk}, huntmaster {huntTalk}; hides 5: tanner {tannerFull}");

            // M3: a second quest that is truly ready: the mark stays 2. Two collect quests: hides 2 of 5 (short) and wood 2 of 2 (full). Then wood is short too, and both quests are in progress: 3.
            Rig c = Rig.Make(TwoCollects);
            c.Take(Fixtures.Tanner, "m_hides");
            c.Take(Fixtures.Tanner, "m_wood");
            c.Pack.Items["DeerHide"] = 2;
            c.Pack.Items["Wood"] = 2;
            c.Sync();
            int oneReady = Mark(Fixtures.Tanner);
            c.Pack.Items["Wood"] = 1;
            int noneReady = Mark(Fixtures.Tanner);
            c.Pack.Items["DeerHide"] = 5;
            int hidesOnly = Mark(Fixtures.Tanner);
            check(oneReady == QuestingQuestAPI.MarkReady && noneReady == QuestingQuestAPI.MarkInProgress && hidesOnly == QuestingQuestAPI.MarkReady,
                "M3", "two collect quests at the tanner: hides short but wood full keeps the mark at ready (2, a quest is truly ready); both short lowers it (3); hides full with wood short is ready again (2)",
                $"hides 2 + wood 2 -> {oneReady}; hides 2 + wood 1 -> {noneReady}; hides 5 + wood 1 -> {hidesOnly}");

            // M4: no journal, a journal that does not parse, a journal that does not match the server's: the server's mark stays 2 (a missing source, a null, garbage, an empty string).
            Rig d = Rig.Make(null);
            d.Take(Fixtures.Tanner, "meadowstead_tanner_hides");
            d.Pack.Items["DeerHide"] = 2;
            d.Sync(false);
            int noSource = Mark(Fixtures.Tanner);
            MarkRefine.RawJournal = () => d.RawJournal;
            MarkRefine.CountedJournal = () => null;
            int nullCounted = Mark(Fixtures.Tanner);
            MarkRefine.CountedJournal = () => "this is {not json";
            int garbage = Mark(Fixtures.Tanner);
            MarkRefine.CountedJournal = () => "";
            int empty = Mark(Fixtures.Tanner);
            MarkRefine.RawJournal = () => null;
            MarkRefine.CountedJournal = () => CollectCounts.Fill(d.RawJournal, d.Pack.Count);
            int noRaw = Mark(Fixtures.Tanner);
            MarkRefine.RawJournal = () => throw new InvalidOperationException("a source that breaks");
            int throws = Mark(Fixtures.Tanner);
            MarkRefine.RawJournal = () => d.RawJournal;
            int healed = Mark(Fixtures.Tanner);
            check(noSource == 2 && nullCounted == 2 && garbage == 2 && empty == 2 && noRaw == 2 && throws == 2 && healed == 3,
                "M4", "with no journal (no source wired, a null, an empty string, garbage, a source that throws) the mark stays the server's 2; with both documents back it is 3 at once",
                $"no source {noSource}, null {nullCounted}, garbage {garbage}, empty {empty}, no raw {noRaw}, throws {throws}; both back {healed}");

            // M5: offer, none, in progress and the talk kind are untouched, whatever the journal says (a table built by hand over the lowering journal of M1).
            a.Pack.Items["DeerHide"] = 2;
            a.Sync();
            GiverClient.Apply(new List<MarkEntry>
            {
                new MarkEntry { Id = "t.offer", Kind = GiverKind.Offer },
                new MarkEntry { Id = "t.ready", Kind = GiverKind.Ready },
                new MarkEntry { Id = "t.prog", Kind = GiverKind.Progress },
                new MarkEntry { Id = "t.talk", Kind = GiverKind.Talk }
            });
            int mOffer = QuestingQuestAPI.MarkFor("t.offer"), mReady = QuestingQuestAPI.MarkFor("t.ready"), mProg = QuestingQuestAPI.MarkFor("t.prog"), mTalk = QuestingQuestAPI.MarkFor("t.talk"), mNone = QuestingQuestAPI.MarkFor("t.nobody"), mNull = QuestingQuestAPI.MarkFor(null);
            string hTalk = QuestingQuestAPI.HoverLine("t.talk"), hOffer = QuestingQuestAPI.HoverLine("t.offer");
            check(mOffer == QuestingQuestAPI.MarkOffer && mReady == QuestingQuestAPI.MarkInProgress && mProg == QuestingQuestAPI.MarkInProgress && mTalk == QuestingQuestAPI.MarkReady && mNone == QuestingQuestAPI.MarkNone && mNull == QuestingQuestAPI.MarkNone
                  && hTalk == "Your quest sent you here" && hOffer == "Has work for you",
                "M5", "while the pack proves nothing is ready: offer stays 1, a person a quest sent the player to (the talk kind) stays 2 with its own hover line, in progress stays 3, an unknown giver and null stay 0; only the ready kind drops to 3",
                $"offer {mOffer} ('{hOffer}'), ready {mReady}, in progress {mProg}, talk {mTalk} ('{hTalk}'), nobody {mNone}, null {mNull}");

            // M6: only one answer ever differs from the server's: the ready kind, and only to in progress (3), and only while the lowering holds. Every other kind byte (0 to 6, the unknown ones
            // included) answers exactly the server's mark with the lowering on and off, and the ready kind answers 2 with it off. Nothing is ever raised to ready or to an offer.
            int differs = 0, tried = 0, lowered = 0;
            foreach (bool lowering in new[] { false, true })
            {
                a.Pack.Items["DeerHide"] = lowering ? 2 : 5;
                a.Sync();
                for (byte kind = 0; kind <= 6; kind++)
                {
                    GiverClient.Apply(kind == 0 ? new List<MarkEntry>() : new List<MarkEntry> { new MarkEntry { Id = "k", Kind = kind } });
                    tried++;
                    int got = QuestingQuestAPI.MarkFor("k"), server6 = GiverKind.Mark(kind);
                    if (got == server6) continue;
                    if (lowering && kind == GiverKind.Ready && got == QuestingQuestAPI.MarkInProgress) lowered++;
                    else differs++;
                }
            }
            check(differs == 0 && lowered == 1 && tried == 14, "M6", "only the ready kind with the lowering on is changed (to 3): for every kind byte 0 to 6, with the lowering on and off, MarkFor is the server's own mark, bar that one answer",
                $"{differs} other answers differ, {lowered} lowered, of {tried} answers");

            // M7: the refinement moves RefinedRevision (what raises MarksChanged) when the pack crosses 5 hides, and the server's own Revision does not move.
            a.Pack.Items["DeerHide"] = 2;
            a.Sync();
            int rev = GiverClient.Revision, ref2 = GiverClient.RefinedRevision;
            a.Pack.Items["DeerHide"] = 5;
            int rev5 = GiverClient.Revision, ref5 = GiverClient.RefinedRevision;
            a.Pack.Items["DeerHide"] = 5;
            int ref5b = GiverClient.RefinedRevision;
            a.Pack.Items["DeerHide"] = 3;
            int ref3 = GiverClient.RefinedRevision;
            check(rev == rev5 && ref2 != ref5 && ref5 == ref5b && ref3 != ref5,
                "M7", "when the pack crosses 5 hides the refined revision (the stamp MarksChanged is raised from) moves although the server's table did not, and it is steady while nothing changes",
                $"table revision {rev} -> {rev5}; refined {ref2} -> {ref5} -> {ref5b} -> {ref3}");

            // M8: the pure judgement over hand-written documents: what it keeps (false) and what it lowers (true).
            const string rawReadyHides = "{\"active\":[{\"id\":\"q1\",\"state\":\"ready\",\"objectives\":[{\"id\":\"o\",\"kind\":\"collect\",\"have\":0,\"need\":5,\"done\":false,\"item\":\"DeerHide\"}]}]}";
            const string cntShort = "{\"active\":[{\"id\":\"q1\",\"state\":\"active\",\"objectives\":[{\"id\":\"o\",\"kind\":\"collect\",\"have\":2,\"need\":5,\"done\":false,\"item\":\"DeerHide\"}]}]}";
            const string cntFull = "{\"active\":[{\"id\":\"q1\",\"state\":\"ready\",\"objectives\":[{\"id\":\"o\",\"kind\":\"collect\",\"have\":5,\"need\":5,\"done\":true,\"item\":\"DeerHide\"}]}]}";
            string withExtra(string extraQuest, string baseDoc) => baseDoc.Replace("{\"active\":[", "{\"active\":[" + extraQuest + ",");
            const string talkUndone = "{\"id\":\"q2\",\"state\":\"active\",\"objectives\":[{\"id\":\"t\",\"kind\":\"talk\",\"have\":0,\"need\":1,\"done\":false}]}";
            const string talkDone = "{\"id\":\"q2\",\"state\":\"active\",\"objectives\":[{\"id\":\"t\",\"kind\":\"talk\",\"have\":1,\"need\":1,\"done\":true},{\"id\":\"k\",\"kind\":\"kill\",\"have\":1,\"need\":5,\"done\":false}]}";
            const string unreadable = "{\"id\":\"q2\",\"state\":\"active\",\"objectives\":[{\"id\":\"x\",\"kind\":\"\",\"have\":1,\"need\":1,\"done\":false}]}";
            const string retired = "{\"id\":\"q2\",\"state\":\"retired\",\"objectives\":[{\"id\":\"x\",\"kind\":\"\",\"have\":1,\"need\":1,\"done\":false}]}";
            const string killOnly = "{\"id\":\"q2\",\"state\":\"active\",\"objectives\":[{\"id\":\"k\",\"kind\":\"kill\",\"have\":1,\"need\":5,\"done\":false}]}";
            const string outsideTask = "{\"id\":\"q2\",\"state\":\"active\",\"objectives\":[{\"id\":\"w\",\"kind\":\"outside\",\"have\":0,\"need\":3,\"done\":false}]}";
            const string outsideReady = "{\"id\":\"q2\",\"state\":\"ready\",\"objectives\":[{\"id\":\"w\",\"kind\":\"outside\",\"have\":3,\"need\":3,\"done\":true}]}";
            string rawWith(string extra) => withExtra(extra, rawReadyHides);
            string cntWith(string extra) => withExtra(extra, cntShort);
            var cases = new List<KeyValuePair<string, bool>>
            {
                new KeyValuePair<string, bool>("short collect alone", MarkRefine.Judge(rawReadyHides, cntShort)),                              // true
                new KeyValuePair<string, bool>("a full pack (ready again)", !MarkRefine.Judge(rawReadyHides, cntFull)),                          // false
                new KeyValuePair<string, bool>("an undone talk step elsewhere", !MarkRefine.Judge(rawWith(talkUndone), cntWith(talkUndone))),    // false
                new KeyValuePair<string, bool>("a done talk step and a kill short", MarkRefine.Judge(rawWith(talkDone), cntWith(talkDone))),     // true
                new KeyValuePair<string, bool>("a step with no kind (no catalog labels)", !MarkRefine.Judge(rawWith(unreadable), cntWith(unreadable))), // false
                new KeyValuePair<string, bool>("a retired quest alongside", MarkRefine.Judge(rawWith(retired), cntWith(retired))),               // true
                new KeyValuePair<string, bool>("a kill-only quest in progress", MarkRefine.Judge(rawWith(killOnly), cntWith(killOnly))),        // true
                new KeyValuePair<string, bool>("an outside task in progress", MarkRefine.Judge(rawWith(outsideTask), cntWith(outsideTask))),      // true
                new KeyValuePair<string, bool>("an outside quest the server calls ready", !MarkRefine.Judge(rawWith(outsideReady), cntWith(outsideReady))), // false
                new KeyValuePair<string, bool>("nothing the server called ready", !MarkRefine.Judge(cntShort, cntShort)),                          // false
                new KeyValuePair<string, bool>("documents of different quests", !MarkRefine.Judge(rawReadyHides, cntShort.Replace("\"q1\"", "\"q9\""))), // false
                new KeyValuePair<string, bool>("a count of quests that does not match", !MarkRefine.Judge(rawReadyHides, withExtra(killOnly, cntShort))), // false
                new KeyValuePair<string, bool>("not an object / no active list", !MarkRefine.Judge("[]", cntShort) && !MarkRefine.Judge(rawReadyHides, "{}") && !MarkRefine.Judge(null, cntShort) && !MarkRefine.Judge(rawReadyHides, "")),
                new KeyValuePair<string, bool>("ready that was never lowered (no collect step)", !MarkRefine.Judge(rawReadyHides, cntShort.Replace("collect", "kill")))   // false
            };
            var wrong = cases.Where(x => !x.Value).Select(x => x.Key).ToList();
            check(wrong.Count == 0, "M8", "the judgement over hand-written documents keeps the server's mark for a full pack, an undone talk step, a step it cannot read, an outside quest the server calls ready, documents that do not match or do not parse, and lowers it for a short collect step beside done talk steps, kill and outside tasks in progress, or a retired quest",
                $"{cases.Count - wrong.Count} of {cases.Count} cases as expected{(wrong.Count > 0 ? "; wrong: " + string.Join(", ", wrong) : "")}");
        }
    }
}
