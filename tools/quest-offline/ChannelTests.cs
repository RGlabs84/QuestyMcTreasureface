// C: the quest channel at protocol 2 (Quests\Server\QuestChannel.cs), with no game. The SERVER half is the real one (QuestChannelServer
// reading real frames, QuestRules, the real EngineQuestBook behind IQuestBook, stand-in connections that are just a player key);
// the CLIENT half is the real QuestChannelClient with a FAKE IQuestPack standing in for the player's pack. Every frame crosses as
// BYTES (the same layout a ZPackage writes), so the wire is exercised, not just the objects.
//   C1-C9    a whole collect quest from accept to reward acknowledged, and what the server refuses on the way
//   C10-C16  resending: a reward until acknowledged and not after, a take request until answered and not twice taken
//   C17-C22  protocol 1 and bad frames, the request budget, the test book, a long ledger
//   C23-C27  the client's half with a pack that cannot, a pack that throws, a pack that does half
//   C28-C29  the adapter on the game's own ZPackage (loaded from libs-Tools when the rig can find it)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using QuestMod.Offline.Engine;
using QuestMod.Quests;
using QuestMod.Quests.Engine;
using QuestMod.Quests.Server;
using JournalQuest = QuestMod.Quests.JournalQuest;

namespace QuestMod.Offline
{
    internal static class ChannelTests
    {
        const string Hides = "meadowstead_tanner_hides";

        // ---- the bytes: an in-memory frame, laid out the way a ZPackage lays it out (BinaryWriter, strings with a 7-bit length) ------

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

        static MemWire Reading(byte[] b) => new MemWire(b);

        // ---- the player's pack, as a fake ---------------------------------------------------------------------------------------

        sealed class FakePack : IQuestPack
        {
            public readonly Dictionary<string, int> Inv = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly List<string> Applied = new List<string>();
            public bool CanApply = true, Room = true, Throws;
            public int TakeCalls, ApplyCalls;
            public string LastRefusal = "";
            public int OnlyApply = int.MaxValue;   // apply at most this many grants per call batch (the rest answer false)
            int _appliedThisFrame;

            public int Count(string prefab, int quality, bool exact) => Inv.TryGetValue(prefab, out int n) ? n : 0;

            public bool TryTake(IList<GrantLine> takes, IList<GrantLine> mayGive, out string reason)
            {
                TakeCalls++;
                if (Throws) throw new InvalidOperationException("the pack broke");
                reason = "";
                foreach (GrantLine l in takes)
                    if (Count(l.Name, l.Quality, l.Exact) < l.Count) { reason = "you do not carry " + l.Count + " " + l.Name; LastRefusal = reason; return false; }
                if (mayGive != null && !Room) { reason = "your pack is full"; LastRefusal = reason; return false; }
                foreach (GrantLine l in takes)
                    if (!l.Keep) Inv[l.Name] -= l.Count;
                return true;
            }

            public bool Apply(Grant grant, out string reason)
            {
                ApplyCalls++;
                reason = "";
                if (Throws) throw new InvalidOperationException("the pack broke");
                if (!CanApply) { reason = "no character yet"; return false; }
                if (Applied.Contains(grant.Id)) return true;                       // sent again: nothing the second time, still true
                if (_appliedThisFrame >= OnlyApply) { reason = "not now"; return false; }
                _appliedThisFrame++;
                foreach (GrantLine l in grant.Lines)
                    if (l.Kind == GrantKind.Item) Inv[l.Name] = Count(l.Name, 1, false) + l.Count;
                Applied.Add(grant.Id);
                return true;
            }

            public bool WasApplied(string grantId) => Applied.Contains(grantId);
            public void NewFrame() => _appliedThisFrame = 0;
        }

        // ---- a server with a book, and a way to cross frames ---------------------------------------------------------------------

        sealed class World
        {
            public double T = 1000;
            public readonly FakeClock Clock = new FakeClock();
            public readonly EngineQuestBook Book;
            public readonly QuestChannelServer Srv;
            public readonly NpcInfo Tanner = Fixtures.Tanner;

            public World(LoadResult loaded)
            {
                var store = new QuestStore { World = "TestWorld", WorldUid = 1 };
                foreach (NpcInfo n in new[] { Fixtures.Herald, Fixtures.Huntmaster, Fixtures.Tanner })
                    store.BoundGivers[n.Id] = new BoundGiver { NpcId = n.Id, Role = n.Role, Town = n.Town, Name = n.Name, X = n.X, Y = n.Y, Z = n.Z };
                Book = new EngineQuestBook(loaded.Catalog, store, Clock, new ScriptedRandom(0.0));
                Srv = new QuestChannelServer(() => T) { SendMarks = false };   // group C counts take requests and grants frame by frame; the marks frame is group N's
            }

            public void Advance(double seconds)
            {
                T += seconds;
                Clock.Advance((int)seconds);
            }

            public RequestResult Send(string player, FrameWriter f, bool counted = true)
            {
                byte[] b = Bytes(f);
                return Srv.Handle(Book, player, Reading(b), b.Length, counted);
            }

            public RequestResult Req(string player, QuestRequest kind, string id, int arg) => Send(player, x => QuestFrames.WriteRequest(x, kind, id, arg));

            // Accept the hides quest at the tanner and hand it in: the answer carries the take request.
            public RequestResult ToTakeRequest(string player)
            {
                Req(player, QuestRequest.Hello, "", 0);
                Req(player, QuestRequest.OpenDialog, Tanner.Id, 0);
                Req(player, QuestRequest.Accept, Hides, 0);
                return Req(player, QuestRequest.TurnIn, Hides, 0);
            }

            public int Due(string player) => Srv.Due(Book, player).Count;
        }

