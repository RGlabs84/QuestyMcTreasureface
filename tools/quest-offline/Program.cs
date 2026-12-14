// QuestOffline: the parts of the mod that need no game, checked against the BUILT QuestMod.dll.
//   S  the reader's own self-test (QuestSelfTest: the pinned documents of version 1, and documents wrong on purpose)
//   R  the server's rules (QuestRules): who a player is, what a request may do
//   B  the in-memory test book (TestQuestBook) driven the way the server drives it: every decision, and every refusal
//   Q  the request budget
// Each line is PASS or FAIL with what was seen. Exit 0 PASS, 1 FAIL.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using QuestMod;
using QuestMod.Quests;
using QuestMod.Quests.Server;

static class Program
{
    static int pass, fail;

    static void Check(bool ok, string id, string what, string seen)
    {
        if (ok) pass++; else fail++;
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {id}  {what}  ({seen})");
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

    static string States(QuestDialog d)
    {
        if (d == null) return "no dialog";
        var parts = new List<string>();
        foreach (DialogEntry e in d.Entries) parts.Add(e.QuestId + "=" + e.State);
        return string.Join(", ", parts);
    }

    static string State(QuestDialog d, string quest)
    {
        if (d != null)
            foreach (DialogEntry e in d.Entries)
                if (e.QuestId == quest) return e.State;
        return "absent";
    }

    // A book that says yes to nothing, to show that the test-only request reaches the test book and no other.
    sealed class EmptyBook : IQuestBook
    {
        public string Name => "an empty book";
        public int QuestCount => 0;
        public int Closed;
        public string JournalJson(string player) => null;
        public string DialogJson(string player) => null;
        public bool OpenDialog(string player, string giverId) => false;
        public bool CloseDialog(string player) { Closed++; return false; }
        public bool Accept(string player, string questId) => false;
        public bool Decline(string player, string questId) => false;
        public bool Abandon(string player, string questId) => false;
        public bool TurnIn(string player, string questId, int rewardChoice) => false;
        public bool Track(string player, string questId, bool on) => false;
        public void Forget(string player) { }
        public QuestMod.Quests.Engine.TakeRequest PendingTake(string player) => null;
        public bool Taken(string player, string token, bool ok, string reason) => false;
        public List<QuestMod.Quests.Engine.Grant> UnackedGrants(string player) => new List<QuestMod.Quests.Engine.Grant>();
        public int Ack(string player, IEnumerable<string> ids) => 0;
    }

    // The API's public shape, one line per member, as the built DLL has it: constants with their values, and every public
    // static method (property getters as get_X, an event's add_X and remove_X) with its return and parameter types.
    static List<string> Contract()
    {
        Type t = typeof(QuestingQuestAPI);
        var lines = new List<string> { "type " + t.FullName };
        foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.Static).OrderBy(f => f.Name, StringComparer.Ordinal))
            if (f.IsLiteral) lines.Add($"const {f.FieldType.FullName} {f.Name} = {f.GetRawConstantValue()}");
        foreach (MethodInfo m in t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly).OrderBy(m => m.Name, StringComparer.Ordinal).ThenBy(m => m.ToString(), StringComparer.Ordinal))
            lines.Add("method " + m.ToString());
        return lines;
    }

    static int Main(string[] args)
    {
        // --write-contract <file>: writes the shape of THIS build as the frozen contract (done once, when the list is final,
        // and again only when a member is ADDED).
        if (args.Length == 2 && args[0] == "--write-contract")
        {
            System.IO.File.WriteAllText(args[1], string.Join("\n", Contract()) + "\n", new System.Text.UTF8Encoding(false));
            Console.WriteLine($"contract written: {Contract().Count} lines to {args[1]}");
            return 0;
        }

        string dll = typeof(QuestRules).Assembly.Location;
        using (var sha = SHA256.Create())
            Console.WriteLine($"QuestMod.dll: sha256 {BitConverter.ToString(sha.ComputeHash(System.IO.File.ReadAllBytes(dll))).Replace("-", "").ToLowerInvariant()}");

        // ---- S: the reader's self-test ---------------------------------------------------------------------------------------
        string summary = "";
        var failures = new List<string>();
        int selfFailed = QuestSelfTest.Run(line =>
        {
            if (line.StartsWith("questcheck (offline)", StringComparison.Ordinal)) summary = line;
            else if (line.IndexOf("FAIL", StringComparison.Ordinal) >= 0) failures.Add(line.Trim());
        });
        Check(selfFailed == 0 && summary.Length > 0, "S1", "the reader's self-test passes", summary + (failures.Count > 0 ? "; " + string.Join("; ", failures) : ""));

        // ---- R: the server's rules -----------------------------------------------------------------------------------------------
        Check(QuestRules.PlayerKeyOf(null) == null && QuestRules.PlayerKeyOf("") == null && QuestRules.PlayerKeyOf("   ") == null,
            "R1", "a connection with no platform id gets no key", "null, empty and blank all gave null");
        Check(QuestRules.PlayerKeyOf(" Steam_1234 ") == "p:Steam_1234", "R2", "the key is the connection's platform id", QuestRules.PlayerKeyOf(" Steam_1234 ") ?? "null");
        Check(QuestRules.PlayerKeyOf(new string('x', 129)) == null, "R3", "an id too long to be a platform id gets no key", "129 characters gave null");
        Check(QuestRules.PlayerKeyOf("local") != QuestRules.LocalPlayer, "R4", "no platform id can make the host's own key", $"'{QuestRules.PlayerKeyOf("local")}' is not '{QuestRules.LocalPlayer}'");

        double clock = 1000;
        var book = new TestQuestBook(() => clock);
        const string A = "p:A", B = "p:B";

        Check(!QuestRules.Apply(null, A, QuestRequest.Accept, "test_gather", 0), "R5", "with no book every request is refused", "Accept with a null book gave false");
        Check(!QuestRules.Apply(book, null, QuestRequest.OpenDialog, TestQuestBook.GiverId, 0) && !QuestRules.Apply(book, "", QuestRequest.Hello, "", 0) && book.PlayerCount == 0,
            "R6", "a request with no player key is refused and leaves no state", $"{book.PlayerCount} players in the book");
        Check(!QuestRules.Apply(book, A, (QuestRequest)200, "x", 0), "R7", "an unknown kind of request is refused", "kind 200 gave false");
        var empty = new EmptyBook();
        Check(!QuestRules.Apply(empty, A, QuestRequest.TestAdvance, "", 0), "R8", "the test-only request reaches the test book and no other book", "an empty book gave false");
        Check(QuestRules.Apply(empty, A, QuestRequest.Hello, "", 0) && empty.Closed == 1, "R9", "Hello closes a dialog left from before", $"CloseDialog called {empty.Closed} time(s)");

        // ---- B: the test book, through the rules ---------------------------------------------------------------------------------
        QuestJournal j = Journal(book, A);
        Check(j != null && j.Active.Count == 0 && j.Done.Count == 0 && j.MaxActive == TestQuestBook.MaxActive, "B1", "a new player's journal reads, and is empty",
            j == null ? "not readable" : $"{j.Active.Count} active, {j.Done.Count} finished, cap {j.MaxActive}");
        Check(book.DialogJson(A) == null, "B2", "no dialog until the player opens one", "DialogJson is null");
        Check(!QuestRules.Apply(book, A, QuestRequest.Accept, "test_gather", 0) && Journal(book, A).Active.Count == 0, "B3", "a quest cannot be taken without the giver's dialog open",
            $"{Journal(book, A).Active.Count} active after Accept");
        Check(!QuestRules.Apply(book, A, QuestRequest.OpenDialog, "some.other.giver", 0) && book.DialogJson(A) == null, "B4", "a giver the server does not know opens nothing", "refused");

        bool opened = QuestRules.Apply(book, A, QuestRequest.OpenDialog, TestQuestBook.GiverId, 0);
        QuestDialog d = Dialog(book, A);
        Check(opened && d != null && d.Entries.Count == 3 && State(d, "test_gather") == "offer" && State(d, "test_choice") == "offer" && State(d, "test_patience") == "locked",
            "B5", "the test giver's dialog reads: two offers and a locked quest", States(d));
        Check(book.DialogJson(B) == null && Journal(book, B).Active.Count == 0, "B6", "another player sees none of it", "player B has no dialog and an empty journal");

        Check(!QuestRules.Apply(book, A, QuestRequest.Accept, "test_patience", 0), "B7", "a locked quest cannot be taken", State(Dialog(book, A), "test_patience"));
        Check(!QuestRules.Apply(book, A, QuestRequest.Accept, "no_such_quest", 0) && !QuestRules.Apply(book, A, QuestRequest.Accept, null, 0)
              && !QuestRules.Apply(book, A, QuestRequest.Accept, new string('q', QuestRules.MaxIdLength + 1), 0),
            "B8", "an unknown, missing or over-long quest id is refused", "three refusals");

        bool took = QuestRules.Apply(book, A, QuestRequest.Accept, "test_gather", 0);
        j = Journal(book, A);
        Check(took && j.Active.Count == 1 && j.Active[0].Id == "test_gather" && j.Active[0].State == "active" && State(Dialog(book, A), "test_gather") == "progress",
            "B9", "an offer taken is in the journal and in progress", $"{j.Active.Count} active, dialog {State(Dialog(book, A), "test_gather")}");
        Check(!QuestRules.Apply(book, A, QuestRequest.Accept, "test_gather", 0) && Journal(book, A).Active.Count == 1, "B10", "a quest already taken cannot be taken again", "refused, still 1 active");
        Check(!QuestRules.Apply(book, A, QuestRequest.TurnIn, "test_gather", 0) && Journal(book, A).Done.Count == 0, "B11", "the server refuses a hand-in before the objectives are done",
            "refused with 0 of 3");
        Check(!QuestRules.Apply(book, B, QuestRequest.TestAdvance, "", 0), "B12", "one player cannot move another's quest on", "player B's advance moved nothing");

        int moved = 0;
        for (int i = 0; i < 5; i++) if (QuestRules.Apply(book, A, QuestRequest.TestAdvance, "", 0)) moved++;
        j = Journal(book, A);
        Check(moved == 3 && j.Active[0].IsReady && j.Active[0].Objectives[0].Have == 3 && State(Dialog(book, A), "test_gather") == "report",
            "B13", "progress stops at what the quest asks, and the quest is then ready", $"{moved} of 5 advances moved it; {j.Active[0].Objectives[0].Have}/{j.Active[0].Objectives[0].Need}");
        Check(!QuestRules.Apply(book, A, QuestRequest.TurnIn, "test_gather", 1), "B14", "a reward choice on a quest that has none is refused", "choice 1 refused");

        QuestRules.Apply(book, A, QuestRequest.CloseDialog, "", 0);
        Check(!QuestRules.Apply(book, A, QuestRequest.TurnIn, "test_gather", 0), "B15", "a hand-in needs the giver's dialog open", "refused with the dialog closed");
        QuestRules.Apply(book, A, QuestRequest.OpenDialog, TestQuestBook.GiverId, 0);

        bool handed = QuestRules.Apply(book, A, QuestRequest.TurnIn, "test_gather", 0);
        j = Journal(book, A);
        d = Dialog(book, A);
        Check(handed && j.Active.Count == 0 && j.Done.Count == 1 && j.Done[0].Times == 1 && State(d, "test_gather") == "cooldown" && State(d, "test_patience") == "offer",
            "B16", "a hand-in the server accepts finishes the quest, starts its cooldown and unlocks the next", $"{j.Done.Count} finished; {States(d)}");
        Check(!QuestRules.Apply(book, A, QuestRequest.Accept, "test_gather", 0), "B17", "a quest on cooldown cannot be taken", "refused");
        clock += TestQuestBook.GatherCooldownS + 1;
        Check(State(Dialog(book, A), "test_gather") == "offer", "B18", "after the cooldown it is offered again", State(Dialog(book, A), "test_gather"));

        // the choice, and the time limit
        QuestRules.Apply(book, A, QuestRequest.Accept, "test_choice", 0);
        j = Journal(book, A);
        Check(j.Active.Count == 1 && j.Active[0].TimeLeftS > 0 && j.Active[0].TimeLeftS <= TestQuestBook.ChoiceTimeLimitS, "B19", "a timed quest shows its time left",
            $"{j.Active[0].TimeLeftS} s of {TestQuestBook.ChoiceTimeLimitS}");
        QuestRules.Apply(book, A, QuestRequest.TestAdvance, "", 0);
        d = Dialog(book, A);
        DialogEntry choice = d.Entries.Find(e => e.QuestId == "test_choice");
        Check(choice != null && choice.State == "report" && choice.Chooser != null && choice.Chooser.Options.Count == 2, "B20", "the hand-in offers a choice of two rewards",
            choice == null ? "absent" : $"{choice.State}, {(choice.Chooser != null ? choice.Chooser.Options.Count : 0)} options");
        Check(!QuestRules.Apply(book, A, QuestRequest.TurnIn, "test_choice", 2) && !QuestRules.Apply(book, A, QuestRequest.TurnIn, "test_choice", -1),
            "B21", "a reward choice outside the list is refused", "2 and -1 refused");
        Check(QuestRules.Apply(book, A, QuestRequest.TurnIn, "test_choice", 1) && Journal(book, A).Done.Count == 2, "B22", "a reward choice inside the list is accepted",
            $"{Journal(book, A).Done.Count} finished");

        QuestRules.Apply(book, A, QuestRequest.Accept, "test_choice", 0);
        QuestRules.Apply(book, A, QuestRequest.TestAdvance, "", 0);
        clock += TestQuestBook.ChoiceTimeLimitS + 1;
        Check(Journal(book, A).Active.Count == 0 && !QuestRules.Apply(book, A, QuestRequest.TurnIn, "test_choice", 0) && Journal(book, A).Done.Count == 2,
            "B23", "a quest whose time ran out leaves the journal and cannot be handed in", $"{Journal(book, A).Active.Count} active, {Journal(book, A).Done.Count} finished");

        // abandon, track, hello
        QuestRules.Apply(book, A, QuestRequest.Accept, "test_patience", 0);
        Check(QuestRules.Apply(book, A, QuestRequest.Track, "test_patience", 1) && Journal(book, A).Tracked == "test_patience" && !QuestRules.Apply(book, A, QuestRequest.Track, "test_gather", 1),
            "B24", "only a quest the player has can be tracked", $"tracked '{Journal(book, A).Tracked}'");
        Check(QuestRules.Apply(book, A, QuestRequest.Abandon, "test_patience", 0) && Journal(book, A).Active.Count == 0 && Journal(book, A).Tracked == ""
              && !QuestRules.Apply(book, A, QuestRequest.Abandon, "test_patience", 0),
            "B25", "an abandoned quest leaves the journal, once", $"{Journal(book, A).Active.Count} active, tracked '{Journal(book, A).Tracked}'");
        Check(book.DialogJson(A) != null && QuestRules.Apply(book, A, QuestRequest.Hello, "", 0) && book.DialogJson(A) == null, "B26", "a player who arrives again has no dialog left open", "open before Hello, closed after");
        Check(Journal(book, B).Active.Count == 0 && Journal(book, B).Done.Count == 0, "B27", "through all of it the other player's journal never changed", "player B: 0 active, 0 finished");

        // ---- Q: the request budget ---------------------------------------------------------------------------------------------------
        double t = 0;
        var budget = new RequestBudget(60, 10.0, () => t);
        int allowed = 0;
        for (int i = 0; i < 100; i++) if (budget.Allow(A)) allowed++;
        Check(allowed == 60, "Q1", "at most 60 requests in ten seconds are let through", $"{allowed} of 100");
        Check(budget.Allow(B), "Q2", "one player's flood does not cost another player a request", "player B allowed");
        t = 10.5;
        Check(budget.Allow(A), "Q3", "after the ten seconds the player is served again", "allowed at 10.5 s");
        Check(!budget.Allow(null) && !budget.Allow(""), "Q4", "a request with no player key is never let through", "null and empty refused");

        // ---- A: QuestingQuestAPI, what can be shown with no game -----------------------------------------------------------------
        Check(QuestingQuestAPI.ApiVersion == 1, "A1", "the API says it is version 1", $"ApiVersion {QuestingQuestAPI.ApiVersion}");
        Check(QuestingQuestAPI.Has("journal") && QuestingQuestAPI.Has("pinned") && QuestingQuestAPI.Has("givers") && QuestingQuestAPI.Has("marks")
              && QuestingQuestAPI.Has("quests") && QuestingQuestAPI.Has("outside-tasks") && QuestingQuestAPI.Has("areas") && !QuestingQuestAPI.Has("anything else") && !QuestingQuestAPI.Has(null),
            "A2", "the feature words say what this build does (milestone 4 built the givers, the marks, outside quests and outside tasks; RegisterAreas added the word areas), and nothing it has not built", "journal, pinned, givers, marks, quests, outside-tasks, areas: true; an unknown word, null: false");
        Check(QuestingQuestAPI.MarkNone == 0 && QuestingQuestAPI.MarkOffer == 1 && QuestingQuestAPI.MarkReady == 2 && QuestingQuestAPI.MarkInProgress == 3,
            "A3", "the mark values are 0 none, 1 offer, 2 ready, 3 in progress", "0, 1, 2, 3");
        Check(!QuestingQuestAPI.Talk("x") && !QuestingQuestAPI.HasWork("x") && QuestingQuestAPI.HoverLine("x") == null && QuestingQuestAPI.UseVerb("x") == null
              && QuestingQuestAPI.MarkFor("x") == QuestingQuestAPI.MarkNone && !QuestingQuestAPI.ReportProgress("x", 1, "q", "t", 1)
              && !QuestingQuestAPI.RegisterGivers(null, () => "[]", id => null) && !QuestingQuestAPI.RegisterGivers("x", null, null) && !QuestingQuestAPI.RegisterQuests("x", "no", () => "{}") && !QuestingQuestAPI.RegisterAreas("x", "[]"),
            "A4", "with no world and no server the client members answer false, null and no mark, nothing is sent, and a registration with no owner, no source or a bad prefix is refused, and RegisterAreas from a process that is no server is false (the working of each is group N)",
            "talk, work, hover, verb, mark, report, three bad registrations and a client's RegisterAreas all inert");

        string contractPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(dll), "..", "..", "..", "docs", "QUESTINGQUEST-API.contract.txt"));
        if (!System.IO.File.Exists(contractPath))
        {
            Check(false, "A5", "the built DLL has every member the frozen contract lists", "no contract file at " + contractPath);
        }
        else
        {
            var frozen = System.IO.File.ReadAllLines(contractPath).Where(l => l.Trim().Length > 0).ToList();
            var built = new HashSet<string>(Contract(), StringComparer.Ordinal);
            var missing = frozen.Where(l => !built.Contains(l)).ToList();
            var added = built.Where(l => !frozen.Contains(l)).ToList();
            Check(missing.Count == 0, "A5", "the built DLL has every member the frozen contract lists, unchanged",
                missing.Count == 0 ? $"{frozen.Count} of {frozen.Count} lines" : $"{missing.Count} of {frozen.Count} missing or changed: " + string.Join(" || ", missing.Take(3)));
            Check(added.Count == 0, "A6", "the contract file lists every public member of the built DLL (an added member is written into it)",
                added.Count == 0 ? $"{built.Count} members, none unlisted" : $"{added.Count} not in the file: " + string.Join(" || ", added.Take(3)));
        }

        QuestMod.Offline.Engine.EngineTests.Run(Check);   // E: the quest engine (tools\quest-offline\Engine)
        QuestMod.Offline.BookTests.Run(Check);            // K: the real book, the engine behind IQuestBook (BookTests.cs)
        QuestMod.Offline.PackTests.Run(Check);            // P: the pack's pure part, all-or-nothing take, room, applied grants (PackTests.cs)
        QuestMod.Offline.ChannelTests.Run(Check);         // C: the quest channel, protocol 2 (ChannelTests.cs)
        QuestMod.Offline.EngineTextTests.Run(Check);      // T: the engine speaks in tokens, the client draws them (EngineTextTests.cs)
        QuestMod.Offline.ServeTests.Run(Check);           // V: serving the real book, keys, folder, save file, binding (ServeTests.cs)
        QuestMod.Offline.KillTests.Run(Check);            // X: kills the server credits, what counts for nobody, whose word it is (KillTests.cs)
        QuestMod.Offline.GiverTests.Run(Check);           // N: givers, quest sets, the reach, marks, the API's server and client halves, outside quests (GiverTests.cs)
        QuestMod.Offline.TreasureTests.Run(Check);        // Z: the treasure maps: the spot chooser, the dig, the chest, the loot, the drop, the save (TreasureTests.cs)
        QuestMod.Offline.DisplayFaultTests.Run(Check);    // Y: the journal's giver is a name, never an id (DisplayFaultTests.cs)
        QuestMod.Offline.CollectCountTests.Run(Check);    // W: the client counts its own pack into a collect objective, display and the Complete button only (CollectCountTests.cs)
        QuestMod.Offline.MarkRefineTests.Run(Check);      // M: a ready mark the pack proves is not ready is shown in progress; never raised, nothing sent (MarkRefineTests.cs)
        QuestMod.Offline.BoardTests.Run(Check);           // NB: the notice board: place, remove, the server's watch, the admin-only menu, its hover, the prefab table, the embedded bundle (BoardTests.cs)

        // G1 (moved here from the client driver's A8, 2026-12-13): the BUILT DLL read with Cecil. The engine is reachable on purpose from the
        // channel and the book (Quests.Server), the pack (Quests.Client, IQuestPack), the client's receive half (ServerQuestSource) and the
        // admin commands (QuestCommands: giver binding). The windows and the API may use the engine's text resolver (EngineText) and nothing
        // else of it. Any other reference from outside Quests.Engine is a FAIL: the windows, the readout and the API stay apart from the rules.
        {
            const string ns = "QuestMod.Quests.Engine";
            var module = Mono.Cecil.ModuleDefinition.ReadModule(typeof(QuestMod.Plugin).Assembly.Location);
            var bad = new SortedSet<string>(StringComparer.Ordinal);
            int g1Allowed = 0, outside = 0, inside = 0;
            foreach (var gt in module.GetTypes())
            {
                var top = gt; while (top.DeclaringType != null) top = top.DeclaringType;
                string tns = top.Namespace ?? "";
                if (tns == ns || tns.StartsWith(ns + ".")) { inside++; continue; }
                outside++;
                bool whole = tns == "QuestMod.Quests.Server" || tns == "QuestMod.Quests.Client" || tns == "QuestMod.Quests.Treasure"
                    || top.FullName == "QuestMod.Quests.IQuestPack" || top.FullName == "QuestMod.Quests.QuestPacks" || top.FullName == "QuestMod.Quests.NoPack"
                    || top.FullName == "QuestMod.Quests.ServerQuestSource" || top.FullName == "QuestMod.Quests.QuestCommands";
                Action<object> see = o =>
                {
                    string text = o?.ToString();
                    if (text == null || !text.Contains(ns + ".")) return;
                    bool textOnly = text.Contains(ns + ".EngineText") && !System.Text.RegularExpressions.Regex.IsMatch(text.Replace(ns + ".EngineText", ""), System.Text.RegularExpressions.Regex.Escape(ns) + @"\.");
                    if (whole || textOnly) g1Allowed++; else bad.Add(top.FullName);
                };
                see(gt.BaseType);
                foreach (var x in gt.Interfaces) see(x.InterfaceType);
                foreach (var x in gt.CustomAttributes) see(x.AttributeType);
                foreach (var f in gt.Fields) see(f.FieldType);
                foreach (var m in gt.Methods)
                {
                    see(m.FullName);
                    if (!m.HasBody) continue;
                    foreach (var v in m.Body.Variables) see(v.VariableType);
                    foreach (var ins in m.Body.Instructions) see(ins.Operand);
                }
            }
            Check(bad.Count == 0 && inside > 0, "G1", "outside Quests.Engine only the channel, the book, the pack, the client's receive half and the admin commands use the engine; the windows and the API use only its text resolver (the built DLL, read with Cecil)",
                $"{inside} types inside, {outside} outside, {g1Allowed} allowed reference(s), {bad.Count} type(s) reaching in otherwise" + (bad.Count > 0 ? ": " + string.Join(", ", bad.Take(8)) : ""));
        }

        // G2 (2026-12-13): the package manifest is never stale. HexiumDist\manifest.json is written by hand; its name and version must be
        // ModInfo's (the DLL's own), its description within the store's 250 characters, and it must not depend on Peons & Peasants (the
        // owner's "Keep optional", PLAN.md milestone 4).
        {
            string root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", ".."));
            for (string g2 = AppDomain.CurrentDomain.BaseDirectory; g2 != null; g2 = Path.GetDirectoryName(g2))
                if (File.Exists(Path.Combine(g2, "ModInfo.cs"))) { root = g2; break; }
            string mf = Path.Combine(root, "HexiumDist", "manifest.json");
            string seen; bool ok = false;
            if (!File.Exists(mf)) seen = "no HexiumDist\\manifest.json";
            else
            {
                var m = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(mf));
                string name = (string)m["name"], ver = (string)m["version_number"], desc = (string)m["description"] ?? "";
                var deps = (m["dependencies"] as Newtonsoft.Json.Linq.JArray)?.Select(t => (string)t).ToList() ?? new List<string>();
                bool noPeons = !deps.Any(x => x != null && x.IndexOf("Peons", StringComparison.OrdinalIgnoreCase) >= 0);
                ok = name == QuestMod.ModInfo.Name && ver == QuestMod.ModInfo.Version && desc.Length > 0 && desc.Length <= 250 && noPeons
                     && deps.Any(x => x != null && x.StartsWith("denikson-BepInExPack_Valheim-", StringComparison.Ordinal));
                seen = $"name '{name}' (ModInfo '{QuestMod.ModInfo.Name}'), version {ver} (ModInfo {QuestMod.ModInfo.Version}), description {desc.Length} of 250 chars, dependencies {string.Join(", ", deps)}";
            }
            Check(ok, "G2", "the package manifest matches the DLL: name and version are ModInfo's, the description fits the store, BepInExPack is its one dependency and Peons & Peasants is not one", seen);
        }

        // G3 (2026-12-13): the store page lists every setting. Each Synced(...)/Local(...) entry in Configuration\QuestConfig.cs must appear in
        // README.src.md's settings tables as {{key <name>}}, so a new setting cannot ship unlisted (README schema v4.1; readme_gen.py reads its numbers).
        {
            string root3 = null;
            for (string g3 = AppDomain.CurrentDomain.BaseDirectory; g3 != null; g3 = Path.GetDirectoryName(g3))
                if (File.Exists(Path.Combine(g3, "ModInfo.cs"))) { root3 = g3; break; }
            string cfg = root3 != null ? Path.Combine(root3, "Configuration", "QuestConfig.cs") : null, page = root3 != null ? Path.Combine(root3, "README.src.md") : null;
            if (cfg == null || !File.Exists(cfg) || !File.Exists(page)) Check(false, "G3", "the store page lists every setting", "QuestConfig.cs or README.src.md not found");
            else
            {
                var keys = System.Text.RegularExpressions.Regex.Matches(string.Join("\n", Directory.GetFiles(Path.GetDirectoryName(cfg), "QuestConfig*.cs").Select(File.ReadAllText)), "(?:Synced|Local)\\(config,\\s*(?:\"[^\"]+\"|\\w+),\\s*\"([^\"]+)\"")
                    .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).Distinct().ToList();
                string text = File.ReadAllText(page);
                var missing = keys.Where(k => text.IndexOf("{{key " + k + "}}", StringComparison.Ordinal) < 0).ToList();
                Check(keys.Count > 0 && missing.Count == 0, "G3", "the store page lists every setting the code has ({{key ...}} in README.src.md for each Synced/Local entry of QuestConfig.cs)",
                    missing.Count == 0 ? $"{keys.Count} of {keys.Count} settings listed" : $"{missing.Count} of {keys.Count} missing: " + string.Join(", ", missing));
            }
        }

        // G4 (2026-12-13): nothing borrowed ships. The owner's d05 took every Ultima-derived name out of what ships; the built DLL (with its
        // embedded starter file and English words) is scanned as UTF-8 and UTF-16 for each of them. The skill-title ladder counts as a whole
        // (its words are ordinary English one by one, so only the ones that are not common words are listed).
        {
            string[] banned = { "britain", "felucca", "trammel", "ocllo", "towncrier", "guildmaster", "ultima", "modernuo", "neophyte", "journeyman", "grandmaster", "grand master", "legendary", "gwen the crier", "mistress edda", "ser aldric", " thee ", " thou ", "plainly drawn", "expertly drawn", "adeptly drawn", "cleverly drawn", "deviously drawn", "ingeniously drawn" };
            byte[] g4Bytes = File.ReadAllBytes(typeof(QuestMod.Plugin).Assembly.Location);
            // UTF-16 text sits in the DLL's #US heap at an even OR an odd offset, and a decode of the whole file reads only one of the two alignments: so it
            // is decoded twice, from byte 0 and from byte 1 (found by the mutation "borrowed-map-name-ships", 2026-12-14: a banned name in an English string stayed unseen)
            string a8 = System.Text.Encoding.UTF8.GetString(g4Bytes).ToLowerInvariant();
            string a16 = System.Text.Encoding.Unicode.GetString(g4Bytes).ToLowerInvariant() + "\n" + System.Text.Encoding.Unicode.GetString(g4Bytes, 1, g4Bytes.Length - 1).ToLowerInvariant();
            var found = banned.Where(w => a8.Contains(w) || a16.Contains(w)).ToList();
            Check(found.Count == 0, "G4", "nothing borrowed ships: the built DLL holds none of the Ultima-derived names the owner took out (d05), as UTF-8 or UTF-16 (at either alignment)",
                found.Count == 0 ? $"0 of {banned.Length} names found" : "found: " + string.Join(", ", found));
        }

        Console.WriteLine($"==== VERDICT: {(fail == 0 ? "PASS" : "FAIL")}  ({pass} pass, {fail} fail of {pass + fail} checks)");
        return fail == 0 ? 0 : 1;
    }
}
