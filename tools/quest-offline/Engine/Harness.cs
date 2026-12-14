// Came from VALtimaOnline, tools/VALtima.Quests.Tests/Harness.cs.
// Changed: the checks' bookkeeping reports through EngineTests.cs and owns the store checks' scratch folder; the shipped starter
// set is read from fixtures/ as JSON; what only the community-quest cases used (RepoRoot, AllShipped, WorldIndex) is gone.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QuestMod.Quests.Engine;

namespace QuestMod.Offline.Engine
{
    // The checks' own bookkeeping, in the style of VALtima.Data.Tests: a check is a bool and a name, a failure prints its name, and the exit code is
    // the number of failures (0 = green). Nothing here stops at the first failure, so one run shows everything that is wrong.
    internal static class T
    {
        internal static int Passed;
        internal static int Failed;
        internal static readonly List<string> Failures = new List<string>();

        private static string _scratch;

        // A folder of this run's own under the temp folder, removed when the run ends.
        internal static string ScratchFolder()
        {
            if (_scratch == null)
            {
                _scratch = Path.Combine(Path.GetTempPath(), "quest-engine-tests-" + System.Diagnostics.Process.GetCurrentProcess().Id);
                Directory.CreateDirectory(_scratch);
            }
            return _scratch;
        }

        internal static void CleanUp()
        {
            try
            {
                if (_scratch != null) Directory.Delete(_scratch, true);
            }
            catch (Exception)
            {
            }
            _scratch = null;
        }

        internal static void Check(bool ok, string name)
        {
            if (ok) Passed++;
            else
            {
                Failed++;
                Failures.Add(name);
                Console.WriteLine("  FAIL: " + name);
            }
        }

        internal static void Eq<TValue>(TValue actual, TValue expected, string name)
        {
            bool ok = EqualityComparer<TValue>.Default.Equals(actual, expected);
            Check(ok, ok ? name : $"{name}: expected <{expected}> but got <{actual}>");
        }

        internal static void Section(string title) => Console.WriteLine("-- " + title);

        // The text contains each part, in any order. Reports the first missing one.
        internal static void Has(string text, string part, string name)
        {
            bool ok = text != null && text.Contains(part);
            Check(ok, ok ? name : $"{name}: <{part}> is not in <{Clip(text)}>");
        }

        internal static void HasNot(string text, string part, string name)
        {
            bool ok = text == null || !text.Contains(part);
            Check(ok, ok ? name : $"{name}: <{part}> is in <{Clip(text)}>");
        }

        private static string Clip(string s) => s == null ? "(null)" : s.Length <= 200 ? s : s.Substring(0, 200) + "...";
    }

    internal sealed class FakeClock : IClock
    {
        internal DateTime Now = new DateTime(2026, 10, 6, 12, 0, 0, DateTimeKind.Utc);

        public DateTime UtcNow => Now;

        internal void Advance(double seconds) => Now = Now.AddSeconds(seconds);
    }

    // A random source that hands out the numbers it was given, then repeats the last one: a test decides what the dice say.
    internal sealed class ScriptedRandom : IRandom
    {
        private readonly Queue<double> _values;
        private double _last;

        internal ScriptedRandom(params double[] values)
        {
            _values = new Queue<double>(values);
        }

        public double NextDouble()
        {
            if (_values.Count > 0) _last = _values.Dequeue();
            return _last;
        }

        public int Next(int maxExclusive)
        {
            if (maxExclusive <= 1) return 0;
            int n = (int)(NextDouble() * maxExclusive);
            return n >= maxExclusive ? maxExclusive - 1 : n;
        }
    }

    internal sealed class FakeFacts : IFacts
    {
        internal readonly HashSet<string> WorldKeys = new HashSet<string>();
        internal readonly Dictionary<string, int> Skills = new Dictionary<string, int>();
        internal readonly HashSet<string> PlayerKeys = new HashSet<string>();
        internal readonly Dictionary<string, int> Items = new Dictionary<string, int>();
        internal bool WorldKnown = true;
        internal bool ClientKnown = true;

        public bool? WorldKey(string key) => WorldKnown ? WorldKeys.Contains(key) : (bool?)null;
        public int? SkillLevel(string skill) => ClientKnown ? (Skills.TryGetValue(skill, out int n) ? n : 0) : (int?)null;
        public bool? PlayerKey(string key) => ClientKnown ? PlayerKeys.Contains(key) : (bool?)null;
        public int? ItemCount(string prefab) => ClientKnown ? (Items.TryGetValue(prefab, out int n) ? n : 0) : (int?)null;
        public string Season => null;
    }

