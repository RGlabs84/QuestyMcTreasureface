// Z: the treasure maps (milestone 5, owner's answer q04 "first-version"), with no game. The decisions are the real ones (SpotChooser, TreasureBook, TreasureRules,
// TreasureGrants over a real EngineQuestBook, TreasureFile, the channel's frames); the game's own facts are stood in for by a made-up island (ISpotTerrain) and a fake world
// (ITreasureWorld: where the players are, whether a chest could be made, whether a guardian lives).
//   Z1-Z7    the wire: the three requests and the server's frame as bytes, what the channel does with them, the request budget, protocol 2
//   Z8-Z20   the spot chooser: biome by level, dry, not steep, away from the start, buildings and places, spacing, edges, deterministic, gives up cleanly, the area draw
//   Z21-Z30  making and reading a map: whose it is, the caps, no spot, the party of one, a map revoked
//   Z31-Z40  the dig: too far, the wrong player's map, the rhythm, one dig per map, a chest that cannot be made, a spot a chest already holds
//   Z41-Z50  the chest: only the digger and their party, the guardians, once, a delivery that fails, loot by level, the loot as numbered grants
//   Z51-Z60  a creature's drop, the save (the text and the file), time, and the settings that switch it off
// What these cannot show (needs a game): WorldGenerator's answers, the ZDO authoring of a chest and its guardians, the client's use hook, the terrain hook and the
// chest's use hook, the pin, the rise, the real grant being applied by the pack. The plan for those is in the hand-over report (a smoke line and a client phase).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QuestMod.Offline.Engine;
using QuestMod.Quests;
using QuestMod.Quests.Engine;
using QuestMod.Quests.Server;
using QuestMod.Quests.Treasure;

namespace QuestMod.Offline
{
    internal static class TreasureTests
    {
        const string A = "p:Steam_1:100", B = "p:Steam_2:200", C = "p:Steam_3:300";

        // ---- the wire ----------------------------------------------------------------------------------------------------------------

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

        static byte[] Bytes(Action<IFrameWriter> f)
        {
            var w = new MemWire();
            f(w);
            return w.ToArray();
        }

        // ---- the island: a made-up world the chooser can be asked about ----------------------------------------------------------------------

        // Rings of biome out from the centre, flat dry ground, unless a test replaces the biome or the height.
        sealed class Island : ISpotTerrain
        {
            public Func<float, float, string> Biome = Rings;
            public Func<float, float, float> Height = (x, z) => 40f;
            public float Water = 30f;
            public long BiomeCalls, HeightCalls;

            public string BiomeAt(float x, float z) { BiomeCalls++; return Biome(x, z); }
            public float HeightAt(float x, float z) { HeightCalls++; return Height(x, z); }
            public float WaterLevel => Water;

            public static string Rings(float x, float z)
            {
                double r = Math.Sqrt((double)x * x + (double)z * z);
                if (r < 1500) return "Meadows";
                if (r < 3000) return "BlackForest";
                if (r < 4500) return "Swamp";
                if (r < 6000) return "Mountain";
                if (r < 7000) return "Plains";
                if (r < 8000) return "Mistlands";
                if (r < 9000) return "AshLands";
                if (r < 9600) return "DeepNorth";
                return "Ocean";
            }
        }

        static string BiomeOf(int level) => new[] { "Meadows", "BlackForest", "Swamp", "Mountain", "Plains", "Mistlands", "AshLands" }[level];

        static float Dist(SpotResult r, float x, float z) => (float)Math.Sqrt((r.X - x) * (r.X - x) + (r.Z - z) * (r.Z - z));

        // ---- the fake world for the book ---------------------------------------------------------------------------------------------------------

        sealed class FakeWorld : ITreasureWorld
        {
            public readonly Island Terrain = new Island();
            public readonly Dictionary<string, Position> Players = new Dictionary<string, Position>(StringComparer.Ordinal);
            public readonly SpotPointIndex Buildings = new SpotPointIndex();
            public readonly List<SpotCircle> Places = new List<SpotCircle>();
            public readonly SpotLimits Limits = new SpotLimits();
            public readonly List<ChestRecord> Raised = new List<ChestRecord>(), Removed = new List<ChestRecord>();
            public readonly HashSet<string> Alive = new HashSet<string>(StringComparer.Ordinal);
            public SpotPoint Start = new SpotPoint(0f, 0f);
            public bool ChestWorks = true, NoSpot;
            public int LastGuardians = -1, Searches;
            public int UnknownTier;
            public bool UnknownBoss = false;
            public Func<string, bool> Has = _ => true;

            public Position? PlayerAt(string key) => key != null && Players.TryGetValue(key, out Position p) ? p : (Position?)null;

            public SpotResult FindSpot(int level, ulong seed, IList<SpotPoint> inUse)
            {
                Searches++;
                if (NoSpot) return new SpotResult { Seed = seed, Tries = 1 };
                return SpotChooser.Choose(Terrain, level, seed, Start, Buildings, Places, inUse, Limits);
            }

            public bool RaiseChest(ChestRecord chest, int guardians)
            {
                if (!ChestWorks) return false;
                chest.Y = 40f;
                LastGuardians = guardians;
                Raised.Add(chest);
                return true;
            }

            public void RemoveChest(ChestRecord chest) => Removed.Add(chest);
            public bool GuardiansAlive(string chestId) => Alive.Contains(chestId);
            public bool ItemExists(string prefab) => Has(prefab);
            public int TierOfUnknown(string prefab, Position site, out bool boss) { boss = UnknownBoss; return UnknownTier; }
        }

        sealed class Rig
        {
            public readonly FakeWorld World = new FakeWorld();
            public readonly TreasureSettings Settings = new TreasureSettings();
            public double T = 10000;
            public readonly TreasureBook Book;

            public Rig(long worldSeed = 12345, ulong randomSeed = 42)
            {
                Book = new TreasureBook(World, () => T, new SeededRandom(randomSeed), Settings, worldSeed);
            }

            // A map for the player, read, and the player standing `away` metres from its spot (on the east side).
            public MapRecord Map(string player, int level, float away = 3f)
            {
                IssueResult r = Book.IssueMap(player, level);
                if (r.Map == null) return null;
                Book.Read(player, level);
                World.Players[player] = new Position(r.Map.X + away, 40f, r.Map.Z);
                return r.Map;
            }

            public BlowResult Blow(string player, MapRecord map, float hitDx = 1f) => Book.Blow(player, "Name-" + player, map.X + hitDx, map.Z);

            // Six blows a second apart by the player: the chest rises on the last. Returns the last result.
            public BlowResult Dig(string player, MapRecord map)
            {
                BlowResult last = null;
                for (int i = 0; i < Settings.DigBlows; i++)
                {
                    T += 1.0;
                    last = Blow(player, map);
                }
                return last;
            }
        }

        // ---- helpers for the checks ---------------------------------------------------------------------------------------------------------------

        static string Join(IEnumerable<string> parts) => string.Join(", ", parts);

        static bool AllAre<T>(IEnumerable<T> items, Func<T, bool> test, out int count)
        {
            count = 0;
            bool ok = true;
            foreach (T item in items) { count++; ok &= test(item); }
            return ok && count > 0;
        }

        static EngineQuestBook NewBook(FakeClock clock) =>
            new EngineQuestBook(Catalog.Empty, new QuestStore { World = "TestWorld", WorldUid = 1 }, clock, new SeededRandom(1));

        static string TempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "questmod-treasure-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            return dir;
        }

        // ---- the checks -----------------------------------------------------------------------------------------------------------------------------

