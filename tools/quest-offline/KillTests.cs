// X: kills (milestone 3, owner's answer q07 "old-plus-death"), with no game. The decisions are the real ones (KillRegistry, KillCredit, the
// channel's frames, EngineQuestBook.CreditKill); the game's own facts are stood in for by a map of creatures and players (IKillWorld).
//   X1-X3    a kill the server saw counts for every attacker in range, and for nobody who is far, offline or never hit it
//   X4-X8    what counts for nobody: no such creature, the wrong prefab, still alive, too far from it, too late
//   X9-X11   whose word it is: another connection's report cannot credit someone else; a duplicate counts once
//   X12-X14  the numbers come from the server's own copy (place, level), the range is exact, the party hook
//   X15-X17  the wire: a kill frame, the request budget, a frame no server of ours would take, bytes in and credit out
//   X18-X19  the book: the rate cap, a kill no quest asks for
// What these cannot show (needs a game): the death hook, the destroy event, the ZDO reads, the real flags. The plan for those is the client
// autotest's kill phase and the two-player rig, both written by others.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QuestMod.Offline.Engine;
using QuestMod.Quests;
using QuestMod.Quests.Engine;
using QuestMod.Quests.Server;
using JournalQuest = QuestMod.Quests.JournalQuest;

namespace QuestMod.Offline
{
    internal static class KillTests
    {
        const string Q = "x_boars";
        static readonly string A = QuestRules.CharacterKeyOf("Steam_1", 100), B = QuestRules.CharacterKeyOf("Steam_2", 200),
            C = QuestRules.CharacterKeyOf("Steam_3", 300), D = QuestRules.CharacterKeyOf("Steam_4", 400);

        const string QuestFile = @"{ ""format"": 1, ""defaults"": { ""town"": ""meadowstead"", ""visibility"": ""hidden"" },
  ""givers"": { ""meadowstead_huntmaster"": { ""name"": ""The Huntmaster"", ""role"": ""Huntmaster@meadowstead"" } },
  ""quests"": [ { ""id"": ""x_boars"", ""title"": ""Boars"", ""giver"": ""meadowstead_huntmaster"",
    ""text"": { ""offer"": ""o"", ""progress"": ""p"", ""complete"": ""c"" },
    ""objectives"": [ { ""id"": ""boars"", ""kill"": { ""creature"": ""Boar"", ""count"": 60 } } ] } ] }";

        // ---- the world, as numbers --------------------------------------------------------------------------------------------------

        sealed class FakeWorld : IKillWorld
        {
            public readonly Dictionary<string, CreatureView> Creatures = new Dictionary<string, CreatureView>(StringComparer.Ordinal);
            public readonly Dictionary<string, PlayerView> Players = new Dictionary<string, PlayerView>(StringComparer.Ordinal);
            public double Now = 5000;

            public CreatureView Look(long user, uint id) => Creatures.TryGetValue(KillRules.KeyOf(user, id), out CreatureView c) ? c : null;
            public PlayerView Player(string key) => key != null && Players.TryGetValue(key, out PlayerView p) ? p : null;
            public IEnumerable<PlayerView> Online() => Players.Values;

            // A creature the server holds. Its ZDOID is (7, id).
            public CreatureView Add(uint id, string prefab, float x, float z, long owner, int stars = 0, params string[] attackers)
            {
                var c = new CreatureView { Prefab = prefab, Stars = stars, Site = new Position(x, 30f, z), OwnerPeer = owner };
                c.Attackers.AddRange(attackers);
                Creatures[KillRules.KeyOf(7, id)] = c;
                return c;
            }

            public void Die(uint id)
            {
                CreatureView c = Creatures[KillRules.KeyOf(7, id)];
                c.Gone = true;
                c.GoneAt = Now;
            }

            public PlayerView AddPlayer(string key, string name, long peer, uint charId, float x, float z)
            {
                var p = new PlayerView { Key = key, Name = name, Peer = peer, CharUser = peer, CharId = charId, At = new Position(x, 30f, z) };
                Players[key] = p;
                return p;
            }
        }

        // A report as a creature's owner would send it: the creature's id, what it says it is, and who it names (by character and by name).
        static KillReport Report(uint id, string prefab, params PlayerView[] named)
        {
            var r = new KillReport { Prefab = prefab, Level = 1, X = 0, Y = 0, Z = 0, ZdoUser = 7, ZdoId = id };
            foreach (PlayerView p in named) r.Attackers.Add(new KillAttacker { Name = p.Name, CharacterUser = p.CharUser, CharacterId = p.CharId });
            return r;
        }

