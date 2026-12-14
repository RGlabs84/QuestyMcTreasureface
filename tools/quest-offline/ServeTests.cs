// V: serving the real book (milestone 2, slice 3), with no game. The DECISIONS are the real ones (QuestRules' keys, ServeRules, QuestSession,
// the engine book, the engine's StoreFile on real temp folders); only the game's own facts are stood in for by numbers and a fake clock.
//   V1-V8    who a player is: the character key, "not ready", two characters of one account, two accounts, a character that is not the peer's own
//   V9-V12   the setting that chooses the book, and where the quest folder and the save file are
//   V13-V16  the quest folder: the starter set written once, read, a change noticed, a parse error keeping the old catalog
//   V17-V21  the save file: written beside the world, read back after a "restart", a whole quest survives, one character's progress never another's
//   V22-V24  binding a giver, the way the admin's command does
// What these cannot show (needs a game): the hooks on ZNet.Save and ZNet.Shutdown, the read of the character ZDO, the folder on a real server.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QuestMod.Configuration;
using QuestMod.Offline.Engine;
using QuestMod.Quests;
using QuestMod.Quests.Engine;
using QuestMod.Quests.Server;
using DialogEntry = QuestMod.Quests.DialogEntry;

namespace QuestMod.Offline
{
    internal static class ServeTests
    {
        const string News = "meadowstead_herald_news", Boars = "meadowstead_huntmaster_boars", Hides = "meadowstead_tanner_hides";
        static string _root;

        static string Fresh(string name)
        {
            string dir = Path.Combine(_root, name);
            Directory.CreateDirectory(dir);
            return dir;
        }

        // The game index the server has today: the engine's own test lists, with the objective kinds the server can really run.
        static IGameIndex ServerIndex()
        {
            SimpleGameIndex index = Fixtures.Index();
            index.ActiveKinds.Clear();
            foreach (ObjectiveKind k in Enum.GetValues(typeof(ObjectiveKind)))
                if (ServeRules.IsKindActive(k)) index.ActiveKinds.Add(k);
            return index;
        }

        static string FolderOf(string root) => Path.Combine(root, "config", "quests");
        static string SaveOf(string root, string world) => ServeRules.SavePath(Path.Combine(root, "worlds_local"), world);

        static QuestSession Open(string root, FakeClock clock, string world = "Dev", long uid = 7) =>
            QuestSession.Open(FolderOf(root), SaveOf(root, world), world, uid, npcs => ServerIndex(), clock, new ScriptedRandom(0.0), new EngineOptions());

        static void BindThree(QuestSession s)
        {
            uint object_ = 1;   // three objects: one object is one giver
            foreach (NpcInfo n in new[] { Fixtures.Herald, Fixtures.Huntmaster, Fixtures.Tanner })
                BoundGiverRules.Bind(s.Disk.Store, n.Id, n.Role, n.Town, n.Name, "sign", 1, object_++, n.X, n.Y, n.Z, out _);
            s.MarkChanged();
        }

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

        static string NewsId => Fixtures.Herald.Id;

        internal static void Run(Action<bool, string, string, string> check)
        {
            _root = Path.Combine(Path.GetTempPath(), "quest-serve-tests-" + System.Diagnostics.Process.GetCurrentProcess().Id);
            try
            {
                Directory.CreateDirectory(_root);
                Keys(check);
                Settings(check);
                Folder(check);
                Saving(check);
                Binding(check);
            }
            finally
            {
                try { Directory.Delete(_root, true); } catch (Exception) { }
            }
        }

        // ---- who a player is ---------------------------------------------------------------------------------------------------------