    internal static class Fixtures
    {
        internal static readonly NpcInfo Herald = new NpcInfo { Id = "meadowstead.herald", Role = "Herald", Town = "meadowstead", Name = "Sigrid the Herald", X = 100, Y = 30, Z = 100 };
        internal static readonly NpcInfo Huntmaster = new NpcInfo { Id = "meadowstead.huntmaster", Role = "Huntmaster", Town = "meadowstead", Name = "Bjorn the Huntmaster", X = 140, Y = 30, Z = 100 };
        internal static readonly NpcInfo Tanner = new NpcInfo { Id = "meadowstead.tanner", Role = "Tanner", Town = "meadowstead", Name = "Tove the Tanner", X = 100, Y = 30, Z = 140 };
        internal static readonly NpcInfo OtherTanner = new NpcInfo { Id = "oakridge.tanner", Role = "Tanner", Town = "oakridge", Name = "Marit the Tanner", X = -500, Y = 30, Z = 100 };

        // THE STARTER SET: Meadowstead's three quests (the old config/quests/meadowstead/first-steps.yml, converted by tools/quest-convert).
        // The engine, document and journal checks use it as their fixture ("the shipped quests"). The path is from bin/.
        internal static List<QuestSource> Shipped() => new List<QuestSource>
        {
            new QuestSource("shipped/meadowstead/first-steps.json", File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "..", "Engine", "fixtures", "meadowstead", "first-steps.json"), System.Text.Encoding.UTF8), 0)
        };

        internal static SimpleGameIndex Index()
        {
            var index = new SimpleGameIndex();
            index.Prefabs["Boar"] = PrefabKind.Character;
            index.Prefabs["Neck"] = PrefabKind.Character;
            index.Prefabs["Greydwarf"] = PrefabKind.Character;
            index.Prefabs["DeerHide"] = PrefabKind.ItemDrop;
            index.Prefabs["Coins"] = PrefabKind.ItemDrop;
            index.Prefabs["LeatherScraps"] = PrefabKind.ItemDrop;
            index.Prefabs["Wood"] = PrefabKind.ItemDrop;
            index.Prefabs["RaspberryBush"] = PrefabKind.Pickable;
            index.Prefabs["piece_workbench"] = PrefabKind.Piece;
            foreach (string s in new[] { "Swords", "Clubs", "Bows", "Blacksmithing", "Mining" }) index.Skills.Add(s);
            return index;
        }

        internal static LoadResult Load(string json, IGameIndex index = null, string name = "test.json")
        {
            return QuestLoader.Load(new[] { new QuestSource(name, json) }, index ?? Index());
        }

        internal static LoadResult LoadShipped(IGameIndex index = null) => QuestLoader.Load(Shipped(), index ?? Index());
    }

    // A catalog, a store and an engine on a fake clock: the usual start of a rules check.
    internal sealed class World
    {
        internal readonly LoadResult Loaded;
        internal readonly Catalog Catalog;
        internal readonly QuestStore Store = new QuestStore { World = "TestWorld", WorldUid = 1 };
        internal readonly FakeClock Clock = new FakeClock();
        internal ScriptedRandom Dice = new ScriptedRandom(0.0);
        internal readonly QuestEngine Engine;
        internal readonly FakeFacts Facts = new FakeFacts();
        internal readonly EngineOptions Options = new EngineOptions();

        internal World(string json, IGameIndex index = null)
            : this(Fixtures.Load(json, index))
        {
        }

        internal World(LoadResult loaded)
        {
            Loaded = loaded;
            Catalog = loaded.Catalog;
            Engine = new QuestEngine(Catalog, Store, Clock, new DelegatingRandom(() => Dice), Options);
        }

        internal static World Shipped() => new World(Fixtures.LoadShipped());

        internal CharacterRecord Player(string key = "Steam_1:100", string name = "Tester") => Store.GetOrCreate(key, name, Clock.Now);

        internal bool Ok(Outcome o) => o.Ok;
    }

    // Lets a test swap the dice between calls without rebuilding the engine.
    internal sealed class DelegatingRandom : IRandom
    {
        private readonly Func<IRandom> _source;

        internal DelegatingRandom(Func<IRandom> source)
        {
            _source = source;
        }

        public double NextDouble() => _source().NextDouble();

        public int Next(int maxExclusive) => _source().Next(maxExclusive);
    }

    // A package writer and reader over a byte stream: a ZPackage's half of the protocol, without Valheim.
    internal sealed class BinaryPackage : IPackageWriter, IPackageReader
    {
        private readonly MemoryStream _stream = new MemoryStream();
        private readonly BinaryWriter _writer;
        private BinaryReader _reader;

        internal BinaryPackage()
        {
            _writer = new BinaryWriter(_stream);
        }

        public void Write(int value) => _writer.Write(value);
        public void Write(long value) => _writer.Write(value);
        public void Write(bool value) => _writer.Write(value);
        public void Write(float value) => _writer.Write(value);
        public void Write(string value) => _writer.Write(value ?? "");

        internal BinaryPackage Rewind()
        {
            _writer.Flush();
            _stream.Position = 0;
            _reader = new BinaryReader(_stream);
            return this;
        }

        internal int Length => (int)_stream.Length;

        public int ReadInt() => _reader.ReadInt32();
        public long ReadLong() => _reader.ReadInt64();
        public bool ReadBool() => _reader.ReadBoolean();
        public float ReadFloat() => _reader.ReadSingle();
        public string ReadString() => _reader.ReadString();
    }
}
