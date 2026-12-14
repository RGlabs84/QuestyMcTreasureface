// N: givers (milestone 4), with no game. The decisions are the real ones: the API's static calls land in the real registries, the real session reads the real
// quest-sets.json and builds the real directory behind the real book, the real channel carries the marks and the requests as BYTES, and the client's table is the real
// GiverClient. The game's own facts (where a player stands, which peer is which) are stood in for by plain numbers, as in KillTests.
//   N1-N3    a stand-in mod registers people through the API and the server serves them like marked objects; the quest sets mapping rules (town, smallest area, elsewhere, none)
//   N4-N8    every message of the sets file's validator; a mistake switches off one entry, not the file; an unmapped set is not offered; quest_sets; the file read again
//   N9-N11   the reach: a far player is refused at the dialog, the accept and the hand-in; the server's own numbers; the live position of a person is clamped
//   N12-N15  marks and the client: the table over the channel, MarkFor offer / ready / none for one player and not another, Talk, the hover words, the same answers as the engine
//   N16-N18  events fire once and after the decision; a throwing subscriber costs only itself; a client cannot register, report or bring a quest
//   N19-N23  quests another mod brings: the validator's rules for them, the outside task and who may report it, the admin's switches
//   N24-N25  registry faults (a delegate that throws, a bad answer); marks frames
//   N26-N27  the frozen contract (46 of 46 since RegisterAreas); a registration is replaced, not doubled
//   N28-N35  UNMAPPED MEANS EVERYWHERE (2026-12-14): a quest set nothing maps is offered by every giver whose job a quest names, with no quest-sets.json at all, and a mapped set is still
//            narrowed; RegisterAreas (replace, clear, the file wins a clash, a client's call changes nothing, bad JSON keeps the old areas, Has("areas")); quest_sets lists the areas
// What these cannot show (needs a game): the ZDO reads (the server's own place for a player, a marked object's live place), the interact and hover patches on a marked
// object, the real Peons & Peasants 0.1.2 calling the API, drawn marks, the use key on a townsperson, the log lines on a real server.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using QuestMod.Offline.Engine;
using QuestMod.Quests;
using QuestMod.Quests.Client;
using QuestMod.Quests.Engine;
using QuestMod.Quests.Server;
using JournalQuest = QuestMod.Quests.JournalQuest;

namespace QuestMod.Offline
{
    internal static class GiverTests
    {
        static readonly string A = QuestRules.CharacterKeyOf("Steam_1", 100), B = QuestRules.CharacterKeyOf("Steam_2", 200);
        const long UidA = 11, UidB = 12;

        // Three givers of jobs in three sets, and three quests: a talk with a hand-in, a kill, and one whose set nobody is mapped to.
        const string QuestsJson = @"{ ""format"": 1, ""defaults"": { ""visibility"": ""hidden"" },
  ""givers"": {
    ""n_baker"": { ""name"": ""The Baker"", ""role"": ""Baker@set01"" },
    ""n_herald"": { ""name"": ""The Herald"", ""role"": ""Herald@set01"" },
    ""n_smith"": { ""name"": ""The Smith"", ""role"": ""Smith@set02"" },
    ""n_ghost"": { ""name"": ""The Ghost"", ""role"": ""Ghost@set09"" } },
  ""quests"": [
    { ""id"": ""n_bread"", ""title"": ""Bread"", ""giver"": ""n_baker"", ""text"": { ""offer"": ""o"", ""progress"": ""p"", ""complete"": ""c"" },
      ""objectives"": [ { ""id"": ""meet"", ""talk"": { ""giver"": ""n_herald"" } } ] },
    { ""id"": ""n_nails"", ""title"": ""Nails"", ""giver"": ""n_smith"", ""text"": { ""offer"": ""o"", ""progress"": ""p"", ""complete"": ""c"" },
      ""objectives"": [ { ""id"": ""boars"", ""kill"": { ""creature"": ""Boar"", ""count"": 2 } } ] },
    { ""id"": ""n_boo"", ""title"": ""Boo"", ""giver"": ""n_ghost"", ""text"": { ""offer"": ""o"", ""progress"": ""p"", ""complete"": ""c"" },
      ""objectives"": [ { ""id"": ""x"", ""talk"": { ""giver"": ""n_baker"" } } ] } ] }";