        internal static void Run(Action<bool, string, string, string> check)
        {
            // ======================= Z1-Z7: the wire =======================

            // Z1: each request and the server's frame, written and read back as bytes (the same layout a ZPackage writes).
            {
                var read = TreasureFrames.ReadRequest(Skip(Bytes(w => TreasureFrames.WriteRequest(w, new TreasureRequest { Op = TreasureOp.Read, Level = 4 }))));
                var blow = TreasureFrames.ReadRequest(Skip(Bytes(w => TreasureFrames.WriteRequest(w, new TreasureRequest { Op = TreasureOp.Blow, X = 12.5f, Z = -80.25f }))));
                var open = TreasureFrames.ReadRequest(Skip(Bytes(w => TreasureFrames.WriteRequest(w, new TreasureRequest { Op = TreasureOp.Open, ChestId = "abc123" }))));
                byte[] noteBytes = Bytes(w => TreasureFrames.WriteNote(w, new TreasureNote { Show = TreasureShow.Spot, Level = 3, X = 100.5f, Z = -7f, Key = "qst_tr_read_shown", A1 = "qst_tr_map_3", A2 = "x" }));
                var note = TreasureFrames.ReadNote(Skip(noteBytes));
                check(read.Op == TreasureOp.Read && read.Level == 4 && blow.Op == TreasureOp.Blow && blow.X == 12.5f && blow.Z == -80.25f && open.Op == TreasureOp.Open && open.ChestId == "abc123"
                      && note.Show == TreasureShow.Spot && note.Level == 3 && note.X == 100.5f && note.Z == -7f && note.Key == "qst_tr_read_shown" && note.A1 == "qst_tr_map_3" && note.A2 == "x",
                    "Z1", "the three requests and the server's frame survive as bytes", "read, blow, open and one note read back as written");
            }

            // Z2: a treasure request reaches the book's own handler as a decoded pointer, with the player the CONNECTION named; it is not answered with the documents; the first byte is protocol 2.
            {
                var clock = new FakeClock();
                var book = NewBook(clock);
                double t = 0;
                var srv = new QuestChannelServer(() => t);
                byte[] bytes = Bytes(w => TreasureFrames.WriteRequest(w, new TreasureRequest { Op = TreasureOp.Blow, X = 5f, Z = 6f }));
                RequestResult r = srv.Handle(book, A, new MemWire(bytes), bytes.Length);
                check(bytes[0] == QuestRules.Protocol && QuestRules.Protocol == 2 && bytes[1] == (byte)QuestRequest.Treasure && QuestRequest.Treasure == (QuestRequest)20
                      && r.Status == RequestStatus.Handled && r.Treasure != null && r.Treasure.Op == TreasureOp.Blow && r.Treasure.X == 5f && r.Frames.Count == 0,
                    "Z2", "a treasure request is read as a pointer on protocol 2 and gets no documents back (the book answers it with its own frame)",
                    $"protocol byte {bytes[0]}, kind byte {bytes[1]}, status {r.Status}, {r.Frames.Count} frames");
            }

            // Z3: the request budget counts the new requests: 60 in ten seconds, the 61st is dropped, and another player is still served.
            {
                var book = NewBook(new FakeClock());
                double t = 0;
                var srv = new QuestChannelServer(() => t);
                byte[] bytes = Bytes(w => TreasureFrames.WriteRequest(w, new TreasureRequest { Op = TreasureOp.Read, Level = 0 }));
                int handled = 0, over = 0;
                for (int i = 0; i < 70; i++)
                {
                    RequestResult r = srv.Handle(book, A, new MemWire(bytes), bytes.Length);
                    if (r.Status == RequestStatus.Handled) handled++; else if (r.Status == RequestStatus.OverBudget) over++;
                }
                RequestResult other = srv.Handle(book, B, new MemWire(bytes), bytes.Length);
                t = 10.5;
                RequestResult later = srv.Handle(book, A, new MemWire(bytes), bytes.Length);
                check(handled == 60 && over == 10 && other.Status == RequestStatus.Handled && later.Status == RequestStatus.Handled,
                    "Z3", "treasure requests are counted by the request budget like every other request", $"{handled} handled and {over} dropped of 70; another player served; served again after ten seconds");
            }

            // Z4: a request that is not honest is dropped without a throw: a level outside 0 to 6, a blow at NaN, a chest id too long, an unknown operation, a frame far too large.
            {
                var book = NewBook(new FakeClock());
                var srv = new QuestChannelServer(() => 0.0);
                var cases = new List<byte[]>
                {
                    Bytes(w => { w.WriteByte(QuestRules.Protocol); w.WriteByte((byte)QuestRequest.Treasure); w.WriteByte((byte)TreasureOp.Read); w.Write(9); }),
                    Bytes(w => { w.WriteByte(QuestRules.Protocol); w.WriteByte((byte)QuestRequest.Treasure); w.WriteByte((byte)TreasureOp.Blow); w.Write(float.NaN); w.Write(1f); }),
                    Bytes(w => { w.WriteByte(QuestRules.Protocol); w.WriteByte((byte)QuestRequest.Treasure); w.WriteByte((byte)TreasureOp.Open); w.Write(new string('c', 65)); }),
                    Bytes(w => { w.WriteByte(QuestRules.Protocol); w.WriteByte((byte)QuestRequest.Treasure); w.WriteByte(77); }),
                    Bytes(w => { w.WriteByte(QuestRules.Protocol); w.WriteByte((byte)QuestRequest.Treasure); w.WriteByte((byte)TreasureOp.Open); w.Write(new string('c', 400)); }),
                    Bytes(w => { w.WriteByte(QuestRules.Protocol); w.WriteByte((byte)QuestRequest.Treasure); }),
                };
                int dropped = 0;
                string seen = "";
                foreach (byte[] b in cases)
                {
                    RequestResult r = srv.Handle(book, A, new MemWire(b), b.Length);
                    if (r.Status != RequestStatus.Handled && r.Treasure == null) dropped++;
                    seen += r.Status + " ";
                }
                check(dropped == cases.Count, "Z4", "a level outside 0 to 6, a blow at NaN, an id too long, an unknown operation, an oversized and a cut-short frame are all dropped", $"{dropped} of {cases.Count}: {seen.Trim()}");
            }

            // Z5: protocol 1 is still refused before anything else is read.
            {
                var srv = new QuestChannelServer(() => 0.0);
                byte[] b = { 1, (byte)QuestRequest.Treasure, (byte)TreasureOp.Read, 0, 0, 0, 0 };
                RequestResult r = srv.Handle(NewBook(new FakeClock()), A, new MemWire(b), b.Length);
                check(r.Status == RequestStatus.WrongProtocol && r.Treasure == null, "Z5", "a frame of protocol 1 is dropped before the treasure body is read", r.Status.ToString());
            }

            // Z6: the client's half reads a treasure frame (and ignores nothing else); a frame of another protocol is dropped.
            {
                var client = new QuestChannelClient();
                byte[] b = Bytes(w => TreasureFrames.WriteNote(w, new TreasureNote { Show = TreasureShow.Spent, Level = 2, Key = "qst_tr_chest_up" }));
                ClientResult r = client.Handle(NoPack.Instance, new MemWire(b));
                byte[] old = (byte[])b.Clone();
                old[0] = 1;
                ClientResult wrong = client.Handle(NoPack.Instance, new MemWire(old));
                check(r.Status == ServerFrameStatus.Treasure && r.Treasure != null && r.Treasure.Show == TreasureShow.Spent && r.Treasure.Level == 2 && r.Treasure.Key == "qst_tr_chest_up"
                      && wrong.Status == ServerFrameStatus.WrongProtocol,
                    "Z6", "the client's half reads the server's treasure frame, and drops one of another protocol", $"{r.Status}; {wrong.Status}");
            }

            // Z7: the frames carry no sender, no spot of a map and no item: the request holds a level, a point or an id, and the server's frame is text tokens.
            {
                byte[] read = Bytes(w => TreasureFrames.WriteRequest(w, new TreasureRequest { Op = TreasureOp.Read, Level = 3, ChestId = "ignored", X = 9, Z = 9 }));
                byte[] blow = Bytes(w => TreasureFrames.WriteRequest(w, new TreasureRequest { Op = TreasureOp.Blow, Level = 3, ChestId = "ignored", X = 9, Z = 9 }));
                byte[] open = Bytes(w => TreasureFrames.WriteRequest(w, new TreasureRequest { Op = TreasureOp.Open, Level = 3, ChestId = "xy", X = 9, Z = 9 }));
                // 2 header bytes + the operation byte, then exactly the fields of the operation: a level (4), two floats (8), a string (1 length + 2)
                check(read.Length == 3 + 4 && blow.Length == 3 + 8 && open.Length == 3 + 3, "Z7", "a request holds only the fields of its operation: no player, no item, no spot",
                    $"read {read.Length} bytes, blow {blow.Length}, open {open.Length}");
            }

            // ======================= Z8-Z20: the spot chooser =======================

            // Z8: a spot for every level, in that level's biome, by the terrain's own answer at the point and at the four points round it.
            {
                var terrain = new Island();
                var results = new List<string>();
                bool all = true;
                for (int level = 0; level <= 6; level++)
                {
                    SpotResult r = SpotChooser.Choose(terrain, level, SeededRandom.Seed(7, 1, level), new SpotPoint(0, 0), null, null, null, new SpotLimits());
                    bool fits = r.Found && TreasureRules.BiomeFitsLevel(terrain.BiomeAt(r.X, r.Z), level) && TreasureRules.BiomeFitsLevel(terrain.BiomeAt(r.X + 8, r.Z), level)
                                && TreasureRules.BiomeFitsLevel(terrain.BiomeAt(r.X, r.Z - 8), level);
                    all &= fits;
                    results.Add($"L{level} {terrain.BiomeAt(r.X, r.Z)}");
                }
                check(all, "Z8", "a map of each of the seven levels gets a spot in its own biome (Meadows, Black Forest, Swamp, Mountain, Plains, Mistlands, Ashlands or Deep North)", Join(results));
            }

            // Z9: level 6 may name Ashlands or the Deep North, and no other level may; the tier table is the old one.
            {
                bool six = TreasureRules.BiomeFitsLevel("AshLands", 6) && TreasureRules.BiomeFitsLevel("DeepNorth", 6) && !TreasureRules.BiomeFitsLevel("Mistlands", 6) && !TreasureRules.BiomeFitsLevel("Ocean", 6);
                bool none = true;
                for (int l = 0; l <= 5; l++) none &= !TreasureRules.BiomeFitsLevel("AshLands", l) && !TreasureRules.BiomeFitsLevel("Ocean", l) && !TreasureRules.BiomeFitsLevel("", l);
                check(six && none && TreasureRules.TierOfBiome("Meadows") == 1 && TreasureRules.TierOfBiome("BlackForest") == 2 && TreasureRules.TierOfBiome("Swamp") == 3
                      && TreasureRules.TierOfBiome("Mountain") == 4 && TreasureRules.TierOfBiome("Plains") == 5 && TreasureRules.TierOfBiome("Mistlands") == 6 && TreasureRules.TierOfBiome("Nowhere") == 0,
                    "Z9", "Ashlands and the Deep North are both level 6's; the ocean and an unknown name are no level's", "tiers 1 to 7 as before");
            }

            // Z10: deterministic: the same arguments give the same spot, a different seed or serial or world seed gives another, and SplitMix64 is pinned to its published first output.
            {
                var terrain = new Island();
                SpotResult a = SpotChooser.Choose(terrain, 2, 99, new SpotPoint(0, 0), null, null, null, new SpotLimits());
                SpotResult b = SpotChooser.Choose(terrain, 2, 99, new SpotPoint(0, 0), null, null, null, new SpotLimits());
                SpotResult c = SpotChooser.Choose(terrain, 2, 100, new SpotPoint(0, 0), null, null, null, new SpotLimits());
                bool same = a.Found && a.X == b.X && a.Z == b.Z && a.Tries == b.Tries;
                bool differs = c.Found && (c.X != a.X || c.Z != a.Z);
                ulong s1 = SeededRandom.Seed(1, 1, 1), s2 = SeededRandom.Seed(2, 1, 1), s3 = SeededRandom.Seed(1, 2, 1), s4 = SeededRandom.Seed(1, 1, 2);
                bool seeds = new HashSet<ulong> { s1, s2, s3, s4 }.Count == 4 && SeededRandom.Seed(1, 1, 1) == s1;
                ulong first = new SeededRandom(0).NextUInt64();
                check(same && differs && seeds && first == 0xE220A8397B1DCDAFUL, "Z10", "the spot is deterministic from the seed (world seed, serial, level); the generator is SplitMix64",
                    $"same {same}, other seed differs {differs}, four seeds distinct {seeds}, first output of seed 0 {first:X}");
            }

            // Z11: never in water: only a thin band of land stands above the sea, and every spot is dry by the margin on all four sides.
            {
                var terrain = new Island { Height = (x, z) => (x > 100 && x < 400) ? 40f : 29f };
                int found = 0, wet = 0;
                for (int i = 0; i < 60; i++)
                {
                    SpotResult r = SpotChooser.Choose(terrain, 0, SeededRandom.Seed(5, i, 0), new SpotPoint(-9000, 0), null, null, null, new SpotLimits { Tries = 3000 });
                    if (!r.Found) continue;
                    found++;
                    if (terrain.HeightAt(r.X, r.Z) < 31f || terrain.HeightAt(r.X + 3, r.Z) < 31f || terrain.HeightAt(r.X - 3, r.Z) < 31f) wet++;
                }
                var sunk = new Island { Height = (x, z) => 20f };
                SpotResult none = SpotChooser.Choose(sunk, 0, 1, new SpotPoint(0, 0), null, null, null, new SpotLimits());
                check(found > 20 && wet == 0 && !none.Found && none.Rejected[(int)SpotReject.Dry] > 0, "Z11", "a spot is on dry ground (1 m above the sea on the point and the ring round it); a drowned world gives none",
                    $"{found} of 60 searches found a spot, {wet} wet; a world 10 m under the sea: found {none.Found}, {none.Rejected[(int)SpotReject.Dry]} turned away as wet");
            }

            // Z12: never steep: the west is a 45 degree slope, the east flat; every spot is east, and an all-steep world gives none.
            {
                var terrain = new Island { Height = (x, z) => x < 0 ? 40f + (-x) : 40f };
                int found = 0, west = 0;
                for (int i = 0; i < 60; i++)
                {
                    SpotResult r = SpotChooser.Choose(terrain, 0, SeededRandom.Seed(6, i, 0), new SpotPoint(9000, 9000), null, null, null, new SpotLimits());
                    if (!r.Found) continue;
                    found++;
                    if (r.X < -3f) west++;
                }
                var cliff = new Island { Height = (x, z) => 40f + 1.0f * x };   // 45 degrees everywhere
                SpotResult none = SpotChooser.Choose(cliff, 0, 2, new SpotPoint(0, 0), null, null, null, new SpotLimits());
                var gentle = new Island { Height = (x, z) => 40f + 0.3f * x };  // 16.7 degrees: allowed
                SpotResult ok = SpotChooser.Choose(gentle, 0, 3, new SpotPoint(0, 0), null, null, null, new SpotLimits());
                check(found == 60 && west == 0 && !none.Found && none.Rejected[(int)SpotReject.Steep] > 0 && ok.Found,
                    "Z12", "a spot is not on a steep slope (over 25 degrees): a 45 degree face gives none, a 17 degree slope is fine",
                    $"{found} of 60 found, {west} on the west slope; a 45 degree world: found {none.Found}; 17 degrees: found {ok.Found}");
            }

            // Z13: away from the world's start: every spot is at least the clearance from it, and a clearance that covers all the Meadows gives none.
            {
                var terrain = new Island();
                int n = 0, near = 0;
                for (int i = 0; i < 200; i++)
                {
                    SpotResult r = SpotChooser.Choose(terrain, 0, SeededRandom.Seed(8, i, 0), new SpotPoint(100, -50), null, null, null, new SpotLimits());
                    if (!r.Found) continue;
                    n++;
                    if (Dist(r, 100, -50) < 250f) near++;
                }
                SpotResult cover = SpotChooser.Choose(terrain, 0, 1, new SpotPoint(0, 0), null, null, null, new SpotLimits { StartClear = 5000f });
                check(n == 200 && near == 0 && !cover.Found && cover.Rejected[(int)SpotReject.Start] > 0, "Z13", "a spot is at least 250 m from the world's start", $"{n} of 200 found, {near} nearer than 250 m; a 5 km clearance: found {cover.Found}");
            }

            // Z14: away from the players' buildings: pieces cover the western half of the Meadows; no spot is within the clearance of any; pieces everywhere give none.
            {
                var terrain = new Island();
                var pieces = new SpotPointIndex();
                var list = new List<SpotPoint>();
                for (float x = -1500; x <= 0; x += 100)
                    for (float z = -1500; z <= 1500; z += 100) { pieces.Add(x, z); list.Add(new SpotPoint(x, z)); }
                int n = 0, bad = 0;
                for (int i = 0; i < 100; i++)
                {
                    SpotResult r = SpotChooser.Choose(terrain, 0, SeededRandom.Seed(9, i, 0), new SpotPoint(9000, 9000), pieces, null, null, new SpotLimits { BuildingClear = 150f });
                    if (!r.Found) continue;
                    n++;
                    foreach (SpotPoint p in list) if (p.FlatDistanceTo(r.X, r.Z) < 150f) { bad++; break; }
                }
                var everywhere = new SpotPointIndex();
                for (float x = -1600; x <= 1600; x += 100)
                    for (float z = -1600; z <= 1600; z += 100) everywhere.Add(x, z);
                SpotResult none = SpotChooser.Choose(terrain, 0, 4, new SpotPoint(9000, 9000), everywhere, null, null, new SpotLimits { BuildingClear = 150f });
                SpotResult small = SpotChooser.Choose(terrain, 0, 4, new SpotPoint(9000, 9000), everywhere, null, null, new SpotLimits { BuildingClear = 20f });
                check(n == 100 && bad == 0 && !none.Found && none.Rejected[(int)SpotReject.Buildings] > 0 && small.Found,
                    "Z14", "a spot is at least 150 m from every piece a player placed; a world built over everywhere gives none, and a 20 m clearance finds room",
                    $"{n} of 100 found, {bad} within 150 m of a piece; built over: found {none.Found}; 20 m clearance: found {small.Found}");
            }

            // Z15: away from the world's own places: a ring-shaped place of radius 1400 covers most of the Meadows; spots lie outside its radius plus 20 m.
            {
                var terrain = new Island();
                var places = new List<SpotCircle> { new SpotCircle(0, 0, 1400f), new SpotCircle(1480, 0, 30f) };
                int n = 0, inside = 0;
                for (int i = 0; i < 80; i++)
                {
                    SpotResult r = SpotChooser.Choose(terrain, 0, SeededRandom.Seed(10, i, 0), new SpotPoint(9000, 9000), null, places, null, new SpotLimits { Tries = 4000 });
                    if (!r.Found) continue;
                    n++;
                    if (Dist(r, 0, 0) < 1420f || Dist(r, 1480, 0) < 50f) inside++;
                }
                check(n > 20 && inside == 0, "Z15", "a spot is outside every place's radius plus 20 m (crypts, camps, the start's own temple)", $"{n} of 80 found, {inside} inside a place");
            }

            // Z16: away from the spots already in use: no spot is within 60 m of a spot of an undug map; a map on every point of a fine lattice leaves none.
            {
                var terrain = new Island();
                var used = new List<SpotPoint> { new SpotPoint(0, 700), new SpotPoint(300, -900) };
                int n = 0, close = 0;
                for (int i = 0; i < 100; i++)
                {
                    SpotResult r = SpotChooser.Choose(terrain, 0, SeededRandom.Seed(11, i, 0), new SpotPoint(9000, 9000), null, null, used, new SpotLimits());
                    if (!r.Found) continue;
                    n++;
                    foreach (SpotPoint p in used) if (p.FlatDistanceTo(r.X, r.Z) < 60f) close++;
                }
                var lattice = new List<SpotPoint>();
                for (float x = -1600; x <= 1600; x += 40) for (float z = -1600; z <= 1600; z += 40) lattice.Add(new SpotPoint(x, z));
                SpotResult none = SpotChooser.Choose(terrain, 0, 5, new SpotPoint(9000, 9000), null, null, lattice, new SpotLimits());
                check(n == 100 && close == 0 && !none.Found && none.Rejected[(int)SpotReject.Spacing] > 0, "Z16", "a spot is at least 60 m from every undug map's spot", $"{n} of 100 found, {close} too close; a lattice of spots: found {none.Found}");
            }

            // Z17: not at a biome's edge: the Meadows are a strip 30 m wide (x from 1000 to 1030) in an ocean; every spot is at least 8 m inside it.
            {
                var terrain = new Island { Biome = (x, z) => x >= 1000f && x < 1030f ? "Meadows" : "Ocean" };
                int n = 0, edge = 0;
                float least = 9999f, most = -9999f;
                for (int i = 0; i < 200; i++)
                {
                    SpotResult r = SpotChooser.Choose(terrain, 0, SeededRandom.Seed(12, i, 0), new SpotPoint(-9000, 0), null, null, null, new SpotLimits { Tries = 20000 });
                    if (!r.Found) continue;
                    n++;
                    least = Math.Min(least, r.X);
                    most = Math.Max(most, r.X);
                    if (r.X < 1008f || r.X >= 1022f) edge++;
                }
                check(n >= 190 && edge == 0, "Z17", "a spot is not at a biome's edge: in a strip of Meadows 30 m wide every spot is at least 8 m inside it", $"{n} of 200 found, {edge} within 8 m of the border; x from {least:0.0} to {most:0.0}");
            }

            // Z18: it gives up cleanly: no biome for the level means no spot after exactly the tries asked, with the count of why, and no exception; the hard cap holds.
            {
                var terrain = new Island { Biome = (x, z) => "Ocean" };
                SpotResult r = SpotChooser.Choose(terrain, 3, 1, new SpotPoint(20000, 20000), null, null, null, new SpotLimits { Tries = 40 });
                string line = r.Describe(3);
                int sum = r.Rejected.Sum();
                var counting = new Island { Biome = (x, z) => "Ocean" };
                SpotResult capped = SpotChooser.Choose(counting, 3, 1, new SpotPoint(0, 0), null, null, null, new SpotLimits { Tries = 5000000 });
                SpotResult one = SpotChooser.Choose(terrain, 3, 1, new SpotPoint(0, 0), null, null, null, new SpotLimits { Tries = 0 });
                check(!r.Found && r.Tries == 40 && sum == 40 && r.Rejected[(int)SpotReject.Biome] == 40 && line.StartsWith("no spot for a level 3 map in 40 tries (rejected: start 0, biome 40") && capped.Tries == SpotLimits.HardMaxTries && one.Tries == 1,
                    "Z18", "with no biome for the level it gives up after exactly the tries asked, says why in one line, and never runs past the hard cap of 20,000", line + $"; capped at {capped.Tries}; zero tries made {one.Tries}");
            }

            // Z19: the draw is over the disc's area: at one try a spot's radius is not crowded to the centre (a quarter of the draws are inside half the radius).
            {
                var terrain = new Island { Biome = (x, z) => "Meadows" };
                int inner = 0, total = 0;
                for (int i = 0; i < 4000; i++)
                {
                    SpotResult r = SpotChooser.Choose(terrain, 0, SeededRandom.Seed(13, i, 0), new SpotPoint(20000, 20000), null, null, null, new SpotLimits { Tries = 1, BiomeMargin = 0f });
                    if (!r.Found) continue;
                    total++;
                    if (Math.Sqrt((double)r.X * r.X + (double)r.Z * r.Z) < 5000.0) inner++;
                }
                double share = total == 0 ? 0 : (double)inner / total;
                check(total == 4000 && share > 0.22 && share < 0.28, "Z19", "points are drawn over the disc's area, not its radius: a quarter land inside half the radius", $"{inner} of {total} ({share:P1})");
            }

            // Z20: the order of the rules: a point that fails two reports the first (the start before the biome, the biome before the ground).
            {
                var terrain = new Island { Biome = (x, z) => "Ocean", Height = (x, z) => 0f };
                SpotResult r = SpotChooser.Choose(terrain, 0, 1, new SpotPoint(0, 0), null, null, null, new SpotLimits { Tries = 50, StartClear = 20000f });
                SpotResult q = SpotChooser.Choose(terrain, 0, 1, new SpotPoint(20000, 20000), null, null, null, new SpotLimits { Tries = 50 });
                check(r.Rejected[(int)SpotReject.Start] == 50 && q.Rejected[(int)SpotReject.Biome] == 50 && q.Rejected[(int)SpotReject.Dry] == 0,
                    "Z20", "the rules apply in the design note's order and the first to fail is the one counted", $"start first: {r.Rejected[(int)SpotReject.Start]}; then biome: {q.Rejected[(int)SpotReject.Biome]}, dry 0");
            }

            // ======================= Z21-Z30: making and reading a map =======================

            // Z21: a map is made for a holder from the world's spot, recorded, with a deterministic id; the serial counts up.
            {
                var rig = new Rig();
                IssueResult r1 = rig.Book.IssueMap(A, 2);
                IssueResult r2 = rig.Book.IssueMap(A, 2);
                var rig2 = new Rig();
                IssueResult again = rig2.Book.IssueMap(A, 2);
                bool inBiome = r1.Map != null && TreasureRules.BiomeFitsLevel(rig.World.Terrain.BiomeAt(r1.Map.X, r1.Map.Z), 2);
                check(r1.Status == IssueStatus.Ok && inBiome && r1.Map.Holder == A && r1.Map.Level == 2 && r1.Map.Serial == 1 && r2.Map.Serial == 2 && r1.Map.Id != r2.Map.Id && rig.Book.MapCount == 2
                      && again.Map.Id == r1.Map.Id && again.Map.X == r1.Map.X && again.Map.Z == r1.Map.Z,
                    "Z21", "a map is recorded with the holder, its level and a spot in its biome; the same world makes the same first map", $"ids {r1.Map?.Id} and {r2.Map?.Id}; the same world again {again.Map?.Id}");
            }

            // Z22: two maps in one world never name the same place (spots in use are kept 60 m apart).
            {
                var rig = new Rig();
                var maps = new List<MapRecord>();
                for (int i = 0; i < 15; i++) { IssueResult r = rig.Book.IssueMap(i % 2 == 0 ? A : B, 0, admin: true); if (r.Map != null) maps.Add(r.Map); }
                bool apart = true;
                for (int i = 0; i < maps.Count; i++)
                    for (int j = i + 1; j < maps.Count; j++)
                        if (Math.Sqrt(Math.Pow(maps[i].X - maps[j].X, 2) + Math.Pow(maps[i].Z - maps[j].Z, 2)) < 60.0) apart = false;
                check(maps.Count == 15 && apart, "Z22", "fifteen maps of one level name fifteen different places, none within 60 m of another", $"{maps.Count} maps, apart {apart}");
            }

            // Z23: no spot, no map: nothing is recorded and the answer says so; the serial moves on so the next try draws other points.
            {
                var rig = new Rig();
                rig.World.NoSpot = true;
                IssueResult r = rig.Book.IssueMap(A, 3);
                int serial = rig.Book.Serial;
                rig.World.NoSpot = false;
                IssueResult next = rig.Book.IssueMap(A, 3);
                check(r.Status == IssueStatus.NoSpot && r.Map == null && serial == 1 && rig.Book.MapCount == 1 && next.Status == IssueStatus.Ok && next.Map.Serial == 2 && r.Level == 3,
                    "Z23", "when no spot is found no map is made, and the next search draws different points", $"first {r.Status}, then {next.Status}, {rig.Book.MapCount} record");
            }

            // Z24: the caps: 20 undug maps for one player, 10 in ten minutes; an admin's map ignores both; another player is not held back.
            {
                var rig = new Rig();
                int made = 0;
                IssueStatus last = IssueStatus.Ok;
                for (int i = 0; i < 12; i++) { IssueResult r = rig.Book.IssueMap(A, 0); last = r.Status; if (r.Map != null) made++; }
                IssueResult other = rig.Book.IssueMap(B, 0);
                rig.T += 601;
                IssueResult after = rig.Book.IssueMap(A, 0);
                IssueResult admin = rig.Book.IssueMap(A, 0, admin: true);
                var rig2 = new Rig();
                int made2 = 0;
                IssueStatus last2 = IssueStatus.Ok;
                for (int i = 0; i < 25; i++) { rig2.T += 61; IssueResult r = rig2.Book.IssueMap(A, 0); last2 = r.Status; if (r.Map != null) made2++; }
                check(made == 10 && last == IssueStatus.Capped && other.Status == IssueStatus.Ok && after.Status == IssueStatus.Ok && admin.Status == IssueStatus.Ok && made2 == 20 && last2 == IssueStatus.Capped,
                    "Z24", "at most 10 maps in ten minutes and 20 undug ones for a player; an admin's map and another player are not held back", $"{made} then {last}; {made2} spread over time then {last2}");
            }

            // Z25: reading a map finds the player's own map of that level, with its spot; another player's map is never found.
            {
                var rig = new Rig();
                MapRecord a = rig.Book.IssueMap(A, 1).Map;
                ReadResult byOwner = rig.Book.Read(A, 1);
                ReadResult byOther = rig.Book.Read(B, 1);
                ReadResult wrongLevel = rig.Book.Read(A, 2);
                ReadResult none = rig.Book.Read(null, 1);
                ReadResult badLevel = rig.Book.Read(A, 99);
                check(byOwner.Ok && byOwner.Map == a && a.Read && !byOther.Ok && byOther.Key == TreasureRules.KeyBlank && !wrongLevel.Ok && wrongLevel.Key == TreasureRules.KeyBlank && !none.Ok && !badLevel.Ok,
                    "Z25", "a map is read by the player it was given to and by nobody else, and only at its own level", $"owner {byOwner.Ok}, other {byOther.Key}, wrong level {wrongLevel.Key}");
            }

            // Z26: the first map read stays the one in use; with two, the older is read first; a map already dug says so.
            {
                var rig = new Rig();
                MapRecord first = rig.Book.IssueMap(A, 0).Map;
                MapRecord second = rig.Book.IssueMap(A, 0).Map;
                ReadResult r1 = rig.Book.Read(A, 0);
                ReadResult r2 = rig.Book.Read(A, 0);
                first.Dug = true;
                ReadResult r3 = rig.Book.Read(A, 0);
                second.Dug = true;
                ReadResult r4 = rig.Book.Read(A, 0);
                check(r1.Map == first && r2.Map == first && r3.Map == second && !r4.Ok && r4.Key == TreasureRules.KeyFound,
                    "Z26", "the oldest map is read first and stays the one in use; a level whose maps are all dug says the treasure was found", $"{r1.Map?.Serial}, {r2.Map?.Serial}, {r3.Map?.Serial}, then {r4.Key}");
            }

            // Z27: a map that was made and could not be given is taken back; one that was read or dug is not.
            {
                var rig = new Rig();
                MapRecord m = rig.Book.IssueMap(A, 0).Map;
                MapRecord read = rig.Book.IssueMap(A, 0).Map;
                rig.Book.Read(A, 0);   // reads the older one: m
                bool revokedRead = rig.Book.Revoke(m.Id);
                bool revoked = rig.Book.Revoke(read.Id);
                check(!revokedRead && revoked && rig.Book.FindMap(read.Id) == null && rig.Book.FindMap(m.Id) != null && !rig.Book.Revoke("nope"), "Z27", "an unread undug map can be taken back; a read one stays", $"{rig.Book.MapCount} record left");
            }

            // Z28: the party hook defaults to the player alone, and a map's holder is never anybody the connection did not name (a missing holder makes no map).
            {
                var rig = new Rig();
                IssueResult none = rig.Book.IssueMap("", 0);
                IssueResult nul = rig.Book.IssueMap(null, 0);
                check(none.Status == IssueStatus.NoHolder && nul.Status == IssueStatus.NoHolder && rig.Book.PartyOf == null && rig.Book.MapCount == 0, "Z28", "no player key, no map; and the party hook is empty until something sets it (the player alone)", $"{none.Status}, {nul.Status}");
            }

            // ======================= Z31-Z40: the dig =======================

            // Z31: a blow too far from the spot is refused and counts for nothing: by the SERVER's position of the player, whatever point the report names.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 0);
                rig.World.Players[A] = new Position(m.X + 60f, 40f, m.Z);                        // the server places the player 60 m away
                rig.T += 1;
                BlowResult far = rig.Book.Blow(A, "Alice", m.X, m.Z);                             // the report claims a blow right on the spot
                rig.World.Players[A] = new Position(m.X + 3f, 40f, m.Z);
                rig.T += 1;
                BlowResult wild = rig.Book.Blow(A, "Alice", m.X + 40f, m.Z);                      // the player is near, the blow is said to be 40 m away
                rig.T += 1;
                BlowResult fine = rig.Book.Blow(A, "Alice", m.X + 1f, m.Z);
                check(far.Status == BlowStatus.Refused && far.Key == TreasureRules.KeyTooFar && wild.Status == BlowStatus.Refused && wild.Key == TreasureRules.KeyTooFar && fine.Status == BlowStatus.Begun && fine.Count == 1,
                    "Z31", "a blow too far from the spot is refused by the server's own position of the player, whatever the report says, and a blow at the spot counts", $"far {far.Status}/{far.Key}, wild {wild.Key}, fine {fine.Status} {fine.Count}");
            }