        static void Keys(Action<bool, string, string, string> check)
        {
            string k1 = QuestRules.CharacterKeyOf("Steam_100", 23);
            check(k1 == "p:Steam_100:23" && QuestRules.CharacterKeyOf(" Steam_100 ", 23) == k1, "V1",
                "a character's key is the connection's platform id plus the character's own id", k1 ?? "null");

            KeyResult none = QuestRules.Resolve(null, 23, true), blank = QuestRules.Resolve("  ", 23, true);
            KeyResult noChar = QuestRules.Resolve("Steam_100", 0, true);
            check(none.Status == KeyStatus.NoPlatform && blank.Status == KeyStatus.NoPlatform && none.Key == null && noChar.Status == KeyStatus.NotReady && noChar.Key == null, "V2",
                "no platform id is served nothing, and a platform id with no character yet is NOT READY (no key, so nothing can be applied)",
                $"no id {none.Status}, blank {blank.Status}, no character {noChar.Status}");

            // Not ready changes no state: with no key the channel is never reached, so a book that was given nothing holds nothing.
            var clock = new FakeClock();
            string root = Fresh("v3");
            QuestSession s = Open(root, clock);
            BindThree(s);
            int before = s.Disk.Store.Characters.Count;
            long rev = s.Book.Revision;
            KeyResult early = QuestRules.Resolve("Steam_100", 0, true);
            bool applied = early.Key != null && QuestRules.Apply(s.Book, early.Key, QuestRequest.OpenDialog, NewsId, 0);
            check(early.Status == KeyStatus.NotReady && !applied && s.Disk.Store.Characters.Count == before && s.Book.Revision == rev, "V3",
                "a request before the character is known changes nothing in the book",
                $"status {early.Status}, applied {applied}, records {before} then {s.Disk.Store.Characters.Count}, revision {rev} then {s.Book.Revision}");
            s.Close();

            string a1 = QuestRules.CharacterKeyOf("Steam_100", 1), a2 = QuestRules.CharacterKeyOf("Steam_100", 2);
            check(a1 != a2 && a1 != null && a2 != null, "V4", "two characters of one account have two keys", $"{a1} and {a2}");

            string x = QuestRules.CharacterKeyOf("Steam_100", 5), y = QuestRules.CharacterKeyOf("Steam_200", 5);
            check(x != y, "V5", "two accounts never share a key, even for the same character id", $"{x} and {y}");

            // A client may name any character id: the best it gets is a record under ITS OWN platform id.
            string lie = QuestRules.CharacterKeyOf("Steam_200", 1);
            string tricky1 = QuestRules.CharacterKeyOf("Steam_1", 23), tricky2 = QuestRules.CharacterKeyOf("Steam_1:2", 3), neg = QuestRules.CharacterKeyOf("Steam_1", -23);
            check(lie != a1 && lie.StartsWith("p:Steam_200:", StringComparison.Ordinal) && tricky1 != tricky2 && neg == "p:Steam_1:-23" && neg != tricky1, "V6",
                "whatever character id a client names, its key still begins with ITS platform id; ids that look alike when joined stay apart; a negative id is a valid id",
                $"another account's id for character 1: {lie} (not {a1}); '{tricky1}' vs '{tricky2}'; negative id {neg}");

            long own = QuestRules.CharacterIdFrom(77, 77, 4242), theirs = QuestRules.CharacterIdFrom(77, 88, 4242), unowned = QuestRules.CharacterIdFrom(77, 0, 4242);
            long noUid = QuestRules.CharacterIdFrom(0, 0, 4242), unset = QuestRules.CharacterIdFrom(77, 77, 0), negId = QuestRules.CharacterIdFrom(77, 77, -4242);
            check(own == 4242 && theirs == 0 && unowned == 0 && noUid == 0 && unset == 0 && negId == -4242, "V7",
                "a character ZDO counts only when the server's own table says THIS peer owns it: pointing at another player's character (or at nobody's) is 'not ready'",
                $"own {own}, another peer's {theirs}, unowned {unowned}, peer 0 {noUid}, id unset {unset}, negative id {negId}");

            KeyResult perAccount = QuestRules.Resolve("Steam_100", 0, false), perChar = QuestRules.Resolve("Steam_100", 23, true);
            check(perAccount.Status == KeyStatus.Ready && perAccount.Key == QuestRules.PlayerKeyOf("Steam_100") && perChar.Key == k1
                  && QuestRules.CharacterKeyOf("local", 1) != QuestRules.LocalPlayer, "V8",
                "the test book still keys by the connection alone and needs no character; no character key can be the host's own 'local' key",
                $"test book key {perAccount.Key}, real book key {perChar.Key}");
        }