        const string SetsJson = @"{ ""format"": 1, ""sets"": [
  { ""set"": ""set01"", ""town"": ""harbourtown"" },
  { ""set"": ""set02"", ""towns"": [""northwatch""] } ] }";

        // A document another mod brings: one quest with an outside task of five, paid 25 coins, given by the file's baker.
        const string BankJson = @"{ ""format"": 1, ""quests"": [
  { ""id"": ""bank_deposit"", ""title"": ""Deposit"", ""giver"": ""n_baker"", ""text"": { ""offer"": ""o"", ""progress"": ""p"", ""complete"": ""c"" },
    ""objectives"": [ { ""id"": ""dep"", ""label"": ""Coins deposited"", ""outside"": 5 } ], ""rewards"": [ { ""coins"": 25 } ] } ] }";

        // ---- the bytes ------------------------------------------------------------------------------------------------------------

        sealed class MemWire : IFrameWriter, IFrameReader
        {
            readonly MemoryStream _ms = new MemoryStream();
            readonly BinaryWriter _w;
            BinaryReader _r;
            public MemWire() { _w = new BinaryWriter(_ms); }
            public MemWire(byte[] bytes) { _ms = new MemoryStream(bytes); _r = new BinaryReader(_ms); }
            public void WriteByte(byte v) => _w.Write(v);
            public void Write(int v) => _w.Write(v);
            public void Write(long v) => _w.Write(v);
            public void Write(bool v) => _w.Write(v);
            public void Write(float v) => _w.Write(v);
            public void Write(string v) => _w.Write(v);
            public byte[] ToArray() { _w.Flush(); return _ms.ToArray(); }
            public byte ReadByte() => _r.ReadByte();
            public int ReadInt() => _r.ReadInt32();
            public long ReadLong() => _r.ReadInt64();
            public bool ReadBool() => _r.ReadBoolean();
            public float ReadFloat() => _r.ReadSingle();
            public string ReadString() => _r.ReadString();
        }

        static byte[] Bytes(FrameWriter f)
        {
            var w = new MemWire();
            f(w);
            return w.ToArray();
        }

        static byte[] Request(QuestRequest kind, string id, int arg = 0)
        {
            var w = new MemWire();
            QuestFrames.WriteRequest(w, kind, id, arg);
            return w.ToArray();
        }

        // ---- a stand-in for a mod that has people (Peons & Peasants, in 0.1.2): it registers through the API's static calls, as a real caller would -------------

        sealed class StandInPeons
        {
            internal const string Owner = "Stand-in Peons";
            internal readonly List<JObject> People = new List<JObject>();
            internal readonly Dictionary<string, float[]> Live = new Dictionary<string, float[]>(StringComparer.Ordinal);
            internal int Asked, PositionAsked;

            internal void Add(string id, string role, string town, string name, float x, float z) =>
                People.Add(new JObject { ["id"] = id, ["role"] = role, ["town"] = town, ["name"] = name, ["x"] = x, ["y"] = 30f, ["z"] = z, ["extra"] = "ignored" });

            internal string Json()
            {
                Asked++;
                return new JArray(People).ToString();
            }

            internal float[] PositionOf(string id)
            {
                PositionAsked++;
                return Live.TryGetValue(id, out float[] at) ? at : null;
            }

            internal bool Register() => QuestingQuestAPI.RegisterGivers(Owner, Json, PositionOf);
        }

        // ---- a session on a temp folder, with the server's own numbers stood in for ------------------------------------------------------------------------

        static int _rigs;

        const string AreaOwner = "Stand-in Territory";

        // The same stand-in mod, registered into a hub of its own (so a test never touches the process-wide table another test reads).
        static void RegisterIn(GiverHub hub, StandInPeons p) => hub.Givers.Register(StandInPeons.Owner, p.Json, p.PositionOf);

        static string AreasJson(params (string set, string name, float x, float z, float r)[] areas) =>
            new JObject { ["format"] = 1, ["areas"] = new JArray(areas.Select(a => new JObject { ["set"] = a.set, ["name"] = a.name, ["x"] = a.x, ["z"] = a.z, ["radius"] = a.r, ["extra"] = "ignored" })) }.ToString();

        static GiverHub NewHub() => new GiverHub(new GiverRegistry(), new OutsideQuestRegistry(), new AreaRegistry());

        // Whether a person offers a quest to a player standing next to it, by the real book (the dialog is opened and shut again).
        static bool OffersAt(Rig r, string player, string person, float x, float z, string quest)
        {
            r.Stand(player, x + 1f, z);
            bool opened = r.Book.OpenDialog(player, person);
            bool offers = opened && Offers(Dialog(r.Book, player), quest);
            r.Book.CloseDialog(player);
            return offers;
        }

        sealed class Rig
        {
            internal readonly string Cfg, Folder, SetsPath;
            internal readonly FakeClock Clock = new FakeClock();
            internal readonly GiverHub Hub;
            internal readonly QuestSession S;
            internal readonly OutsideLimits Limits = new OutsideLimits();
            internal readonly Dictionary<string, Position?> At = new Dictionary<string, Position?>(StringComparer.Ordinal);
            internal EngineQuestBook Book => S.Book;

            internal Rig(GiverHub hub, string quests = QuestsJson, string sets = SetsJson, bool makeFolder = true, bool reach = true)
            {
                Hub = hub;
                Cfg = Path.Combine(T.ScratchFolder(), "g" + (++_rigs), "cfg");
                Folder = ServeRules.QuestFolderOf(Cfg);
                SetsPath = ServeRules.SetsPathOf(Folder);
                if (makeFolder)
                {
                    Directory.CreateDirectory(Folder);
                    File.WriteAllText(Path.Combine(Folder, "n.json"), quests);
                }
                if (sets != null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(SetsPath));
                    File.WriteAllText(SetsPath, sets);
                }
                SimpleGameIndex index = Fixtures.Index();
                index.ActiveKinds.Add(ObjectiveKind.Outside);
                S = QuestSession.Open(Folder, Path.Combine(Cfg, "w.questmod.json"), "W", 1, npcs => index, Clock, new ScriptedRandom(0.0), new EngineOptions(), hub, () => Limits);
                if (reach)
                {
                    Book.PlayerPosition = k => At.TryGetValue(k, out Position? p) ? p : (Position?)null;
                    Book.ReachRange = () => GiverReach.DefaultRange;
                }
            }

            internal void Stand(string player, float x, float z) => At[player] = new Position(x, 30f, z);
        }

        static QuestJournal Journal(IQuestBook b, string p) => b.JournalJson(p) is string j && QuestJson.TryParseJournal(j, out QuestJournal q, out _) ? q : null;
        static QuestDialog Dialog(IQuestBook b, string p) => b.DialogJson(p) is string d && QuestJson.TryParseDialog(d, out QuestDialog q, out _) ? q : null;
        static bool Offers(QuestDialog d, string quest) => d != null && d.Entries.Any(e => e.QuestId == quest);

        static StandInPeons Peons(bool herald = true)
        {
            var p = new StandInPeons();
            p.Add("harbour.baker", "Baker", "harbourtown", "Aslak the baker", 100, 100);
            if (herald) p.Add("harbour.herald", "Herald", "harbourtown", "Brita the herald", 110, 100);
            p.Add("north.smith", "Smith", "northwatch", "Eirik the smith", 500, 500);
            return p;
        }

        static int KindAt(MarkTable t, string id) => t == null ? -1 : t.Entries.Where(e => e.Id == id).Select(e => (int)e.Kind).DefaultIfEmpty(0).First();

        static SetMap Map(string text, string[] used, string[] towns) => SetFile.Parse(text, "quest-sets.json").Build(used, towns);

        static string Lines(IEnumerable<string> l) => string.Join(" | ", l);

        internal static void Run(Action<bool, string, string, string> check)
        {
            // offline there is no Unity player: Plugin.Headless would make the native call and throw (every API read would then answer "nothing"); say what a client says
            FieldInfo headless = typeof(Plugin).GetField("_headless", BindingFlags.NonPublic | BindingFlags.Static);
            object before = headless.GetValue(null);
            headless.SetValue(null, (bool?)false);
            GiverClient.Clear();
            Func<bool> serverProbe = GiverGame.IsServerProcess;
            try
            {
                RunAll(check);
            }
            finally
            {
                GiverGame.IsServerProcess = serverProbe;
                GiverHub.Instance.Areas.Register(AreaOwner, "[]", true);
                headless.SetValue(null, before);
                GiverClient.Clear();
                GiverHub.Instance.Givers.Unregister(StandInPeons.Owner);
                GiverHub.Instance.Outside.Unregister("Stand-in Bank");
            }
        }

        static void RunAll(Action<bool, string, string, string> check)
        {
            // ====================================================================================================================================
            // N1-N3: a stand-in mod registers through the API; the server serves its people like marked objects; the sets mapping rules
            // ====================================================================================================================================
            var peons = Peons(herald: false);
            bool registered = peons.Register();
            var rig = new Rig(GiverHub.Instance);
            EngineQuestBook book = rig.Book;
            NpcInfo baker = book.Npcs.Find("harbour.baker"), smith = book.Npcs.Find("north.smith");
            BoundGiverRules.Bind(rig.S.Disk.Store, "bound.herald", "Herald", "set01", "The bound herald", "sign", 7, 77, 110, 30, 100, out _);
            rig.S.MarkChanged();
            NpcInfo bound = book.Npcs.Find("bound.herald");
            check(registered && baker != null && baker.Role == "Baker" && baker.Town == "set01" && smith != null && smith.Town == "set02" && bound != null && bound.Town == "set01"
                  && book.Npcs.All().Count() == 3 && baker.HasPosition && baker.X == 100f,
                "N1", "a stand-in mod's people, registered through the API's static call, are in the server's directory beside a marked object, each with the quest set its town is mapped to",
                $"registered {registered}; baker {baker?.Town}, smith {smith?.Town}, marked {bound?.Town}; {book.Npcs.All().Count()} givers in all");

            rig.Stand(A, 102, 100);
            bool openedPerson = book.OpenDialog(A, "harbour.baker");
            QuestDialog d = Dialog(book, A);
            bool personOffers = Offers(d, "n_bread");
            book.CloseDialog(A);
            rig.Stand(B, 112, 100);
            bool openedBound = book.OpenDialog(B, "bound.herald");
            QuestDialog db = Dialog(book, B);
            check(openedPerson && personOffers && openedBound && db != null && !Offers(db, "n_bread") && !Offers(db, "n_nails"), "N2",
                "a registered person gives the quests of its job in its set (the baker offers the set's baker quest) and a marked object gives its own: both open a dialog the same way",
                $"person opened {openedPerson}, offers n_bread {personOffers}; marked herald opened {openedBound}, offers {(db == null ? "nothing" : string.Join(",", db.Entries.Select(e => e.QuestId)))}");
            book.CloseDialog(B);

            // the mapping rules, one place per rule
            const string Rules = @"{ ""format"": 1, ""sets"": [
  { ""set"": ""set01"", ""town"": ""harbourtown"" },
  { ""set"": ""set02"", ""area"": { ""x"": 1000, ""z"": 0, ""radius"": 500 } },
  { ""set"": ""set03"", ""areas"": [ { ""x"": 1000, ""z"": 0, ""radius"": 100 }, { ""x"": -3000, ""z"": 0, ""radius"": 50 } ] } ], ""elsewhere"": ""set04"" }";
            string[] used = { "set01", "set02", "set03", "set04" };
            SetMap m = Map(Rules, used, new[] { "harbourtown", "northwatch" });
            var seen = new List<string>
            {
                m.SetOf("harbourtown", true, 1000, 0),     // the town's entry beats the area the person stands in
                m.SetOf("HarbourTown", true, 9000, 9000),  // a town is matched without caring about case
                m.SetOf("northwatch", true, 1000, 10),     // no entry for the town: the smallest area its post lies in (set03's, r 100, inside set02's, r 500)
                m.SetOf("", true, 1300, 0),                // a person placed by hand, no town: the area it stands in (set02 only)
                m.SetOf("", true, -3010, 5),               // the second circle of set03
                m.SetOf("northwatch", true, 5000, 5000),   // in no area: elsewhere
                m.SetOf("", false, 0, 0),                  // no post at all: elsewhere
            };
            string[] want = { "set01", "set01", "set03", "set02", "set03", "set04", "set04" };
            SetMap noElse = Map(@"{ ""format"": 1, ""sets"": [ { ""set"": ""set01"", ""town"": ""harbourtown"" } ] }", used, null);
            // the new rule (2026-12-14, "unmapped means everywhere"): a set that nothing maps is OPEN. Here the file maps set01, set02, set03 and (elsewhere) set04: none is open; with only set01 mapped the other three are
            HashSet<string> openAll = m.OpenSets(used), openFew = noElse.OpenSets(used), openNone = SetMap.None.OpenSets(used);
            check(seen.SequenceEqual(want) && noElse.SetOf("northwatch", true, 0, 0) == null && noElse.SetOf("", false, 0, 0) == null && m.Messages.Count == 0
                  && openAll.Count == 0 && openFew.SetEquals(new[] { "set02", "set03", "set04" }) && openNone.SetEquals(used) && openFew.Contains("SET02"),
                "N3", "a person's set is, in order: the entry naming its town; the smallest area its post lies in; elsewhere; none - and the sets nothing maps (no entry, no elsewhere, no file at all) are OPEN, offered by every giver of their jobs anywhere, while a mapped set is not open",
                $"{string.Join(",", seen)} (wanted {string.Join(",", want)}); with no elsewhere: {noElse.SetOf("northwatch", true, 0, 0) ?? "none"}, {noElse.SetOf("", false, 0, 0) ?? "none"}; {m.Messages.Count} message(s); open sets: all mapped {openAll.Count}, only set01 mapped [{string.Join(",", openFew.OrderBy(x => x))}], no file [{string.Join(",", openNone.OrderBy(x => x))}]");

            // ====================================================================================================================================
            // N4-N8: every message of the validator; one entry off, not the file; an unmapped set is not offered; quest_sets; the file read again
            // ====================================================================================================================================
            var cases = new List<(string name, string text, string part, string[] towns, int active)>
            {
                ("not JSON", "{ \"format\": 1, \"sets\": [ ", "is not valid JSON (line", null, 0),
                ("not an object", "[ 1, 2 ]", "must be one JSON object", null, 0),
                ("unknown format", "{ \"format\": 2, \"sets\": [] }", "reads format 1 only", null, 0),
                ("no sets list", "{ \"format\": 1 }", "there is no \"sets\" list", null, 0),
                ("sets not a list", "{ \"format\": 1, \"sets\": 5 }", "there is no \"sets\" list", null, 0),
                ("entry not an object", "{ \"sets\": [ \"set01\" ] }", "is text, not an object like", null, 0),
                ("no set name", "{ \"sets\": [ { \"town\": \"harbourtown\" } ] }", "has no usable \"set\"", null, 0),
                ("set with an @", "{ \"sets\": [ { \"set\": \"a@b\", \"town\": \"x\" } ] }", "has no usable \"set\"", null, 0),
                ("set no quest uses", "{ \"sets\": [ { \"set\": \"set1\", \"town\": \"harbourtown\" } ] }", "no quest uses the set 'set1'", null, 0),
                ("nearest names", "{ \"sets\": [ { \"set\": \"set1\", \"town\": \"harbourtown\" } ] }", "The nearest set names that quests use: set01", null, 0),
                ("no town and no area", "{ \"sets\": [ { \"set\": \"set01\" } ] }", "names no town and no area", null, 0),
                ("town not text", "{ \"sets\": [ { \"set\": \"set01\", \"town\": 5 } ] }", "a town must be the name of a town", null, 0),
                ("towns not a list", "{ \"sets\": [ { \"set\": \"set01\", \"towns\": \"harbourtown\" } ] }", "\"towns\" must be a list of town names", null, 0),
                ("town the people do not have", "{ \"sets\": [ { \"set\": \"set01\", \"town\": \"nowhere\" } ] }", "the town 'nowhere' is not one the registered people stand in", new[] { "harbourtown", "northwatch" }, 0),
                ("the towns they have are named", "{ \"sets\": [ { \"set\": \"set01\", \"town\": \"nowhere\" } ] }", "The towns they stand in: harbourtown, northwatch", new[] { "harbourtown", "northwatch" }, 0),
                ("area with no size", "{ \"sets\": [ { \"set\": \"set01\", \"area\": { \"x\": 1, \"z\": 2 } } ] }", "the area has no size", null, 0),
                ("area with a size of zero", "{ \"sets\": [ { \"set\": \"set01\", \"area\": { \"x\": 1, \"z\": 2, \"radius\": 0 } } ] }", "the area has no size", null, 0),
                ("area with no place", "{ \"sets\": [ { \"set\": \"set01\", \"area\": { \"radius\": 5 } } ] }", "needs a number for \"x\" and for \"z\"", null, 0),
                ("area not an object", "{ \"sets\": [ { \"set\": \"set01\", \"area\": 7 } ] }", "an area must be an object like", null, 0),
                ("areas not a list", "{ \"sets\": [ { \"set\": \"set01\", \"areas\": {} } ] }", "\"areas\" must be a list of circles", null, 0),
                ("an area bigger than the world", "{ \"sets\": [ { \"set\": \"set01\", \"area\": { \"x\": 1, \"z\": 2, \"radius\": 99999 } } ] }", "more than the world could hold", null, 0),
                ("two entries claim a town", "{ \"sets\": [ { \"set\": \"set01\", \"town\": \"harbourtown\" }, { \"set\": \"set02\", \"town\": \"harbourtown\" } ] }", "is already claimed by entry 1 (set 'set01')", null, 1),
                ("elsewhere no quest uses", "{ \"sets\": [], \"elsewhere\": \"nope\" }", "\"elsewhere\" names the set 'nope', which no quest uses", null, 0),
                ("elsewhere not text", "{ \"sets\": [], \"elsewhere\": 4 }", "\"elsewhere\" must be the name of one set", null, 0),
                ("an unknown field in the file", "{ \"sets\": [], \"colour\": 1 }", "the field \"colour\" is not one this version knows and is ignored", null, 0),
                ("an unknown field in an entry", "{ \"sets\": [ { \"set\": \"set01\", \"town\": \"harbourtown\", \"tonw\": 1 } ] }", "the field \"tonw\" is not one this version knows and is ignored", null, 1),
                ("a file too big", "{ \"sets\": [], \"pad\": \"" + new string('x', SetFile.MaxFileChars) + "\" }", "over the cap", null, 0),
            };
            var misses = new List<string>();
            foreach (var c in cases)
            {
                SetMap cm = Map(c.text, new[] { "set01", "set02" }, c.towns);
                if (!cm.Messages.Any(x => x.Contains(c.part)) || cm.Active.Count != c.active) misses.Add($"{c.name}: wanted '{c.part}' and {c.active} on, got {cm.Active.Count} on and [{Lines(cm.Messages)}]");
            }
            // the entry cap, said once; and the file that is not there is said by the directory
            var many = new JArray(Enumerable.Range(0, SetFile.MaxEntries + 3).Select(i => new JObject { ["set"] = "set01", ["town"] = "t" + i }));
            SetMap capped = Map(new JObject { ["sets"] = many }.ToString(), new[] { "set01" }, null);
            if (!capped.Messages.Any(x => x.Contains("only the first 500 entries are read; the 3 after them are ignored")) || capped.Active.Count != 500) misses.Add("entry cap: " + Lines(capped.Messages.Take(2)));
            check(misses.Count == 0, "N4", $"every message of the sets file's validator says what is wrong in plain words with its line ({cases.Count + 1} messages tried)",
                misses.Count == 0 ? $"{cases.Count + 1} of {cases.Count + 1} messages seen with the entries that should be on" : $"{misses.Count} missing: {Lines(misses.Take(3))}");

            // a mistake switches off one entry, not the file
            SetMap oneBad = Map(@"{ ""sets"": [ { ""set"": ""set01"", ""town"": ""harbourtown"" }, { ""set"": ""setX"", ""town"": ""b"" }, { ""set"": ""set02"", ""town"": ""northwatch"" } ] }", new[] { "set01", "set02" }, null);
            check(oneBad.Active.Count == 2 && oneBad.Messages.Count == 1 && oneBad.SetOf("northwatch", true, 0, 0) == "set02" && oneBad.SetOf("harbourtown", true, 0, 0) == "set01" && oneBad.Messages[0].Contains("entry 2"),
                "N5", "a mistake in one entry switches off that entry (and names it), not the file: the other two entries still map their towns",
                $"{oneBad.Active.Count} of 3 on; {Lines(oneBad.Messages)}");

            // UNMAPPED MEANS EVERYWHERE: set09 (the ghost's) is mapped by nothing, so the ghost offers it where it stands; set01 IS mapped (to harbourtown), so a baker of another town still does not offer it;
            // and a job no quest names offers nothing at all. One plain log line says which sets are open, however often the quests load.
            peons.Add("else.baker", "Baker", "elsetown", "Hild the other baker", 300, 300);
            peons.Add("ghost.ghost", "Ghost", "ghosttown", "The haunt", 900, 900);
            peons.Add("far.ghost", "Ghost", "", "A ghost placed by hand", -4000, 4000);
            GiverHub.Instance.Givers.Changed(StandInPeons.Owner);
            rig.S.Reload();
            NpcInfo elseBaker = book.Npcs.Find("else.baker"), ghost = book.Npcs.Find("ghost.ghost");
            rig.Stand(A, 302, 300);
            bool openedElse = book.OpenDialog(A, "else.baker");
            bool elseOffers = Offers(Dialog(book, A), "n_bread");
            book.CloseDialog(A);
            rig.Stand(A, 902, 900);
            book.OpenDialog(A, "ghost.ghost");
            bool ghostOffers = Offers(Dialog(book, A), "n_boo");
            book.CloseDialog(A);
            rig.Stand(B, -3998, 4000);
            book.OpenDialog(B, "far.ghost");
            bool farGhostOffers = Offers(Dialog(book, B), "n_boo");
            book.CloseDialog(B);
            MarkTable unmappedMarks = book.MarksFor(A);
            string log = Lines(rig.S.Messages);
            int setLines = rig.S.Messages.Count(x => x.Contains("quest sets: the quests use"));
            rig.S.Reload();
            int setLinesAfter = rig.S.Messages.Count(x => x.Contains("quest sets: the quests use")) + rig.S.GiverNews().Count(x => x.Contains("quest sets: the quests use"));
            check(elseBaker != null && elseBaker.Town == "" && ghost != null && ghost.Town == "" && openedElse && !elseOffers && ghostOffers && farGhostOffers
                  && KindAt(unmappedMarks, "else.baker") == 0 && KindAt(unmappedMarks, "ghost.ghost") == GiverKind.Offer && KindAt(unmappedMarks, "far.ghost") == GiverKind.Offer
                  && setLines == 1 && log.Contains("set09") && log.Contains("every giver whose job they name offers them") && setLinesAfter == 1,
                "N6", "a set nobody is mapped to is offered by every giver of its job wherever it stands (the ghosts of two towns and of no town offer it and show an offer mark), a MAPPED set is still narrowed (a baker of an unmapped town has no set and does not offer set01's bread, nor shows a mark), and the server says which sets are open in ONE plain line however often the quests load",
                $"else.baker set '{elseBaker?.Town}' offers {elseOffers}; ghost set '{ghost?.Town}' offers {ghostOffers}, the ghost of no town offers {farGhostOffers}; marks {KindAt(unmappedMarks, "else.baker")}/{KindAt(unmappedMarks, "ghost.ghost")}/{KindAt(unmappedMarks, "far.ghost")}; set lines {setLines} then {setLinesAfter}; says set09: {log.Contains("set09")}");

            // quest_sets: what is mapped, which jobs a set still lacks
            List<string> report = rig.S.Givers.Report(rig.S.Disk.Store);
            string reportText = Lines(report);
            bool lacksHerald = reportText.Contains("set01: mapped to towns harbourtown") && reportText.Contains("1 of 2 job(s) have somebody") == false;   // the marked herald (bound.herald, set01) holds that job
            // the marked object holds Herald in set01 (so set01 lacks nothing); remove it and the report says what is missing
            BoundGiverRules.Unbind(rig.S.Disk.Store, "bound.herald", out _);
            string afterUnbind = Lines(rig.S.Givers.Report(rig.S.Disk.Store));
            peons.Add("harbour.herald", "Herald", "harbourtown", "Brita the herald", 110, 100);
            GiverHub.Instance.Givers.Changed(StandInPeons.Owner);
            string afterHerald = Lines(rig.S.Givers.Report(rig.S.Disk.Store));
            check(reportText.Contains("2 of 2 job(s) have somebody") && afterUnbind.Contains("set01: mapped to towns harbourtown; 1 of 2 job(s) have somebody. It still lacks: Herald")
                  && afterUnbind.Contains("set09: NOT MAPPED, so open") && afterHerald.Contains("set01: mapped to towns harbourtown; 2 of 2 job(s) have somebody.") && afterUnbind.Contains("set02: mapped to towns northwatch; 1 of 1 job(s) have somebody"),
                "N7", "quest_sets lists each set, how it is mapped, how many of its jobs somebody holds and which it still lacks (the marked object counts as holding its job); it follows a person who arrives",
                $"with the marked herald: {(reportText.Contains("2 of 2 job(s) have somebody") ? "2 of 2" : "?")}; without: {Extract(afterUnbind, "set01:")}; herald registered: {Extract(afterHerald, "set01:")}; {Extract(afterUnbind, "set09:")}");

            // the file read again on a change (not a quest file: the quest folder's fingerprint is unmoved), a broken file keeps the catalog
            rig.S.Reload();
            bool unmovedBefore = !rig.S.SetsChanged();
            File.WriteAllText(rig.SetsPath, @"{ ""sets"": [ { ""set"": ""set01"", ""towns"": [""harbourtown"", ""elsetown""] }, { ""set"": ""set02"", ""town"": ""northwatch"" } ] }");
            File.SetLastWriteTimeUtc(rig.SetsPath, DateTime.UtcNow.AddMinutes(1));
            bool changed = rig.S.SetsChanged(), questFolderQuiet = !rig.S.FolderChanged();
            ReloadResult poll = rig.S.PollFolder();
            string elseSetNow = book.Npcs.Find("else.baker")?.Town;
            File.WriteAllText(rig.SetsPath, "this is { not json");
            File.SetLastWriteTimeUtc(rig.SetsPath, DateTime.UtcNow.AddMinutes(2));
            ReloadResult bad = rig.S.PollFolder();
            string harbourSetNow = book.Npcs.Find("harbour.baker")?.Town;
            bool boundStill = BoundGiverRules.Bind(rig.S.Disk.Store, "bound.again", "Smith", "set02", "Again", "sign", 8, 88, 500, 30, 500, out _) && book.Npcs.Find("bound.again").Town == "set02";
            check(unmovedBefore && changed && questFolderQuiet && poll != null && poll.Applied && elseSetNow == "set01" && bad != null && bad.Applied && harbourSetNow == "" && bad.Messages.Any(x => x.Contains("is not valid JSON")) && boundStill && rig.S.Last.Catalog.EnabledCount == 3,
                "N8", "quest-sets.json is read again when it changes (it is not a quest file: the quest folder's own change check says nothing), the new mapping takes the baker of elsetown into set01, a file that is not JSON leaves every set unmapped and says why without stopping the quests, and a marked object still carries its own set",
                $"changed {changed}, folder quiet {questFolderQuiet}, reloaded {poll?.Applied}; else.baker now '{elseSetNow}'; broken file: reloaded {bad?.Applied}, harbour baker '{harbourSetNow}', says {Lines((bad?.Messages ?? new List<string>()).Where(x => x.Contains("not valid JSON")).Take(1))}; {rig.S.Last.Catalog.EnabledCount} quests on");

            // a fresh server: the starter set, and beside the quest folder (not in it) the example of quest-sets.json, written once; with no file, one line says where the example is
            var fresh = new Rig(new GiverHub(new GiverRegistry(), new OutsideQuestRegistry()), makeFolder: false, sets: null, reach: false);
            string example = ServeRules.SetsExamplePathOf(fresh.Folder);
            SetFile exampleFile = SetFile.Parse(File.Exists(example) ? File.ReadAllText(example) : null, "quest-sets.example.json");
            string freshLog = Lines(fresh.S.Messages);
            check(File.Exists(example) && Path.GetDirectoryName(example) == Path.GetDirectoryName(fresh.Folder) && exampleFile.Entries.Count == 3 && exampleFile.Elsewhere == "set01" && !exampleFile.Broken
                  && !fresh.S.FolderChanged() && fresh.S.Last.Catalog.EnabledCount == 3 && freshLog.Contains("quest-sets.json is not there") && freshLog.Contains(example) && freshLog.Contains("wrote an example of quest-sets.json"),
                "N9", "a new server gets the example of quest-sets.json beside its quest folder (3 entries and elsewhere, read without a mistake; not read as a quest), and with no real file one log line says it is not there and where the example is",
                $"example written {File.Exists(example)}; {exampleFile.Entries.Count} entries, elsewhere '{exampleFile.Elsewhere}'; {fresh.S.Last.Catalog.EnabledCount} starter quests on; says not there {freshLog.Contains("quest-sets.json is not there")}");

            // ====================================================================================================================================
            // N10-N12: the reach
            // ====================================================================================================================================
            GiverHub.Instance.Givers.Unregister(StandInPeons.Owner);
            var peons2 = Peons();
            peons2.Register();
            var r2 = new Rig(GiverHub.Instance);
            EngineQuestBook b2 = r2.Book;
            r2.Stand(A, 100, 100 + GiverReach.DefaultRange - 0.5f);   // a hair inside
            bool inside = b2.OpenDialog(A, "harbour.baker");
            b2.CloseDialog(A);
            r2.Stand(A, 100, 100 + GiverReach.DefaultRange + 0.5f);   // a hair outside
            bool outside = b2.OpenDialog(A, "harbour.baker");
            string why = b2.LastDenial(A);
            r2.Stand(A, 100, 700);
            bool far = b2.OpenDialog(A, "harbour.baker");
            bool unknownPlayer = b2.OpenDialog(B, "harbour.baker");   // the server cannot place B at all
            string whyB = b2.LastDenial(B);
            r2.Stand(B, 100, 100);
            bool noSuch = b2.OpenDialog(B, "nobody.here");
            check(inside && !outside && why.Contains("too far") && !far && !unknownPlayer && whyB.Contains("cannot place") && !noSuch && GiverReach.DefaultRange == 8f && b2.DialogJson(A) == null,
                "N10", "a dialog opens only when the server places the player within the reach of the giver (8 m by default: 5 m of game reach and 3 m of slack): 7.5 m yes, 8.5 m no, 600 m no, a player the server cannot place no, an unknown giver no",
                $"7.5 m {inside}, 8.5 m {outside} ('{why}'), 600 m {far}, unplaced player {unknownPlayer} ('{whyB}'), no such giver {noSuch}; default {GiverReach.DefaultRange} m");

            // the accept and the hand-in need the reach as well, at the giver the dialog is open at; a closer range is honoured live
            r2.Stand(A, 100, 100);
            b2.OpenDialog(A, "harbour.baker");
            r2.Stand(A, 100, 400);   // walked away with the dialog open
            bool farAccept = b2.Accept(A, "n_bread");
            string whyAccept = b2.LastDenial(A);
            r2.Stand(A, 100, 103);
            b2.ReachRange = () => 2f;   // the admin tightened the setting: the same 3 m is now too far
            bool tightAccept = b2.Accept(A, "n_bread");
            b2.ReachRange = () => GiverReach.DefaultRange;
            bool nearAccept = b2.Accept(A, "n_bread");
            QuestJournal ja = Journal(b2, A);
            r2.Stand(A, 110, 100);
            b2.CloseDialog(A);
            b2.OpenDialog(A, "harbour.herald");   // the talk task at the herald
            ja = Journal(b2, A);
            bool readyNow = ja.Find("n_bread") != null && ja.Find("n_bread").IsReady;
            r2.Stand(A, 100, 100);
            b2.CloseDialog(A);
            b2.OpenDialog(A, "harbour.baker");
            r2.Stand(A, 100, 300);
            bool farTurnIn = b2.TurnIn(A, "n_bread", 0);
            string whyTurn = b2.LastDenial(A);
            r2.Stand(A, 100, 101);
            bool nearTurnIn = b2.TurnIn(A, "n_bread", 0);
            check(!farAccept && whyAccept.Contains("too far") && !tightAccept && nearAccept && readyNow && !farTurnIn && whyTurn.Contains("too far") && nearTurnIn && Journal(b2, A).Done.Any(x => x.Id == "n_bread"),
                "N11", "an accept and a hand-in are refused when the player has walked away from the giver whose dialog is open, honour the server-owned range as it is now, and go through when the player is back (a talk objective needs the reach too: far, it did not count)",
                $"far accept {farAccept} ('{whyAccept}'), 3 m under a 2 m range {tightAccept}, near accept {nearAccept}; quest ready after talking at the herald {readyNow}; far hand-in {farTurnIn} ('{whyTurn}'), near hand-in {nearTurnIn}");

            // the giver's own place: a live position is believed only within 50 m of the post; a poster that throws costs only itself
            peons2.Live["harbour.baker"] = new float[] { 100, 30, 130 };   // walked 30 m: believed
            r2.Stand(B, 100, 133);
            b2.CloseDialog(B);
            bool followed = b2.OpenDialog(B, "harbour.baker");
            b2.CloseDialog(B);
            peons2.Live["harbour.baker"] = new float[] { 100, 30, 100 + 400 };   // a client dragged it 400 m: not believed, the post stands
            r2.Stand(B, 100, 500);
            bool dragged = b2.OpenDialog(B, "harbour.baker");
            r2.Stand(B, 100, 102);
            bool post = b2.OpenDialog(B, "harbour.baker");
            b2.CloseDialog(B);
            peons2.Live["harbour.baker"] = new float[] { float.NaN, 0, 0 };
            bool nan = b2.OpenDialog(B, "harbour.baker");
            // a person with no x and z has no post: the server cannot place it, so no reach is possible
            bool noPost = GiverRegistry.TryParsePeople(@"[ { ""id"": ""lost.one"", ""role"": ""Baker"", ""town"": ""harbourtown"" } ]", "t", out List<RegisteredPerson> lost, out _, out _) && lost.Count == 1 && !lost[0].HasPosition;
            check(followed && !dragged && post && nan && noPost,
                "N12", "a person that walked 30 m is found where it walks, one dragged 400 m (or a position that is not a number) is still where its post is, and a person with no post cannot be reached at all",
                $"followed 30 m {followed}, dragged 400 m (reached at the new place) {dragged}, at the post {post}, NaN {nan}, no post {noPost}");

            // ====================================================================================================================================
            // N13-N16: marks and the client
            // ====================================================================================================================================
            r2.Stand(A, 100, 100);
            r2.Stand(B, 100, 100);
            var srv = new QuestChannelServer(() => r2.Clock.Now.Ticks / 1e7, 100000, 10.0);   // a budget no test reaches: the hostile frames below must be READ, not dropped for their number
            var client = new QuestChannelClient();
            Func<string, byte[], List<ClientResult>> exchange = (player, bytes) =>
            {
                RequestResult rr = srv.Handle(b2, player, new MemWire(bytes), bytes.Length);
                var results = new List<ClientResult>();
                foreach (FrameWriter f in rr.Frames)
                {
                    ClientResult cr = client.Handle(null, new MemWire(Bytes(f)));
                    if (cr.Status == ServerFrameStatus.Marks) GiverClient.Apply(cr.Marks);
                    results.Add(cr);
                }
                return results;
            };

            // player B has done nothing: the baker offers (A finished n_bread above and the quest does not repeat). Use B as "the player in front of the screen".
            GiverClient.Clear();
            List<ClientResult> hello = exchange(B, Request(QuestRequest.Hello, ""));
            ClientResult marksFrame = hello.FirstOrDefault(x => x.Status == ServerFrameStatus.Marks);
            check(marksFrame != null && GiverClient.MarkOf("harbour.baker") == QuestingQuestAPI.MarkOffer && QuestingQuestAPI.MarkFor("harbour.baker") == QuestingQuestAPI.MarkOffer && QuestingQuestAPI.HasWork("harbour.baker")
                  && QuestingQuestAPI.MarkFor("north.smith") == QuestingQuestAPI.MarkOffer && QuestingQuestAPI.MarkFor("harbour.herald") == QuestingQuestAPI.MarkNone && !QuestingQuestAPI.HasWork("harbour.herald")
                  && QuestingQuestAPI.MarkFor("nobody") == QuestingQuestAPI.MarkNone && QuestingQuestAPI.MarkFor(null) == QuestingQuestAPI.MarkNone,
                "N13", "the server sends each player the table of what each giver has for THEM as one frame on the existing channel, and the API answers from it: the baker and the smith offer (1), the herald has nothing (0, no work), an unknown giver and null are none",
                $"marks frame {marksFrame != null} with {GiverClient.Count} entries; baker {QuestingQuestAPI.MarkFor("harbour.baker")}, smith {QuestingQuestAPI.MarkFor("north.smith")}, herald {QuestingQuestAPI.MarkFor("harbour.herald")}");

            // it is personal: A, who finished the baker's quest, sees the baker without an offer; and the same table sent twice is not sent again
            int framesAgain = exchange(B, Request(QuestRequest.Refresh, "")).Count(x => x.Status == ServerFrameStatus.Marks);
            MarkTable tableA = b2.MarksFor(A), tableB = b2.MarksFor(B);
            check(KindAt(tableA, "harbour.baker") == 0 && KindAt(tableA, "north.smith") == GiverKind.Offer && KindAt(tableB, "harbour.baker") == GiverKind.Offer && framesAgain == 0,
                "N14", "the table is personal (the player who finished the baker's quest sees no offer there, the one who has not sees it) and an unchanged table is not sent again",
                $"A: baker {KindAt(tableA, "harbour.baker")}, smith {KindAt(tableA, "north.smith")}; B: baker {KindAt(tableB, "harbour.baker")}; marks frames on a refresh with nothing new: {framesAgain}");

            // the use key: Talk sends only when the table says there is work, and the SERVER decides what comes back
            int sent = 0;
            Func<string, bool> send = id =>
            {
                sent++;
                exchange(B, Request(QuestRequest.OpenDialog, id));
                return true;
            };
            bool noWork = GiverClient.Talk("harbour.herald", true, send), unknownTalk = GiverClient.Talk("nobody", true, send), noWindows = GiverClient.Talk("harbour.baker", false, send), longId = GiverClient.Talk(new string('x', 500), true, send);
            int sentBefore = sent;
            bool apiTalk = QuestingQuestAPI.Talk("harbour.baker");   // the real API call, with no windows drawing offline: false, nothing sent
            bool talked = GiverClient.Talk("harbour.baker", true, send);
            bool dialogOpen = Dialog(b2, B) != null && Offers(Dialog(b2, B), "n_bread");
            b2.CloseDialog(B);
            r2.Stand(B, 100, 900);   // the player's game is told to talk by a stale table; the server places the player far away and refuses
            talked = talked && GiverClient.Talk("harbour.baker", true, send);
            bool farDialog = b2.DialogJson(B) != null;
            check(!noWork && !unknownTalk && !noWindows && !longId && sentBefore == 0 && !apiTalk && talked && dialogOpen && !farDialog && sent == 2,
                "N15", "Talk sends nothing for a giver with no work, an unknown giver, an over-long id or while the windows are not up; with work it sends one request over the channel and the dialog opens - but sent again from 800 m away the server places the player far off and answers with no dialog",
                $"no work {noWork}, unknown {unknownTalk}, no windows {noWindows}, long id {longId}, API Talk with no windows {apiTalk}; requests sent {sent}; dialog {(dialogOpen ? "open" : "shut")} near, {(farDialog ? "open" : "shut")} far");
            r2.Stand(B, 100, 100);

            // the three states, one player at a time: offer -> in progress -> (the herald to speak with) -> ready -> done; and the words
            b2.CloseDialog(B);
            b2.OpenDialog(B, "harbour.baker");
            b2.Accept(B, "n_bread");
            b2.CloseDialog(B);
            exchange(B, Request(QuestRequest.Refresh, ""));
            r2.Clock.Advance(2);
            exchange(B, Request(QuestRequest.Refresh, ""));
            int acceptedBaker = QuestingQuestAPI.MarkFor("harbour.baker"), acceptedHerald = QuestingQuestAPI.MarkFor("harbour.herald");
            string hoverHerald = QuestingQuestAPI.HoverLine("harbour.herald"), verbHerald = QuestingQuestAPI.UseVerb("harbour.herald");
            r2.Stand(B, 110, 100);
            b2.OpenDialog(B, "harbour.herald");
            b2.CloseDialog(B);
            r2.Clock.Advance(2);
            exchange(B, Request(QuestRequest.Refresh, ""));
            int readyBaker = QuestingQuestAPI.MarkFor("harbour.baker"), noneHerald = QuestingQuestAPI.MarkFor("harbour.herald");
            string hoverReady = QuestingQuestAPI.HoverLine("harbour.baker"), verbReady = QuestingQuestAPI.UseVerb("harbour.baker");
            check(acceptedBaker == QuestingQuestAPI.MarkInProgress && acceptedHerald == QuestingQuestAPI.MarkReady && readyBaker == QuestingQuestAPI.MarkReady && noneHerald == QuestingQuestAPI.MarkNone
                  && hoverHerald == "Your quest sent you here" && verbHerald == "Quests" && hoverReady == "Quest ready to hand in" && verbReady == "Hand in"
                  && QuestingQuestAPI.HoverLine("nobody") == null && QuestingQuestAPI.UseVerb("nobody") == null,
                "N16", "MarkFor follows one player's quest: taken at the baker = in progress (3); the herald the quest sends them to = ready (2, a talk to finish); once they have spoken the baker is ready (2) and the herald none; the hover line and the use verb are the words of that state and null with nothing",
                $"after taking: baker {acceptedBaker} herald {acceptedHerald} ('{hoverHerald}' / '{verbHerald}'); after talking: baker {readyBaker} ('{hoverReady}' / '{verbReady}') herald {noneHerald}");

            // the same answers as the engine's own marker rule (outside the new "talk" kind), over a few states of one player
            {
                var engine = new QuestEngine(r2.S.Last.Catalog, r2.S.Disk.Store, r2.Clock, new ScriptedRandom(0.0), new EngineOptions());
                int compared = 0, differ = 0;
                var states = new List<string>();
                foreach (string who in new[] { A, B, "p:none:1" })
                {
                    CharacterRecord rec = r2.S.Disk.Store.GetOrCreate(who, null, r2.Clock.Now);
                    var npcs = b2.Npcs.All().ToList();
                    Dictionary<string, string> theirs = engine.MarkersFor(rec, npcs, NoFacts.Instance).ToDictionary(x => x.NpcId, x => x.Marker);
                    foreach (MarkEntry e in GiverMarks.Compute(r2.S.Last.Catalog, rec, npcs, NoFacts.Instance, r2.Clock.Now, r2.S.Disk.Store))
                    {
                        if (e.Kind == GiverKind.Talk) continue;   // the one thing the new rule adds
                        compared++;
                        string mine = e.Kind == GiverKind.Offer ? "offer" : e.Kind == GiverKind.Ready ? "ready" : "progress";
                        if (!theirs.TryGetValue(e.Id, out string t) || t != mine) { differ++; states.Add($"{who}:{e.Id} {mine} vs {(theirs.TryGetValue(e.Id, out string x) ? x : "none")}"); }
                    }
                    foreach (var kv in theirs)
                        if (!GiverMarks.Compute(r2.S.Last.Catalog, rec, npcs, NoFacts.Instance, r2.Clock.Now, r2.S.Disk.Store).Any(e => e.Id == kv.Key) && kv.Value != "progress") { differ++; states.Add($"{who}:{kv.Key} engine {kv.Value} vs none"); }
                    compared += theirs.Count;
                }
                check(differ == 0 && compared > 0, "N17", "the server's marks are the engine's own marker rule (ready over offer over in progress, per person) for three characters, plus the talk kind; nothing is invented", $"{compared} answers compared, {differ} differ{(differ > 0 ? ": " + Lines(states.Take(3)) : "")}");
            }

            // ====================================================================================================================================
            // N18-N19: events; a client cannot register, report or bring a quest
            // ====================================================================================================================================
            var ev = new List<string>();
            Action<long, string> good = (uid, q) => ev.Add("A:" + uid + ":" + q);
            Action<long, string> bad2 = (uid, q) => throw new InvalidOperationException("a subscriber that breaks");
            Action<long, string> good2 = (uid, q) => ev.Add("B:" + uid + ":" + q);
            QuestingQuestAPI.QuestAccepted += good;
            QuestingQuestAPI.QuestAccepted += bad2;
            QuestingQuestAPI.QuestAccepted += good2;
            QuestingQuestAPI.QuestCompleted += good;
            QuestingQuestAPI.QuestAbandoned += good;
            Func<string, long> uidOf = key => key == A ? UidA : key == B ? UidB : 0;
            b2.Events.Clear();
            r2.Stand(B, 500, 500);
            b2.OpenDialog(B, "north.smith");
            int refusedEvents = 0;
            if (!b2.Accept(A, "n_nails")) refusedEvents += GiverChores.RaiseEvents(b2.Events, uidOf, QuestingQuestAPI.RaiseQuestEvent);   // A has no dialog open: refused, no event
            bool tookNails = b2.Accept(B, "n_nails");
            int nAccepted = GiverChores.RaiseEvents(b2.Events, uidOf, QuestingQuestAPI.RaiseQuestEvent);
            int again = GiverChores.RaiseEvents(b2.Events, uidOf, QuestingQuestAPI.RaiseQuestEvent);   // nothing new: nothing raised
            bool abandoned = b2.Abandon(B, "n_nails");
            int nAbandoned = GiverChores.RaiseEvents(b2.Events, uidOf, QuestingQuestAPI.RaiseQuestEvent);
            b2.CloseDialog(B);
            r2.Stand(B, 100, 100);
            b2.OpenDialog(B, "harbour.baker");
            bool handed = b2.TurnIn(B, "n_bread", 0);
            int nCompleted = GiverChores.RaiseEvents(b2.Events, uidOf, QuestingQuestAPI.RaiseQuestEvent);
            // an event for a player who is not connected any more is dropped
            b2.Events.Enqueue(new QuestEvent { Kind = QuestEvent.Completed, Player = "p:gone:1", QuestId = "n_bread" });
            int nGone = GiverChores.RaiseEvents(b2.Events, uidOf, QuestingQuestAPI.RaiseQuestEvent);
            QuestingQuestAPI.QuestAccepted -= good;
            QuestingQuestAPI.QuestAccepted -= bad2;
            QuestingQuestAPI.QuestAccepted -= good2;
            QuestingQuestAPI.QuestCompleted -= good;
            QuestingQuestAPI.QuestAbandoned -= good;
            check(refusedEvents == 0 && tookNails && abandoned && handed && nAccepted == 1 && again == 0 && nAbandoned == 1 && nCompleted == 1 && nGone == 0
                  && ev.SequenceEqual(new[] { "A:12:n_nails", "B:12:n_nails", "A:12:n_nails", "A:12:n_bread" }),
                "N18", "QuestAccepted, QuestCompleted and QuestAbandoned fire once each, after the decision, naming the server's own peer id; a refused request and an unchanged book raise nothing; a subscriber that throws costs only itself (the next one is still called); an event for a player no longer connected is dropped",
                $"events {Lines(ev)}; raised {nAccepted}/{nAbandoned}/{nCompleted}; refused {refusedEvents}; again {again}; gone {nGone}");

            // a client cannot register a giver, bring a quest or report progress: the channel has no such request, and every unknown or hostile frame changes nothing
            int peopleBefore = GiverHub.Instance.Givers.People().Count, versionBefore = GiverHub.Instance.Givers.Version, outsideBefore = GiverHub.Instance.Outside.Version, areasBefore = GiverHub.Instance.Areas.Version;
            var hostile = new List<string>();
            for (int kind = 1; kind < 256; kind++)
            {
                if (kind == (int)QuestRequest.Hello || kind == (int)QuestRequest.Refresh) continue;
                var w = new MemWire();
                w.WriteByte(QuestRules.Protocol);
                w.WriteByte((byte)kind);
                w.Write("{\"id\":\"evil.one\",\"role\":\"Baker\",\"town\":\"harbourtown\",\"x\":100,\"z\":100}");
                w.Write(1);
                byte[] bytes = w.ToArray();
                RequestResult rr = srv.Handle(b2, B, new MemWire(bytes), bytes.Length);
                if (b2.Npcs.Find("evil.one") != null || GiverHub.Instance.Givers.People().Count != peopleBefore || GiverHub.Instance.Givers.Version != versionBefore || GiverHub.Instance.Outside.Version != outsideBefore || GiverHub.Instance.Areas.Version != areasBefore) hostile.Add("kind " + kind);
            }
            bool noRegisterRequest = !Enum.GetNames(typeof(QuestRequest)).Any(n => n.IndexOf("Regist", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Report", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Giver", StringComparison.OrdinalIgnoreCase) >= 0);
            Journal(b2, B);
            bool reportFromNowhere = !QuestingQuestAPI.ReportProgress("Stand-in Bank", UidB, "bank_deposit", "dep", 5);   // no server in this process: a client's call is false
            bool talkIdForged = !b2.OpenDialog(B, "evil.one") && b2.Npcs.Find("evil.one") == null;
            check(hostile.Count == 0 && noRegisterRequest && reportFromNowhere && talkIdForged && GiverHub.Instance.Givers.People().Count == peopleBefore,
                "N19", "a client cannot register a person or an area, bring a quest or report progress: the channel has no such request, 253 other request kinds with a person written into them change no table, a call to ReportProgress where no server runs is false, and a giver id it makes up opens nothing",
                $"{hostile.Count} of 253 kinds changed something{(hostile.Count > 0 ? " (" + Lines(hostile.Take(3)) + ")" : "")}; request kinds with a giver or register in the name: {(noRegisterRequest ? "none" : "some")}; report with no server {(reportFromNowhere ? "false" : "true")}; made-up giver refused {talkIdForged}");

            // ====================================================================================================================================
            // N20-N23: quests another mod brings
            // ====================================================================================================================================
            GiverHub.Instance.Outside.Unregister("Stand-in Bank");
            string bankJson = BankJson;
            int bankAsked = 0;
            bool bankRegistered = QuestingQuestAPI.RegisterQuests("Stand-in Bank", "bank_", () => { bankAsked++; return bankJson; });
            bool twoOwnersSamePrefix = QuestingQuestAPI.RegisterQuests("Another Bank", "bank_", () => "{}"), nested = QuestingQuestAPI.RegisterQuests("Another Bank", "bank_x_", () => "{}"), shorter = QuestingQuestAPI.RegisterQuests("Another Bank", "ban", () => "{}");
            bool shortPrefix = QuestingQuestAPI.RegisterQuests("Third", "ab", () => "{}"), badChars = QuestingQuestAPI.RegisterQuests("Third", "Bank_!", () => "{}"), noSource = QuestingQuestAPI.RegisterQuests("Third", "third_", null);
            var r3 = new Rig(GiverHub.Instance);
            EngineQuestBook b3 = r3.Book;
            QuestDef bank = r3.S.Last.Catalog.Find("bank_deposit");
            check(bankRegistered && !twoOwnersSamePrefix && !nested && !shorter && !shortPrefix && !badChars && !noSource && bank != null && bank.Enabled && bank.OutsideOwner == "Stand-in Bank" && bank.Credit == "Stand-in Bank"
                  && bank.Objectives[0].Kind == ObjectiveKind.Outside && bank.Objectives[0].Need == 5 && bankAsked >= 1 && r3.S.Last.Catalog.EnabledCount == 4,
                "N20", "a stand-in mod's quest document, registered through the API, loads through the same reader and validator as a file: it is on, carries its owner's name as its credit, holds an outside task of 5; no other owner can take the same prefix, one inside it or one around it; a prefix that is not 3 to 32 plain characters, or no source, is refused",
                $"registered {bankRegistered}; the same prefix {twoOwnersSamePrefix}, nested {nested}, enclosing {shorter}, too short {shortPrefix}, bad characters {badChars}, no source {noSource}; quest on {bank?.Enabled}, owner '{bank?.OutsideOwner}', credit '{bank?.Credit}', need {bank?.Objectives[0].Need}; {r3.S.Last.Catalog.EnabledCount} quests on");

            // the outside task: who may move it
            Func<long, string> keyOfUid = uid => uid == UidA ? A : uid == UidB ? B : null;
            Func<string, long, string, string, int, bool> rep = (owner, uid, q, t, n) => GiverChores.Report(b3, GiverHub.Instance.Outside, keyOfUid, owner, uid, q, t, n);
            var peonsForBank = Peons();
            GiverHub.Instance.Givers.Unregister(StandInPeons.Owner);
            peonsForBank.Register();
            r3.S.Reload();
            r3.Stand(A, 100, 100);
            b3.OpenDialog(A, "harbour.baker");
            bool offered = Offers(Dialog(b3, A), "bank_deposit");
            bool tookBank = b3.Accept(A, "bank_deposit");
            bool notYet = rep("Stand-in Bank", UidB, "bank_deposit", "dep", 1);     // B has not taken it
            bool wrongOwner = rep("Another Bank", UidA, "bank_deposit", "dep", 1) | rep("Stand-in Peons", UidA, "bank_deposit", "dep", 1);
            bool fileQuest = rep("Stand-in Bank", UidA, "n_bread", "meet", 1);      // not an outside task, not this owner's quest
            bool wrongTask = rep("Stand-in Bank", UidA, "bank_deposit", "nope", 1);
            bool zero = rep("Stand-in Bank", UidA, "bank_deposit", "dep", 0) | rep("Stand-in Bank", UidA, "bank_deposit", "dep", -3);
            bool unknownPlayer2 = rep("Stand-in Bank", 999, "bank_deposit", "dep", 1) | rep("Stand-in Bank", 0, "bank_deposit", "dep", 1);
            int haveBefore = Journal(b3, A).Find("bank_deposit").Objectives[0].Have;
            bool moved3 = rep("Stand-in Bank", UidA, "bank_deposit", "dep", 3);
            int have3 = Journal(b3, A).Find("bank_deposit").Objectives[0].Have;
            bool moved10 = rep("Stand-in Bank", UidA, "bank_deposit", "dep", 10);
            JournalQuest jq = Journal(b3, A).Find("bank_deposit");
            bool done = rep("Stand-in Bank", UidA, "bank_deposit", "dep", 1);
            check(offered && tookBank && !notYet && !wrongOwner && !fileQuest && !wrongTask && !zero && !unknownPlayer2 && haveBefore == 0 && moved3 && have3 == 3 && moved10 && jq.Objectives[0].Have == 5 && jq.IsReady && !done,
                "N21", "ReportProgress moves an outside task only for the owner who registered the quest, for a player who has it, by the server's own peer id; never for a quest from a file, another owner, a task that is not there, an amount of nothing or a player nobody connected; never past 5; and a finished task changes nothing (false)",
                $"offered {offered}, taken {tookBank}; refused: no quest {!notYet}, other owner {!wrongOwner}, file quest {!fileQuest}, no such task {!wrongTask}, zero/negative {!zero}, unknown peer {!unknownPlayer2}; moved {have3} of 5 then {jq.Objectives[0].Have} of 5 (ready {jq.IsReady}); again {done}");

            // the rules for a quest another mod brings, one document that breaks each of them
            var broken = new Dictionary<string, string>
            {
                ["id outside the prefix"] = BankJson.Replace("bank_deposit", "other_deposit"),
                ["an item reward"] = BankJson.Replace("{ \"coins\": 25 }", "{ \"item\": { \"prefab\": \"Wood\", \"count\": 3 } }"),
                ["a skill reward"] = BankJson.Replace("{ \"coins\": 25 }", "{ \"skill_xp\": { \"skill\": \"Swords\", \"amount\": 10 } }"),
                ["coins above the ceiling"] = BankJson.Replace("\"coins\": 25", "\"coins\": 5000"),
                ["a spawn action"] = BankJson.Replace("\"objectives\":", "\"on_complete\": [ { \"give_item\": { \"prefab\": \"Wood\", \"count\": 1 } } ], \"objectives\":"),
                ["a giver outside the prefix"] = BankJson.Replace("\"quests\": [", "\"givers\": { \"evil_giver\": { \"role\": \"Baker@set01\" } }, \"quests\": ["),
                ["an outside task with no label"] = BankJson.Replace("\"label\": \"Coins deposited\", ", ""),
            };
            var ruleMisses = new List<string>();
            foreach (var kv in broken)
            {
                bankJson = kv.Value;
                ReloadResult rr = null;
                GiverHub.Instance.Outside.Changed("Stand-in Bank");
                r3.Clock.Advance(1);
                rr = r3.S.PollFolder();
                QuestDef q = r3.S.Last.Catalog.Find("bank_deposit") ?? r3.S.Last.Catalog.Find("other_deposit");
                bool offAndSaid = q != null && !q.Enabled && r3.S.Last.Catalog.Diagnostics.Items.Any(x => x.Severity == Severity.Error && (x.QuestId == q.Id) && x.Message.Contains("(Stand-in Bank)"));
                if (!offAndSaid && kv.Key == "an outside task with no label") offAndSaid = q != null && !q.Enabled && r3.S.Last.Catalog.Diagnostics.Items.Any(x => x.QuestId == q.Id && x.Message.Contains("needs a 'label'"));
                if (rr == null || !offAndSaid) ruleMisses.Add(kv.Key + (q == null ? " (quest missing)" : q.Enabled ? " (still on)" : " (off but not said with the owner's name)"));
            }
            // a file quest cannot take a registered prefix or hold an outside task; one quest of a mixed document does not spoil the file's own
            bankJson = BankJson;
            File.WriteAllText(Path.Combine(r3.Folder, "squat.json"), @"{ ""format"": 1, ""quests"": [
  { ""id"": ""bank_squat"", ""title"": ""S"", ""giver"": ""n_baker"", ""text"": { ""offer"": ""o"" }, ""objectives"": [ { ""id"": ""t"", ""talk"": { ""giver"": ""n_herald"" } } ] },
  { ""id"": ""file_outside"", ""title"": ""F"", ""giver"": ""n_baker"", ""text"": { ""offer"": ""o"" }, ""objectives"": [ { ""id"": ""t"", ""label"": ""x"", ""outside"": 2 } ] } ] }");
            File.SetLastWriteTimeUtc(Path.Combine(r3.Folder, "squat.json"), DateTime.UtcNow.AddMinutes(5));
            ReloadResult squat = r3.S.PollFolder();
            Catalog cat = r3.S.Last.Catalog;
            bool squatOff = cat.Find("bank_squat") != null && !cat.Find("bank_squat").Enabled && cat.Diagnostics.Items.Any(x => x.QuestId == "bank_squat" && x.Message.Contains("belongs to Stand-in Bank's quests"));
            bool fileOutsideOff = cat.Find("file_outside") != null && !cat.Find("file_outside").Enabled && cat.Diagnostics.Items.Any(x => x.QuestId == "file_outside" && x.Message.Contains("only a quest another mod registers can hold"));
            File.Delete(Path.Combine(r3.Folder, "squat.json"));
            check(ruleMisses.Count == 0 && squat != null && squatOff && fileOutsideOff && cat.Find("bank_deposit").Enabled && cat.Find("n_bread").Enabled,
                "N22", "the rules for a quest another mod brings are enforced, each with the owner's name in the logged reason: ids under its prefix, coins only and within the admin's ceiling, messages and notices only, givers under its prefix, a label on its outside task; and a quest in a FILE cannot take a registered prefix or hold an outside task (its own quests stay on)",
                ruleMisses.Count == 0 ? $"{broken.Count} of {broken.Count} broken documents switched off with a reason; file squatting on the prefix off {squatOff}; file outside task off {fileOutsideOff}" : $"{ruleMisses.Count} of {broken.Count} not enforced: {Lines(ruleMisses)}");

            // the admin's switches, and what one owner's failure costs
            bankJson = BankJson;
            r3.Limits.OffOwners = OutsideLimits.ParseOwners("stand-in bank, someone else");
            GiverHub.Instance.Outside.Changed("Stand-in Bank");
            ReloadResult offOne = r3.S.Reload();
            bool ownerOff = r3.S.Last.Catalog.Find("bank_deposit") == null && r3.S.Last.Catalog.Find("n_bread") != null;
            r3.Limits.OffOwners = new HashSet<string>();
            r3.Limits.Enabled = false;
            r3.S.Reload();
            bool allOff = r3.S.Last.Catalog.Find("bank_deposit") == null && r3.S.Last.Catalog.EnabledCount == 3;
            r3.Limits.Enabled = true;
            r3.Limits.CoinCeiling = 10;
            r3.S.Reload();
            bool ceilingOff = r3.S.Last.Catalog.Find("bank_deposit") != null && !r3.S.Last.Catalog.Find("bank_deposit").Enabled;
            r3.Limits.CoinCeiling = OutsideLimits.DefaultCoinCeiling;
            // a document that is not JSON, and a source that throws, cost that owner only and never keep the old catalog or blank the files' own quests
            bankJson = "{ this is not json";
            GiverHub.Instance.Outside.Changed("Stand-in Bank");
            ReloadResult notJson = r3.S.PollFolder();
            bool notJsonOk = notJson != null && notJson.Applied && !notJson.KeptOld && r3.S.Last.Catalog.Find("bank_deposit") == null && r3.S.Last.Catalog.EnabledCount == 3;
            var logged = new List<string>();
            GiverHub.Instance.Outside.Log = logged.Add;
            QuestingQuestAPI.RegisterQuests("Thrower", "throw_", () => throw new InvalidOperationException("boom"));
            for (int i = 0; i < 7; i++) r3.S.Reload();
            bool thrower = r3.S.Last.Catalog.EnabledCount == 3 && logged.Count(x => x.Contains("Thrower") && x.Contains("boom")) == 1 && logged.Any(x => x.Contains("for the rest of the session"));
            GiverHub.Instance.Outside.Log = null;
            bankJson = BankJson;
            QuestingQuestAPI.UnregisterQuests("Thrower");
            QuestingQuestAPI.UnregisterQuests("Stand-in Bank");
            ReloadResult gone = r3.S.PollFolder();
            bool unregistered = gone != null && r3.S.Last.Catalog.Find("bank_deposit") == null && !QuestingQuestAPI.UnregisterQuests("Stand-in Bank");
            check(ownerOff && allOff && ceilingOff && notJsonOk && thrower && unregistered,
                "N23", "an admin can switch off one owner's quests or all registered quests, and lower the coin ceiling; an owner whose document is not JSON, or whose source throws, costs only itself (said once with its name, left out after five throws) and never blocks a reload or the files' own quests; unregistering removes the quests",
                $"one owner off {ownerOff}, all off {allOff}, ceiling {ceilingOff}, not JSON {notJsonOk}, thrower {thrower}, unregistered {unregistered}");

            // ====================================================================================================================================
            // N24-N27: the registry's faults, the frame's limits, the marked object's ZDO, the contract
            // ====================================================================================================================================
            var faultLog = new List<string>();
            var reg2 = new GiverRegistry { Log = faultLog.Add };
            int thrown = 0;
            bool r = reg2.Register("Flaky", () => { thrown++; throw new InvalidOperationException("table not ready"); }, null);
            for (int i = 0; i < 8; i++) { reg2.Changed("Flaky"); reg2.People(); }
            bool fiveThenLeftOut = thrown == 5 && faultLog.Count(x => x.Contains("Flaky") && x.Contains("table not ready")) == 1 && faultLog.Any(x => x.Contains("Flaky") && x.Contains("rest of the session"));
            var posThrows = 0;
            reg2.Register("Walker", () => "[ { \"id\": \"w.one\", \"role\": \"Baker\", \"town\": \"t\", \"x\": 1, \"z\": 1 } ]", id => { posThrows++; throw new InvalidOperationException("no body"); });
            for (int i = 0; i < 9; i++) reg2.Live("w.one");
            bool positionFiveThenPost = posThrows == 5 && reg2.Live("w.one") == null;
            // an empty first answer means "not yet", then GiversChanged fills it in; unknown fields are ignored; a bad answer is a fault, a good empty list is not
            string answer = "[]";
            reg2.Register("Late", () => answer, null);
            int none = reg2.People().Count(p => p.Owner == "Late");
            answer = "[ { \"id\": \"late.one\", \"role\": \"Smith\", \"town\": \"north\", \"x\": 5, \"z\": 5, \"mood\": \"cheerful\" } ]";
            reg2.Changed("Late");
            int one = reg2.People().Count(p => p.Owner == "Late");
            reg2.Register("Dup", () => "[ { \"id\": \"late.one\", \"role\": \"Baker\", \"x\": 1, \"z\": 1 } ]", null);
            RegisteredPerson lateOne = reg2.People().First(p => p.Id == "late.one");
            bool badJson = !GiverRegistry.TryParsePeople("not json", "x", out _, out _, out string prob);
            bool notArray = !GiverRegistry.TryParsePeople("{}", "x", out _, out _, out string prob2);
            bool junkRead = GiverRegistry.TryParsePeople("[ 5, { \"id\": \"\" }, { \"role\": \"x\" }, { \"id\": \"a\", \"x\": \"far\", \"z\": 1 } ]", "x", out List<RegisteredPerson> junk, out int skipped, out _);
            check(r && fiveThenLeftOut && positionFiveThenPost && none == 0 && one == 1 && lateOne.Owner == "Late" && badJson && prob.Contains("not valid JSON") && notArray && prob2.Contains("not a JSON array") && junkRead && junk.Count == 0 && skipped == 4,
                "N24", "a registered source that throws is asked 5 times, logged once with its owner's name and then left out; a position source that throws 5 times is not asked again (the post stands); an empty first answer is not a fault and GiversChanged fills it in; unknown fields are ignored; the first owner keeps an id two claim; unusable entries are skipped and counted",
                $"people source asked {thrown}x, logged {faultLog.Count(x => x.Contains("Flaky"))}x; position source asked {posThrows}x; late: {none} then {one} (owner '{lateOne.Owner}'); junk entries skipped {skipped} of 4");

            // the frame's limits and a marked object's ZDO
            var big = new List<MarkEntry>();
            for (int i = 0; i < 1300; i++) big.Add(new MarkEntry { Id = "g" + i.ToString("D4"), Kind = GiverKind.Offer });
            List<MarkEntry> capped2 = GiverMarks.Cap(big, id => new Position(int.Parse(id.Substring(1)), 0, 0), new Position(1000, 0, 0));
            bool nearest = capped2.Count == GiverMarks.MaxEntries && capped2.Any(e => e.Id == "g1000") && capped2.Any(e => e.Id == "g0300") && capped2.Any(e => e.Id == "g1299") && !capped2.Any(e => e.Id == "g0200") && !capped2.Any(e => e.Id == "g0000");
            var zdoTable = new MarkTable(new List<MarkEntry> { new MarkEntry { Id = "bound.sign", Kind = GiverKind.Ready, HasZdo = true, ZdoUser = -7788, ZdoId = 4000000000u }, new MarkEntry { Id = "p.one", Kind = GiverKind.Talk } });
            var fw = new MemWire();
            QuestFrames.WriteMarks(fw, zdoTable);
            ClientResult rt = new QuestChannelClient().Handle(null, new MemWire(fw.ToArray()));
            GiverClient.Clear();
            GiverClient.Apply(rt.Marks);
            bool zdoRound = rt.Status == ServerFrameStatus.Marks && rt.Marks.Count == 2 && GiverClient.IdOfZdo(-7788, 4000000000u) == "bound.sign" && GiverClient.IdOfZdo(-7788, 1) == null && GiverClient.MarkOf("bound.sign") == 2 && GiverClient.MarkOf("p.one") == 2;
            int rev = GiverClient.Revision;
            GiverClient.Apply(rt.Marks);   // the same table again: not a change
            bool quiet = GiverClient.Revision == rev;
            var tooMany = new MemWire();
            tooMany.WriteByte(QuestRules.Protocol);
            tooMany.WriteByte((byte)ServerFrame.Marks);
            tooMany.Write(5000);
            ClientResult hugeCount = new QuestChannelClient().Handle(null, new MemWire(tooMany.ToArray()));
            // a marked object bound with its ZDO reaches the client table with it
            BoundGiverRules.Bind(r3.S.Disk.Store, "bound.sign", "Baker", "set01", "A sign", "sign", 31, 4242, 105, 30, 100, out _);
            r3.S.MarkChanged();
            r3.Clock.Advance(3);
            MarkTable withZdo = b3.MarksFor(B);
            MarkEntry signEntry = withZdo.Entries.FirstOrDefault(e => e.Id == "bound.sign");
            check(nearest && zdoRound && quiet && hugeCount.Status == ServerFrameStatus.Unreadable && signEntry != null && signEntry.HasZdo && signEntry.ZdoUser == 31 && signEntry.ZdoId == 4242u,
                "N25", "a marks frame holds at most 1024 givers (the nearest to the player when there are more), carries a marked object's ZDO id so the client knows which object it is, is read back exactly, does not count as a change when it is the same, and is dropped whole when its count is a lie",
                $"capped {capped2.Count}, nearest kept {nearest}; ZDO round trip {zdoRound}; same table again quiet {quiet}; count 5000 {hugeCount.Status}; bound sign carries its ZDO {signEntry?.HasZdo} ({signEntry?.ZdoUser}/{signEntry?.ZdoId})");

            // the events that fire (the sets and a registered person's changes do not move the client's table unless they changed what a player sees)
            // the contract is 46 of 46 (RegisterAreas was added, 2026-12-14): every older member is unchanged
            string contractPath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(QuestRules).Assembly.Location), "..", "..", "..", "docs", "QUESTINGQUEST-API.contract.txt"));
            List<string> built = ContractOfBuild();
            List<string> frozen = File.Exists(contractPath) ? File.ReadAllLines(contractPath).Where(l => l.Trim().Length > 0).ToList() : new List<string>();
            var builtSet = new HashSet<string>(built, StringComparer.Ordinal);
            int matching = frozen.Count(builtSet.Contains);
            check(frozen.Count == 46 && matching == 46 && built.Count == 46 && frozen.Contains("method Boolean RegisterAreas(System.String, System.String)"), "N26", "the frozen contract is 46 of 46 (the givers, the marks, the outside quests and, since 2026-12-14, RegisterAreas(string owner, string areasJson)): no older member was removed or changed (signatures included)",
                $"{matching} of {frozen.Count} frozen lines match the built DLL; the DLL has {built.Count} lines");

            // the process-wide tables the API lands in: a registration is replaced, not doubled, by the same owner, and removed by its owner
            GiverHub.Instance.Givers.Unregister(StandInPeons.Owner);
            var again2 = new StandInPeons();
            again2.Add("a.one", "Baker", "t", "A", 1, 1);
            bool first = again2.Register(), second = again2.Register();
            int count = GiverHub.Instance.Givers.People().Count(p => p.Owner == StandInPeons.Owner);
            bool removed = QuestingQuestAPI.UnregisterGivers(StandInPeons.Owner), removedTwice = QuestingQuestAPI.UnregisterGivers(StandInPeons.Owner);
            QuestingQuestAPI.GiversChanged("nobody registered under this name");   // never throws
            check(first && second && count == 1 && removed && !removedTwice && GiverHub.Instance.Givers.People().All(p => p.Owner != StandInPeons.Owner),
                "N27", "a mod that registers twice under one name is replaced, not doubled; UnregisterGivers removes its people (true once, false after); GiversChanged for a name nobody holds is harmless",
                $"first {first}, again {second}, people {count}, unregister {removed} then {removedTwice}");

            RunUnmapped(check);
        }

        // N28-N35, in a scope of their own (the names above are the earlier checks').
        static void RunUnmapped(Action<bool, string, string, string> check)
        {
            // ====================================================================================================================================
            // N28-N36: UNMAPPED MEANS EVERYWHERE (the owner, 2026-12-14: "no, i want it to work out of the box"), and RegisterAreas
            // ====================================================================================================================================

            // N28: NO quest-sets.json at all. Every set is open: a giver of a job a quest names offers it wherever it stands, whatever its town (or none); a marked object bound with a job does the same;
            // a job no quest names offers nothing; and the quest runs through (take, talk to the open herald, hand in).
            {
                GiverHub hub = NewHub();
                var wild = new StandInPeons();
                wild.Add("w.baker", "Baker", "nowhere", "A baker of a town nobody mapped", 4000, 4000);
                wild.Add("w.herald", "Herald", "", "A herald placed by hand", -2000, 3000);
                wild.Add("w.smith", "Smith", "anytown", "A smith", 0, -5000);
                wild.Add("w.fisher", "Fisher", "harbourtown", "A fisher: no quest names this job", 5, 5);
                RegisterIn(hub, wild);
                var wr = new Rig(hub, sets: null);
                BoundGiverRules.Bind(wr.S.Disk.Store, "w.bound", "Smith", "", "A marked smith with no set", "sign", 9, 99, 800, 30, 800, out _);
                wr.S.MarkChanged();
                bool bakerOffers = OffersAt(wr, A, "w.baker", 4000, 4000, "n_bread");
                bool smithOffers = OffersAt(wr, A, "w.smith", 0, -5000, "n_nails");
                bool boundOffers = OffersAt(wr, A, "w.bound", 800, 800, "n_nails");
                bool fisherOffers = OffersAt(wr, A, "w.fisher", 5, 5, "n_bread") || OffersAt(wr, A, "w.fisher", 5, 5, "n_nails") || OffersAt(wr, A, "w.fisher", 5, 5, "n_boo");
                MarkTable open = wr.Book.MarksFor(A);
                wr.Stand(A, 4001, 4000);
                bool took = wr.Book.OpenDialog(A, "w.baker") && wr.Book.Accept(A, "n_bread");
                wr.Book.CloseDialog(A);
                wr.Stand(A, -1999, 3000);
                bool talked = wr.Book.OpenDialog(A, "w.herald");
                wr.Book.CloseDialog(A);
                wr.Stand(A, 4001, 4000);
                bool handed = wr.Book.OpenDialog(A, "w.baker") && wr.Book.TurnIn(A, "n_bread", 0);
                bool done = Journal(wr.Book, A).Done.Any(q => q.Id == "n_bread");
                string said = Lines(wr.S.Messages);
                check(bakerOffers && smithOffers && boundOffers && !fisherOffers && KindAt(open, "w.baker") == GiverKind.Offer && KindAt(open, "w.smith") == GiverKind.Offer && KindAt(open, "w.bound") == GiverKind.Offer
                      && KindAt(open, "w.fisher") == 0 && KindAt(open, "w.herald") == 0 && took && talked && handed && done && wr.S.Last.Catalog.EnabledCount == 3
                      && said.Contains("quest-sets.json is not there. That is fine") && said.Contains("not mapped, so every giver whose job they name offers them"),
                    "N28", "with NO quest-sets.json every set is open: a baker of an unmapped town, a smith and a marked smith with no set offer their quests wherever they stand and show an offer mark; a fisher (no quest names that job) offers nothing; the whole quest runs (take, talk to the herald of no town, hand in); the log says the file is optional",
                    $"baker {bakerOffers}, smith {smithOffers}, marked smith {boundOffers}, fisher offers {fisherOffers}; marks {KindAt(open, "w.baker")}/{KindAt(open, "w.smith")}/{KindAt(open, "w.bound")}/{KindAt(open, "w.fisher")}/{KindAt(open, "w.herald")}; took {took}, talked {talked}, handed in {handed}, done {done}; {wr.S.Last.Catalog.EnabledCount} quests on; says optional {said.Contains("That is fine")}");
            }

            // N29: a MAPPED set is still narrowed (the file maps set01 to harbourtown and set02 to northwatch), an open set does not widen it, and a job is the job: the open ghost set gives nothing to a baker.
            {
                GiverHub hub = NewHub();
                var mixed = new StandInPeons();
                mixed.Add("m.baker", "Baker", "harbourtown", "Aslak", 100, 100);
                mixed.Add("m.stray", "Baker", "nowhere", "A baker of another town", 600, 600);
                mixed.Add("m.nowhere", "Baker", "", "A baker of no town", 700, 700);
                mixed.Add("m.smith", "Smith", "harbourtown", "A smith in the wrong town", 120, 100);
                mixed.Add("m.ghost", "Ghost", "nowhere", "A ghost of another town", -800, -800);
                mixed.Add("m.north", "Baker", "northwatch", "Eirik's baker", 500, 500);   // the file's two towns must be towns somebody stands in, or the validator switches the entry off
                RegisterIn(hub, mixed);
                var mr = new Rig(hub);   // the default file: set01 to harbourtown, set02 to northwatch; set09 mapped by nothing
                bool inTown = OffersAt(mr, A, "m.baker", 100, 100, "n_bread");
                bool strayOffers = OffersAt(mr, A, "m.stray", 600, 600, "n_bread");
                bool noTownOffers = OffersAt(mr, A, "m.nowhere", 700, 700, "n_bread");
                bool smithWrongTown = OffersAt(mr, A, "m.smith", 120, 100, "n_nails");
                bool ghostOffers = OffersAt(mr, A, "m.ghost", -800, -800, "n_boo");
                bool bakerGhost = OffersAt(mr, A, "m.baker", 100, 100, "n_boo");
                MarkTable t = mr.Book.MarksFor(A);
                check(inTown && !strayOffers && !noTownOffers && !smithWrongTown && ghostOffers && !bakerGhost && KindAt(t, "m.baker") == GiverKind.Offer && KindAt(t, "m.stray") == 0 && KindAt(t, "m.nowhere") == 0 && KindAt(t, "m.smith") == 0 && KindAt(t, "m.ghost") == GiverKind.Offer,
                    "N29", "a mapped set is still narrowed to its towns (the baker of harbourtown offers set01's bread; a baker of another town, of no town and a smith of the wrong town do not, and show no mark) while the open set09 is offered to its job anywhere (the ghost of another town) and to no other job (the baker does not offer the ghost's quest)",
                    $"in town {inTown}, stray {strayOffers}, no town {noTownOffers}, smith in the wrong town {smithWrongTown}, ghost {ghostOffers}, baker offers the ghost's quest {bakerGhost}; marks {KindAt(t, "m.baker")}/{KindAt(t, "m.stray")}/{KindAt(t, "m.nowhere")}/{KindAt(t, "m.smith")}/{KindAt(t, "m.ghost")}");
            }

            // N30: a set mapped only by an area another mod REGISTERED (no file) is narrowed to that circle exactly as a file's area is; clearing the areas opens it again, live.
            {
                GiverHub hub = NewHub();
                var area = new StandInPeons();
                area.Add("a.in", "Baker", "", "A baker inside the circle", 110, 100);
                area.Add("a.out", "Baker", "", "A baker far outside it", 5000, 5000);
                area.Add("a.edge", "Baker", "", "A baker 49 m from the centre", 149, 100);
                area.Add("a.over", "Baker", "", "A baker 51 m from the centre", 151, 100);
                RegisterIn(hub, area);
                var ar = new Rig(hub, sets: null);
                bool openBefore = OffersAt(ar, A, "a.out", 5000, 5000, "n_bread");
                bool registered = hub.Areas.Register(AreaOwner, AreasJson(("set01", "Harbour", 100, 100, 50)), true);
                int versionAfter = ar.S.Givers.Version;
                bool inside = OffersAt(ar, A, "a.in", 110, 100, "n_bread"), edge = OffersAt(ar, A, "a.edge", 149, 100, "n_bread");
                bool outside = OffersAt(ar, A, "a.out", 5000, 5000, "n_bread"), over = OffersAt(ar, A, "a.over", 151, 100, "n_bread");
                string setOfIn = ar.Book.Npcs.Find("a.in")?.Town, setOfOut = ar.Book.Npcs.Find("a.out")?.Town;
                hub.Areas.Register(AreaOwner, "[]", true);
                bool openAgain = OffersAt(ar, A, "a.out", 5000, 5000, "n_bread");
                bool versionMoved = ar.S.Givers.Version != versionAfter;
                check(openBefore && registered && inside && edge && !outside && !over && setOfIn == "set01" && setOfOut == "" && openAgain && versionMoved,
                    "N30", "a registered area maps its set like a file's area entry: with no file the set is open until an area is registered, then only the givers inside the circle (49 m in, 51 m out, a far one out) offer it; clearing the areas opens it again at once",
                    $"before {openBefore}; registered {registered}; inside {inside}, edge {edge}, outside {outside}, 51 m {over}; sets '{setOfIn}' / '{setOfOut}'; after clearing: far baker offers {openAgain}, directory moved {versionMoved}");
            }

            // N31: the registry: replace, clear (two spellings), the owner's name trimmed and limited, nothing doubled, nothing kept from a bad call
            {
                var reg = new AreaRegistry();
                string two = AreasJson(("set01", "Harbour", 100, 100, 50), ("set02", "North", 500, 500, 80));
                bool first = reg.Register("Terr", two, true);
                int afterFirst = reg.All().Count, v1 = reg.Version;
                bool again = reg.Register("Terr", two, true);
                bool sameAgainQuiet = reg.Version == v1;   // the same list again moves nothing
                bool replaced = reg.Register(" Terr ", AreasJson(("set03", "Only", 1, 2, 3)), true);   // trimmed: the same owner
                int afterReplace = reg.All().Count;
                string only = reg.All().Count == 1 ? reg.All()[0].Set + "/" + reg.All()[0].Name + "/" + reg.All()[0].Owner : "?";
                bool otherOwner = reg.Register("Other", AreasJson(("set01", "Mine", 9, 9, 9)), true);
                int both = reg.All().Count;
                bool cleared = reg.Register("Terr", "[]", true);
                int afterClear = reg.All().Count;
                bool clearedOther = reg.Register("Other", "{\"format\":1,\"areas\":[]}", true);
                bool clearNothing = reg.Register("Never registered", "[]", true);
                bool longOwner = reg.Register(new string('o', AreaRegistry.MaxOwnerChars + 1), two, true), blankOwner = reg.Register("   ", two, true), nullOwner = reg.Register(null, two, true);
                bool maxOwner = reg.Register(new string('o', AreaRegistry.MaxOwnerChars), two, true);
                bool bareList = reg.Register("Bare", "[ { \"set\": \"set01\", \"x\": 1, \"z\": 2, \"radius\": 3 } ]", true);   // a bare list is read; no name: the set's own
                string bareName = reg.All().Where(a => a.Owner == "Bare").Select(a => a.Name).FirstOrDefault();
                check(first && afterFirst == 2 && again && sameAgainQuiet && replaced && afterReplace == 1 && only == "set03/Only/Terr" && otherOwner && both == 2 && cleared && afterClear == 1 && clearedOther && reg.All().Count(a => a.Owner == "Other") == 0
                      && clearNothing && !longOwner && !blankOwner && !nullOwner && maxOwner && bareList && bareName == "set01",
                    "N31", "RegisterAreas replaces the same owner's areas (the name trimmed), the same list again changes nothing, an empty list ('[]' or an empty 'areas') clears only that owner's, an owner over 64 characters, blank or null is refused, a bare list is read and a missing name is the set's",
                    $"first {first} ({afterFirst} areas), replaced {replaced} -> {only}; with a second owner {both}; cleared {cleared} -> {afterClear}; other cleared {clearedOther}; refused: long {!longOwner}, blank {!blankOwner}, null {!nullOwner}; 64-character owner {maxOwner}; bare name '{bareName}'");
            }

            // N32: only a server may register: a client's call answers false and changes nothing (the call itself, and the registry); the same call from a server lands in the process's table
            {
                Func<bool> probe = GiverGame.IsServerProcess;
                try
                {
                    GiverHub.Instance.Areas.Register(AreaOwner, "[]", true);
                    int v0 = GiverHub.Instance.Areas.Version;
                    string json = AreasJson(("set01", "Harbour", 100, 100, 50));
                    GiverGame.IsServerProcess = () => false;
                    bool refusedApi = !QuestingQuestAPI.RegisterAreas(AreaOwner, json);
                    bool refusedDirect = !new AreaRegistry().Register(AreaOwner, json, false);
                    bool changedByClient = GiverHub.Instance.Areas.All().Count != 0 || GiverHub.Instance.Areas.Version != v0;
                    // offline there is no game at all, so the REAL probe (no dedicated server, no world) is a client too
                    GiverGame.IsServerProcess = probe;
                    bool realProbeRefuses = !QuestingQuestAPI.RegisterAreas(AreaOwner, json) && GiverHub.Instance.Areas.All().Count == 0;
                    GiverGame.IsServerProcess = () => true;
                    bool okApi = QuestingQuestAPI.RegisterAreas(AreaOwner, json);
                    int landed = GiverHub.Instance.Areas.All().Count;
                    bool clearApi = QuestingQuestAPI.RegisterAreas(AreaOwner, "[]");
                    check(refusedApi && refusedDirect && !changedByClient && realProbeRefuses && okApi && landed == 1 && clearApi && GiverHub.Instance.Areas.All().Count == 0 && QuestingQuestAPI.Has("areas"),
                        "N32", "RegisterAreas is for a server: a call from a client (or a game with no world) answers false and changes nothing, the same call from a server lands in the process's table, '[]' clears it, and Has(\"areas\") is true",
                        $"client call refused {refusedApi}/{refusedDirect}, anything changed {changedByClient}; the real probe with no game refuses {realProbeRefuses}; server call {okApi} -> {landed} area; cleared {clearApi}; Has(areas) {QuestingQuestAPI.Has("areas")}");
                }
                finally
                {
                    GiverGame.IsServerProcess = probe;
                }
            }

            // N33: a document with any mistake is refused whole: the owner's old areas stand, and the reason is logged in plain words with the owner's name (once)
            {
                var reg = new AreaRegistry();
                var said = new List<string>();
                reg.Log = said.Add;
                reg.Register("Terr", AreasJson(("set01", "Harbour", 100, 100, 50)), true);
                int v = reg.Version;
                var bad = new (string name, string text, string part)[]
                {
                    ("not JSON", "{ \"format\": 1, \"areas\": [", "not valid JSON"),
                    ("nothing", "", "gave no document"),
                    ("a number", "5", "must be an object with an \"areas\" list"),
                    ("wrong format", "{ \"format\": 2, \"areas\": [] }", "\"format\" must be 1"),
                    ("no list", "{ \"format\": 1 }", "no \"areas\" list"),
                    ("areas not a list", "{ \"format\": 1, \"areas\": {} }", "no \"areas\" list"),
                    ("entry not an object", "[ 5 ]", "area 1 is not an object"),
                    ("no set", "[ { \"x\": 1, \"z\": 2, \"radius\": 3 } ]", "no usable \"set\""),
                    ("set with an @", "[ { \"set\": \"a@b\", \"x\": 1, \"z\": 2, \"radius\": 3 } ]", "no usable \"set\""),
                    ("set with a space", "[ { \"set\": \"a b\", \"x\": 1, \"z\": 2, \"radius\": 3 } ]", "no usable \"set\""),
                    ("x is text", "[ { \"set\": \"s\", \"x\": \"1\", \"z\": 2, \"radius\": 3 } ]", "needs a number for \"x\" and for \"z\""),
                    ("z missing", "[ { \"set\": \"s\", \"x\": 1, \"radius\": 3 } ]", "needs a number for \"x\" and for \"z\""),
                    ("radius zero", "[ { \"set\": \"s\", \"x\": 1, \"z\": 2, \"radius\": 0 } ]", "has no size"),
                    ("radius missing", "[ { \"set\": \"s\", \"x\": 1, \"z\": 2 } ]", "has no size"),
                    ("radius over the world", "[ { \"set\": \"s\", \"x\": 1, \"z\": 2, \"radius\": 99999 } ]", "more than the world could hold"),
                    ("name not text", "[ { \"set\": \"s\", \"name\": 4, \"x\": 1, \"z\": 2, \"radius\": 3 } ]", "\"name\" that is not plain text"),
                    ("one bad among good", "[ { \"set\": \"s\", \"x\": 1, \"z\": 2, \"radius\": 3 }, { \"set\": \"t\", \"x\": 1, \"z\": 2, \"radius\": -1 } ]", "area 2 (set 't') has no size"),
                    ("too many", "[" + string.Join(",", Enumerable.Repeat("{\"set\":\"s\",\"x\":1,\"z\":2,\"radius\":3}", AreaRegistry.MaxAreasPerOwner + 1)) + "]", "over the cap"),
                    ("too big", "[ { \"set\": \"s\", \"x\": 1, \"z\": 2, \"radius\": 3, \"pad\": \"" + new string('x', AreaRegistry.MaxJsonChars) + "\" } ]", "over the cap"),
                };
                var wrong = new List<string>();
                foreach (var b in bad)
                {
                    bool r = reg.Register("Terr", b.text, true);
                    bool kept = reg.All().Count == 1 && reg.All()[0].Name == "Harbour" && reg.Version == v;
                    bool reasoned = AreaRegistry.TryParse(b.text, "Terr", out _, out string why) == false && why.Contains(b.part);
                    if (r || !kept || !reasoned) wrong.Add($"{b.name}: accepted {r}, old kept {kept}, reason '{why}'");
                }
                bool onceEach = said.Count > 0 && said.All(l => l.Contains("Terr") && l.Contains("what it registered before stands"));
                bool fine = reg.Register("Terr", "[ { \"set\": \"s\", \"x\": -3.5, \"z\": 2e3, \"radius\": 3, \"future\": [1] } ]", true) && reg.All().Count == 1 && reg.All()[0].Z == 2000f;   // unknown fields are ignored; any number form
                check(wrong.Count == 0 && onceEach && fine,
                    "N33", $"a document with any mistake is refused whole and the owner's old areas stand ({bad.Length} bad documents tried: not JSON, empty, a wrong shape or format, a set with an @ or a space, a number that is not one, no radius, a radius over the world, a name that is not text, one bad entry among good, too many, too big), each refused with its reason in plain words and the owner's name in the log; unknown fields are ignored",
                    wrong.Count == 0 ? $"{bad.Length} of {bad.Length} refused with the old area kept; {said.Count} log line(s) naming the owner; a good document with an unknown field read: {fine}" : $"{wrong.Count} of {bad.Length} wrong: {Lines(wrong.Take(3))}");
            }

            // N34: a clash is the FILE's: where quest-sets.json maps a set, a registered circle of that set is left out; a set the file does not map takes the registered circle; quest_sets lists them with their owner
            {
                GiverHub hub = NewHub();
                var clash = new StandInPeons();
                clash.Add("c.baker", "Baker", "elsetown", "Hild", 300, 300);
                clash.Add("c.near", "Ghost", "", "A ghost in the haunt", 900, 900);
                clash.Add("c.far", "Ghost", "", "A ghost far from it", -900, -900);
                clash.Add("c.h", "Fisher", "harbourtown", "A fisher", 10, 10);      // the file's two towns must be towns somebody stands in
                clash.Add("c.n", "Fisher", "northwatch", "A fisher", 20, 20);
                RegisterIn(hub, clash);
                hub.Areas.Register(AreaOwner, AreasJson(("set01", "Elsewhere", 300, 300, 50), ("set09", "The haunt", 900, 900, 50), ("set77", "A set no quest uses", 0, 0, 10)), true);
                var cr = new Rig(hub);   // the file maps set01 to harbourtown and set02 to northwatch
                bool bakerClash = OffersAt(cr, A, "c.baker", 300, 300, "n_bread");
                bool nearOffers = OffersAt(cr, A, "c.near", 900, 900, "n_boo"), farOffers = OffersAt(cr, A, "c.far", -900, -900, "n_boo");
                string report = Lines(cr.S.Givers.Report(cr.S.Disk.Store));
                bool listed = report.Contains("registered areas: 3 from 1 mod(s), 1 in use, 1 left out because quest-sets.json maps the same set, 1 for a set no quest uses")
                              && report.Contains($"{AreaOwner}: set set01, 'Elsewhere' at (300, 300) r 50; left out: quest-sets.json maps this set")
                              && report.Contains($"{AreaOwner}: set set09, 'The haunt' at (900, 900) r 50") && report.Contains($"{AreaOwner}: set set77, 'A set no quest uses' at (0, 0) r 10; no quest uses this set")
                              && report.Contains($"set09: mapped to areas (900, 900) r 50 (registered by {AreaOwner}: The haunt)") && report.Contains("set01: mapped to towns harbourtown");
                hub.Areas.Register(AreaOwner, "[]", true);
                bool farAfter = OffersAt(cr, A, "c.far", -900, -900, "n_boo");
                string reportAfter = Lines(cr.S.Givers.Report(cr.S.Disk.Store));
                check(!bakerClash && nearOffers && !farOffers && listed && farAfter && reportAfter.Contains("registered areas: none.") && reportAfter.Contains("set09: NOT MAPPED, so open"),
                    "N34", "where quest-sets.json maps a set the FILE wins (the baker standing in a registered circle of set01 still does not offer it); a set the file leaves alone takes the registered circle (the ghost in it offers, a far one does not); quest_sets lists each area with its owner, and says which was left out and why; cleared, the set is open again",
                    $"clash: baker offers {bakerClash}; haunt: near {nearOffers}, far {farOffers}; listed {listed}; after clearing the far ghost offers {farAfter}; the report says none {reportAfter.Contains("registered areas: none.")}");
            }

            // N35: a broken quest-sets.json maps nothing (so every set is open), says why, and the registered areas still work
            {
                GiverHub hub = NewHub();
                var broke = new StandInPeons();
                broke.Add("k.in", "Baker", "", "Inside", 100, 100);
                broke.Add("k.out", "Baker", "", "Outside", 5000, 5000);
                RegisterIn(hub, broke);
                hub.Areas.Register(AreaOwner, AreasJson(("set01", "Harbour", 100, 100, 50)), true);
                var kr = new Rig(hub, sets: "this is { not json");
                bool kin = OffersAt(kr, A, "k.in", 100, 100, "n_bread"), kout = OffersAt(kr, A, "k.out", 5000, 5000, "n_bread");
                bool smithAnywhere = OffersAt(kr, A, "k.in", 100, 100, "n_nails") == false;   // a baker is not a smith
                string said = Lines(kr.S.Messages);
                check(kin && !kout && smithAnywhere && said.Contains("is not valid JSON") && said.Contains("every set is offered by every giver of its jobs"),
                    "N35", "a quest-sets.json that is not JSON maps nothing and says so (every set is then open), while an area another mod registered still maps its set: the baker inside the circle offers, the one outside does not",
                    $"inside {kin}, outside {kout}; says invalid JSON {said.Contains("is not valid JSON")}, says every set is offered {said.Contains("every set is offered")}");
            }

            // N36-N40: A MARKED OBJECT BOUND WITH NO TOWN STANDS IN THE AREA ITS PLACE FALLS IN (found in a real game, 2026-12-14: with "meadowstead" mapped by a registered area, a sign bound with
            // `quest_bind <id> <job> -` offered nothing, not even inside the circle). A giver bound to an explicit town keeps that town: the admin's binding wins.

            // N36: a set mapped by a REGISTERED area: the no-town marked object inside the circle offers (and shows its mark), the one outside does not, and the mapping gives the one inside its set.
            {
                GiverHub hub = NewHub();
                hub.Areas.Register(AreaOwner, AreasJson(("set01", "Harbour", 100, 100, 50)), true);
                var br = new Rig(hub, sets: null);
                BoundGiverRules.Bind(br.S.Disk.Store, "b.in", "Baker", "", "A sign inside the circle", "sign", 61, 6001, 110, 30, 100, out _);
                BoundGiverRules.Bind(br.S.Disk.Store, "b.out", "Baker", "", "A sign far outside it", "sign", 62, 6002, 5000, 30, 5000, out _);
                br.S.MarkChanged();
                bool bin = OffersAt(br, A, "b.in", 110, 100, "n_bread"), bout = OffersAt(br, A, "b.out", 5000, 5000, "n_bread");
                MarkTable t = br.Book.MarksFor(A);
                string setIn = br.Book.Npcs.Find("b.in")?.Town, setOut = br.Book.Npcs.Find("b.out")?.Town;
                check(bin && !bout && KindAt(t, "b.in") == GiverKind.Offer && KindAt(t, "b.out") == 0 && setIn == "set01" && setOut == "",
                    "N36", "a set mapped by a registered area is offered by a marked object bound with no town that stands inside the circle (and it shows an offer mark), and not by one that stands outside it",
                    $"inside {bin}, outside {bout}; marks {KindAt(t, "b.in")}/{KindAt(t, "b.out")}; sets '{setIn}' / '{setOut}'");
            }

            // N37: the same with an area of quest-sets.json (no registered area): inside offers, outside does not.
            {
                GiverHub hub = NewHub();
                const string areaFile = @"{ ""format"": 1, ""sets"": [ { ""set"": ""set01"", ""area"": { ""x"": 100, ""z"": 100, ""radius"": 50 } } ] }";
                var fr = new Rig(hub, sets: areaFile);
                BoundGiverRules.Bind(fr.S.Disk.Store, "f.in", "Baker", "", "A sign inside the circle", "sign", 63, 6003, 110, 30, 100, out _);
                BoundGiverRules.Bind(fr.S.Disk.Store, "f.out", "Baker", "", "A sign far outside it", "sign", 64, 6004, 5000, 30, 5000, out _);
                fr.S.MarkChanged();
                bool fin = OffersAt(fr, A, "f.in", 110, 100, "n_bread"), fout = OffersAt(fr, A, "f.out", 5000, 5000, "n_bread");
                MarkTable t = fr.Book.MarksFor(A);
                check(fin && !fout && KindAt(t, "f.in") == GiverKind.Offer && KindAt(t, "f.out") == 0,
                    "N37", "a set mapped by a quest-sets.json area is offered by a marked object bound with no town that stands inside the circle, and not by one outside it",
                    $"inside {fin}, outside {fout}; marks {KindAt(t, "f.in")}/{KindAt(t, "f.out")}");
            }

            // N38: a marked object bound to an EXPLICIT town keeps it, wherever it stands: the admin's binding wins (bound to set01 it offers set01 from far outside the circle, and it is not moved by the area it stands in).
            {
                GiverHub hub = NewHub();
                hub.Areas.Register(AreaOwner, AreasJson(("set01", "Harbour", 100, 100, 50), ("set02", "Far", 5000, 5000, 50)), true);
                var er = new Rig(hub, sets: null);
                BoundGiverRules.Bind(er.S.Disk.Store, "e.named", "Baker", "set01", "A sign bound to set01, far outside its circle", "sign", 65, 6005, 5000, 30, 5000, out _);
                BoundGiverRules.Bind(er.S.Disk.Store, "e.other", "Baker", "set02", "A sign bound to set02, standing inside set01's circle", "sign", 66, 6006, 110, 30, 100, out _);
                er.S.MarkChanged();
                bool named = OffersAt(er, A, "e.named", 5000, 5000, "n_bread"), other = OffersAt(er, A, "e.other", 110, 100, "n_bread");
                string townNamed = er.Book.Npcs.Find("e.named")?.Town, townOther = er.Book.Npcs.Find("e.other")?.Town;
                check(named && !other && townNamed == "set01" && townOther == "set02",
                    "N38", "a marked object bound to an explicit town keeps it: the baker bound to set01 offers set01's bread from far outside the circle, the one bound to set02 does not offer it from inside set01's circle, and neither town is changed by where the object stands",
                    $"bound to set01, outside: {named}; bound to set02, inside set01's circle: {other}; towns '{townNamed}' / '{townOther}'");
            }

            // N39: a set nothing maps stays OPEN to a marked object with no town (the out-of-the-box rule), wherever it stands.
            {
                GiverHub hub = NewHub();
                var ur = new Rig(hub, sets: null);
                BoundGiverRules.Bind(ur.S.Disk.Store, "o.far", "Baker", "", "A sign anywhere", "sign", 67, 6007, 5000, 30, 5000, out _);
                BoundGiverRules.Bind(ur.S.Disk.Store, "o.near", "Baker", "", "A sign at the origin", "sign", 68, 6008, 110, 30, 100, out _);
                ur.S.MarkChanged();
                bool far = OffersAt(ur, A, "o.far", 5000, 5000, "n_bread"), near = OffersAt(ur, A, "o.near", 110, 100, "n_bread");
                MarkTable t = ur.Book.MarksFor(A);
                check(far && near && KindAt(t, "o.far") == GiverKind.Offer && KindAt(t, "o.near") == GiverKind.Offer,
                    "N39", "with the set mapped by nothing a marked object bound with no town offers it wherever it stands (the out-of-the-box rule is unchanged)",
                    $"far {far}, near {near}; marks {KindAt(t, "o.far")}/{KindAt(t, "o.near")}");
            }

            // N40: the marked object follows the areas live: open before a registration, narrowed to the circle by it, moved with the circle when it is replaced, open again when the areas are cleared.
            {
                GiverHub hub = NewHub();
                var lr = new Rig(hub, sets: null);
                BoundGiverRules.Bind(lr.S.Disk.Store, "l.a", "Baker", "", "A sign at (110, 100)", "sign", 69, 6009, 110, 30, 100, out _);
                BoundGiverRules.Bind(lr.S.Disk.Store, "l.b", "Baker", "", "A sign at (5000, 5000)", "sign", 70, 6010, 5000, 30, 5000, out _);
                lr.S.MarkChanged();
                bool openA = OffersAt(lr, A, "l.a", 110, 100, "n_bread"), openB = OffersAt(lr, A, "l.b", 5000, 5000, "n_bread");
                MarkTable m0 = lr.Book.MarksFor(A);
                hub.Areas.Register(AreaOwner, AreasJson(("set01", "Harbour", 100, 100, 50)), true);
                bool narrowA = OffersAt(lr, A, "l.a", 110, 100, "n_bread"), narrowB = OffersAt(lr, A, "l.b", 5000, 5000, "n_bread");
                lr.Clock.Advance(2);   // a table is never worked out twice within a second (EngineQuestBook.MarkMinGapSeconds)
                MarkTable m1 = lr.Book.MarksFor(A);
                hub.Areas.Register(AreaOwner, AreasJson(("set01", "Moved", 5000, 5000, 50)), true);
                bool movedA = OffersAt(lr, A, "l.a", 110, 100, "n_bread"), movedB = OffersAt(lr, A, "l.b", 5000, 5000, "n_bread");
                lr.Clock.Advance(2);   // a table is never worked out twice within a second (EngineQuestBook.MarkMinGapSeconds)
                MarkTable m2 = lr.Book.MarksFor(A);
                hub.Areas.Register(AreaOwner, "[]", true);
                bool clearA = OffersAt(lr, A, "l.a", 110, 100, "n_bread"), clearB = OffersAt(lr, A, "l.b", 5000, 5000, "n_bread");
                lr.Clock.Advance(2);   // a table is never worked out twice within a second (EngineQuestBook.MarkMinGapSeconds)
                MarkTable m3 = lr.Book.MarksFor(A);
                check(openA && openB && KindAt(m0, "l.a") == GiverKind.Offer && KindAt(m0, "l.b") == GiverKind.Offer
                      && narrowA && !narrowB && KindAt(m1, "l.a") == GiverKind.Offer && KindAt(m1, "l.b") == 0
                      && !movedA && movedB && KindAt(m2, "l.a") == 0 && KindAt(m2, "l.b") == GiverKind.Offer
                      && clearA && clearB && KindAt(m3, "l.a") == GiverKind.Offer && KindAt(m3, "l.b") == GiverKind.Offer,
                    "N40", "a marked object with no town follows the registered areas live: both offer while the set is open, only the one in the circle once it is registered, only the other once the circle is replaced by one around it, both again when the areas are cleared (the marks follow each change)",
                    $"open {openA}/{openB}; registered {narrowA}/{narrowB}; replaced {movedA}/{movedB}; cleared {clearA}/{clearB}; marks {KindAt(m0, "l.a")}{KindAt(m0, "l.b")} {KindAt(m1, "l.a")}{KindAt(m1, "l.b")} {KindAt(m2, "l.a")}{KindAt(m2, "l.b")} {KindAt(m3, "l.a")}{KindAt(m3, "l.b")}");
            }
        }

        static string Extract(string text, string from)
        {
            int at = text.IndexOf(from, StringComparison.Ordinal);
            if (at < 0) return "(absent)";
            int end = text.IndexOf(" | ", at, StringComparison.Ordinal);
            return (end < 0 ? text.Substring(at) : text.Substring(at, end - at)).Trim();
        }

        // The API's public shape, as Program.Contract() writes it: constants with values, then every public static method.
        static List<string> ContractOfBuild()
        {
            Type t = typeof(QuestingQuestAPI);
            var lines = new List<string> { "type " + t.FullName };
            foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.Static).OrderBy(f => f.Name, StringComparer.Ordinal))
                if (f.IsLiteral) lines.Add($"const {f.FieldType.FullName} {f.Name} = {f.GetRawConstantValue()}");
            foreach (MethodInfo m in t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly).OrderBy(m => m.Name, StringComparer.Ordinal).ThenBy(m => m.ToString(), StringComparer.Ordinal))
                lines.Add("method " + m.ToString());
            return lines;
        }
    }
}