        static string Who(IEnumerable<KillCreditEvent> credits) => credits.Count() == 0 ? "nobody" : string.Join("+", credits.Select(c => Short(c.Player)));
        static string Short(string key) => key == A ? "A" : key == B ? "B" : key == C ? "C" : key == D ? "D" : key;
        static bool Is(IEnumerable<KillCreditEvent> credits, params string[] keys) =>
            credits.Select(c => c.Player).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(keys.OrderBy(x => x, StringComparer.Ordinal));

        // ---- the book ----------------------------------------------------------------------------------------------------------------

        sealed class Rig
        {
            public readonly FakeClock Clock = new FakeClock();
            public readonly EngineQuestBook Book;
            public readonly LoadResult Loaded;

            public Rig()
            {
                Loaded = Fixtures.Load(QuestFile, null, "x-kills.json");
                var store = new QuestStore { World = "TestWorld", WorldUid = 1 };
                store.BoundGivers[Fixtures.Huntmaster.Id] = new BoundGiver { NpcId = Fixtures.Huntmaster.Id, Role = Fixtures.Huntmaster.Role, Town = Fixtures.Huntmaster.Town, Name = Fixtures.Huntmaster.Name, X = Fixtures.Huntmaster.X, Y = Fixtures.Huntmaster.Y, Z = Fixtures.Huntmaster.Z };
                Book = new EngineQuestBook(Loaded.Catalog, store, Clock, new ScriptedRandom(0.0));
                foreach (string p in new[] { A, B, C, D })
                {
                    Book.OpenDialog(p, Fixtures.Huntmaster.Id);
                    Book.Accept(p, Q);
                }
            }

            public int Have(string player)
            {
                string json = Book.JournalJson(player);
                if (json == null || !QuestJson.TryParseJournal(json, out QuestJournal j, out _)) return -1;
                JournalQuest q = j.Find(Q);
                return q == null ? -1 : q.Objectives[0].Have;
            }

            public int Apply(IEnumerable<KillCreditEvent> credits)
            {
                int moved = 0;
                foreach (KillCreditEvent c in credits) if (Book.CreditKill(c.Player, c.Prefab, c.Stars)) moved++;
                return moved;
            }
        }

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

        static byte[] KillBytes(KillReport r)
        {
            var w = new MemWire();
            QuestFrames.WriteKill(w, r);
            return w.ToArray();
        }

        static RequestResult Send(QuestChannelServer srv, IQuestBook book, string connection, byte[] bytes) =>
            srv.Handle(book, connection, new MemWire(bytes), bytes.Length);

        // ---- the checks -------------------------------------------------------------------------------------------------------------