        // Crosses frames between the server and ONE client until nothing more moves: each server frame goes to the client, each answer
        // the client makes goes back to the server, and what the server answers to that goes to the client again.
        static int Cross(World w, string player, QuestChannelClient client, FakePack pack, IEnumerable<FrameWriter> first, List<ClientResult> seen = null)
        {
            var queue = new Queue<FrameWriter>(first);
            int frames = 0;
            while (queue.Count > 0 && frames < 40)
            {
                FrameWriter frame = queue.Dequeue();
                frames++;
                pack.NewFrame();
                ClientResult result = client.Handle(pack, Reading(Bytes(frame)));
                seen?.Add(result);
                foreach (FrameWriter reply in result.Replies)
                {
                    RequestResult answered = w.Send(player, reply);
                    if (answered.Status == RequestStatus.Handled)
                        foreach (FrameWriter f in answered.Frames) queue.Enqueue(f);
                }
            }
            return frames;
        }

        static QuestJournal Journal(IQuestBook book, string player)
        {
            string json = book.JournalJson(player);
            return json != null && QuestJson.TryParseJournal(json, out QuestJournal j, out _) ? j : null;
        }

        static bool Done(IQuestBook book, string player, string quest) => Journal(book, player)?.Done.Any(q => q.Id == quest) == true;
        static bool Active(IQuestBook book, string player, string quest) => Journal(book, player)?.Find(quest) != null;

        static ServerFrame KindOf(FrameWriter f) => (ServerFrame)Bytes(f)[1];

        static string Kinds(List<FrameWriter> frames) => frames.Count == 0 ? "none" : string.Join("+", frames.Select(f => KindOf(f).ToString()));

        // A stand-in for a book with a long ledger.
        sealed class LongLedgerBook : IQuestBook
        {
            public readonly List<Grant> Owed = new List<Grant>();
            public string Name => "a long ledger";
            public int QuestCount => 0;
            public string JournalJson(string player) => null;
            public string DialogJson(string player) => null;
            public bool OpenDialog(string player, string giverId) => false;
            public bool CloseDialog(string player) => false;
            public bool Accept(string player, string questId) => false;
            public bool Decline(string player, string questId) => false;
            public bool Abandon(string player, string questId) => false;
            public bool TurnIn(string player, string questId, int rewardChoice) => false;
            public bool Track(string player, string questId, bool on) => false;
            public void Forget(string player) { }
            public TakeRequest PendingTake(string player) => null;
            public bool Taken(string player, string token, bool ok, string reason) => false;
            public List<Grant> UnackedGrants(string player) => new List<Grant>(Owed);
            public int Ack(string player, IEnumerable<string> ids) => Owed.RemoveAll(g => ids.Contains(g.Id));
        }