        // ---- the setting, the folder and the file ---------------------------------------------------------------------------------------

        static void Settings(Action<bool, string, string, string> check)
        {
            check(ServeRules.Choose(true, QuestBookMode.Off) == QuestBookMode.Test && ServeRules.Choose(true, QuestBookMode.Files) == QuestBookMode.Test
                  && ServeRules.Choose(false, QuestBookMode.Off) == QuestBookMode.Off && ServeRules.Choose(false, QuestBookMode.Files) == QuestBookMode.Files
                  && ServeRules.Choose(false, QuestBookMode.Test) == QuestBookMode.Test, "V9",
                "Test Quests on always serves the test book (its old meaning, which the rigs flip); off, the setting Quest Book picks Off, Files or Test",
                $"on+Off {ServeRules.Choose(true, QuestBookMode.Off)}, on+Files {ServeRules.Choose(true, QuestBookMode.Files)}, off+Off {ServeRules.Choose(false, QuestBookMode.Off)}, off+Files {ServeRules.Choose(false, QuestBookMode.Files)}, off+Test {ServeRules.Choose(false, QuestBookMode.Test)}");

            check(ServeRules.DefaultBook == QuestBookMode.Files, "V10", "a server that changes nothing serves the real book", $"default {ServeRules.DefaultBook}");

            string cfg = Path.Combine("x", "BepInEx", "config");
            string folder = ServeRules.QuestFolderOf(cfg);
            string worlds = Path.Combine("x", "saves", "worlds_local");
            string save = ServeRules.SavePath(worlds, "My: World?");
            string setsFile = Path.Combine(Path.Combine(cfg, ModInfo.ConfigFolder), "quest-sets.json");
            check(folder == Path.Combine(Path.Combine(cfg, ModInfo.ConfigFolder), "quests") && Path.GetDirectoryName(save) == worlds && save.EndsWith(".questmod.json", StringComparison.Ordinal)
                  && Path.GetFileName(save).IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && Path.GetExtension(save) == ".json" && !setsFile.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal), "V11",
                "the quest folder is <config>/<mod folder>/quests, the save sits beside the world (a name the game's save scanner does not take for a world), and quest-sets.json lies outside the quest folder",
                $"folder {folder}; save {save}; sets file {setsFile}");

            check(ServeRules.SafeFileName("") == "world" && ServeRules.SafeFileName("   ") == "world" && ServeRules.SafeFileName("Dev World") == "Dev World" && ServeRules.SafeFileName("a/b") == "a_b", "V12",
                "a world's name becomes a safe file name", $"'{ServeRules.SafeFileName("a/b")}', '{ServeRules.SafeFileName("")}'");
        }