        internal static void Run(Action<bool, string, string, string> check)
        {
            // X1: the plain kill. Two attackers the server's own copy shows, one of them far away; a third player who never hit it, close by.
            {
                var w = new FakeWorld();
                var rig = new Rig();
                w.AddPlayer(A, "Alice", 11, 100, 10, 0);
                w.AddPlayer(B, "Bob", 12, 200, 30, 0);
                w.AddPlayer(C, "Cara", 13, 300, 500, 0);   // hit it, then ran far off
                w.AddPlayer(D, "Dina", 14, 400, 5, 5);     // stood by and never hit it
                w.Add(1, "Boar", 0, 0, 11, 0, A, B, C);
                w.Die(1);
                var reg = new KillRegistry(w, () => w.Now);
                KillVerdict v = reg.Report(A, Report(1, "Boar"));
                int moved = rig.Apply(v.Credits);
                // Expectation changed 2026-12-13 with the owner's rule "radius from death, configable": every connected player within range of the death is credited, hit or no hit.
                check(v.Status == KillStatus.Counted && Is(v.Credits, A, B, D) && rig.Have(A) == 1 && rig.Have(B) == 1 && rig.Have(C) == 0 && rig.Have(D) == 1, "X1",
                    "a kill the server saw is credited to every connected player the server places within range of the death, hit or no hit (D never hit it and is credited); one outside range gets nothing though it hit (C)",
                    $"{v.Status}, credited {Who(v.Credits)} ({moved} quests moved); progress A {rig.Have(A)} B {rig.Have(B)} C {rig.Have(C)} (far) D {rig.Have(D)} (never hit it)");
            }

            // X2: the reporter's own "I hit it" is the one claim the server takes: a one-hit kill never syncs its flag.
            {
                var w = new FakeWorld();
                PlayerView a = w.AddPlayer(A, "Alice", 11, 100, 4, 4);
                w.Add(2, "Boar", 0, 0, 11, 0);   // no flag in the server's copy at all
                w.Die(2);
                var reg = new KillRegistry(w, () => w.Now);
                KillVerdict v = reg.Report(A, Report(2, "Boar", a));
                var w2 = new FakeWorld();
                w2.AddPlayer(A, "Alice", 11, 100, 4, 4);
                w2.Add(2, "Boar", 0, 0, 11, 0);
                w2.Die(2);
                KillVerdict none = new KillRegistry(w2, () => w2.Now).Report(A, Report(2, "Boar"));   // the owner names nobody
                // Expectation changed 2026-12-13 with the owner's rule "radius from death, configable": every connected player within range of the death is credited, hit or no hit.
                check(Is(v.Credits, A) && none.Status == KillStatus.Counted && Is(none.Credits, A), "X2",
                    "who a report names changes nothing: a report naming the reporter and one naming nobody both credit the player within range (a one-hit kill, no flag)",
                    $"self-claim: {Who(v.Credits)}; named nobody: {Who(none.Credits)}");
            }

            // X3: the same kill, reported while the creature is still there, then seen going: counted only at the death (the "plus death" of q07).
            {
                var w = new FakeWorld();
                var rig = new Rig();
                w.AddPlayer(A, "Alice", 11, 100, 10, 0);
                w.Add(3, "Boar", 0, 0, 11, 0, A);
                var reg = new KillRegistry(w, () => w.Now, () => new KillLimits { Range = 64f, WaitSeconds = 8 });
                KillVerdict v = reg.Report(A, Report(3, "Boar"));
                KillTick t0 = reg.Tick();
                int before = rig.Have(A);
                w.Now += 3;
                w.Die(3);
                KillTick t1 = reg.Tick();
                rig.Apply(t1.Credits);
                KillTick t2 = reg.Tick();
                check(v.Status == KillStatus.Waiting && t0.Credits.Count == 0 && before == 0 && Is(t1.Credits, A) && rig.Have(A) == 1 && t2.Credits.Count == 0 && reg.WaitingCount == 0, "X3",
                    "a report for a creature that is still there waits; the kill counts when the server sees the creature go, once",
                    $"first {v.Status}, credited before the death {t0.Credits.Count}, progress then {before}; after the death credited {Who(t1.Credits)}, progress {rig.Have(A)}; ticking again {t2.Credits.Count}, waiting {reg.WaitingCount}");
            }

            // X4: nothing there, wrong prefab.
            {
                var w = new FakeWorld();
                var rig = new Rig();
                w.AddPlayer(A, "Alice", 11, 100, 10, 0);
                w.Add(4, "Neck", 0, 0, 11, 0, A);
                w.Die(4);
                var reg = new KillRegistry(w, () => w.Now);
                KillVerdict noSuch = reg.Report(A, Report(99, "Boar"));
                KillVerdict wrong = reg.Report(A, Report(4, "Boar"));   // the server's copy is a Neck
                KillVerdict hostile = reg.Report(A, new KillReport { Prefab = "Boar", ZdoUser = 123456789L, ZdoId = 1 });   // a user number the server has never seen
                check(noSuch.Status == KillStatus.Refused && wrong.Status == KillStatus.Refused && hostile.Status == KillStatus.Refused && rig.Apply(noSuch.Credits.Concat(wrong.Credits).Concat(hostile.Credits)) == 0 && rig.Have(A) == 0, "X4",
                    "a report of a creature the server holds no copy of, or that is another kind than the report says, counts for nobody",
                    $"no such creature: {noSuch.Status} ({noSuch.Why}); wrong prefab: {wrong.Status} ({wrong.Why}); unknown user: {hostile.Status}; progress {rig.Have(A)}");
            }

            // X5: still alive for the whole wait: dropped, counts for nobody, even if it dies later.
            {
                var w = new FakeWorld();
                var rig = new Rig();
                w.AddPlayer(A, "Alice", 11, 100, 10, 0);
                w.Add(5, "Boar", 0, 0, 11, 0, A);
                var reg = new KillRegistry(w, () => w.Now, () => new KillLimits { Range = 64f, WaitSeconds = 8 });
                KillVerdict v = reg.Report(A, Report(5, "Boar"));
                w.Now += 7.5;
                KillTick early = reg.Tick();
                w.Now += 1;
                KillTick late = reg.Tick();
                w.Die(5);
                KillTick afterDeath = reg.Tick();
                rig.Apply(late.Credits);
                check(v.Status == KillStatus.Waiting && early.Dropped.Count == 0 && late.Dropped.Count == 1 && late.Credits.Count == 0 && afterDeath.Credits.Count == 0 && rig.Have(A) == 0 && reg.WaitingCount == 0 && reg.DroppedKills == 1, "X5",
                    "a report for a creature the server still sees after the wait is dropped and counts for nobody",
                    $"after 7.5 s dropped {early.Dropped.Count}; after 8.5 s dropped {late.Dropped.Count} ({(late.Dropped.Count > 0 ? late.Dropped[0] : "")}); credited {late.Credits.Count + afterDeath.Credits.Count}; progress {rig.Have(A)}");
            }

            // X6: too far. The reporter neither owns it nor stands near it; an owner far away is still the owner; a bystander near it is enough.
            {
                var w = new FakeWorld();
                // Distances changed 2026-12-13 with the 400 m reporter rule (LordsLadies): was 400 m against a 100 m rule.
                w.AddPlayer(A, "Alice", 11, 100, 500, 0);   // 500 m away, not the owner
                w.AddPlayer(B, "Bob", 12, 200, 500, 0);     // 500 m away, the owner
                w.AddPlayer(C, "Cara", 13, 300, 60, 0);     // 60 m away, not the owner
                w.Add(6, "Boar", 0, 0, 12, 0, A, B, C);
                w.Die(6);
                var reg = new KillRegistry(w, () => w.Now);
                KillVerdict far = reg.Report(A, Report(6, "Boar"));
                KillVerdict owner = reg.Report(B, Report(6, "Boar"));
                KillVerdict near = reg.Report(C, Report(6, "Boar"));
                check(far.Status == KillStatus.Refused && owner.Status == KillStatus.Counted && near.Status == KillStatus.Counted, "X6",
                    "a report from a player who neither owns the creature nor is within 400 m of it is refused; the owner, and a player near it, are heard",
                    $"far and not the owner: {far.Status} ({far.Why}); the owner (500 m off): {owner.Status}, credited {Who(owner.Credits)}; near: {near.Status}, credited {Who(near.Credits)}");
            }

            // X7: too late.
            {
                var w = new FakeWorld();
                w.AddPlayer(A, "Alice", 11, 100, 10, 0);
                w.Add(7, "Boar", 0, 0, 11, 0, A);
                w.Add(8, "Boar", 0, 0, 11, 0, A);
                w.Die(7);
                w.Now += 14;
                w.Die(8);
                w.Now += 5;   // 7 went 19 s ago, 8 went 5 s ago
                var reg = new KillRegistry(w, () => w.Now);
                KillVerdict late = reg.Report(A, Report(7, "Boar"));
                KillVerdict inTime = reg.Report(A, Report(8, "Boar"));
                check(late.Status == KillStatus.Refused && inTime.Status == KillStatus.Counted && Is(inTime.Credits, A), "X7",
                    "a report that comes more than 15 s after the creature went counts for nobody; one that comes sooner is counted",
                    $"19 s after: {late.Status} ({late.Why}); 5 s after: {inTime.Status}, credited {Who(inTime.Credits)}");
            }

            // X8: a reporter who is not a connected player.
            {
                var w = new FakeWorld();
                w.AddPlayer(A, "Alice", 11, 100, 10, 0);
                w.Add(9, "Boar", 0, 0, 11, 0, A);
                w.Die(9);
                var reg = new KillRegistry(w, () => w.Now);
                KillVerdict ghost = reg.Report(QuestRules.CharacterKeyOf("Steam_999", 9), Report(9, "Boar"));
                KillVerdict empty = reg.Report(A, new KillReport { Prefab = "", ZdoUser = 7, ZdoId = 9 });
                KillVerdict nothing = reg.Report(A, null);
                check(ghost.Status == KillStatus.Refused && empty.Status == KillStatus.Refused && nothing.Status == KillStatus.Refused, "X8",
                    "a report from a key that is no connected player, an empty report and no report count for nobody",
                    $"unknown reporter: {ghost.Status}; empty prefab: {empty.Status}; none: {nothing.Status}");
            }

            // X9: another player's connection cannot credit someone else. B reports a kill and names A (A's character id and A's name); the server's own copy
            // does not show A, so A gets nothing. B is credited only for B's own claim; naming A with A's id is not a claim of B's.
            {
                var w = new FakeWorld();
                var rig = new Rig();
                PlayerView a = w.AddPlayer(A, "Alice", 11, 100, 10, 0);
                PlayerView b = w.AddPlayer(B, "Bob", 12, 200, 12, 0);
                w.Add(10, "Boar", 0, 0, 12, 0);   // B owns it; no flags in the server's copy
                w.Die(10);
                var reg = new KillRegistry(w, () => w.Now);
                KillVerdict v = reg.Report(B, Report(10, "Boar", a));   // names A only
                rig.Apply(v.Credits);

                var w2 = new FakeWorld();
                PlayerView a2 = w2.AddPlayer(A, "Alice", 11, 100, 10, 0);
                w2.AddPlayer(B, "Bob", 12, 200, 12, 0);
                w2.Add(10, "Boar", 0, 0, 12, 0);
                w2.Die(10);
                PlayerView far2 = w2.AddPlayer(C, "Cara", 13, 300, 400, 0);                // far from the death
                KillVerdict both = new KillRegistry(w2, () => w2.Now).Report(B, Report(10, "Boar", a2, w2.Players[B], far2));   // names A, itself and the far C
                // Expectation changed 2026-12-13 with the owner's rule "radius from death, configable": every connected player within range of the death is credited, hit or no hit.
                check(v.Status == KillStatus.Counted && Is(v.Credits, A, B) && rig.Have(A) == 1 && rig.Have(B) == 1 && Is(both.Credits, A, B), "X9",
                    "a report cannot credit anyone the radius leaves out: B naming the far player C credits C nothing; who is credited is the server's own places (A and B are near)",
                    $"B names only A: credited {Who(v.Credits)}, progress A {rig.Have(A)} B {rig.Have(B)}; B names A, itself and C (400 m off): credited {Who(both.Credits)}");
            }

            // X10: duplicates count once: the same reporter twice; a second reporter adds only who is new; a player is never credited twice for one creature.
            {
                var w = new FakeWorld();
                var rig = new Rig();
                PlayerView a = w.AddPlayer(A, "Alice", 11, 100, 10, 0);
                PlayerView b = w.AddPlayer(B, "Bob", 12, 200, 20, 0);
                w.Add(11, "Boar", 0, 0, 11, 0, A);   // the server's copy shows A
                w.Die(11);
                var reg = new KillRegistry(w, () => w.Now);
                KillVerdict first = reg.Report(A, Report(11, "Boar", a));
                rig.Apply(first.Credits);
                KillVerdict again = reg.Report(A, Report(11, "Boar", a));            // the same player again
                KillVerdict second = reg.Report(B, Report(11, "Boar", a, b));         // another player: A already counted, B is new
                rig.Apply(second.Credits);
                KillVerdict third = reg.Report(B, Report(11, "Boar", a, b));          // B again
                // Expectation changed 2026-12-13 with the owner's rule "radius from death, configable": every connected player within range of the death is credited, hit or no hit.
                check(Is(first.Credits, A, B) && again.Status == KillStatus.Refused && second.Credits.Count == 0 && third.Status == KillStatus.Refused && rig.Have(A) == 1 && rig.Have(B) == 1, "X10",
                    "a creature counts once for a player however many times it is reported: the first report credits both near players, the same report again is refused, a second reporter credits nobody new",
                    $"first {Who(first.Credits)}; same again {again.Status}; second reporter {Who(second.Credits)}; B again {third.Status}; progress A {rig.Have(A)} B {rig.Have(B)}");
            }

            // X11: the same, while the creature still stands: two reports of it wait together and settle once.
            {
                var w = new FakeWorld();
                var rig = new Rig();
                PlayerView a = w.AddPlayer(A, "Alice", 11, 100, 10, 0);
                PlayerView b = w.AddPlayer(B, "Bob", 12, 200, 20, 0);
                w.Add(12, "Boar", 0, 0, 11, 0, A);
                var reg = new KillRegistry(w, () => w.Now);
                KillVerdict r1 = reg.Report(A, Report(12, "Boar", a));
                KillVerdict r2 = reg.Report(B, Report(12, "Boar", b));
                int waiting = reg.WaitingCount;
                w.Die(12);
                KillTick t = reg.Tick();
                rig.Apply(t.Credits);
                check(r1.Status == KillStatus.Waiting && r2.Status == KillStatus.Waiting && waiting == 1 && Is(t.Credits, A, B) && rig.Have(A) == 1 && rig.Have(B) == 1 && reg.CountedKills == 1, "X11",
                    "two reports of one creature that is still there wait as one case and are settled together at its death, each player once",
                    $"{r1.Status}, {r2.Status}, waiting cases {waiting}; at the death credited {Who(t.Credits)}, counted creatures {reg.CountedKills}");
            }

            // X12: place and level are the SERVER's: the report claims a place far from anyone and one star; the server's copy is next to the player and has two stars.
            {
                var w = new FakeWorld();
                var rig = new Rig();
                PlayerView a = w.AddPlayer(A, "Alice", 11, 100, 10, 0);
                w.Add(13, "Boar", 5, 5, 11, 2, A);
                w.Die(13);
                var reg = new KillRegistry(w, () => w.Now);
                KillReport lie = Report(13, "Boar", a);
                lie.X = 9000; lie.Z = 9000; lie.Level = 1;
                KillVerdict v = reg.Report(A, lie);
                check(Is(v.Credits, A) && v.Credits[0].Stars == 2, "X12", "the place and the level are the server's own copy's, not the report's: a report that lies about both still credits by what the server saw",
                    $"credited {Who(v.Credits)}, stars {(v.Credits.Count > 0 ? v.Credits[0].Stars.ToString() : "-")} (the report said 0 stars, 9000 m away)");
            }

            // X13: the range is exact: at the limit counts, past it does not; the setting is the range.
            {
                var w = new FakeWorld();
                w.AddPlayer(A, "Alice", 11, 100, 64f, 0);
                w.AddPlayer(B, "Bob", 12, 200, 64.5f, 0);
                w.Add(14, "Boar", 0, 0, 11, 0, A, B);
                w.Die(14);
                KillVerdict v = new KillRegistry(w, () => w.Now, () => new KillLimits { Range = 64f, WaitSeconds = 8 }).Report(A, Report(14, "Boar"));
                var w2 = new FakeWorld();
                w2.AddPlayer(A, "Alice", 11, 100, 64f, 0);
                w2.AddPlayer(B, "Bob", 12, 200, 64.5f, 0);
                w2.Add(14, "Boar", 0, 0, 11, 0, A, B);
                w2.Die(14);
                KillVerdict wide = new KillRegistry(w2, () => w2.Now, () => new KillLimits { Range = 100f, WaitSeconds = 8 }).Report(A, Report(14, "Boar"));
                check(Is(v.Credits, A) && Is(wide.Credits, A, B), "X13", "range 64 m credits a player at 64 m and not one at 64.5 m; with the setting at 100 m both are credited",
                    $"range 64: {Who(v.Credits)}; range 100: {Who(wide.Credits)}");
            }

            // X14: the party hook. By default the player alone; with a hook, a member in the party radius is credited too and a far one is not.
            {
                var w = new FakeWorld();
                w.AddPlayer(A, "Alice", 11, 100, 10, 0);
                w.AddPlayer(B, "Bob", 12, 200, 90, 0);      // Alice's partner, 90 m off: outside the attacker range, inside the party range
                w.AddPlayer(C, "Cara", 13, 300, 400, 0);    // Alice's partner, far off
                w.Add(15, "Boar", 0, 0, 11, 0, A);
                w.Die(15);
                // The radius is set to 64 m here (the default is 100 m since 2026-12-13): this line tests the party hook, so B must stand outside the
                // radius and inside the party range.
                var alone = new KillRegistry(w, () => w.Now, () => new KillLimits { Range = 64f, WaitSeconds = 8 });
                KillVerdict a1 = alone.Report(A, Report(15, "Boar"));
                var w2 = new FakeWorld();
                w2.AddPlayer(A, "Alice", 11, 100, 10, 0);
                w2.AddPlayer(B, "Bob", 12, 200, 90, 0);
                w2.AddPlayer(C, "Cara", 13, 300, 400, 0);
                w2.Add(15, "Boar", 0, 0, 11, 0, A);
                w2.Die(15);
                var party = new KillRegistry(w2, () => w2.Now, () => new KillLimits { Range = 64f, WaitSeconds = 8 }) { PartyOf = k => k == A ? new[] { A, B, C } : null };
                KillVerdict a2 = party.Report(A, Report(15, "Boar"));
                check(Is(a1.Credits, A) && Is(a2.Credits, A, B), "X14", "the party hook defaults to the player alone; with one, a party member within 100 m is credited and a far one is not",
                    $"no hook: {Who(a1.Credits)}; hook: {Who(a2.Credits)}");
            }

            // X15: the server's own process reports (it owned the creature): no connection, no claim, its own copy complete.
            {
                var w = new FakeWorld();
                var rig = new Rig();
                w.AddPlayer(A, "Alice", 11, 100, 10, 0);
                w.AddPlayer(B, "Bob", 12, 200, 400, 0);
                w.Add(16, "Boar", 0, 0, 0, 0, A, B);   // owned by the server (peer 0 is "none" here: the server's own is not a peer to be near)
                var reg = new KillRegistry(w, () => w.Now);
                KillVerdict wait = reg.Report(null, Report(16, "Boar"));
                w.Die(16);
                KillTick t = reg.Tick();
                rig.Apply(t.Credits);
                check(wait.Status == KillStatus.Waiting && Is(t.Credits, A) && rig.Have(A) == 1 && rig.Have(B) == 0, "X15",
                    "the server's own report (it owned the creature) also waits for the death and credits who its copy shows, in range",
                    $"{wait.Status}; credited {Who(t.Credits)}");
            }

            // X16: the wire. A kill frame goes through the channel as bytes; the channel decodes it, answers nothing, and decides nothing.
            {
                var w = new FakeWorld();
                var rig = new Rig();
                PlayerView a = w.AddPlayer(A, "Alice", 11, 100, 10, 0);
                PlayerView b = w.AddPlayer(B, "Bob", 12, 200, 12, 0);
                w.Add(17, "Boar", 0, 0, 12, 0);
                w.Die(17);
                var srv = new QuestChannelServer(() => w.Now);
                var reg = new KillRegistry(w, () => w.Now);

                // B's connection sends a report that names A. The channel hands the decoded report up; the caller pairs it with THE CONNECTION'S key (B).
                RequestResult r = Send(srv, rig.Book, B, KillBytes(Report(17, "Boar", a)));
                KillVerdict v = r.Kill != null ? reg.Report(B, r.Kill) : null;
                rig.Apply(v?.Credits ?? new List<KillCreditEvent>());
                bool decoded = r.Kill != null && r.Kill.Prefab == "Boar" && r.Kill.ZdoUser == 7 && r.Kill.ZdoId == 17 && r.Kill.Attackers.Count == 1 && r.Kill.Attackers[0].Name == "Alice";
                // Expectation changed 2026-12-13 with the owner's rule "radius from death, configable": every connected player within range of the death is credited, hit or no hit.
                check(r.Status == RequestStatus.Handled && r.Kind == QuestRequest.Kill && decoded && r.Frames.Count == 0 && v != null && Is(v.Credits, A, B) && rig.Have(A) == 1, "X16",
                    "a kill frame crosses as bytes, is decoded by the channel and answered with no frame; the reporter is the connection (B), and credit is the radius, not the names in the frame",
                    $"status {r.Status}, kind {r.Kind}, decoded {decoded}, frames answered {r.Frames.Count}, credited {(v == null ? "-" : Who(v.Credits))}, progress A {rig.Have(A)}");
            }

            // X17: the request budget counts kill reports; a kill frame too large is dropped; a frame of the old protocol is dropped.
            {
                var rig = new Rig();
                var w = new FakeWorld();
                var srv = new QuestChannelServer(() => w.Now);
                byte[] ok = KillBytes(Report(18, "Boar"));
                int handled = 0, over = 0;
                for (int i = 0; i < 70; i++)
                {
                    RequestResult r = Send(srv, rig.Book, A, ok);
                    if (r.Status == RequestStatus.Handled) handled++; else if (r.Status == RequestStatus.OverBudget) over++;
                }
                var big = new KillReport { Prefab = "Boar", ZdoUser = 7, ZdoId = 19 };
                for (int i = 0; i < 64; i++) big.Attackers.Add(new KillAttacker { Name = new string('N', 200), CharacterUser = i, CharacterId = (uint)i });
                byte[] bigBytes = KillBytes(big);
                RequestResult tooBig = Send(new QuestChannelServer(() => w.Now), rig.Book, B, bigBytes);
                byte[] old = (byte[])ok.Clone();
                old[0] = 1;   // protocol 1
                RequestResult wrong = Send(new QuestChannelServer(() => w.Now), rig.Book, B, old);
                check(handled == 60 && over == 10 && tooBig.Status == RequestStatus.TooLarge && tooBig.Kill == null && wrong.Status == RequestStatus.WrongProtocol && wrong.Kill == null, "X17",
                    "kill reports are counted by the request budget (60 in 10 s, the rest dropped), a kill frame over 4 KiB is dropped unread, and a frame of protocol 1 is dropped",
                    $"70 kill frames from one player: {handled} handled, {over} over the budget; {bigBytes.Length}-byte frame {tooBig.Status}; protocol 1 {wrong.Status}");
            }

            // X18: a kill frame no server of ours knows how to read (an unknown kind) is harmless: the same road an older server's `default` takes.
            {
                var rig = new Rig();
                var w = new FakeWorld();
                var srv = new QuestChannelServer(() => w.Now);
                byte[] bytes = KillBytes(Report(20, "Boar"));
                bytes[1] = 99;   // a kind this server has never heard of; the body is a kill report
                string seen;
                RequestResult r = null;
                try
                {
                    r = Send(srv, rig.Book, A, bytes);
                    seen = $"{r.Status}, kill decoded {(r.Kill != null ? "yes" : "no")}, accepted {r.Accepted}";
                }
                catch (Exception ex)
                {
                    seen = "THREW " + ex.GetType().Name;
                }
                bool applied = QuestRules.Apply(rig.Book, A, (QuestRequest)99, "Boar", 0);
                check(r != null && r.Kill == null && !r.Accepted && !applied && rig.Have(A) == 0, "X18",
                    "a frame of a kind the server does not know (what an older protocol-2 server sees of a kill report) is read as an old-style request, refused, and credits nothing",
                    seen + $"; QuestRules.Apply says {applied}; progress {rig.Have(A)}");
            }

            // X19: the book: a kill no active quest asks for changes nothing; the rate cap is 40 kills in 10 s per character.
            {
                var rig = new Rig();
                long rev = rig.Book.Revision;
                bool neck = rig.Book.CreditKill(A, "Neck", 0);
                bool unknown = rig.Book.CreditKill("p:Steam_77:9", "Boar", 0);   // a character with no quest
                int moved = 0;
                for (int i = 0; i < 45; i++) if (rig.Book.CreditKill(A, "Boar", 0)) moved++;
                int have = rig.Have(A);
                rig.Clock.Advance(11);
                bool later = rig.Book.CreditKill(A, "Boar", 0);
                int after = rig.Have(A);
                check(!neck && !unknown && moved == 39 && have == 39 && later && after == 40 && rig.Book.Revision > rev, "X19",
                    "a kill no quest asks for moves nothing; one character is credited at most 40 kills in 10 s, every credited kill counting toward the cap, the irrelevant Neck too (the rest are not counted); after the window it counts again",
                    $"a Neck {neck}, a character with no quest {unknown}; of 45 boars in one instant {moved} counted (progress {have}); 11 s later {later} (progress {after})");
            }

            // X20: the switch. Kill objectives are on in this build (the starter set's boars quest is served).
            {
                bool on = ServeRules.KillsAreCredited && ServeRules.IsKindActive(ObjectiveKind.Kill);
                check(on, "X20", "kill objectives are active: the starter set's kill quest is not switched off", $"KillsAreCredited {ServeRules.KillsAreCredited}, IsKindActive(Kill) {ServeRules.IsKindActive(ObjectiveKind.Kill)}");
            }

            // X21: the owner's defaults, "like BWH": a 100 m radius from the death (BlightedHeart, LordsLadies) and a 400 m reporter limit
            // (LordsLadies); and the setting's own default is the same figure.
            {
                var w = new FakeWorld();
                var rig = new Rig();
                w.AddPlayer(A, "Alice", 11, 100, 100f, 0);    // exactly 100 m: in
                w.AddPlayer(B, "Bob", 12, 200, 100.5f, 0);    // just past: out
                w.AddPlayer(C, "Cara", 13, 300, 399f, 0);     // a reporter just inside 400 m, not the owner
                w.AddPlayer(D, "Dina", 14, 400, 401f, 0);     // a reporter just past 400 m, not the owner
                w.Add(30, "Boar", 0, 0, 99, 0);
                w.Die(30);
                var reg = new KillRegistry(w, () => w.Now);
                KillVerdict tooFar = reg.Report(D, Report(30, "Boar"));
                KillVerdict v = reg.Report(C, Report(30, "Boar"));
                bool defaults = KillRules.DefaultRange == 100f && KillRules.ReporterNearMeters == 400f && KillLimits.Default.Range == 100f;
                check(defaults && tooFar.Status == KillStatus.Refused && v.Status == KillStatus.Counted && Is(v.Credits, A), "X21",
                    "the defaults are the owner's \"like BWH\": every player within 100 m of the death is credited (100 m in, 100.5 m out), and a non-owner reporter past 400 m is refused",
                    $"defaults range {KillRules.DefaultRange} m, reporter {KillRules.ReporterNearMeters} m; reporter at 401 m: {tooFar.Status}; reporter at 399 m: {v.Status}, credited {Who(v.Credits)}");
            }
        }
    }
}