        internal static void Run(Action<bool, string, string, string> check)
        {
            LoadResult loaded = Fixtures.LoadShipped();
            string A = QuestRules.PlayerKeyOf("Steam_1"), B = QuestRules.PlayerKeyOf("Steam_2");

            // ---- C1-C9: a whole collect quest, across the frames ---------------------------------------------------------------
            check(QuestRules.Protocol == 2 && (byte)QuestRequest.Taken == 11 && (byte)QuestRequest.Ack == 12, "C1",
                "the channel speaks protocol 2, and the two new requests are kinds 11 and 12", $"protocol {QuestRules.Protocol}, Taken {(byte)QuestRequest.Taken}, Ack {(byte)QuestRequest.Ack}");

            var w = new World(loaded);
            var packA = new FakePack();
            packA.Inv["DeerHide"] = 5;
            var cliA = new QuestChannelClient();

            RequestResult hello = w.Req(A, QuestRequest.Hello, "", 0);
            var seen = new List<ClientResult>();
            Cross(w, A, cliA, packA, hello.Frames, seen);
            check(hello.Status == RequestStatus.Handled && hello.Frames.Count == 1 && seen.Count == 1 && seen[0].Status == ServerFrameStatus.State && seen[0].Available && seen[0].Journal.Length > 0,
                "C2", "a Hello is answered with the documents alone when nothing is owed", $"{hello.Status}, frames {Kinds(hello.Frames)}, client read {seen.FirstOrDefault()?.Status}, journal {seen.FirstOrDefault()?.Journal?.Length} characters");

            w.Req(A, QuestRequest.OpenDialog, w.Tanner.Id, 0);
            bool took = w.Req(A, QuestRequest.Accept, Hides, 0).Accepted;
            RequestResult turnIn = w.Req(A, QuestRequest.TurnIn, Hides, 0);
            TakeRequest pending = w.Book.PendingTake(A);
            check(took && turnIn.Accepted && turnIn.Frames.Count == 2 && KindOf(turnIn.Frames[0]) == ServerFrame.State && KindOf(turnIn.Frames[1]) == ServerFrame.Take
                  && pending != null && Active(w.Book, A, Hides) && !Done(w.Book, A, Hides) && w.Book.UnackedGrants(A).Count == 0,
                "C3", "handing in a collect quest answers with the documents AND the take request, and nothing is paid yet",
                $"accepted {took}, hand-in {turnIn.Accepted}, frames {Kinds(turnIn.Frames)}, still active {Active(w.Book, A, Hides)}, owed {w.Book.UnackedGrants(A).Count}");

            seen.Clear();
            int crossed = Cross(w, A, cliA, packA, turnIn.Frames, seen);
            check(packA.TakeCalls == 1 && packA.Count("DeerHide", 1, false) == 0 && seen.Count(r => r.Status == ServerFrameStatus.Take) == 1 && seen.Any(r => r.Status == ServerFrameStatus.Take && r.Replies.Count == 1),
                "C4", "the client hands the take request to its pack once, the pack takes the five hides, and the client answers Taken",
                $"pack asked {packA.TakeCalls} time(s), hides left {packA.Count("DeerHide", 1, false)}, {crossed} frames crossed");
            check(Done(w.Book, A, Hides) && w.Book.PendingTake(A) == null, "C5", "the server finishes the quest on that Taken, and no take request is left standing",
                $"done {Done(w.Book, A, Hides)}, take pending {w.Book.PendingTake(A) != null}");
            check(packA.Applied.Count == 1 && packA.ApplyCalls == 1 && seen.Count(r => r.Status == ServerFrameStatus.Grants) == 1 && seen.Any(r => r.Status == ServerFrameStatus.Grants && r.Applied == 1),
                "C6", "the reward comes in the SAME exchange as one numbered grant, the pack applies it once", $"applied {string.Join(",", packA.Applied)}, apply calls {packA.ApplyCalls}");
            check(w.Book.UnackedGrants(A).Count == 0 && w.Due(A) == 0, "C7", "the client's Ack empties the ledger, and nothing is owed or due after it",
                $"owed {w.Book.UnackedGrants(A).Count}, due {w.Due(A)}");

            // C8: a Taken from the wrong player's key is refused, byte for byte the same frame the right player's key is heard on.
            var w2 = new World(loaded);
            RequestResult ask2 = w2.ToTakeRequest(A);
            string token2 = w2.Book.PendingTake(A)?.Token ?? "";
            byte[] takenBytes = Bytes(x => QuestFrames.WriteTaken(x, token2, true, ""));
            RequestResult fromB = w2.Srv.Handle(w2.Book, B, Reading(takenBytes), takenBytes.Length);
            bool stillA = w2.Book.PendingTake(A) != null && !Done(w2.Book, A, Hides) && w2.Book.UnackedGrants(A).Count == 0 && w2.Book.UnackedGrants(B).Count == 0;
            RequestResult fromA = w2.Srv.Handle(w2.Book, A, Reading(takenBytes), takenBytes.Length);
            check(token2.Length > 0 && fromB.Status == RequestStatus.Handled && !fromB.Accepted && stillA && fromA.Accepted && Done(w2.Book, A, Hides) && w2.Book.UnackedGrants(A).Count == 1 && w2.Book.UnackedGrants(B).Count == 0,
                "C8", "a Taken with A's token sent from B's connection is refused and pays nobody; the very same bytes from A's connection finish A's quest (the player is the connection, never the frame)",
                $"from B accepted {fromB.Accepted}, A's hand-in still waiting {stillA}; from A accepted {fromA.Accepted}, done {Done(w2.Book, A, Hides)}, owed A {w2.Book.UnackedGrants(A).Count} B {w2.Book.UnackedGrants(B).Count}");

            // C9: an Ack from another player does nothing; the owner's own Ack empties it; an unknown id does nothing.
            List<Grant> owed2 = w2.Book.UnackedGrants(A);
            byte[] ackBytes = Bytes(x => QuestFrames.WriteAck(x, owed2.Select(g => g.Id).ToList()));
            RequestResult ackB = w2.Srv.Handle(w2.Book, B, Reading(ackBytes), ackBytes.Length);
            bool kept = w2.Book.UnackedGrants(A).Count == 1;
            byte[] unknownBytes = Bytes(x => QuestFrames.WriteAck(x, new List<string> { "g-999999", new string('x', QuestRules.MaxIdLength + 1) }));
            RequestResult ackUnknown = w2.Srv.Handle(w2.Book, A, Reading(unknownBytes), unknownBytes.Length);
            bool keptAgain = w2.Book.UnackedGrants(A).Count == 1;
            RequestResult ackA = w2.Srv.Handle(w2.Book, A, Reading(ackBytes), ackBytes.Length);
            check(!ackB.Accepted && kept && !ackUnknown.Accepted && keptAgain && ackA.Accepted && w2.Book.UnackedGrants(A).Count == 0,
                "C9", "an Ack from another player, and an Ack of made-up ids, leave the reward owed; only its own player's Ack clears it",
                $"B's {ackB.Accepted} (owed {(kept ? 1 : 0)}), made-up {ackUnknown.Accepted} (owed {(keptAgain ? 1 : 0)}), A's {ackA.Accepted} (owed {w2.Book.UnackedGrants(A).Count})");

            // ---- C10-C16: resending ---------------------------------------------------------------------------------------------
            // A pack with no character yet cannot apply: the grant is not acknowledged, and comes again every five seconds, until it is.
            var w3 = new World(loaded);
            var pack3 = new FakePack { CanApply = false };
            pack3.Inv["DeerHide"] = 5;
            var cli3 = new QuestChannelClient();
            RequestResult ask3 = w3.ToTakeRequest(A);
            Cross(w3, A, cli3, pack3, ask3.Frames);
            bool owed3 = w3.Book.UnackedGrants(A).Count == 1 && pack3.Applied.Count == 0 && Done(w3.Book, A, Hides);
            check(QuestChannelServer.ResendSeconds == 5.0 && owed3, "C10", "a reward the pack could not apply is not acknowledged: the quest is finished and the reward stays owed",
                $"owed {w3.Book.UnackedGrants(A).Count}, applied {pack3.Applied.Count}, resend every {QuestChannelServer.ResendSeconds} s");

            w3.Advance(1); int d1 = w3.Due(A);
            w3.Advance(3.9); int d2 = w3.Due(A);
            w3.Advance(0.1); var frames5 = w3.Srv.Due(w3.Book, A);
            w3.Advance(4.9); int d4 = w3.Due(A);
            w3.Advance(0.1); var frames10 = w3.Srv.Due(w3.Book, A);
            check(d1 == 0 && d2 == 0 && frames5.Count == 1 && KindOf(frames5[0]) == ServerFrame.Grants && d4 == 0 && frames10.Count == 1,
                "C11", "an unacknowledged reward is sent again every five seconds, not sooner", $"at 1 s {d1}, 4.9 s {d2}, 5 s {frames5.Count}, 9.9 s {d4}, 10 s {frames10.Count} frame(s)");

            pack3.CanApply = true;
            seen.Clear();
            Cross(w3, A, cli3, pack3, frames10, seen);
            w3.Advance(5); int after5 = w3.Due(A);
            w3.Advance(60); int after65 = w3.Due(A);
            check(pack3.Applied.Count == 1 && w3.Book.UnackedGrants(A).Count == 0 && after5 == 0 && after65 == 0 && seen.Any(r => r.Status == ServerFrameStatus.Grants && r.Applied == 1),
                "C12", "once the pack applies it and the client acknowledges, the reward is never sent again", $"applied {pack3.Applied.Count}, owed {w3.Book.UnackedGrants(A).Count}, due 5 s later {after5}, 65 s later {after65}");

            // C13: a player who has never spoken this protocol is sent nothing unasked; a Hello makes what is owed due at once.
            var w4 = new World(loaded);
            var pack4 = new FakePack { CanApply = false };
            pack4.Inv["DeerHide"] = 5;
            var cli4 = new QuestChannelClient();
            Cross(w4, A, cli4, pack4, w4.ToTakeRequest(A).Frames);
            int strangerDue = w4.Due(B);
            w4.Advance(1);
            RequestResult reHello = w4.Req(A, QuestRequest.Hello, "", 0);
            check(strangerDue == 0 && reHello.Frames.Count == 2 && KindOf(reHello.Frames[1]) == ServerFrame.Grants,
                "C13", "a player who has not spoken is sent nothing unasked, and a returning player's Hello brings what is owed at once (a crash cannot lose a reward)",
                $"stranger due {strangerDue}; Hello 1 s after the last send answered {Kinds(reHello.Frames)}");

            // C14: a take request nobody answers is sent again every five seconds, the same token, and a late duplicate does not take twice.
            var w5 = new World(loaded);
            var pack5 = new FakePack();
            pack5.Inv["DeerHide"] = 5;
            var cli5 = new QuestChannelClient();
            RequestResult ask5 = w5.ToTakeRequest(A);   // this answer's take frame is lost: nobody delivers it
            string token5 = w5.Book.PendingTake(A)?.Token ?? "";
            w5.Advance(4.9); int t1 = w5.Due(A);
            w5.Advance(0.1); var again = w5.Srv.Due(w5.Book, A);
            check(t1 == 0 && again.Count == 1 && KindOf(again[0]) == ServerFrame.Take && ask5.Frames.Count == 2,
                "C14", "a take request nobody answered is sent again after five seconds, and not before", $"at 4.9 s {t1} frame(s), at 5 s {Kinds(again)}");

            seen.Clear();
            Cross(w5, A, cli5, pack5, again, seen);                   // answered
            var duplicate = ask5.Frames[1];                           // the first copy turns up late
            ClientResult dup = cli5.Handle(pack5, Reading(Bytes(duplicate)));
            RequestResult dupTaken = dup.Replies.Count == 1 ? w5.Send(A, dup.Replies[0]) : null;
            check(pack5.TakeCalls == 1 && pack5.Count("DeerHide", 1, false) == 0 && dup.Status == ServerFrameStatus.Take && dup.Replies.Count == 1 && dupTaken != null && !dupTaken.Accepted
                  && w5.Book.UnackedGrants(A).Count == 0 && packA.Applied.Count == 1 && pack5.Applied.Count == 1,
                "C15", "a take request that arrives twice takes the items ONCE (the client answers the same way), and the server hears the second answer as the spent token it is: nothing is paid twice",
                $"pack asked {pack5.TakeCalls} time(s), hides left {pack5.Count("DeerHide", 1, false)}, second answer accepted {dupTaken?.Accepted}, applied {pack5.Applied.Count}, token {token5.Length} chars");

            // C16: the take request is not offered in the last 30 seconds of its ten minutes, so an answer never arrives after the token died.
            var w6 = new World(loaded);
            w6.ToTakeRequest(A);
            w6.Advance(300); int mid = w6.Srv.Due(w6.Book, A).Count;
            w6.Advance(271); int late = w6.Srv.Due(w6.Book, A).Count;
            check(mid == 1 && late == 0 && w6.Book.PendingTake(A) == null, "C16", "a take request is sent again while it can still be answered, and no more once it is within 30 seconds of its end",
                $"at 300 s {mid} frame(s), at 571 s {late}, still offered {w6.Book.PendingTake(A) != null}");

            // ---- C17-C22: protocol 1, bad frames, the budget, the test book, a long ledger --------------------------------------
            var w7 = new World(loaded);
            byte[] v1Request = Bytes(x => { x.WriteByte(1); x.WriteByte((byte)QuestRequest.OpenDialog); x.Write(w7.Tanner.Id); x.Write(0); });
            RequestResult old = w7.Srv.Handle(w7.Book, A, Reading(v1Request), v1Request.Length);
            byte[] v1Accept = Bytes(x => { x.WriteByte(1); x.WriteByte((byte)QuestRequest.Accept); x.Write(Hides); x.Write(0); });
            RequestResult old2 = w7.Srv.Handle(w7.Book, A, Reading(v1Accept), v1Accept.Length);
            check(old.Status == RequestStatus.WrongProtocol && old.FoundProtocol == 1 && old.Frames.Count == 0 && old2.Status == RequestStatus.WrongProtocol && w7.Book.DialogJson(A) == null && !Active(w7.Book, A, Hides) && w7.Due(A) == 0,
                "C17", "a request in protocol 1 is dropped before anything is read or answered: no dialog opens, no quest is taken, nothing is sent back",
                $"{old.Status} (found {old.FoundProtocol}), frames {old.Frames.Count}, dialog {(w7.Book.DialogJson(A) == null ? "none" : "open")}");

            byte[] v1State = Bytes(x => { x.WriteByte(1); x.Write(true); x.Write("{}"); x.Write(""); });
            ClientResult v1Frame = new QuestChannelClient().Handle(new FakePack(), Reading(v1State));
            byte[] v3State = Bytes(x => { x.WriteByte(3); x.WriteByte(1); x.Write(true); x.Write("{}"); x.Write(""); });
            ClientResult v3Frame = new QuestChannelClient().Handle(new FakePack(), Reading(v3State));
            check(v1Frame.Status == ServerFrameStatus.WrongProtocol && v1Frame.FoundProtocol == 1 && v3Frame.Status == ServerFrameStatus.WrongProtocol && v1Frame.Replies.Count == 0 && v1Frame.Journal == null,
                "C18", "the client drops a server frame in protocol 1 (or 3) and shows nothing from it", $"{v1Frame.Status} (found {v1Frame.FoundProtocol}), {v3Frame.Status} (found {v3Frame.FoundProtocol})");

            // C19: bad frames: truncated, the engine's version wrong, a list far too long, far too large, no player. None changes anything.
            var w8 = new World(loaded);
            w8.ToTakeRequest(A);
            string tok8 = w8.Book.PendingTake(A).Token;
            byte[] good = Bytes(x => QuestFrames.WriteTaken(x, tok8, true, ""));
            byte[] cut = good.Take(good.Length - 3).ToArray();
            byte[] badVersion = Bytes(x => { x.WriteByte(QuestRules.Protocol); x.WriteByte((byte)QuestRequest.Taken); x.Write(7); x.Write(tok8); x.Write(true); x.Write(""); });
            byte[] manyIds = Bytes(x => { x.WriteByte(QuestRules.Protocol); x.WriteByte((byte)QuestRequest.Ack); x.Write(1); x.Write(100000); });
            byte[] huge = new byte[QuestChannelServer.MaxFrameBytes + 1];
            huge[0] = QuestRules.Protocol;
            var bad = new[] { cut, badVersion, manyIds }.Select(b => w8.Srv.Handle(w8.Book, A, Reading(b), b.Length)).ToList();
            RequestResult tooBig = w8.Srv.Handle(w8.Book, A, Reading(huge), huge.Length);
            RequestResult noPlayer = w8.Srv.Handle(w8.Book, null, Reading(good), good.Length);
            check(bad.All(r => r.Status == RequestStatus.Unreadable && r.Frames.Count == 0) && tooBig.Status == RequestStatus.TooLarge && noPlayer.Status == RequestStatus.NoPlayer
                  && w8.Book.PendingTake(A) != null && !Done(w8.Book, A, Hides),
                "C19", "a truncated frame, a wrong engine version, an absurd list, an oversize frame and a connection with no player key are all dropped, and the hand-in they touched still stands",
                $"{string.Join(", ", bad.Select(r => r.Status))}, {tooBig.Status}, {noPlayer.Status}; hand-in waiting {w8.Book.PendingTake(A) != null}");

            // C20: nothing in the frames names a sender: the new frames hold exactly the fields the engine wrote and nothing more.
            int takenLen = 2 + 4 + (1 + tok8.Length) + 1 + 1;                    // protocol, kind, engine version, token, ok, empty reason
            int ackLen = 2 + 4 + 4 + (1 + 6);                                    // protocol, kind, engine version, count, one id "g-0001"
            int reqLen = 2 + (1 + 5) + 4;                                        // protocol, kind, the id "hello", the number
            byte[] ackSample = Bytes(x => QuestFrames.WriteAck(x, new List<string> { "g-0001" }));
            byte[] reqSample = Bytes(x => QuestFrames.WriteRequest(x, QuestRequest.Track, "hello", 1));
            check(good.Length == takenLen && ackSample.Length == ackLen && reqSample.Length == reqLen, "C20", "no frame has a sender field: the Taken, Ack and request frames are exactly their own fields",
                $"Taken {good.Length} of {takenLen} bytes, Ack {ackSample.Length} of {ackLen}, request {reqSample.Length} of {reqLen}");

            // C21: the budget counts the new requests too: 60 in ten seconds, whatever their kind, then dropped; another player and later seconds are served.
            var w9 = new World(loaded);
            byte[] ackOne = Bytes(x => QuestFrames.WriteAck(x, new List<string> { "g-000001" }));
            byte[] takenOne = Bytes(x => QuestFrames.WriteTaken(x, "a-token", false, "no"));
            int handled = 0, dropped = 0;
            for (int i = 0; i < 70; i++)
            {
                byte[] b = i % 3 == 0 ? ackOne : i % 3 == 1 ? takenOne : Bytes(x => QuestFrames.WriteRequest(x, QuestRequest.Refresh, "", 0));
                RequestResult r = w9.Srv.Handle(w9.Book, A, Reading(b), b.Length);
                if (r.Status == RequestStatus.Handled) handled++; else if (r.Status == RequestStatus.OverBudget) dropped++;
            }
            RequestResult otherPlayer = w9.Srv.Handle(w9.Book, B, Reading(takenOne), takenOne.Length);
            w9.Advance(10.5);
            RequestResult later = w9.Srv.Handle(w9.Book, A, Reading(ackOne), ackOne.Length);
            bool localFlood = Enumerable.Range(0, 200).All(_ => w9.Srv.Handle(w9.Book, QuestRules.LocalPlayer, Reading(takenOne), takenOne.Length, false).Status == RequestStatus.Handled);
            check(handled == 60 && dropped == 10 && otherPlayer.Status == RequestStatus.Handled && later.Status == RequestStatus.Handled && localFlood, "C21",
                "at most 60 requests in ten seconds are let through whatever their kind (Taken and Ack count), one player's flood costs another nothing, and the host's own player has no connection to flood",
                $"{handled} handled and {dropped} dropped of 70, other player {otherPlayer.Status}, 10.5 s later {later.Status}, host 200 of 200 {localFlood}");

            // C22: the test book, behind the same channel, owes nothing and hears no Taken or Ack; and Apply does not take the new kinds.
            var testBook = new TestQuestBook(() => w9.T);
            var srvT = new QuestChannelServer(() => w9.T);
            byte[] hi = Bytes(x => QuestFrames.WriteRequest(x, QuestRequest.Hello, "", 0));
            RequestResult helloT = srvT.Handle(testBook, A, Reading(hi), hi.Length);
            RequestResult takenT = srvT.Handle(testBook, A, Reading(takenOne), takenOne.Length);
            RequestResult ackT = srvT.Handle(testBook, A, Reading(ackOne), ackOne.Length);
            check(helloT.Frames.Count == 1 && !takenT.Accepted && !ackT.Accepted && takenT.Frames.Count == 1 && srvT.Due(testBook, A).Count == 0
                  && !QuestRules.Apply(testBook, A, QuestRequest.Taken, "a-token", 0) && !QuestRules.Apply(testBook, A, QuestRequest.Ack, "g-1", 0),
                "C22", "the test book sends no take request and owes no reward: Taken and Ack are refused and only the documents are answered",
                $"Hello {Kinds(helloT.Frames)}, Taken {takenT.Accepted}, Ack {ackT.Accepted}, due {srvT.Due(testBook, A).Count}");

            // C23: a ledger longer than one frame holds goes out 64 at a time, the next ones after the first are acknowledged.
            var longBook = new LongLedgerBook();
            for (int i = 1; i <= 70; i++) longBook.Owed.Add(new Grant { Id = "g-" + i.ToString("D6"), QuestId = "q", Lines = new List<GrantLine> { new GrantLine { Kind = GrantKind.Message, Name = "m" } } });
            var srvL = new QuestChannelServer(() => w9.T);
            byte[] hiL = Bytes(x => QuestFrames.WriteRequest(x, QuestRequest.Hello, "", 0));
            RequestResult helloL = srvL.Handle(longBook, A, Reading(hiL), hiL.Length);
            var packL = new FakePack();
            var cliL = new QuestChannelClient();
            var seenL = new List<ClientResult>();
            ClientResult first = cliL.Handle(packL, Reading(Bytes(helloL.Frames[1])));
            seenL.Add(first);
            byte[] ackL = Bytes(first.Replies[0]);
            RequestResult ackedL = srvL.Handle(longBook, A, Reading(ackL), ackL.Length);
            var next = ackedL.Frames.Where(f => KindOf(f) == ServerFrame.Grants).ToList();   // the answer to the Ack carries the next batch
            ClientResult second = next.Count == 1 ? cliL.Handle(packL, Reading(Bytes(next[0]))) : null;
            check(first.Status == ServerFrameStatus.Grants && first.Applied == 64 && longBook.Owed.Count == 6 && next.Count == 1 && second != null && second.Applied == 6 && packL.Applied.Count == 70,
                "C23", "70 rewards owed go out 64 at a time (the reader's own bound), and the other 6 follow at once when the first are acknowledged",
                $"first frame applied {first.Applied}, owed after {longBook.Owed.Count}, next frames {next.Count}, second applied {second?.Applied}, in all {packL.Applied.Count}");

            // ---- C24-C27: the client's half ----------------------------------------------------------------------------------
            // C24: a client with no pack code (NoPack) answers a take request "could not", with the pack's own reason, and the quest waits.
            var w10 = new World(loaded);
            RequestResult ask10 = w10.ToTakeRequest(A);
            var cli10 = new QuestChannelClient();
            ClientResult noPackAnswer = cli10.Handle(NoPack.Instance, Reading(Bytes(ask10.Frames[1])));
            RequestResult refused = w10.Send(A, noPackAnswer.Replies[0]);
            check(noPackAnswer.Status == ServerFrameStatus.Take && noPackAnswer.Said.SequenceEqual(new[] { "qst_pack_none" }) && !refused.Accepted && Active(w10.Book, A, Hides) && w10.Book.PendingTake(A) == null && w10.Book.UnackedGrants(A).Count == 0,
                "C24", "a client with no pack answers 'could not' with the pack's own reason (shown to the player), the quest stays active and nothing is paid",
                $"said '{string.Join("|", noPackAnswer.Said)}', server accepted {refused.Accepted}, quest still active {Active(w10.Book, A, Hides)}, owed {w10.Book.UnackedGrants(A).Count}");

            // C25: a pack that has not the items: the same, with its own words; and a pack with no room for the reward.
            var w11 = new World(loaded);
            RequestResult ask11 = w11.ToTakeRequest(A);
            var poor = new FakePack();
            poor.Inv["DeerHide"] = 2;
            ClientResult poorAnswer = new QuestChannelClient().Handle(poor, Reading(Bytes(ask11.Frames[1])));
            w11.Send(A, poorAnswer.Replies[0]);
            var w12 = new World(loaded);
            RequestResult ask12 = w12.ToTakeRequest(A);
            var full = new FakePack { Room = false };
            full.Inv["DeerHide"] = 5;
            ClientResult fullAnswer = new QuestChannelClient().Handle(full, Reading(Bytes(ask12.Frames[1])));
            w12.Send(A, fullAnswer.Replies[0]);
            check(poor.TakeCalls == 1 && poor.Count("DeerHide", 1, false) == 2 && poorAnswer.Said.Count == 1 && Active(w11.Book, A, Hides) && w11.Book.UnackedGrants(A).Count == 0
                  && full.Count("DeerHide", 1, false) == 5 && fullAnswer.Said.SequenceEqual(new[] { "your pack is full" }) && Active(w12.Book, A, Hides) && w12.Book.UnackedGrants(A).Count == 0,
                "C25", "a pack that lacks the items, or has no room for the reward, takes nothing, says why, and the quest waits unpaid", $"poor: '{string.Join("|", poorAnswer.Said)}', full: '{string.Join("|", fullAnswer.Said)}'");

            // C26: a pack that throws is a refusal, not a crash, and takes nothing; on a grant it is not acknowledged.
            var w13 = new World(loaded);
            RequestResult ask13 = w13.ToTakeRequest(A);
            var broken = new FakePack { Throws = true };
            ClientResult brokenTake = new QuestChannelClient().Handle(broken, Reading(Bytes(ask13.Frames[1])));
            RequestResult brokenSent = w13.Send(A, brokenTake.Replies[0]);
            byte[] grantFrame = Bytes(x => QuestFrames.WriteGrants(x, new List<Grant> { new Grant { Id = "g-000001", QuestId = "q", Lines = new List<GrantLine>() } }));
            ClientResult brokenGrant = new QuestChannelClient().Handle(broken, Reading(grantFrame));
            check(brokenTake.Status == ServerFrameStatus.Take && brokenTake.Replies.Count == 1 && !brokenSent.Accepted && Active(w13.Book, A, Hides) && brokenGrant.Status == ServerFrameStatus.Grants && brokenGrant.Replies.Count == 0 && brokenGrant.NotApplied == 1,
                "C26", "a pack that throws gives a refusal to a take request and no acknowledgement to a grant, and nothing escapes the client", $"take {brokenTake.Status}, replies {brokenTake.Replies.Count}; grant not applied {brokenGrant.NotApplied}, acknowledgements {brokenGrant.Replies.Count}");

            // C27: a pack that applies only some of the grants acknowledges only those.
            var halfPack = new FakePack { OnlyApply = 1 };
            byte[] twoGrants = Bytes(x => QuestFrames.WriteGrants(x, new List<Grant>
            {
                new Grant { Id = "g-000001", QuestId = "q", Lines = new List<GrantLine>() },
                new Grant { Id = "g-000002", QuestId = "q", Lines = new List<GrantLine>() }
            }));
            ClientResult half = new QuestChannelClient().Handle(halfPack, Reading(twoGrants));
            List<string> halfBack = half.Replies.Count == 1 ? ReadAckIds(half.Replies[0]) : null;
            check(half.Applied == 1 && half.NotApplied == 1 && half.Replies.Count == 1 && halfBack != null && halfBack.SequenceEqual(new[] { "g-000001" }),
                "C27", "a client acknowledges only the rewards its pack applied; the other stays owed", $"applied {half.Applied}, not applied {half.NotApplied}, acknowledged {(halfBack == null ? "?" : string.Join(",", halfBack))}");

            // C28: the reason of a refusal is display text and is capped at the engine's text cap: cut by the client before it is sent, and cut by the
            // server's rules if it is longer anyway (a frame the reader refuses would drop the whole answer, and the take request would stand).
            var w14 = new World(loaded);
            RequestResult ask14 = w14.ToTakeRequest(A);
            var longReason = new LongReasonPack(new string('r', 9000));
            ClientResult capped = new QuestChannelClient().Handle(longReason, Reading(Bytes(ask14.Frames[1])));
            RequestResult cappedSent = w14.Send(A, capped.Replies[0]);
            var recorder = new ReasonBook();
            bool direct = QuestRules.Taken(recorder, A, "tok", false, new string('z', 9000));
            check(capped.Replies.Count == 1 && capped.Said[0].Length == QuestRules.MaxReasonChars && cappedSent.Status == RequestStatus.Handled && w14.Book.PendingTake(A) == null
                  && recorder.Reason.Length == QuestRules.MaxReasonChars && direct && QuestRules.MaxReasonChars == 4000,
                "C28", "a refusal's reason is only display text and is cut to the engine's 4000-character cap on the client, and again by the server's rules; the answer is still heard",
                $"client sent {capped.Said[0].Length} characters, server status {cappedSent.Status}, hand-in cleared {w14.Book.PendingTake(A) == null}, rules passed on {recorder.Reason.Length}");

            // ---- C28-C29: the adapter on the game's own ZPackage ----------------------------------------------------------------
            ZPackageChecks(check, loaded);
        }

