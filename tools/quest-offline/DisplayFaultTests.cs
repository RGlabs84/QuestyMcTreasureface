// Y: two display faults found in the game run of 2026-12-14 (fixed the same day), written to FAIL on the build before the fix.
//   Y1-Y5, the journal's "Given by": the journal showed the giver's raw id ("meadowstead.huntmaster") where the dialog shows the name.
//   (The second fault, a collect-only quest saying "Ready" with its counted steps short, is W10-W12 in CollectCountTests, beside the counting it belongs to.)
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using QuestMod.Offline.Engine;
using QuestMod.Quests;
using QuestMod.Quests.Engine;
using QuestMod.Quests.Server;
using JournalQuest = QuestMod.Quests.JournalQuest;

namespace QuestMod.Offline
{
    internal static class DisplayFaultTests
    {
        const string Hides = "meadowstead_tanner_hides";
        const string Player = "Steam_1:100";

        // The real book, the tanner bound as `bound` says, the hides quest taken from him. Returns the book and the store so a test can change the world after.
        static EngineQuestBook Taken(string boundName, out QuestStore store)
        {
            LoadResult loaded = Fixtures.LoadShipped();
            store = new QuestStore { World = "TestWorld", WorldUid = 1 };
            NpcInfo n = Fixtures.Tanner;
            store.BoundGivers[n.Id] = new BoundGiver { NpcId = n.Id, Role = n.Role, Town = n.Town, Name = boundName, X = n.X, Y = n.Y, Z = n.Z };
            var book = new EngineQuestBook(loaded.Catalog, store, new FakeClock(), new ScriptedRandom(0.0));
            book.OpenDialog(Player, n.Id);
            book.Accept(Player, Hides);
            return book;
        }

        static JObject Giver(string journalJson) => (JObject)JObject.Parse(journalJson)["active"].First(q => (string)q["id"] == Hides)["giver"];

        internal static void Run(Action<bool, string, string, string> check)
        {
            // Y1: the person who gave the quest is not in the directory when the journal is read (a person unbound, a mod that registered them gone or not yet
            // answered, a save carried to another world): the journal still says the name the dialog showed when the quest was taken, and still names the id beside it.
            EngineQuestBook book = Taken(Fixtures.Tanner.Name, out QuestStore store);
            JObject withGiver = Giver(book.JournalJson(Player));
            store.BoundGivers.Remove(Fixtures.Tanner.Id);
            JObject gone = Giver(book.JournalJson(Player));
            check((string)withGiver["name"] == Fixtures.Tanner.Name && (string)gone["name"] == Fixtures.Tanner.Name && (string)gone["npc"] == Fixtures.Tanner.Id && (string)gone["town"] == "meadowstead",
                "Y1", "the journal says the giver's name (the one the dialog showed) even when the giver is no longer in the directory, and keeps the old fields beside it (npc, town)",
                $"with the giver {withGiver.ToString(Newtonsoft.Json.Formatting.None)}; after the giver left {gone.ToString(Newtonsoft.Json.Formatting.None)}");

            // Y2: a giver bound with no name has none to show: the journal says the role, never the id.
            EngineQuestBook nameless = Taken("", out _);
            JObject anon = Giver(nameless.JournalJson(Player));
            check((string)anon["name"] == Fixtures.Tanner.Role && (string)anon["npc"] == Fixtures.Tanner.Id,
                "Y2", "a giver bound without a name shows as its role in the journal (Tanner), never as its id",
                anon.ToString(Newtonsoft.Json.Formatting.None));

            // Y4: the name survives a restart: written into the save beside the quest, read back, and the journal of a fresh book over it (the giver absent) still says it. A save from
            // before (no such field) cannot say it: the journal then uses the quest files' giver for it (a name or a role) and still never the id.
            LoadResult loaded = Fixtures.LoadShipped();
            Taken(Fixtures.Tanner.Name, out QuestStore saved);
            string saveText = StoreJson.Write(saved);
            QuestStore restored = StoreJson.Read(saveText);
            restored.BoundGivers.Clear();
            string reopened = new EngineQuestBook(loaded.Catalog, restored, new FakeClock(), new ScriptedRandom(0.0)).JournalJson(Player);
            JObject back = Giver(reopened);
            JObject oldSave = JObject.Parse(saveText);
            foreach (JProperty ch in oldSave["characters"].Children<JProperty>())
                foreach (JProperty q in ch.Value["active"].Children<JProperty>()) ((JObject)q.Value).Remove("giverName");
            QuestStore old = StoreJson.Read(oldSave.ToString());
            old.BoundGivers.Clear();
            JObject fromOld = Giver(new EngineQuestBook(loaded.Catalog, old, new FakeClock(), new ScriptedRandom(0.0)).JournalJson(Player));
            string oldName = (string)fromOld["name"] ?? "";
            check(saveText.Contains("Tove the Tanner") && (string)back["name"] == Fixtures.Tanner.Name && oldName.Length > 0 && oldName != Fixtures.Tanner.Id,
                "Y4", "the giver's name is kept in the save and read back after a restart; a save from before has none and the journal then says the quest files' giver for it (a name or a role), never the id",
                $"restarted: {back.ToString(Newtonsoft.Json.Formatting.None)}; save from before: {fromOld.ToString(Newtonsoft.Json.Formatting.None)}");

            // Y5: the client's reader: a journal from a server that still wrote the id as the name draws no id (the name is empty, the window then says a neutral word).
            string oldDoc = "{\"v\":1,\"maxActive\":10,\"tracked\":null,\"active\":[{\"id\":\"q\",\"title\":\"T\",\"state\":\"active\",\"giver\":{\"npc\":\"meadowstead.huntmaster\",\"name\":\"meadowstead.huntmaster\",\"town\":\"meadowstead\"},\"objectives\":[]}],\"done\":[]}";
            string namedDoc = oldDoc.Replace("\"name\":\"meadowstead.huntmaster\"", "\"name\":\"Brann the Huntmaster\"");
            QuestJson.TryParseJournal(oldDoc, out QuestJournal jOld, out _);
            QuestJson.TryParseJournal(namedDoc, out QuestJournal jNamed, out _);
            JournalQuest qOld = jOld?.Active.FirstOrDefault(), qNamed = jNamed?.Active.FirstOrDefault();
            check(qOld != null && qOld.GiverName.Length == 0 && qOld.GiverNpc == "meadowstead.huntmaster" && qNamed != null && qNamed.GiverName == "Brann the Huntmaster",
                "Y5", "the client's journal reader drops a giver 'name' that is just the giver's id (an older server), and keeps a real name",
                $"id as name -> '{qOld?.GiverName}'; real name -> '{qNamed?.GiverName}'");
        }
    }
}