            // Z32: the wrong player's map is refused: B has no map and cannot dig A's; A's own dig is not disturbed by B's blows.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 0);
                rig.World.Players[B] = new Position(m.X + 3f, 40f, m.Z);   // B stands at A's spot
                rig.T += 1;
                BlowResult b = rig.Book.Blow(B, "Bob", m.X, m.Z);
                ReadResult readByB = rig.Book.Read(B, 0);
                rig.T += 1;
                BlowResult b2 = rig.Book.Blow(B, "Bob", m.X, m.Z);
                rig.T += 1;
                BlowResult a = rig.Book.Blow(A, "Alice", m.X, m.Z);
                check(b.Status == BlowStatus.Refused && b.Key == TreasureRules.KeyNoActive && !readByB.Ok && b2.Status == BlowStatus.Refused && a.Status == BlowStatus.Begun && a.Count == 1,
                    "Z32", "another player standing at the spot cannot dig it, and cannot read the map to try; the owner's dig is untouched", $"B: {b.Status}/{b.Key}, read {readByB.Key}; A: {a.Status} {a.Count}");
            }

            // Z33: a blow with no map read, a player the server cannot place, and a blow on top of the spot are not counted.
            {
                var rig = new Rig();
                IssueResult issued = rig.Book.IssueMap(A, 0);
                rig.World.Players[A] = new Position(issued.Map.X + 2f, 40f, issued.Map.Z);
                rig.T += 1;
                BlowResult unread = rig.Book.Blow(A, "Alice", issued.Map.X, issued.Map.Z);   // not read yet: no active map
                rig.Book.Read(A, 0);
                rig.World.Players.Remove(A);
                rig.T += 1;
                BlowResult unplaced = rig.Book.Blow(A, "Alice", issued.Map.X, issued.Map.Z);
                rig.World.Players[A] = new Position(issued.Map.X + 0.5f, 40f, issued.Map.Z);
                rig.T += 1;
                BlowResult top = rig.Book.Blow(A, "Alice", issued.Map.X, issued.Map.Z);
                BlowResult nan = rig.Book.Blow(A, "Alice", float.NaN, 0f);
                check(unread.Key == TreasureRules.KeyNoActive && unplaced.Status == BlowStatus.Ignored && top.Key == TreasureRules.KeyOnTop && nan.Status == BlowStatus.Ignored,
                    "Z33", "no map read, a player the server cannot place, a blow from on top of the chest's place and a blow at NaN count for nothing", $"{unread.Key}, {unplaced.Status}, {top.Key}, {nan.Status}");
            }

            // Z34: six blows raise the chest, one a second apart: five do not; the digger is told on the first and the last; the guardians asked for are the level's.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 0);
                var seen = new List<BlowStatus>();
                BlowResult last = null;
                for (int i = 0; i < 5; i++) { rig.T += 1; last = rig.Blow(A, m); seen.Add(last.Status); }
                bool fiveNone = !m.Dug && rig.Book.ChestCount == 0;
                rig.T += 1;
                BlowResult done = rig.Blow(A, m);
                check(fiveNone && seen[0] == BlowStatus.Begun && seen[1] == BlowStatus.Counted && done.Status == BlowStatus.Done && done.Chest != null && done.Chest.Digger == A && m.Dug && m.DugBy == A && rig.Book.ChestCount == 1
                      && rig.World.Raised.Count == 1 && rig.World.LastGuardians == 3 && done.Key == TreasureRules.KeyChestUp,
                    "Z34", "six blows raise the chest (and bring level 0's three guardians); five do not", $"{string.Join(",", seen)} then {done.Status}; {rig.World.Raised.Count} chest, {rig.World.LastGuardians} guardians");
            }

            // Z35: the rhythm: blows closer than half a second are not counted, a pause over six seconds starts the dig anew, and walking more than 3 m does too.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 0);
                rig.T += 1; rig.Blow(A, m);
                rig.T += 0.3; BlowResult tooFast = rig.Blow(A, m);
                rig.T += 1; BlowResult second = rig.Blow(A, m);
                rig.T += 7; BlowResult afterPause = rig.Blow(A, m);
                rig.T += 1; rig.Blow(A, m);
                rig.T += 1; rig.Blow(A, m);
                rig.World.Players[A] = new Position(m.X + 3f, 40f, m.Z + 5f);    // walked 5 m while digging
                rig.T += 1; BlowResult walked = rig.Blow(A, m);
                check(tooFast.Status == BlowStatus.Ignored && second.Count == 2 && afterPause.Count == 1 && afterPause.Status == BlowStatus.Begun && walked.Status == BlowStatus.Reset && walked.Count == 1 && walked.Key == TreasureRules.KeyMoved,
                    "Z35", "a blow closer than half a second is not counted, a pause over six seconds restarts the dig, and moving more than 3 m restarts it with a word",
                    $"too fast {tooFast.Status}; second {second.Count}; after the pause {afterPause.Count}; after walking {walked.Status} {walked.Count}");
            }

            // Z36: one dig per map: after the chest rose another blow is told the treasure was found, no second chest, the chest's record is the first one.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 0);
                BlowResult done = rig.Dig(A, m);
                for (int i = 0; i < 8; i++) { rig.T += 1; rig.Blow(A, m); }
                rig.T += 1;
                BlowResult more = rig.Blow(A, m);
                check(done.Status == BlowStatus.Done && more.Status == BlowStatus.Refused && rig.World.Raised.Count == 1 && rig.Book.ChestCount == 1,
                    "Z36", "a map is dug once: later blows raise no second chest", $"{rig.World.Raised.Count} chest raised after {6 + 9} blows; the last said {more.Status}/{more.Key}");
            }

            // Z37: a chest that cannot be made burns no map: the map stays undug and the dig can be tried again.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 0);
                rig.World.ChestWorks = false;
                BlowResult fail = rig.Dig(A, m);
                bool intact = !m.Dug && rig.Book.ChestCount == 0;
                rig.World.ChestWorks = true;
                BlowResult done = rig.Dig(A, m);
                check(fail.Status == BlowStatus.Refused && fail.Key == TreasureRules.KeyBlocked && intact && done.Status == BlowStatus.Done && m.Dug, "Z37", "a chest that could not be made burns no map; the next dig works", $"{fail.Status}/{fail.Key}, intact {intact}, then {done.Status}");
            }

            // Z38: a chest already standing at the spot blocks the dig; an opened one does not.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 0);
                rig.Book.TestChest(0, m.X + 1f, m.Z, 0);
                rig.T += 1;
                BlowResult blocked = rig.Blow(A, m);
                foreach (ChestRecord c in rig.Book.Chests) c.Opened = true;
                rig.T += 1;
                BlowResult free = rig.Blow(A, m);
                check(blocked.Status == BlowStatus.Refused && blocked.Key == TreasureRules.KeyBlocked && free.Status == BlowStatus.Begun, "Z38", "a chest standing within 3 m of the spot blocks the dig", $"{blocked.Key}, then {free.Status}");
            }

            // Z39: the dig distance is the setting: at 10 m it works from 9 m, at 6 m it does not.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 0, away: 9f);
                rig.World.Players[A] = new Position(m.X + 9f, 40f, m.Z);
                rig.T += 1;
                BlowResult at6 = rig.Book.Blow(A, "A", m.X + 8f, m.Z);
                rig.Settings.DigDistance = 10f;
                rig.T += 1;
                BlowResult at10 = rig.Book.Blow(A, "A", m.X + 8f, m.Z);
                check(at6.Key == TreasureRules.KeyTooFar && at10.Status == BlowStatus.Begun, "Z39", "how far the digger may stand is the server's setting, read live", $"6 m: {at6.Key}; 10 m: {at10.Status}");
            }

            // Z40: a very fast pick (many calls inside a fifth of a second) cannot dig: only counted blows, spaced.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 0);
                int begun = 0, ignored = 0;
                rig.T += 1;
                for (int i = 0; i < 40; i++)
                {
                    rig.T += 0.05;
                    BlowResult r = rig.Blow(A, m);
                    if (r.Status == BlowStatus.Begun || r.Status == BlowStatus.Counted) begun++; else if (r.Status == BlowStatus.Ignored) ignored++;
                }
                check(!m.Dug && begun <= 5 && ignored >= 30, "Z40", "forty blows in two seconds do not dig a chest up: at most one a half second counts", $"{begun} counted, {ignored} ignored, dug {m.Dug}");
            }

            // ======================= Z41-Z50: the chest =======================

            // Z41: the digger opens their chest, once: the loot is delivered once, a second use is told the chest is gone, and the chest is removed.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 2);
                rig.Dig(A, m);
                ChestRecord chest = rig.Book.FindChest(m.Id);
                rig.World.Players[A] = new Position(chest.X + 2f, 40f, chest.Z);
                int delivered = 0;
                List<LootLine> got = null;
                OpenResult open = rig.Book.Open(A, chest.Id, loot => { delivered++; got = loot; return true; });
                OpenResult again = rig.Book.Open(A, chest.Id, loot => { delivered++; return true; });
                check(open.Status == OpenStatus.Ok && delivered == 1 && got != null && got.Any(l => l.Item == "Coins") && again.Status == OpenStatus.Refused && again.Key == TreasureRules.KeyGone && rig.World.Removed.Contains(chest) && chest.Opened,
                    "Z41", "the digger opens their chest and gets its loot once; a second use is told the chest is gone", $"{delivered} delivery, {got?.Count} loot lines, second: {again.Key}");
            }

            // Z42: only the digger and their party may open it: another player is told so; with the hook the digger's party member may, a stranger still may not.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 1);
                rig.Dig(A, m);
                ChestRecord chest = rig.Book.FindChest(m.Id);
                rig.T += 9;
                rig.World.Players[A] = new Position(chest.X + 2f, 40f, chest.Z);
                rig.World.Players[B] = new Position(chest.X + 2f, 40f, chest.Z);
                rig.World.Players[C] = new Position(chest.X + 2f, 40f, chest.Z);
                OpenResult byB = rig.Book.Open(B, chest.Id, l => true);
                rig.Book.PartyOf = key => key == A ? new[] { A, B } : null;
                OpenResult byC = rig.Book.Open(C, chest.Id, l => true);
                OpenResult byB2 = rig.Book.Open(B, chest.Id, l => true);
                bool partyIsLive = rig.Book.MayOpen(chest, B) && !rig.Book.MayOpen(chest, C) && rig.Book.MayOpen(chest, A);
                check(byB.Status == OpenStatus.Refused && byB.Key == TreasureRules.KeyNotYours && byC.Key == TreasureRules.KeyNotYours && byB2.Status == OpenStatus.Ok && partyIsLive && chest.Opened,
                    "Z42", "only the digger and their party may open the chest: by default the player alone; with the party hook a member may, a stranger may not", $"B alone {byB.Key}, C {byC.Key}, B in A's party {byB2.Status}");
            }

            // Z43: not from far away, not while a guardian lives (the setting's level), and an unknown id is refused. (Changed 2026-12-14: there is no rise to wait out any more; Z69 holds the "at once".)
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 2);
                rig.Dig(A, m);
                ChestRecord chest = rig.Book.FindChest(m.Id);
                rig.World.Players[A] = new Position(chest.X + 2f, 40f, chest.Z);
                rig.World.Players[A] = new Position(chest.X + 30f, 40f, chest.Z);
                OpenResult far = rig.Book.Open(A, chest.Id, l => true);
                rig.World.Players[A] = new Position(chest.X + 2f, 40f, chest.Z);
                rig.World.Alive.Add(chest.Id);
                OpenResult guarded = rig.Book.Open(A, chest.Id, l => true);
                rig.Settings.LockToLevel = -1;
                OpenResult unlocked = rig.Book.Open(A, "no-such-chest", l => true);
                rig.Settings.LockToLevel = 1;                                                   // level 2 is above the setting: not locked
                OpenResult aboveLock = rig.Book.Open(A, chest.Id, l => true);
                check(far.Key == TreasureRules.KeyChestFar && guarded.Key == TreasureRules.KeyGuarded && unlocked.Key == TreasureRules.KeyGone && aboveLock.Status == OpenStatus.Ok,
                    "Z43", "a chest does not open from far away, or while a guardian lives (up to the setting's level); an unknown chest is gone",
                    $"{far.Key}, {guarded.Key}, {unlocked.Key}, level above the lock {aboveLock.Status}");
            }

            // Z44: a hand-over that fails leaves the chest closed; the next use gives the same loot.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 3);
                rig.Dig(A, m);
                ChestRecord chest = rig.Book.FindChest(m.Id);
                rig.T += 9;
                rig.World.Players[A] = new Position(chest.X + 2f, 40f, chest.Z);
                List<LootLine> first = null, second = null;
                OpenResult failed = rig.Book.Open(A, chest.Id, l => { first = l; return false; });
                OpenResult threw = rig.Book.Open(A, chest.Id, l => throw new InvalidOperationException("the ledger broke"));
                OpenResult ok = rig.Book.Open(A, chest.Id, l => { second = l; return true; });
                bool same = first != null && second != null && first.Count == second.Count && first.Zip(second, (x, y) => x.Item == y.Item && x.Amount == y.Amount).All(b => b);
                check(failed.Status == OpenStatus.NotDelivered && threw.Status == OpenStatus.NotDelivered && ok.Status == OpenStatus.Ok && same && chest.Opened,
                    "Z44", "a hand-over that fails (or throws) leaves the chest closed, and the retry holds the same loot", $"{failed.Status}, {threw.Status}, then {ok.Status}; same loot {same}");
            }

            // Z45: an admin's chest (no digger) opens for anyone; the id of an opened chest is remembered a while and then forgotten.
            {
                var rig = new Rig();
                ChestRecord chest = rig.Book.TestChest(4, 100f, 100f, 0);
                rig.T += 9;
                rig.World.Players[B] = new Position(101f, 40f, 100f);
                OpenResult byB = rig.Book.Open(B, chest.Id, l => true);
                check(chest != null && string.IsNullOrEmpty(chest.Digger) && byB.Status == OpenStatus.Ok, "Z45", "an admin's test chest has no digger: anyone may open it", $"{byB.Status}");
            }

            // Z46: the loot by level: coins within the level's range, gems and materials and meads at the level's counts, the level's idols, an ancient gem at level 6 and only there.
            {
                int[][] range = { new[] { 25, 60 }, new[] { 100, 200 }, new[] { 150, 300 }, new[] { 250, 450 }, new[] { 350, 600 }, new[] { 500, 800 }, new[] { 700, 1200 } };
                var means = new double[7];
                bool inRange = true, idolsRight = true, artifactOnlySix = true;
                var notes = new List<string>();
                for (int level = 0; level <= 6; level++)
                {
                    long sum = 0;
                    for (int s = 0; s < 40; s++)
                    {
                        List<LootLine> loot = TreasureRules.RollLoot(level, new SeededRandom((ulong)(s * 31 + level)), 1.0, true, null);
                        LootLine coins = loot.First(l => l.Item == "Coins");
                        inRange &= coins.Amount >= range[level][0] && coins.Amount <= range[level][1];
                        sum += coins.Amount;
                        foreach (LootLine l in loot.Where(l => l.Idol))
                            idolsRight &= l.Item == TreasureRules.IdolName(level, true) || l.Item == TreasureRules.IdolName(level, false) || l.Item == TreasureRules.IdolName(level + 1, true) || l.Item == TreasureRules.IdolName(level + 1, false);
                        bool artifact = loot.Any(l => l.Item.StartsWith("AncientGemstone", StringComparison.Ordinal));
                        artifactOnlySix &= artifact == (level == 6);
                        if (level == 6 && s == 0) notes.Add(string.Join(" ", loot.Select(l => l.ToString())));
                    }
                    means[level] = sum / 40.0;
                }
                bool grows = true;
                for (int l = 1; l <= 6; l++) grows &= means[l] > means[l - 1];
                check(inRange && idolsRight && artifactOnlySix && grows, "Z46", "a chest's loot grows with its level: coins in the level's range (25 to 60 up to 700 to 1,200), the level's idols, an ancient gemstone at level 6 and no other",
                    $"mean coins {string.Join(", ", means.Select(m => m.ToString("0")))}; level 6 chest: {(notes.Count > 0 ? notes[0].Substring(0, Math.Min(90, notes[0].Length)) : "")}");
            }

            // Z47: the loot's other rules: the same seed, the same loot; an item the game lacks is passed over; the scale multiplies amounts, not stacks; idols off leaves none.
            {
                List<LootLine> a = TreasureRules.RollLoot(4, new SeededRandom(5), 1.0, true, null);
                List<LootLine> b = TreasureRules.RollLoot(4, new SeededRandom(5), 1.0, true, null);
                bool same = a.Count == b.Count && a.Zip(b, (x, y) => x.Item == y.Item && x.Amount == y.Amount).All(t => t);
                List<LootLine> noCoins = TreasureRules.RollLoot(4, new SeededRandom(5), 1.0, true, n => n != "Coins");
                List<LootLine> big = TreasureRules.RollLoot(4, new SeededRandom(5), 3.0, true, null);
                List<LootLine> noIdols = TreasureRules.RollLoot(4, new SeededRandom(5), 1.0, false, null);
                check(same && !noCoins.Any(l => l.Item == "Coins") && big.Count == a.Count && big.Single(l => l.Item == "Coins").Amount >= 3 * (a.Single(l => l.Item == "Coins").Amount - 1) && !noIdols.Any(l => l.Idol) && a.Any(l => l.Idol),
                    "Z47", "loot is deterministic for a seed, skips an item the game lacks, scales amounts and not stacks, and drops the idols when told to", $"{a.Count} lines; x3 coins {big.Single(l => l.Item == "Coins").Amount} against {a.Single(l => l.Item == "Coins").Amount}");
            }

            // Z48: a level 0 chest holds another level 0 map three times in four: the opener gets one (a record and a line in the loot), the others do not.
            {
                int chains = 0, total = 400;
                bool recorded = true;
                for (int i = 0; i < total; i++)
                {
                    var rig = new Rig(worldSeed: 1000 + i);
                    ChestRecord chest = rig.Book.TestChest(0, 50f, 50f, 0);
                    rig.T += 9;
                    rig.World.Players[A] = new Position(51f, 40f, 50f);
                    OpenResult r = rig.Book.Open(A, chest.Id, l => true);
                    if (r.Chain != null)
                    {
                        chains++;
                        recorded &= rig.Book.FindMap(r.Chain.Id) != null && r.Chain.Holder == A && r.Chain.Level == 0 && r.Loot.Any(l => l.Item == TreasureRules.MapPrefab(0));
                    }
                }
                var one = new Rig();
                ChestRecord c1 = one.Book.TestChest(3, 0f, 0f, 0);
                one.T += 9;
                one.World.Players[A] = new Position(1f, 40f, 0f);
                OpenResult l3 = one.Book.Open(A, c1.Id, l => true);
                check(chains > 270 && chains < 330 && recorded && l3.Chain == null, "Z48", "a level 0 chest holds a new level 0 map about three times in four (recorded, with its own spot); a higher chest holds none", $"{chains} of {total} ({(double)chains / total:P0})");
            }

            // Z49: the loot is given as numbered grants over the real quest book: stacks split to the item's size, at most 60 lines a grant, every grant numbered and kept until acknowledged.
            {
                var clock = new FakeClock();
                EngineQuestBook book = NewBook(clock);
                var loot = new List<LootLine> { new LootLine { Item = "Coins", Amount = 2500 }, new LootLine { Item = "Ruby", Amount = 3 }, new LootLine { Item = "Upgrader3Armor", Amount = 2, Idol = true } };
                Func<string, int> stack = n => n == "Coins" ? 999 : n == "Ruby" ? 20 : 50;
                List<List<GrantLine>> groups = TreasureGrants.Split(loot, stack);
                int coinsTotal = groups.SelectMany(g => g).Where(l => l.Name == "Coins").Sum(l => l.Count);
                int coinLines = groups.SelectMany(g => g).Count(l => l.Name == "Coins");
                bool given = TreasureGrants.GiveLoot(book, A, "chest1", loot, stack);
                List<Grant> owed = book.UnackedGrants(A);
                int before = owed.Count;
                int acked = book.Ack(A, owed.Select(g => g.Id));
                var huge = new List<LootLine>();
                for (int i = 0; i < 130; i++) huge.Add(new LootLine { Item = "Item" + i, Amount = 1 });
                List<List<GrantLine>> big = TreasureGrants.Split(huge, stack);
                bool none = TreasureGrants.GiveLoot(null, A, "x", loot, stack) || TreasureGrants.GiveLoot(book, "", "x", loot, stack) || TreasureGrants.GiveLoot(book, A, "x", new List<LootLine>(), stack);
                check(groups.Count == 1 && coinsTotal == 2500 && coinLines == 3 && given && before == 1 && owed[0].QuestId == "treasure:chest:chest1" && owed[0].Id.StartsWith("g-", StringComparison.Ordinal) && acked == 1 && book.UnackedGrants(A).Count == 0
                      && big.Count == 3 && big.All(g => g.Count <= 60) && big.Sum(g => g.Count) == 130 && !none,
                    "Z49", "a chest's loot becomes numbered grants (stacks split to the item's size, at most 60 lines each), kept until acknowledged; with no book or no player nothing is written",
                    $"{coinLines} coin stacks for {coinsTotal}; {before} grant owed, {acked} acknowledged; 130 lines in {big.Count} grants");
            }

            // Z50: a map is a one-line grant of its level's prefab; another player's ledger is untouched.
            {
                var book = NewBook(new FakeClock());
                var map = new MapRecord { Id = "m1", Level = 5 };
                bool given = TreasureGrants.GiveMap(book, A, map);
                List<Grant> owed = book.UnackedGrants(A);
                check(given && owed.Count == 1 && owed[0].Lines.Count == 1 && owed[0].Lines[0].Name == "QuestMod_TreasureMap_5" && owed[0].Lines[0].Kind == GrantKind.Item && owed[0].Lines[0].Count == 1 && book.UnackedGrants(B).Count == 0
                      && TreasureRules.LevelOfPrefab("QuestMod_TreasureMap_5") == 5 && TreasureRules.LevelOfPrefab("QuestMod_TreasureMap_7") == -1 && TreasureRules.LevelOfPrefab("DeerHide") == -1,
                    "Z50", "a map is given as one item of its level's prefab, in the holder's own ledger only", owed.Count == 1 ? owed[0].Lines[0].Name : "none");
            }

            // ======================= Z51-Z60: drops, the save, time, the settings =======================

            // Z51: what drops a map: an animal never, a creature of the table at its biome's level, a boss one level up (at most 6), an unknown creature by the world's answer, a summon never.
            {
                var rig = new Rig();
                rig.Settings.DropPercent = 100;
                rig.Settings.BossDropPercent = 100;
                var site = new Position(0, 40, 0);
                Func<string, int> level = prefab => { rig.T += 1000; DropResult d = rig.Book.OnKill(prefab, 1, site, new[] { A }); return d.Map != null ? d.Map.Level : -1; };
                int boar = level("Boar"), grey = level("Greyling"), dwarf = level("Greydwarf"), draugr = level("Draugr"), goblin = level("Goblin"), seeker = level("Seeker"), charred = level("Charred_Melee");
                int eikthyr = level("Eikthyr"), fader = level("Fader"), bone = level("Bonemass");
                int summon = level("Skeleton_Friendly");
                rig.World.UnknownTier = 3;
                int modded = level("ModdedBeast");
                rig.World.UnknownTier = 0;
                int moddedPeaceful = level("ModdedDeer");
                check(boar == -1 && grey == 0 && dwarf == 1 && draugr == 2 && goblin == 4 && seeker == 5 && charred == 6 && eikthyr == 1 && bone == 3 && fader == 6 && summon == -1 && modded == 2 && moddedPeaceful == -1,
                    "Z51", "a creature drops a map of its biome's level (a boss one up, at most 6); an animal or a summon never; one the table does not know takes the world's answer",
                    $"Boar {boar}, Greyling {grey}, Greydwarf {dwarf}, Draugr {draugr}, Goblin {goblin}, Seeker {seeker}, Charred {charred}; bosses Eikthyr {eikthyr}, Bonemass {bone}, Fader {fader}; summon {summon}; modded {modded}/{moddedPeaceful}");
            }

            // Z52: one roll per creature and one map for ONE of the credited players; the chance is the setting's, with stars adding to it; 0 never, 100 always.
            {
                var rig = new Rig();
                rig.Settings.DropPercent = 100;
                var site = new Position(0, 40, 0);
                var winners = new HashSet<string>();
                for (int i = 0; i < 60; i++)
                {
                    rig.T += 1000;
                    DropResult d = rig.Book.OnKill("Greydwarf", 1, site, new[] { A, B, C });
                    if (d.Map != null) { winners.Add(d.Winner); d.Map.Dug = true; }
                    if (d.Map != null && d.Map.Holder != d.Winner) winners.Add("MISMATCH");
                }
                int mapsMade = rig.Book.MapCount;
                var never = new Rig();
                never.Settings.DropPercent = 0;
                int zero = 0;
                for (int i = 0; i < 200; i++) if (never.Book.OnKill("Greydwarf", 1, site, new[] { A }).Map != null) zero++;
                var onePercent = new Rig(randomSeed: 7);
                onePercent.Settings.DropPercent = 1;
                int drops = 0, rolled = 0;
                for (int i = 0; i < 3000; i++)
                {
                    onePercent.T += 1000;   // keep the per-player cap out of the way: this counts the chance
                    DropResult d = onePercent.Book.OnKill("Greydwarf", 1, site, new[] { A });
                    if (d.Rolled) rolled++;
                    if (d.Map != null) { drops++; d.Map.Dug = true; }   // dug maps do not count against the player's undug cap: this counts the chance
                }
                var stars = new Rig(randomSeed: 7);
                stars.Settings.DropPercent = 1;
                int starDrops = 0;
                for (int i = 0; i < 3000; i++)
                {
                    stars.T += 1000;
                    DropResult d = stars.Book.OnKill("Greydwarf", 3, site, new[] { A });   // a two-star creature: 1% x 1.8
                    if (d.Map != null) { starDrops++; d.Map.Dug = true; }
                }
                check(winners.SetEquals(new[] { A, B, C }) && mapsMade == 60 && zero == 0 && rolled == 3000 && drops > 12 && drops < 55 && starDrops > drops,
                    "Z52", "one roll per creature, the map to one of the credited players (chosen at random), the chance the setting's, a starred creature a better one",
                    $"winners {winners.Count} of 3; 0 percent gave {zero}; 1 percent gave {drops} of {rolled}; two stars gave {starDrops}");
            }

            // Z53: a drop for nobody (no credited player) and a drop that finds no spot make nothing; the roll is still taken and the record count is unchanged.
            {
                var rig = new Rig();
                rig.Settings.DropPercent = 100;
                DropResult nobody = rig.Book.OnKill("Greydwarf", 1, new Position(0, 40, 0), new string[0]);
                rig.World.NoSpot = true;
                DropResult noSpot = rig.Book.OnKill("Greydwarf", 1, new Position(0, 40, 0), new[] { A });
                check(nobody.Map == null && !nobody.Rolled && noSpot.Map == null && noSpot.Rolled && noSpot.Issue.Status == IssueStatus.NoSpot && rig.Book.MapCount == 0, "Z53", "no credited player, or no spot, means no map", $"{nobody.Rolled}/{noSpot.Issue?.Status}");
            }

            // Z54: the save, as text: maps and chests (with the loot seed, the open flag, the serial) come back equal; a book loaded from it carries on.
            {
                var rig = new Rig();
                MapRecord m1 = rig.Map(A, 2);
                MapRecord m2 = rig.Book.IssueMap(B, 0).Map;
                rig.Dig(A, m1);
                ChestRecord t = rig.Book.TestChest(5, 10f, 20f, 0);
                t.Opened = true;
                t.OpenedAt = 123.5;
                string text = TreasureJson.Write(rig.Book.Snapshot(), "Dimension X", 777L, new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc));
                TreasureSnapshot back = TreasureJson.Read(text, out string world, out long uid);
                bool same = back.Serial == rig.Book.Serial && back.Maps.Count == 2 && back.Chests.Count == 2 && world == "Dimension X" && uid == 777L;
                MapRecord b1 = back.Maps.First(x => x.Id == m1.Id);
                same &= b1.Level == 2 && b1.X == m1.X && b1.Z == m1.Z && b1.Holder == A && b1.Dug && b1.Read && b1.DugBy == A && b1.Serial == m1.Serial;
                ChestRecord orig = rig.Book.FindChest(m1.Id);
                ChestRecord bc = back.Chests.First(x => x.Id == orig.Id);
                same &= bc.Seed == orig.Seed && bc.Digger == A && bc.DiggerName == "Name-" + A && bc.RaisedAt == orig.RaisedAt && !bc.Opened && back.Chests.First(x => x.Id == t.Id).Opened && back.Chests.First(x => x.Id == t.Id).OpenedAt == 123.5;
                var rig2 = new Rig();
                rig2.Book.Load(back);
                IssueResult next = rig2.Book.IssueMap(A, 0);
                // the map B holds is still B's, the dug map is still dug, and the serial continues
                bool carries = rig2.Book.FindMap(m2.Id).Holder == B && rig2.Book.FindMap(m1.Id).Dug && next.Map != null && next.Map.Serial == rig.Book.Serial + 1;
                check(same && carries, "Z54", "the treasure state (maps, chests, who may open, the loot seed, the serial) survives a save as text and a book loaded from it carries on", $"{back.Maps.Count} maps, {back.Chests.Count} chests; next serial {next.Map?.Serial}");
            }

            // Z55: a duplicate dig and a duplicate open across a restart are still counted once: the dug map stays dug, and an opened chest stays opened.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 0);
                rig.Dig(A, m);
                ChestRecord chest = rig.Book.FindChest(m.Id);
                rig.T += 9;
                rig.World.Players[A] = new Position(chest.X + 2f, 40f, chest.Z);
                int delivered = 0;
                rig.Book.Open(A, chest.Id, l => { delivered++; return true; });
                TreasureSnapshot saved = TreasureJson.Read(TreasureJson.Write(rig.Book.Snapshot(), "W", 1, DateTime.UtcNow), out _, out _);

                var after = new Rig();
                after.Book.Load(saved);
                after.World.Players[A] = new Position(m.X + 3f, 40f, m.Z);
                after.Book.Read(A, 0);
                after.T += 1;
                BlowResult dig = after.Book.Blow(A, "Alice", m.X, m.Z);
                OpenResult open = after.Book.Open(A, chest.Id, l => { delivered++; return true; });
                check(delivered == 1 && dig.Status == BlowStatus.Refused && after.World.Raised.Count == 0 && open.Status == OpenStatus.Refused && open.Key == TreasureRules.KeyGone,
                    "Z55", "after a restart a dug map cannot be dug again and an opened chest cannot be opened again", $"{delivered} delivery in all; dig {dig.Key}; open {open.Key}");
            }

            // Z56: the file: written safely, read back, a copy kept, the damaged main file moved aside and the .bak used, no copy readable means read-only and refused writes.
            {
                string dir = TempDir();
                try
                {
                    string path = Path.Combine(dir, "W.questmod-treasure.json");
                    var snap = new TreasureSnapshot { Serial = 4 };
                    snap.Maps.Add(new MapRecord { Id = "aa", Level = 1, X = 1, Z = 2, Holder = A });
                    TreasureFile f = TreasureFile.Open(path, "W", 5);
                    bool fresh = f.Messages.Any(m => m.Contains("no treasure file yet")) && !f.ReadOnly;
                    bool s1 = f.Save(snap, "W", 5, DateTime.UtcNow, out string e1);
                    snap.Serial = 5;
                    bool s2 = f.Save(snap, "W", 5, DateTime.UtcNow, out string e2);
                    bool hasBak = File.Exists(path + ".bak");
                    TreasureFile g = TreasureFile.Open(path, "W", 5);
                    bool read = g.Loaded.Serial == 5 && g.Loaded.Maps.Count == 1 && g.Loaded.Maps[0].Holder == A && !g.ReadOnly;
                    File.WriteAllText(path, "{ this is not json");
                    TreasureFile h = TreasureFile.Open(path, "W", 5);
                    bool restored = h.Loaded.Serial == 4 && !h.ReadOnly && h.Messages.Any(m => m.Contains("could not be read")) && Directory.GetFiles(dir, "*.corrupt-*").Length == 1;
                    foreach (string x in Directory.GetFiles(dir)) File.WriteAllText(x, "garbage");
                    TreasureFile dead = TreasureFile.Open(path, "W", 5);
                    bool refused = !dead.Save(snap, "W", 5, DateTime.UtcNow, out string e3);
                    dead.AcceptEmpty();
                    bool writable = dead.Save(snap, "W", 5, DateTime.UtcNow, out string e4);
                    check(fresh && s1 && s2 && hasBak && read && restored && dead.Messages.Any(m => m.StartsWith("READ-ONLY")) && refused && e3.Contains("read-only") && writable,
                        "Z56", "the treasure file is written safely (a copy kept), a damaged one is set aside and the last good copy used, and with no good copy it goes read-only until an admin accepts an empty one",
                        $"saved {s1}/{s2}, .bak {hasBak}, read {read}, restored {restored}, no copy -> read-only refused {refused}, accepted -> writes {writable}");
                }
                finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
            }

            // Z57: another world's file (the same name, a different world uid) is set aside, not read; a file of a newer format is never touched and runs read-only.
            {
                string dir = TempDir();
                try
                {
                    string path = Path.Combine(dir, "W.questmod-treasure.json");
                    var snap = new TreasureSnapshot();
                    snap.Maps.Add(new MapRecord { Id = "aa", Level = 0, Holder = A });
                    TreasureFile.Open(path, "W", 1).Save(snap, "W", 1, DateTime.UtcNow, out _);
                    TreasureFile other = TreasureFile.Open(path, "W", 2);
                    bool aside = other.Loaded.Maps.Count == 0 && !other.ReadOnly && File.Exists(path + ".world-1") && !File.Exists(path);
                    File.WriteAllText(path, "{ \"format\": 99, \"world\": \"W\", \"worldUid\": 2 }");
                    string before = File.ReadAllText(path);
                    TreasureFile newer = TreasureFile.Open(path, "W", 2);
                    bool refused = newer.ReadOnly && !newer.Save(new TreasureSnapshot(), "W", 2, DateTime.UtcNow, out _) && File.ReadAllText(path) == before;
                    check(aside && refused, "Z57", "a file written for another world is set aside; a file of a newer version is left alone and the treasure runs read-only", $"set aside {aside}; newer read-only {refused}");
                }
                finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
            }

            // Z58: a corrupt record is refused as a whole file (a map with no id, a chest seed that is not hex, a duplicate id): the reader throws and the file counts as unreadable.
            {
                string[] bad =
                {
                    "{ \"format\": 1, \"maps\": [ { \"level\": 1 } ] }",
                    "{ \"format\": 1, \"chests\": [ { \"id\": \"c\", \"seed\": \"xyz\" } ] }",
                    "{ \"format\": 1, \"maps\": [ { \"id\": \"d\" }, { \"id\": \"d\" } ] }",
                    "{ \"maps\": [] }",
                    "[1,2]"
                };
                int refused = 0;
                foreach (string text in bad)
                {
                    try { TreasureJson.Read(text, out _, out _); }
                    catch (TreasureFormatException) { refused++; }
                    catch (TreasureTooNewException) { }
                    catch (Exception) { refused++; }
                }
                check(refused == bad.Length, "Z58", "a treasure file with a map that has no id, a seed that is not hex, a repeated id, no format or the wrong shape is refused as unreadable", $"{refused} of {bad.Length} refused");
            }

            // Z59: time: a chest nobody opens crumbles after the lifetime (its object is removed, its record goes); an opened one is forgotten after ten minutes; an idle dig is dropped.
            {
                var rig = new Rig();
                rig.Settings.ChestMinutes = 60;
                MapRecord m = rig.Map(A, 0);
                rig.Dig(A, m);
                ChestRecord chest = rig.Book.FindChest(m.Id);
                int early = rig.Book.Sweep();
                rig.T += 61 * 60;
                int late = rig.Book.Sweep();
                var rig2 = new Rig();
                ChestRecord c2 = rig2.Book.TestChest(0, 0, 0, 0);
                rig2.T += 9;
                rig2.World.Players[A] = new Position(1f, 40f, 0f);
                rig2.Book.Open(A, c2.Id, l => true);
                rig2.T += 300;
                rig2.Book.Sweep();
                bool stillThere = rig2.Book.FindChest(c2.Id) != null;
                rig2.T += 400;
                rig2.Book.Sweep();
                check(early == 0 && late == 1 && rig.World.Removed.Contains(chest) && rig.Book.FindChest(m.Id) == null && stillThere && rig2.Book.FindChest(c2.Id) == null,
                    "Z59", "a chest nobody opens crumbles after its lifetime; an opened chest is remembered for ten minutes and then forgotten", $"swept {early} early, {late} late; opened chest kept {stillThere}, then gone {rig2.Book.FindChest(c2.Id) == null}");
            }

            // Z60: the settings switch it off live: with Treasure Maps On off nothing is made, read, dug, opened or dropped, and turning it on again works with what was kept.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 0);
                rig.Settings.Enabled = false;
                IssueResult issue = rig.Book.IssueMap(A, 0);
                ReadResult read = rig.Book.Read(A, 0);
                rig.T += 1;
                BlowResult blow = rig.Blow(A, m);
                OpenResult open = rig.Book.Open(A, "x", l => true);
                DropResult drop = rig.Book.OnKill("Greydwarf", 1, new Position(0, 40, 0), new[] { A });
                rig.Settings.Enabled = true;
                rig.T += 1;
                BlowResult on = rig.Blow(A, m);
                check(issue.Status == IssueStatus.Off && !read.Ok && read.Key == TreasureRules.KeyOff && blow.Key == TreasureRules.KeyOff && open.Key == TreasureRules.KeyOff && !drop.Rolled && on.Status == BlowStatus.Begun,
                    "Z60", "with Treasure Maps On off nothing is made, read, dug, opened or dropped; on again, the kept map digs", $"{issue.Status}, {read.Key}, {blow.Key}, {open.Key}; on again {on.Status}");
            }

            // Z61: the old fourteen settings and their defaults (the numbers the book and the config agree on).
            {
                var s = new TreasureSettings();
                check(s.Enabled && s.DropPercent == 1.0 && s.BossDropPercent == 25.0 && s.DigDistance == 6f && s.DigBlows == 6 && s.ChestMinutes == 180.0 && s.GuardianScale == 1.0 && s.LockToLevel == 6 && s.LootScale == 1.0 && s.LootIdols && !s.Log
                      && s.Spot.StartClear == 250f && s.Spot.BuildingClear == 150f && s.Spot.Tries == 1500 && s.Spot.MaxSlopeDegrees == 25f && s.Spot.WorldRadius == 10000f && s.Spot.SpotSpacing == 60f && s.Spot.LocationMargin == 20f && s.Spot.BiomeMargin == 8f && s.Spot.DryMargin == 1f,
                    "Z61", "the settings' defaults are the old mod's (1 percent, 25 for a boss, 6 blows within 6 m, 180 minutes, guardians x1, all levels locked, loot x1, idols on) and the design note's numbers", "all as listed");
            }

            // Z62: guardians: UO's count by level (3, 0, then 4), the setting scales and rounds, the lock level is a ceiling, every pool creature is a name the loot checker can find.
            {
                bool counts = TreasureRules.GuardianCount(0) == 3 && TreasureRules.GuardianCount(1) == 0 && TreasureRules.GuardianCount(2) == 4 && TreasureRules.GuardianCount(6) == 4;
                bool scale = TreasureRules.GuardiansFor(0, 1.0) == 3 && TreasureRules.GuardiansFor(2, 0.5) == 2 && TreasureRules.GuardiansFor(2, 0.0) == 0 && TreasureRules.GuardiansFor(0, 2.0) == 6 && TreasureRules.GuardiansFor(1, 4.0) == 0;
                bool locks = TreasureRules.GuardiansLock(6, 6) && TreasureRules.GuardiansLock(2, 2) && !TreasureRules.GuardiansLock(3, 2) && !TreasureRules.GuardiansLock(0, -1);
                bool pools = Enumerable.Range(0, 7).All(l => TreasureRules.GuardianPool(l).Count > 0);
                check(counts && scale && locks && pools, "Z62", "guardians: 3, none, then 4 by level, scaled by the setting, locking a chest up to the setting's level", $"counts {counts}, scale {scale}, locks {locks}");
            }

            // Z63: every item and creature the loot and guardian tables ask for is a name in the game's own data (libs-Tools\1.0\ASSET-DATA\sf_data.json) when the rig can find it.
            {
                string path = FindLibs("1.0", "ASSET-DATA", "sf_data.json");
                if (path == null)
                {
                    check(true, "Z63", "NOT ASSESSED: the loot and guardian names are not checked against the game's data (libs-Tools sf_data.json not found)", "no libs-Tools beside the rig");
                }
                else
                {
                    string data = File.ReadAllText(path);
                    var missing = TreasureRules.AllLootNames().Concat(TreasureRules.AllGuardianNames()).Concat(new[] { "DeerHide", "TreasureChest_meadows", "TreasureChest_blackforest", "TreasureChest_swamp", "TreasureChest_mountains", "TreasureChest_heath", "TreasureChest_dvergrtown", "Morkhalla_ChestAncient" })
                        .Where(n => data.IndexOf("\"" + n + "\"", StringComparison.Ordinal) < 0).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
                    int asked = TreasureRules.AllLootNames().Concat(TreasureRules.AllGuardianNames()).Distinct().Count() + 8;
                    check(missing.Count == 0, "Z63", "every name the loot and guardian tables use, and the chest and map donors, is in the game's data (a name a later game lacks is skipped by the server and logged once)", $"{asked - missing.Count} of {asked} found; missing: {Join(missing)}");
                }
            }

            // Z64 (2026-12-14, after the first server run found no Swamp spot): the Swamp's own dry margin and tries. The marsh ground lies within a metre or two of the sea
            // (WorldGenerator.GetMarshHeight), so the 1 m margin of the other levels left it nothing. Ground 0.5 m over the sea is a Swamp spot and not a Meadows one; ground
            // at 0.2 m, or a pool the sea covers, is no spot for either; every Swamp spot still stands on dry ground on the point and the ring; the Swamp gets three times the tries.
            {
                var everywhereSwamp = new Island { Biome = (x, z) => "Swamp", Height = (x, z) => 30.5f };
                var everywhereMeadows = new Island { Biome = (x, z) => "Meadows", Height = (x, z) => 30.5f };
                var awash = new Island { Biome = (x, z) => "Swamp", Height = (x, z) => 30.2f };
                var far = new SpotPoint(20000, 20000);
                SpotResult swamp = SpotChooser.Choose(everywhereSwamp, 2, 11, far, null, null, null, new SpotLimits());
                SpotResult meadows = SpotChooser.Choose(everywhereMeadows, 0, 11, far, null, null, null, new SpotLimits { Tries = 300 });
                SpotResult wet = SpotChooser.Choose(awash, 2, 11, far, null, null, null, new SpotLimits { Tries = 300 });

                // pools: a chequerboard of 10 m cells, half of them 30.5 m and half 29.8 m (under the sea): every spot found has the point and all four ring points dry by 0.3 m
                var pools = new Island { Biome = (x, z) => "Swamp", Height = (x, z) => ((int)Math.Floor(x / 10f) + (int)Math.Floor(z / 10f)) % 2 == 0 ? 30.5f : 29.8f };
                int found = 0, drowned = 0;
                for (int i = 0; i < 60; i++)
                {
                    SpotResult r = SpotChooser.Choose(pools, 2, SeededRandom.Seed(5, i, 2), far, null, null, null, new SpotLimits { Tries = 500 });
                    if (!r.Found) continue;
                    found++;
                    if (pools.HeightAt(r.X, r.Z) < 30.3f || pools.HeightAt(r.X + 3, r.Z) < 30.3f || pools.HeightAt(r.X - 3, r.Z) < 30.3f || pools.HeightAt(r.X, r.Z + 3) < 30.3f || pools.HeightAt(r.X, r.Z - 3) < 30.3f) drowned++;
                }

                // the tries: no Swamp anywhere, 40 asked, 120 made; the cap holds; another level is not given the extra
                var none = new Island { Biome = (x, z) => "Ocean" };
                SpotResult three = SpotChooser.Choose(none, 2, 1, far, null, null, null, new SpotLimits { Tries = 40 });
                SpotResult capped = SpotChooser.Choose(none, 2, 1, far, null, null, null, new SpotLimits { Tries = 15000 });
                SpotResult other = SpotChooser.Choose(none, 4, 1, far, null, null, null, new SpotLimits { Tries = 40 });
                check(swamp.Found && swamp.Rejected[(int)SpotReject.Dry] == 0 && !meadows.Found && meadows.Rejected[(int)SpotReject.Dry] > 0 && !wet.Found && wet.Rejected[(int)SpotReject.Dry] > 0
                      && found > 20 && drowned == 0 && three.Tries == 120 && capped.Tries == SpotLimits.HardMaxTries && other.Tries == 40,
                    "Z64", "the Swamp map is dry by 0.3 m, the other maps by 1 m: ground 0.5 m over the sea is a Swamp spot and no Meadows one, ground 0.2 m over it and a pool the sea covers are none; the Swamp is searched with three times the tries",
                    $"swamp at +0.5 m found {swamp.Found} ({swamp.Rejected[(int)SpotReject.Dry]} turned away as wet); meadows at +0.5 m found {meadows.Found}; swamp at +0.2 m found {wet.Found}; pools: {found} of 60 found, {drowned} with a wet point; tries made for 40 asked: Swamp {three.Tries}, level 4 {other.Tries}, 15000 asked {capped.Tries}");
            }

            // Z65 (2026-12-14, after the first client run): the treasure commands are NOT cheat commands. A client on a dedicated server can never have cheats on (Terminal.IsCheatsEnabled
            // is ZNet.IsServer), so a command registered with isCheat could never be typed by that server's admin ("'quest_treasure_give' is not valid in the current context"). The
            // server's admin list is the gate (RPC_RemoteCommand). The rig has no Terminal, so it reads the source of the registration.
            {
                string src = null;
                for (string dir = AppDomain.CurrentDomain.BaseDirectory; dir != null && src == null; dir = Path.GetDirectoryName(dir))
                {
                    string p = Path.Combine(dir, "Quests", "Treasure", "TreasureCommands.cs");
                    if (File.Exists(p)) src = File.ReadAllText(p);
                }
                if (src == null) check(false, "Z65", "none of the nine treasure console commands is a cheat command: NOT ASSESSED, shown as a failure so that it is not read as a pass", "no Quests\\Treasure\\TreasureCommands.cs above the rig");
                else
                {
                    int registered = System.Text.RegularExpressions.Regex.Matches(src, "new Terminal\\.ConsoleCommand\\(\"quest_treasure").Count;
                    int cheats = System.Text.RegularExpressions.Regex.Matches(src, "isCheat\\s*:\\s*true").Count;
                    check(registered == 9 && cheats == 0, "Z65", "none of the nine treasure console commands is a cheat command, so an admin on a dedicated server can type them (the server's admin list decides)", $"{registered} commands registered, {cheats} marked isCheat");
                }
            }

            // Z66 (2026-12-14): a Swamp chest gets its full guardians. Ground: the sea everywhere except a dry island of radius 4 m round the
            // chest (as a chest the chooser admits: its 3 m ring dry), so the old 5-9 m ring is all water. Every guardian must still find ground
            // within 15 m; with no dry ground at all, none is placed.
            {
                const float water = 30f;
                Func<float, float, float> island = (x, z) => (x * x + z * z) <= 16.01f ? water + 0.35f : water - 1f;
                Func<float, float, float> sea = (x, z) => water - 1f;
                var rnd = new System.Random(7);
                int placed = 0, nearest = 0; bool allDry = true;
                for (int i = 0; i < 4; i++)
                    if (QuestMod.Quests.Treasure.SpotChooser.GuardianSpot(0, 0, island, water, 0.3f, () => rnd.NextDouble(), out float gx, out float gz))
                    {
                        placed++;
                        if (island(gx, gz) < water + 0.3f) allDry = false;
                        if (Math.Sqrt(gx * gx + gz * gz) <= 4.01) nearest++;
                    }
                bool none = !QuestMod.Quests.Treasure.SpotChooser.GuardianSpot(0, 0, sea, water, 0.3f, () => rnd.NextDouble(), out _, out _);
                bool meadow = !QuestMod.Quests.Treasure.SpotChooser.GuardianSpot(0, 0, island, water, 0.4f, () => rnd.NextDouble(), out _, out _);
                check(placed == 4 && allDry && nearest == 4 && none && meadow, "Z66",
                    "a Swamp chest gets its full guardians: when the 5-9 m ring is all water they stand on the nearest dry ground (here the 3-4 m island), never in water; with no dry ground none is placed; the 0.4 m margin of other levels is not lowered",
                    $"placed {placed} of 4 on dry ground {allDry}, all within the island {nearest == 4}; all sea: none placed {none}; 0.4 m margin on 0.35 m ground: none {meadow}");
            }

            // Z67 (2026-12-14): the first game test (T5c) found the chest 1.68 m above its own dug hole, because it was placed by the generated ground (32.29 m) and the dig had
            // lowered the live ground (30.71 m). The ground a chest and a guardian stand on is the live ground whenever the server could read it, and the generated one only
            // where it could not (no reading, or a reading that is not a number).
            {
                float generated = 32.29f, live = 30.71f;
                float withLive = QuestMod.Quests.Treasure.TreasureGround.Pick(generated, live);
                float noReading = QuestMod.Quests.Treasure.TreasureGround.Pick(generated, null);
                float notANumber = QuestMod.Quests.Treasure.TreasureGround.Pick(generated, float.NaN);
                float infinite = QuestMod.Quests.Treasure.TreasureGround.Pick(generated, float.PositiveInfinity);
                float sameAsGenerated = QuestMod.Quests.Treasure.TreasureGround.Pick(generated, generated);
                check(withLive == live && noReading == generated && notANumber == generated && infinite == generated && sameAsGenerated == generated, "Z67",
                    "the chest's ground is the live ground (the dig's hole) when it was read, the generated ground when it was not or the reading is not a number",
                    $"live 30.71 over generated 32.29 -> {withLive:0.00}; no reading -> {noReading:0.00}; NaN -> {notANumber:0.00}; infinity -> {infinite:0.00}; a live reading equal to the generated -> {sameAsGenerated:0.00}");
            }

            // ======================= Z68-Z73 (2026-12-14): the buried chest, at once, no rise =======================
            // The owner chose "vanilla buried chest" in the pop-up of 2026-12-14: the chest is in the world at once, set into the ground, and opens like any chest; the guardians
            // come about two seconds later. These fail on the code before the change (the rise: an 8 s refusal, an 8 s guardian delay, a client-drawn climb, no ChestFootHeight).

            // Z68: where the chest is put: its foot ChestSunkMetres under the live ground (the dig's hole), about half its body, at the lean the vanilla prefab has (read 2026-12-14
            // from TreasureChest_meadows_buried: root y -1.5, a 15.6 degree lean about its own long axis; the model is 0.79 m tall).
            {
                float foot = QuestMod.Quests.Treasure.TreasureGround.ChestFootHeight(30.71f);
                float sunk = 30.71f - foot;
                float lean = QuestMod.Quests.Treasure.TreasureGround.ChestLean();
                check(Math.Abs(foot - 30.31f) < 0.001f && sunk > 0.74f * 0.4f && sunk < 0.74f * 0.7f && Math.Abs(lean - 15.63f) < 0.5f, "Z68",
                    "the chest is put at its sunk height at once: its foot 0.40 m (about half its 0.74 m body) under the live ground, leaning 15.6 degrees as the game's buried chest does",
                    $"ground 30.71 -> foot {foot:0.00}, sunk {sunk:0.00} m, lean {lean:0.0} degrees");
            }

            // Z69: the digger opens the chest AT ONCE, with no time passing since the last blow, when no guardian lives (a level 0 chest has none that lock it past setting 0 by default;
            // here none is alive). Before: refused with qst_tr_rising for eight seconds.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 2);
                rig.Dig(A, m);
                ChestRecord chest = rig.Book.FindChest(m.Id);
                rig.World.Players[A] = new Position(chest.X + 2f, 40f, chest.Z);
                int delivered = 0;
                OpenResult open = rig.Book.Open(A, chest.Id, loot => { delivered++; return true; });
                check(open.Status == OpenStatus.Ok && delivered == 1 && chest.Opened, "Z69", "the digger opens the chest at once, in the same second the last blow raised it, once its guardians are dead (or none came)", $"{open.Status} {open.Key}, {delivered} delivery");
            }

            // Z70: another player never opens it, at once or later, even standing beside it; the digger still may afterwards.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 1);
                rig.Dig(A, m);
                ChestRecord chest = rig.Book.FindChest(m.Id);
                rig.World.Players[A] = new Position(chest.X + 2f, 40f, chest.Z);
                rig.World.Players[B] = new Position(chest.X + 1f, 40f, chest.Z);
                OpenResult atOnce = rig.Book.Open(B, chest.Id, l => true);
                rig.T += 30;
                OpenResult later = rig.Book.Open(B, chest.Id, l => true);
                bool shut = !chest.Opened;
                OpenResult digger = rig.Book.Open(A, chest.Id, l => true);
                check(atOnce.Key == TreasureRules.KeyNotYours && later.Key == TreasureRules.KeyNotYours && shut && digger.Status == OpenStatus.Ok, "Z70",
                    "another player is refused at once and later; the digger opens it after",
                    $"B at once {atOnce.Key}, B 30 s later {later.Key}, then A {digger.Status}");
            }

            // Z71: while a guardian lives the chest stays shut, at once; the moment the last one is dead the digger opens it, with no further wait.
            {
                var rig = new Rig();
                MapRecord m = rig.Map(A, 3);
                rig.Dig(A, m);
                ChestRecord chest = rig.Book.FindChest(m.Id);
                rig.World.Players[A] = new Position(chest.X + 2f, 40f, chest.Z);
                rig.World.Alive.Add(chest.Id);
                OpenResult guarded = rig.Book.Open(A, chest.Id, l => true);
                rig.World.Alive.Remove(chest.Id);
                OpenResult after = rig.Book.Open(A, chest.Id, l => true);
                check(guarded.Key == TreasureRules.KeyGuarded && after.Status == OpenStatus.Ok, "Z71", "a guardian alive keeps the chest shut; with the last guardian dead the digger opens it at once",
                    $"guarded {guarded.Key}, then {after.Status}");
            }

            // Z72: the guardians come about two seconds after the chest appears (not eight): a named constant, due = appearance + 2 s.
            {
                double delay = TreasureRules.GuardianDelaySeconds, due = TreasureRules.GuardianDueAt(100.0);
                check(delay >= 1.5 && delay <= 2.5 && Math.Abs(due - (100.0 + delay)) < 1e-9, "Z72", "the guardians are due about two seconds after the chest appears", $"delay {delay:0.0} s, a chest at t 100 brings them at {due:0.0}");
            }

            // Z73: nothing of the rise is left in the code the game runs: no rise constant in the book, no refusal key, no climbing in the chest component, the server places the
            // chest by ChestFootHeight (the rig has no game, so it reads the sources), and the words are gone from every language's file.
            {
                string root = null;
                for (string dir = AppDomain.CurrentDomain.BaseDirectory; dir != null && root == null; dir = Path.GetDirectoryName(dir))
                    if (File.Exists(Path.Combine(dir, "Quests", "Treasure", "TreasureBook.cs"))) root = dir;
                if (root == null) check(false, "Z73", "no rise is left in the treasure code: NOT ASSESSED, shown as a failure so that it is not read as a pass", "no Quests\\Treasure above the rig");
                else
                {
                    string book = File.ReadAllText(Path.Combine(root, "Quests", "Treasure", "TreasureBook.cs"));
                    string chestSrc = File.ReadAllText(Path.Combine(root, "Quests", "Treasure", "TreasureChest.cs"));
                    string game = File.ReadAllText(Path.Combine(root, "Quests", "Treasure", "TreasureGame.cs"));
                    string rules = File.ReadAllText(Path.Combine(root, "Quests", "Treasure", "TreasureRules.cs"));
                    int languagesWithRising = 0, languages = 0;
                    foreach (string f in Directory.GetFiles(Path.Combine(root, "Translations"), "quests.json", SearchOption.AllDirectories))
                    {
                        languages++;
                        if (File.ReadAllText(f).Contains("qst_tr_rising")) languagesWithRising++;
                    }
                    bool clean = !book.Contains("RiseSeconds") && !rules.Contains("KeyRising") && !chestSrc.Contains("void Update") && !chestSrc.Contains("ApplyRise") && !game.Contains("RiseSeconds")
                                 && game.Contains("TreasureGround.ChestFootHeight(") && game.Contains("TreasureRules.GuardianDueAt(") && languages == 10 && languagesWithRising == 0;
                    check(clean, "Z73", "no rise is left in the code: no rise time, no refusal key or words in the ten languages, no climbing in the chest; the server places the chest by its buried height and the guardians by their two-second delay",
                        $"book has RiseSeconds {book.Contains("RiseSeconds")}, rules has KeyRising {rules.Contains("KeyRising")}, chest climbs {chestSrc.Contains("ApplyRise")}, {languagesWithRising} of {languages} language files still say it");
                }
            }
        }

        static MemWire Skip(byte[] bytes)
        {
            var wire = new MemWire(bytes);
            wire.ReadByte();   // the protocol
            wire.ReadByte();   // the kind
            return wire;
        }

        static string FindLibs(params string[] parts)
        {
            // QUEST_LIBS_TOOLS names the libs-Tools folder directly (the mutation driver's temp copy has no libs-Tools beside it and no junction to one)
            string env = Environment.GetEnvironmentVariable("QUEST_LIBS_TOOLS");
            if (!string.IsNullOrEmpty(env) && Directory.Exists(env))
            {
                string q = Path.Combine(new[] { env }.Concat(parts).ToArray());
                if (File.Exists(q)) return q;
            }
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 10 && dir != null; i++)
            {
                string libs = Path.Combine(dir, "libs-Tools");
                if (Directory.Exists(libs))
                {
                    string p = Path.Combine(new[] { libs }.Concat(parts).ToArray());
                    if (File.Exists(p)) return p;
                }
                dir = Path.GetDirectoryName(dir);
            }
            return null;
        }
    }
}