        // What an Ack frame holds, read back through the engine's own reader.
        static List<string> ReadAckIds(FrameWriter ack)
        {
            MemWire r = Reading(Bytes(ack));
            r.ReadByte();
            r.ReadByte();
            return QuestMod.Quests.Engine.Protocol.Accept(r, out _) ? QuestMod.Quests.Engine.Protocol.ReadIds(r) : null;
        }

        sealed class LongReasonPack : IQuestPack
        {
            readonly string _reason;
            public LongReasonPack(string reason) { _reason = reason; }
            public int Count(string prefab, int quality, bool exact) => 0;
            public bool TryTake(IList<GrantLine> takes, IList<GrantLine> mayGive, out string reason) { reason = _reason; return false; }
            public bool Apply(Grant grant, out string reason) { reason = ""; return false; }
            public bool WasApplied(string grantId) => false;
        }

        // A book that only remembers the reason it was given.
        sealed class ReasonBook : IQuestBook
        {
            public string Reason = "";
            public string Name => "a recorder";
            public int QuestCount => 0;
            public string JournalJson(string player) => null;
            public string DialogJson(string player) => null;
            public bool OpenDialog(string player, string giverId) => false;
            public bool CloseDialog(string player) => false;
            public bool Accept(string player, string questId) => false;
            public bool Decline(string player, string questId) => false;
            public bool Abandon(string player, string questId) => false;
            public bool TurnIn(string player, string questId, int rewardChoice) => false;
            public bool Track(string player, string questId, bool on) => false;
            public void Forget(string player) { }
            public TakeRequest PendingTake(string player) => null;
            public bool Taken(string player, string token, bool ok, string reason) { Reason = reason; return true; }
            public List<Grant> UnackedGrants(string player) => new List<Grant>();
            public int Ack(string player, IEnumerable<string> ids) => 0;
        }