        static void Folder(Action<bool, string, string, string> check)
        {
            string root = Fresh("v13");
            string folder = FolderOf(root);
            string text = ServeRules.StarterText();
            string fixtureText = File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "Engine", "fixtures", "meadowstead", "first-steps.json"), System.Text.Encoding.UTF8);
            bool wrote = ServeRules.EnsureStarter(folder, text, out string problem);
            string path = Path.Combine(folder, ServeRules.StarterFileName);
            string Body(string t) => t.Substring(t.IndexOf("\n{", StringComparison.Ordinal) + 1).Replace("\r\n", "\n");   // below the header comments
            bool same = File.Exists(path) && File.ReadAllText(path, System.Text.Encoding.UTF8) == text && Body(text) == Body(fixtureText);
            File.WriteAllText(path, "[]");
            bool again = ServeRules.EnsureStarter(folder, text, out _);
            bool kept = File.ReadAllText(path) == "[]";
            File.Delete(path);
            bool afterDelete = ServeRules.EnsureStarter(folder, text, out _);
            check(text != null && wrote && problem == null && same && !again && kept && !afterDelete && !File.Exists(path), "V13",
                "the starter set (the shipped file, the engine tests' own fixture) is written when the quest folder is new, and never again: an edit stays, a deleted file stays deleted",
                $"embedded {(text == null ? "MISSING" : text.Length + " characters")}, written {wrote}, as embedded and the same quests as the engine tests' fixture {same}, second run wrote {again}, edit kept {kept}, after deleting wrote {afterDelete}");

            // The first open of a server: folder made, starter read, nothing on disk to read yet.
            var clock = new FakeClock();
            string root2 = Fresh("v14");
            QuestSession s = Open(root2, clock);
            string starter = Path.Combine(FolderOf(root2), ServeRules.StarterFileName);
            check(File.Exists(starter) && s.Book.QuestCount == 3 && s.Last.Summary.Quests == 3 && s.Last.Summary.Errors == 0 && !s.Last.Diagnostics.Items.Any(d => d.Severity == Severity.Error)
                  && s.Book.Name == "quest files", "V14",
                "a new server's first start writes the starter set and reads it: all three quests on, the kill quest too (milestone 3 credits kills), with no error",
                $"starter written {File.Exists(starter)}, {s.Book.QuestCount} on of {s.Last.Summary.Quests}, {s.Last.Summary.Errors} error(s): " + string.Join(" | ", s.Last.Diagnostics.Items.Where(d => d.Severity == Severity.Error).Select(d => d.ToString())));

            // quest-sets.json (a later milestone) sits above the quest folder and is not read as a quest file.
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(FolderOf(root2)), "quest-sets.json"), "this is not a quest file {");
            check(!s.FolderChanged() && s.Reload().Applied && s.Book.QuestCount == 3, "V15",
                "a file next to the quest folder (quest-sets.json) is neither read as a quest nor taken for a change", $"changed {s.FolderChanged()}, {s.Book.QuestCount} on");

            // A change is noticed; a file that is not valid JSON keeps the old catalog; the fixed file is taken.
            string rev0 = s.Last.Catalog.Revision;
            File.WriteAllText(Path.Combine(FolderOf(root2), "extra.json"), "[ { \"id\": \"unfinished\", ");
            bool noticed = s.FolderChanged();
            ReloadResult broken = s.PollFolder();
            bool keptOld = broken != null && broken.KeptOld && !broken.Applied && s.Book.QuestCount == 3 && s.Last.Catalog.Revision == rev0;
            ReloadResult quiet = s.PollFolder();
            File.Delete(Path.Combine(FolderOf(root2), "extra.json"));
            ReloadResult fixedUp = s.PollFolder();
            check(noticed && keptOld && quiet == null && fixedUp != null && fixedUp.Applied && !fixedUp.KeptOld && s.Book.QuestCount == 3, "V16",
                "a changed quest file is noticed once; a file that is not valid JSON leaves the quests as they were (and says so); taking it away reads again",
                $"noticed {noticed}, broken edit kept the old catalog {keptOld}, polled again with no change {(quiet == null ? "nothing" : "read")}, fixed {fixedUp?.Applied}");

            // A good new quest file goes live, and a quest a player holds is not lost when it goes.
            string newQuest = "{ \"format\": 1, \"quests\": [ { \"id\": \"meadowstead_extra\", \"title\": \"Extra\", \"giver\": \"meadowstead_herald\", \"turn_in\": \"meadowstead_huntmaster\", \"text\": { \"offer\": \"o\", \"progress\": \"p\", \"complete\": \"c\" }, \"objectives\": [ { \"id\": \"x\", \"talk\": { \"giver\": \"meadowstead_huntmaster\" } } ] } ] }";
            int onBefore = s.Book.QuestCount;
            File.WriteAllText(Path.Combine(FolderOf(root2), "extra.json"), newQuest);
            ReloadResult added = s.PollFolder();
            check(added != null && added.Applied && s.Book.QuestCount == onBefore + 1, "V16b",
                "a quest file added while the server runs is read by the next poll, without a restart", $"read {added != null}, applied {added?.Applied}, quests on {onBefore} then {s.Book.QuestCount}" + (added != null && !added.Applied ? ": " + added.Summary : ""));
            s.Close();

            // A first read with a broken file has no old catalog to keep: it serves what did read.
            string root3 = Fresh("v17");
            Directory.CreateDirectory(FolderOf(root3));
            File.WriteAllText(Path.Combine(FolderOf(root3), "bad.json"), "{{{");
            File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "Engine", "fixtures", "meadowstead", "first-steps.json"), Path.Combine(FolderOf(root3), "good.json"));
            QuestSession s3 = Open(root3, clock);
            check(s3.Last.ParseFailed && s3.Book.QuestCount == 3 && !File.Exists(Path.Combine(FolderOf(root3), ServeRules.StarterFileName)), "V17",
                "a first read with a broken file serves the quests that did read, and does not write the starter set into a folder that already exists",
                $"parse failed {s3.Last.ParseFailed}, {s3.Book.QuestCount} on");
            s3.Close();
        }

        // ---- the save file ---------------------------------------------------------------------------------------------------------------

        static void Saving(Action<bool, string, string, string> check)
        {
            var clock = new FakeClock();
            string root = Fresh("v18");
            string save = SaveOf(root, "Dev");
            string alice = QuestRules.CharacterKeyOf("Steam_100", 1), alice2 = QuestRules.CharacterKeyOf("Steam_100", 2), bob = QuestRules.CharacterKeyOf("Steam_200", 1);
            string herald = Fixtures.Herald.Id, huntmaster = Fixtures.Huntmaster.Id;

            QuestSession s = Open(root, clock);
            BindThree(s);
            IQuestBook b = s.Book;
            b.OpenDialog(alice, herald);
            bool took = b.Accept(alice, News);
            b.CloseDialog(alice);
            b.OpenDialog(alice, huntmaster);                       // speaking to the one the quest names finishes its talk task
            bool asked = b.TurnIn(alice, News, 0);               // the reward holds items: the server asks the client to take first
            TakeRequest take = b.PendingTake(alice);
            bool done = take != null && b.Taken(alice, take.Token, true, "");
            List<Grant> owed = b.UnackedGrants(alice);
            b.OpenDialog(alice2, herald);                         // her other character holds nothing of it
            check(took && asked && done && owed.Count == 1 && Journal(b, alice).Done.Count == 1 && Journal(b, alice2).Done.Count == 0 && Journal(b, bob).Done.Count == 0, "V18",
                "a whole quest run on the real book: taken, handed in, finished, paid once, and only on the character that did it",
                $"took {took}, asked {asked}, finished {done}, owed {owed.Count}, done: alice {Journal(b, alice).Done.Count}, her other character {Journal(b, alice2).Done.Count}, another account {Journal(b, bob).Done.Count}");

            check(!File.Exists(save), "V19", "nothing is written for a server nobody changed anything on until a save is due", $"save file exists {File.Exists(save)} before the first save");

            clock.Advance(1);
            bool autosavedTooSoon = s.Autosave() && !File.Exists(save);
            clock.Advance(QuestSession.AutosaveSeconds);
            bool autosaved = s.Autosave() && File.Exists(save);
            int saves = s.Disk.Saves;
            clock.Advance(QuestSession.AutosaveSeconds + 1);
            bool idle = s.Autosave() && s.Disk.Saves == saves;                 // nothing moved: no write
            bool forced = s.Flush(true) && s.Disk.Saves == saves + 1;          // a world save always writes
            check(autosavedTooSoon && autosaved && idle && forced && save.EndsWith("Dev.questmod.json", StringComparison.Ordinal), "V20",
                "the file is written after a minute when something moved, not at all when nothing did, and at every world save whether or not anything moved",
                $"too soon wrote nothing {autosavedTooSoon}, autosave wrote {autosaved}, idle minute wrote {!idle}, world save wrote {forced} ({s.Disk.Saves} writes)");

            // THE RESTART: close (the shutdown flush), then open the same world again from the files alone.
            b.OpenDialog(bob, herald);
            b.Accept(bob, News);                                                // an unsaved change, caught by the shutdown write
            bool closed = s.Close();
            QuestSession again = Open(root, clock);
            IQuestBook b2 = again.Book;
            QuestJournal ja = Journal(b2, alice), jb = Journal(b2, bob), ja2 = Journal(b2, alice2);
            List<Grant> owed2 = b2.UnackedGrants(alice);
            check(closed && ja != null && ja.Done.Count == 1 && ja.Done[0].Id == News && owed2.Count == 1 && owed2[0].Id == owed[0].Id && jb != null && jb.Active.Count == 1 && jb.Find(News) != null
                  && ja2.Done.Count == 0 && again.Disk.Store.BoundGivers.Count == 3, "V21",
                "after a restart the finished quest is still finished, its reward is still owed under the same id, another account's quest in progress is still in progress, and the bound givers are still bound",
                $"closed {closed}; alice done {ja?.Done.Count}, owed {owed2.Count}; bob active {jb?.Active.Count}; alice's other character done {ja2?.Done.Count}; {again.Disk.Store.BoundGivers.Count} bound givers; messages: {string.Join(" | ", again.Messages.Take(3))}");

            // After the restart the same quest cannot be done twice, and the second life is played on without trouble.
            b2.OpenDialog(alice, herald);
            string state = State(Dialog(b2, alice), News);
            bool acked = b2.Ack(alice, owed2.Select(g => g.Id)) == 1;
            again.Close();
            QuestSession third = Open(root, clock);
            check(state != "offer" && acked && third.Book.UnackedGrants(alice).Count == 0 && Journal(third.Book, alice).Done.Count == 1, "V22",
                "a finished quest is not on offer again after a restart, and an acknowledged reward stays acknowledged through the next one",
                $"state after restart '{state}', acknowledged {acked}, owed after the second restart {third.Book.UnackedGrants(alice).Count}");
            third.Close();

            // A world of the same name but another uid is not mixed in (the engine's own rule, shown through the session).
            QuestSession other = Open(root, clock, "Dev", 99);
            bool fresh = other.Disk.Store.Characters.Count == 0 && Directory.GetFiles(Path.GetDirectoryName(save), "Dev.questmod.json.world-*").Length == 1;
            other.Close();
            check(fresh, "V23", "a new world that reuses a world's name does not inherit its quests: the old file is set aside",
                $"records in the new world {other.Disk.Store.Characters.Count}, set-aside files {Directory.GetFiles(Path.GetDirectoryName(save), "Dev.questmod.json.world-*").Length}");

            // A save file no copy of which can be read: the engine's rule is that nothing is written over it (read-only), and the session says so.
            string root2 = Fresh("v24");
            Directory.CreateDirectory(Path.Combine(root2, "worlds_local"));
            File.WriteAllText(SaveOf(root2, "Dev"), "this is not a store {");
            QuestSession ro = Open(root2, clock);
            ro.Book.OpenDialog(alice, herald);
            ro.MarkChanged();
            bool wrote = ro.Flush(true);
            bool autosave = ro.Autosave();
            bool quarantined = Directory.GetFiles(Path.Combine(root2, "worlds_local"), "Dev.questmod.json.corrupt-*").Length == 1;
            check(ro.Disk.ReadOnly && !wrote && !string.IsNullOrEmpty(ro.LastError) && ro.Messages.Any(m => m.StartsWith("ERROR: READ-ONLY", StringComparison.Ordinal)) && quarantined && !File.Exists(SaveOf(root2, "Dev")), "V24",
                "a save file that cannot be read is set aside and nothing is written over it: the session runs read-only, says so, and a failed write is reported to the caller",
                $"read-only {ro.Disk.ReadOnly}, flush wrote {wrote}, autosave {autosave}, error '{ro.LastError}', set aside {quarantined}");
            ro.Close();
        }

        // ---- binding a giver --------------------------------------------------------------------------------------------------------------

        static void Binding(Action<bool, string, string, string> check)
        {
            var store = new QuestStore { World = "W", WorldUid = 1 };
            bool bad1 = BoundGiverRules.Bind(store, "Not Valid!", "", "", "", "sign", 1, 1, 0, 0, 0, out string m1);
            bool bad2 = BoundGiverRules.Bind(store, "", "", "", "", "sign", 1, 1, 0, 0, 0, out _);
            bool ok = BoundGiverRules.Bind(store, "meadowstead.herald", "Herald", "Meadowstead", "Sigrid the Herald", "sign", 11, 22, 100, 30, 100, out string m2);
            BoundGiver g = store.BoundGivers.ContainsKey("meadowstead.herald") ? store.BoundGivers["meadowstead.herald"] : null;
            check(!bad1 && !bad2 && ok && g != null && g.Town == "meadowstead" && g.Role == "Herald" && g.ZdoUser == 11 && g.ZdoId == 22 && g.X == 100 && m2.Contains("meadowstead.herald"), "V25",
                "an admin's bind refuses an id that is not usable, and keeps what the server saw of the object (its id, its place) with the town in lower case",
                $"bad id refused {!bad1} ('{m1}'), empty id refused {!bad2}, bound {ok}: {m2}");

            bool again = BoundGiverRules.Bind(store, "meadowstead.herald2", "Herald", "meadowstead", "Second", "sign", 11, 22, 1, 2, 3, out _);
            bool oneObject = !store.BoundGivers.ContainsKey("meadowstead.herald") && store.BoundGivers.ContainsKey("meadowstead.herald2") && store.BoundGivers.Count == 1;
            bool gone = BoundGiverRules.Unbind(store, "meadowstead.herald2", out string m3);
            bool missing = BoundGiverRules.Unbind(store, "meadowstead.herald2", out _);
            check(again && oneObject && gone && !missing && store.BoundGivers.Count == 0 && m3.Contains("Unbound"), "V26",
                "one object is one giver (binding it again under a new id replaces the old), and unbinding removes it, once",
                $"rebound {again}, one object one id {oneObject}, unbound {gone}, again {missing}");

            // The dialog reaches a giver the moment it is bound, with no restart: the directory reads the store live.
            var clock = new FakeClock();
            string root = Fresh("v27");
            QuestSession s = Open(root, clock);
            string me = QuestRules.CharacterKeyOf("Steam_100", 1);
            bool before = s.Book.OpenDialog(me, Fixtures.Herald.Id);
            BoundGiverRules.Bind(s.Disk.Store, Fixtures.Herald.Id, Fixtures.Herald.Role, Fixtures.Herald.Town, Fixtures.Herald.Name, "sign", 1, 1, Fixtures.Herald.X, Fixtures.Herald.Y, Fixtures.Herald.Z, out _);
            bool after = s.Book.OpenDialog(me, Fixtures.Herald.Id);
            string offer = State(Dialog(s.Book, me), News);
            s.Close();
            check(!before && after && offer == "offer", "V27", "a giver the server does not know opens nothing; the moment an admin binds it, its dialog opens with the starter quest on offer",
                $"before binding {before}, after {after}, news {offer}");
        }
    }
}