        // ---- the adapter -------------------------------------------------------------------------------------------------------

        // The game's own ZPackage, loaded from libs-Tools by name (the rig does not reference the game's assembly): the adapter is run against the
        // real class, not a copy of it. Found by walking up from the built DLL; when it is not there the two lines are NOT ASSESSED, never a pass.
        static void ZPackageChecks(Action<bool, string, string, string> check, LoadResult loaded)
        {
            string valheim = FindValheimAssembly();
            if (valheim == null)
            {
                Console.WriteLine("NOT ASSESSED  C29  the adapter writes the same bytes as the layout the rig checks  (assembly_valheim.dll was not found above the built DLL)");
                Console.WriteLine("NOT ASSESSED  C30  a take request and its answer cross the game's own ZPackage through the adapter  (assembly_valheim.dll was not found above the built DLL)");
                return;
            }

            Assembly game;
            try
            {
                game = Assembly.LoadFrom(valheim);
                AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
                {
                    string name = new AssemblyName(e.Name).Name;
                    string path = Path.Combine(Path.GetDirectoryName(valheim), name + ".dll");
                    return File.Exists(path) ? Assembly.LoadFrom(path) : null;
                };
            }
            catch (Exception ex)
            {
                Console.WriteLine("NOT ASSESSED  C29  the adapter on the game's ZPackage  (" + ex.Message + ")");
                Console.WriteLine("NOT ASSESSED  C30  the adapter on the game's ZPackage  (" + ex.Message + ")");
                return;
            }

            Type zp = game.GetType("ZPackage");
            MethodInfo setPos = zp.GetMethod("SetPos");
            MethodInfo getArray = zp.GetMethod("GetArray");

            // The same frames, once through the rig's own layout and once through the adapter on a real ZPackage.
            var take = new TakeRequest { Token = "tok-123", QuestId = Hides, NpcId = "meadowstead.tanner" };
            take.Takes.Add(new GrantLine { Kind = GrantKind.Item, Name = "DeerHide", Count = 5, Quality = 1 });
            take.MayGive.Add(new GrantLine { Kind = GrantKind.Item, Name = "Coins", Count = 10, Quality = 1 });
            var grants = new List<Grant> { new Grant { Id = "g-000001", QuestId = Hides, Lines = new List<GrantLine> { new GrantLine { Kind = GrantKind.Item, Name = "Coins", Count = 10 } } } };
            var frames = new Dictionary<string, FrameWriter>
            {
                ["request"] = x => QuestFrames.WriteRequest(x, QuestRequest.TurnIn, Hides, 2),
                ["taken"] = x => QuestFrames.WriteTaken(x, "tok-123", false, "no hides"),
                ["ack"] = x => QuestFrames.WriteAck(x, new List<string> { "g-000001", "g-000002" }),
                ["state"] = x => QuestFrames.WriteState(x, true, "{\"journal\":1}", ""),
                ["take"] = x => QuestFrames.WriteTake(x, take),
                ["grants"] = x => QuestFrames.WriteGrants(x, grants)
            };

            var same = new List<string>();
            var differ = new List<string>();
            var notRun = new List<string>();
            foreach (var kv in frames)
            {
                try
                {
                    object pkg = Activator.CreateInstance(zp);
                    var wire = (IFrameWriter)Activator.CreateInstance(typeof(ZPackageWire), pkg);
                    kv.Value(wire);
                    byte[] real = (byte[])getArray.Invoke(pkg, null);
                    (real.SequenceEqual(Bytes(kv.Value)) ? same : differ).Add(kv.Key);
                }
                catch (MissingMethodException)
                {
                    // ZPackage.Write(float) calls BitConverter.SingleToInt32Bits, which the game's Mono has and .NET Framework (this rig's runtime) has not.
                    notRun.Add(kv.Key);
                }
            }
            check(differ.Count == 0 && same.Count == 4, "C29", "the adapter writes, on the game's own ZPackage, the very bytes the rig's layout writes (the request, Taken, Ack and State frames)",
                $"{same.Count} of 4 frames byte for byte equal{(differ.Count > 0 ? "; different: " + string.Join(",", differ) : "")}");
            if (notRun.Count > 0)
                Console.WriteLine($"NOT ASSESSED  C29b  the take and grants frames on the game's own ZPackage  ({string.Join(" and ", notRun)} hold floats, and ZPackage.Write(float) needs BitConverter.SingleToInt32Bits, which this rig's .NET Framework lacks; the adapter's float call, Write(float) and ReadFloat, is therefore not exercised on the real class here)");

            // The answer to a take request, end to end through the game's ZPackage for the parts that can run here: the client's Taken is
            // written to a real ZPackage and the server reads it from there; the server's State is written to one and the client reads it.
            var w = new World(loaded);
            string player = QuestRules.PlayerKeyOf("Steam_1");
            RequestResult ask = w.ToTakeRequest(player);
            var pack = new FakePack();
            pack.Inv["DeerHide"] = 5;
            ClientResult got = new QuestChannelClient().Handle(pack, Reading(Bytes(ask.Frames[1])));   // the take frame crosses the rig's own bytes (it holds floats)
            object clientPkg = Activator.CreateInstance(zp);
            got.Replies[0](ZWire(clientPkg));
            setPos.Invoke(clientPkg, new object[] { 0 });
            int size = ((byte[])getArray.Invoke(clientPkg, null)).Length;
            RequestResult done = w.Srv.Handle(w.Book, player, ZWire(clientPkg), size);
            object statePkg = Activator.CreateInstance(zp);
            done.Frames[0](ZWire(statePkg));
            setPos.Invoke(statePkg, new object[] { 0 });
            ClientResult state = new QuestChannelClient().Handle(pack, ZWire(statePkg));
            check(got.Status == ServerFrameStatus.Take && pack.TakeCalls == 1 && done.Status == RequestStatus.Handled && done.Accepted && Done(w.Book, player, Hides) && w.Book.UnackedGrants(player).Count == 1
                  && state.Status == ServerFrameStatus.State && state.Available && state.Journal.Length > 0,
                "C30", "the client's Taken is read by the server from the game's own ZPackage through the adapter and finishes the quest; the server's State is read back by the client from one",
                $"client {got.Status}, server {done.Status} accepted {done.Accepted}, done {Done(w.Book, player, Hides)}, owed {w.Book.UnackedGrants(player).Count}, state read {state.Status} ({state.Journal?.Length} characters)");
        }

        static ZWireBoth ZWire(object pkg) => new ZWireBoth((IFrameWriter)Activator.CreateInstance(typeof(ZPackageWire), pkg));

        // One object that is both halves, over one ZPackageWire made by reflection.
        sealed class ZWireBoth : IFrameWriter, IFrameReader
        {
            readonly ZPackageWire _w;
            public ZWireBoth(IFrameWriter w) { _w = (ZPackageWire)w; }
            public void WriteByte(byte v) => _w.WriteByte(v);
            public void Write(int v) => _w.Write(v);
            public void Write(long v) => _w.Write(v);
            public void Write(bool v) => _w.Write(v);
            public void Write(float v) => _w.Write(v);
            public void Write(string v) => _w.Write(v);
            public byte ReadByte() => _w.ReadByte();
            public int ReadInt() => _w.ReadInt();
            public long ReadLong() => _w.ReadLong();
            public bool ReadBool() => _w.ReadBool();
            public float ReadFloat() => _w.ReadFloat();
            public string ReadString() => _w.ReadString();
        }

        static string FindValheimAssembly()
        {
            // QUEST_LIBS_TOOLS names the libs-Tools folder directly (the mutation driver runs in a temp copy that has no libs-Tools beside it and, by the studio's
            // no-junction rule, no link to one)
            string env = Environment.GetEnvironmentVariable("QUEST_LIBS_TOOLS");
            if (!string.IsNullOrEmpty(env) && File.Exists(Path.Combine(env, "assembly_valheim.dll"))) return Path.Combine(env, "assembly_valheim.dll");
            string dir = Path.GetDirectoryName(typeof(QuestRules).Assembly.Location);
            for (int i = 0; i < 12 && dir != null; i++, dir = Path.GetDirectoryName(dir))
            {
                string candidate = Path.Combine(dir, "libs-Tools", "assembly_valheim.dll");
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }
    }
}
