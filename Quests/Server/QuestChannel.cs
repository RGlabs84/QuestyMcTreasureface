using System;
using System.Collections.Generic;
using System.Text;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Server
{
    // THE QUEST CHANNEL, WITH NO GAME IN IT (milestone 2, slice 2). The frames both halves send, the server's decoding of a
    // request and its resending of what is still owed, and the client's handling of what the server sends. QuestServer and
    // ServerQuestSource are the thin layers that bring ZRpc, ZNet and the connection's player key to it; the offline rig
    // (tools/quest-offline/ChannelTests.cs) drives this file directly with in-memory frames and a fake pack.
    //
    // ONE METHOD EACH WAY, as before: QuestMod_C2S and QuestMod_S2C, each carrying one ZPackage. Every frame starts with two
    // bytes, the protocol (QuestRules.Protocol, 2) and a kind.
    //   client -> server: the kind is a QuestRequest. 1..10: a string id and an int (the old requests). 11 Taken, 12 Ack and 13 Kill:
    //                     the engine's own messages (Protocol.WriteTaken, WriteAck, WriteKill), which start with the engine's version.
    //                     Kind 13 was ADDED to protocol 2 (milestone 3), on purpose without a protocol bump. A server that does not know
    //                     it reads the frame as an old-style request (a string and an int) and ends in one of three harmless ways: the
    //                     read throws and the frame is dropped as Unreadable; the frame is over MaxRequestBytes and is dropped as TooLarge;
    //                     or it reads and QuestRules.Apply answers false for an unknown kind (the answer is then the usual state frame,
    //                     which a client takes for the documents it asked for). Nothing is credited, nothing throws into ZNet. And a client
    //                     of another version cannot connect at all: ServerSync refuses it at the door (ModInfo.Version, both ways).
    //   server -> client: the kind is a ServerFrame. State: the two documents. Take and Grants: the engine's own messages
    //                     (Protocol.WriteTake, Protocol.WriteGrants).
    // There is NO sender field in any frame: who sent it is the connection it came in on (hard rule 1).

    // The two halves of what a ZPackage does, as the engine's wire (IPackageWriter/IPackageReader) plus the one byte the
    // channel's own header needs. ZPackageWire adapts the game's ZPackage; the rig brings its own in-memory one.
    internal interface IFrameWriter : IPackageWriter
    {
        void WriteByte(byte value);
    }

    internal interface IFrameReader : IPackageReader
    {
        byte ReadByte();
    }

    // A frame not yet written: whoever sends it opens a ZPackage (or the rig's memory) and calls this.
    internal delegate void FrameWriter(IFrameWriter w);

    internal enum ServerFrame : byte
    {
        State = 1,      // available, the journal document, the dialog document
        Take = 2,       // a take request: take these items from your pack, and say whether you did
        Grants = 3,     // numbered rewards you have not acknowledged yet

        // What each giver has for you (milestone 4: marks, hover lines, the use key). ADDED to protocol 2 without a bump, on purpose, like request kind 13: the
        // number is 20 so a later milestone's frame kinds can use 4 to 19 without meeting it. A client that does not know the kind drops the frame as unreadable
        // (the last state stands) and the server's version handshake already refuses a client of another version, so the two never meet in practice.
        Marks = 20,
        Treasure = 21   // (21, not 20: milestone 4's Marks took 20 in parallel) a treasure maps' frame (milestone 5): a pin, a line of text as a token, a map used up (Treasure/TreasureFrames.cs)
    }

    // THE BYTES, written and read in one place.
    internal static class QuestFrames
    {
        // ---- client -> server ----

        public static void WriteRequest(IFrameWriter w, QuestRequest kind, string id, int arg)
        {
            w.WriteByte(QuestRules.Protocol);
            w.WriteByte((byte)kind);
            w.Write(id ?? "");
            w.Write(arg);
        }

        public static void WriteTaken(IFrameWriter w, string token, bool ok, string reason)
        {
            w.WriteByte(QuestRules.Protocol);
            w.WriteByte((byte)QuestRequest.Taken);
            Engine.Protocol.WriteTaken(w, token, ok, reason);
        }

        public static void WriteAck(IFrameWriter w, IList<string> ids)
        {
            w.WriteByte(QuestRules.Protocol);
            w.WriteByte((byte)QuestRequest.Ack);
            Engine.Protocol.WriteAck(w, ids);
        }

        // A creature this client owns died (milestone 3). The server treats every field as a pointer to check against its own copy.
        public static void WriteKill(IFrameWriter w, KillReport report)
        {
            w.WriteByte(QuestRules.Protocol);
            w.WriteByte((byte)QuestRequest.Kill);
            Engine.Protocol.WriteKill(w, report);
        }

        // ---- server -> client ----

        public static void WriteState(IFrameWriter w, bool available, string journal, string dialog)
        {
            w.WriteByte(QuestRules.Protocol);
            w.WriteByte((byte)ServerFrame.State);
            w.Write(available);
            w.Write(journal ?? "");
            w.Write(dialog ?? "");
        }

        // The table of what each giver has for this player (GiverMarks). An id, its kind, and for a marked object the ZDO it is. At most GiverMarks.MaxEntries.
        public static void WriteMarks(IFrameWriter w, MarkTable table)
        {
            w.WriteByte(QuestRules.Protocol);
            w.WriteByte((byte)ServerFrame.Marks);
            int count = Math.Min(table.Entries.Count, GiverMarks.MaxEntries);
            w.Write(count);
            for (int i = 0; i < count; i++)
            {
                MarkEntry e = table.Entries[i];
                w.Write(e.Id);
                w.WriteByte(e.Kind);
                w.Write(e.HasZdo);
                if (e.HasZdo)
                {
                    w.Write(e.ZdoUser);
                    w.Write(unchecked((int)e.ZdoId));
                }
            }
        }

        public static List<MarkEntry> ReadMarks(IFrameReader r)
        {
            int count = r.ReadInt();
            if (count < 0 || count > GiverMarks.MaxEntries) throw new ProtocolException("a marks frame of " + count + " entries");
            var list = new List<MarkEntry>(count);
            for (int i = 0; i < count; i++)
            {
                string id = r.ReadString();
                byte kind = r.ReadByte();
                bool hasZdo = r.ReadBool();
                long user = 0;
                uint zid = 0;
                if (hasZdo)
                {
                    user = r.ReadLong();
                    zid = unchecked((uint)r.ReadInt());
                }
                if (string.IsNullOrEmpty(id) || id.Length > QuestRules.MaxIdLength || !GiverKind.HasWork(kind)) continue;   // an entry no honest server writes: left out, the rest still reads
                list.Add(new MarkEntry { Id = id, Kind = kind, HasZdo = hasZdo, ZdoUser = user, ZdoId = zid });
            }
            return list;
        }

        public static void WriteTake(IFrameWriter w, TakeRequest take)
        {
            w.WriteByte(QuestRules.Protocol);
            w.WriteByte((byte)ServerFrame.Take);
            Engine.Protocol.WriteTake(w, take);
        }

        public static void WriteGrants(IFrameWriter w, IList<Grant> grants)
        {
            w.WriteByte(QuestRules.Protocol);
            w.WriteByte((byte)ServerFrame.Grants);
            Engine.Protocol.WriteGrants(w, grants);
        }
    }

    internal enum RequestStatus
    {
        Handled,        // read and decided (the decision may well have been a refusal); the answer frames are in Frames
        OverBudget,     // too many requests from this player: dropped, not answered
        TooLarge,       // far larger than any honest frame: dropped
        WrongProtocol,  // the first byte is not QuestRules.Protocol (a protocol-1 client): dropped before anything else is read
        Unreadable,     // the bytes did not read as the frame they claimed to be: dropped
        NoPlayer        // there is no player key (the connection has no platform id): dropped
    }

    internal sealed class RequestResult
    {
        public RequestStatus Status;
        public QuestRequest Kind;
        public byte FoundProtocol;
        public bool Accepted;                 // the book did what was asked (false is a refusal, and a refusal is silent)
        public KillReport Kill;               // a Kill request, decoded: the caller hands it to the KillRegistry with the player key; nothing is decided here
        public Treasure.TreasureRequest Treasure;   // a Treasure request, decoded (milestone 5): the caller hands it to the treasure maps with the player key; nothing is decided here
        public string Why = "";
        public readonly List<FrameWriter> Frames = new List<FrameWriter>();
    }

    // What the server says about one player's documents: the state frame's content.
    internal struct StateDocs
    {
        public bool Available;
        public string Journal, Dialog;
    }

    // THE SERVER'S HALF OF THE CHANNEL. It reads a request frame from a player the CONNECTION identified, applies it to the book
    // through QuestRules, and makes the answer: the two documents, plus whatever is owed and due (a take request, grants). It
    // owns the request budget and the resend clock. It trusts nothing in a frame: the book checks every id and every state.
    internal sealed class QuestChannelServer
    {
        // The longest frame read at all, and the longest an old-style request (an id and a number) can honestly be.
        public const int MaxFrameBytes = 16384;
        public const int MaxRequestBytes = 4 * QuestRules.MaxIdLength + 64;

        // The longest an honest kill report can be: a creature, a place and up to a few players' names (Protocol.ReadKill reads at most 64).
        public const int MaxKillBytes = 4096;

        // A grant frame holds at most this many grants (the reader's own bound, Protocol.ReadGrants): more are sent after the first
        // ones are acknowledged.
        public const int MaxGrantsPerFrame = 64;

        // HOW OFTEN WHAT IS OWED IS SENT AGAIN: every 5 seconds, until the client answers or acknowledges. The connection itself is
        // reliable, so a resend is only ever for a client that could not act yet (no character loaded, a loading screen) or that
        // reconnected. 5 s is the same beat as the client's own Hello retry (ServerQuestSource.AskEvery): the reward arrives within a
        // breath of the client being able to take it, and a client that never answers costs one small frame per 5 s, not a flood.
        public const double ResendSeconds = 5.0;

        private sealed class Sent
        {
            public string TakeToken;
            public double TakeAt;
            public string GrantIds;
            public double GrantsAt;
            public string MarksSig;   // the signature of the marks table last sent (null: none sent; an empty table is not worth a frame)
        }

        private readonly RequestBudget _budget;
        private readonly Func<double> _now;
        private readonly Dictionary<string, Sent> _sent = new Dictionary<string, Sent>(StringComparer.Ordinal);
        private readonly HashSet<string> _known = new HashSet<string>(StringComparer.Ordinal);

        // Called once with a reason when a document is too long to send (the caller decides how often to say so).
        public Action<string> Warn;

        /// <summary>Whether the table of what each giver has for the player is sent (Marks frames). On in the game; the channel checks that count frames exactly (group C)
        /// switch it off so they keep measuring the take request and the grants alone, and group N measures the marks.</summary>
        public bool SendMarks = true;

        public QuestChannelServer(Func<double> now, int budgetMax = 60, double budgetWindowSeconds = 10.0)
        {
            _now = now ?? throw new ArgumentNullException(nameof(now));
            _budget = new RequestBudget(budgetMax, budgetWindowSeconds, now);
        }

        // ---- a request ------------------------------------------------------------------------------------------------------

        // One request frame from `player`, the key the connection made (never a field of the frame). `counted` is false only for
        // the host's own player, who has no connection to flood. The budget counts EVERY frame, the new kinds included.
        public RequestResult Handle(IQuestBook book, string player, IFrameReader r, int size, bool counted = true)
        {
            var result = new RequestResult();
            if (string.IsNullOrEmpty(player) || r == null) { result.Status = RequestStatus.NoPlayer; return result; }
            if (counted && !_budget.Allow(player)) { result.Status = RequestStatus.OverBudget; return result; }
            if (size > MaxFrameBytes) { result.Status = RequestStatus.TooLarge; return result; }

            try
            {
                byte protocol = r.ReadByte();
                if (protocol != QuestRules.Protocol)
                {
                    result.Status = RequestStatus.WrongProtocol;
                    result.FoundProtocol = protocol;
                    return result;
                }

                var kind = (QuestRequest)r.ReadByte();
                result.Kind = kind;
                switch (kind)
                {
                    case QuestRequest.Taken:
                    {
                        if (!Engine.Protocol.Accept(r, out int found)) throw new ProtocolException("the engine's message is version " + found);
                        Engine.Protocol.ReadTaken(r, out string token, out bool ok, out string reason);
                        result.Accepted = QuestRules.Taken(book, player, token, ok, reason);
                        break;
                    }
                    case QuestRequest.Ack:
                    {
                        if (!Engine.Protocol.Accept(r, out int found)) throw new ProtocolException("the engine's message is version " + found);
                        List<string> ids = Engine.Protocol.ReadIds(r);
                        result.Accepted = QuestRules.Ack(book, player, ids) > 0;
                        break;
                    }
                    case QuestRequest.Kill:
                    {
                        if (size > MaxKillBytes) { result.Status = RequestStatus.TooLarge; return result; }
                        if (!Engine.Protocol.Accept(r, out int found)) throw new ProtocolException("the engine's message is version " + found);
                        result.Kill = Engine.Protocol.ReadKill(r);
                        result.Accepted = true;   // read; the server's own checks come next (KillRegistry), and they are not the channel's
                        break;
                    }
                    case QuestRequest.Treasure:
                    {
                        if (size > Treasure.TreasureFrames.MaxRequestBytes) { result.Status = RequestStatus.TooLarge; return result; }
                        result.Treasure = Treasure.TreasureFrames.ReadRequest(r);
                        result.Accepted = true;   // read; the treasure maps' own checks come next (TreasureBook), and they are not the channel's
                        break;
                    }
                    default:
                    {
                        if (size > MaxRequestBytes) { result.Status = RequestStatus.TooLarge; return result; }
                        string id = r.ReadString();
                        int arg = r.ReadInt();
                        result.Accepted = QuestRules.Apply(book, player, kind, id, arg);
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                // A frame that cannot be read is dropped. Nothing a client sends may throw into ZNet's update.
                result.Status = RequestStatus.Unreadable;
                result.Why = ex.Message;
                return result;
            }

            // From here the player has spoken our protocol: what is owed to them may be sent without being asked.
            _known.Add(player);
            if (result.Kind == QuestRequest.Hello) _sent.Remove(player);   // just arrived: whatever is owed is due at once

            result.Status = RequestStatus.Handled;
            if (result.Kind == QuestRequest.Kill) return result;   // a kill report is not answered: whoever it credits is told when the server credits them
            if (result.Kind == QuestRequest.Treasure) return result;   // a treasure request is answered by the treasure maps' own frame (TreasureServer), not by the documents
            result.Frames.Add(StateFrame(State(book, player)));
            result.Frames.AddRange(Due(book, player));
            return result;
        }

        // The host's own player speaks without a frame (QuestServer.HandleLocal); it still counts as having spoken.
        public void MarkKnown(string player)
        {
            if (!string.IsNullOrEmpty(player)) _known.Add(player);
        }

        // ---- the answer -----------------------------------------------------------------------------------------------------

        public StateDocs State(IQuestBook book, string player)
        {
            return new StateDocs
            {
                Available = book != null,
                Journal = Document(book?.JournalJson(player)),
                Dialog = Document(book?.DialogJson(player))
            };
        }

        public static FrameWriter StateFrame(StateDocs s) => w => QuestFrames.WriteState(w, s.Available, s.Journal, s.Dialog);

        // "" on the wire means "none". A document too long to be honest is not sent.
        private string Document(string json)
        {
            if (string.IsNullOrEmpty(json)) return "";
            if (json.Length <= QuestRules.MaxDocumentChars) return json;
            Warn?.Invoke($"a quest document of {json.Length} characters was not sent (the cap is {QuestRules.MaxDocumentChars})");
            return "";
        }

        // WHAT IS OWED AND DUE FOR THIS PLAYER: a take request still waiting for an answer and unacknowledged grants, each sent when
        // it is new or when ResendSeconds have passed since it was last sent, and never once the player has answered or acknowledged.
        // Only a player who has spoken to the server in this protocol is sent anything unasked (a client without the mod would
        // only drop it).
        public List<FrameWriter> Due(IQuestBook book, string player)
        {
            var frames = new List<FrameWriter>();
            if (book == null || string.IsNullOrEmpty(player) || !_known.Contains(player)) return frames;

            double now = _now();
            if (!_sent.TryGetValue(player, out Sent sent)) _sent[player] = sent = new Sent();

            TakeRequest take = book.PendingTake(player);
            if (take == null) sent.TakeToken = null;
            else if (!string.Equals(take.Token, sent.TakeToken, StringComparison.Ordinal) || now - sent.TakeAt >= ResendSeconds)
            {
                sent.TakeToken = take.Token;
                sent.TakeAt = now;
                frames.Add(w => QuestFrames.WriteTake(w, take));
            }

            List<Grant> grants = book.UnackedGrants(player);
            if (grants == null || grants.Count == 0) sent.GrantIds = null;
            else
            {
                if (grants.Count > MaxGrantsPerFrame) grants = grants.GetRange(0, MaxGrantsPerFrame);
                var ids = new StringBuilder();
                foreach (Grant g in grants) ids.Append(g.Id).Append(',');
                string signature = ids.ToString();
                if (!string.Equals(signature, sent.GrantIds, StringComparison.Ordinal) || now - sent.GrantsAt >= ResendSeconds)
                {
                    sent.GrantIds = signature;
                    sent.GrantsAt = now;
                    List<Grant> send = grants;
                    frames.Add(w => QuestFrames.WriteGrants(w, send));
                }
            }

            // What each giver has for this player: sent when it differs from what was last sent, and never again until it does (the connection is reliable).
            MarkTable marks = SendMarks ? (book as IGiverMarkSource)?.MarksFor(player) : null;
            if (marks != null && !string.Equals(marks.Signature, sent.MarksSig ?? MarkTable.EmptySignature, StringComparison.Ordinal))
            {
                sent.MarksSig = marks.Signature;
                frames.Add(w => QuestFrames.WriteMarks(w, marks));
            }
            return frames;
        }

        public void Forget(string player)
        {
            if (player == null) return;
            _budget.Forget(player);
            _sent.Remove(player);
            _known.Remove(player);
        }

        public void Clear()
        {
            _budget.Clear();
            _sent.Clear();
            _known.Clear();
        }
    }

    internal enum ServerFrameStatus
    {
        State,          // the two documents arrived (Available, Journal, Dialog)
        Take,           // a take request was handled; Replies holds the answer
        Grants,         // grants were handled; Replies holds the acknowledgement (when anything was applied)
        Marks,          // the table of what each giver has for this player arrived (Marks)
        Treasure,       // a treasure maps' frame arrived (Treasure holds it); the client shows it
        WrongProtocol,  // the first byte is not ours: dropped
        Unreadable      // the bytes did not read as the frame they claimed to be: dropped
    }

    internal sealed class ClientResult
    {
        public ServerFrameStatus Status;
        public byte FoundProtocol;
        public string Why = "";

        // State
        public bool Available;
        public string Journal, Dialog;

        // Marks
        public List<MarkEntry> Marks;
        // Treasure (milestone 5)
        public Treasure.TreasureNote Treasure;

        // Take and Grants: the frames to send back, and the texts the player should see (a refusal's reason, in the player's language).
        public readonly List<FrameWriter> Replies = new List<FrameWriter>();
        public readonly List<string> Said = new List<string>();
        public int Applied, NotApplied;
    }

    // THE CLIENT'S HALF OF THE CHANNEL. What the server sends is the server's word; the work of taking items and applying rewards
    // is the player's own pack's (IQuestPack), which says no when it cannot. This decides nothing: it passes the server's list to
    // the pack and reports what the pack answered.
    internal sealed class QuestChannelClient
    {
        // The answers already given to take requests, by token, so a take request sent AGAIN (the server resends until it hears an
        // answer) is answered the same way and never takes the items twice.
        private const int RememberTokens = 16;

        private sealed class Answer
        {
            public bool Ok;
            public string Reason;
        }

        private readonly Dictionary<string, Answer> _answers = new Dictionary<string, Answer>(StringComparer.Ordinal);
        private readonly Queue<string> _order = new Queue<string>();

        // `pack` is QuestPacks.Current. A frame is handled whole or dropped: a ProtocolException or a read error leaves nothing half-done
        // (the take and the apply happen only after the whole frame has been read).
        public ClientResult Handle(IQuestPack pack, IFrameReader r)
        {
            var result = new ClientResult();
            try
            {
                byte protocol = r.ReadByte();
                if (protocol != QuestRules.Protocol)
                {
                    result.Status = ServerFrameStatus.WrongProtocol;
                    result.FoundProtocol = protocol;
                    return result;
                }

                var kind = (ServerFrame)r.ReadByte();
                switch (kind)
                {
                    case ServerFrame.State:
                        result.Status = ServerFrameStatus.State;
                        result.Available = r.ReadBool();
                        result.Journal = r.ReadString();
                        result.Dialog = r.ReadString();
                        return result;

                    case ServerFrame.Marks:
                        result.Status = ServerFrameStatus.Marks;
                        result.Marks = QuestFrames.ReadMarks(r);
                        return result;

                    case ServerFrame.Take:
                    {
                        if (!Engine.Protocol.Accept(r, out int found)) throw new ProtocolException("the engine's message is version " + found);
                        TakeRequest take = Engine.Protocol.ReadTake(r);
                        result.Status = ServerFrameStatus.Take;
                        HandleTake(pack ?? NoPack.Instance, take, result);
                        return result;
                    }

                    case ServerFrame.Treasure:
                        result.Status = ServerFrameStatus.Treasure;
                        result.Treasure = Treasure.TreasureFrames.ReadNote(r);
                        return result;

                    case ServerFrame.Grants:
                    {
                        if (!Engine.Protocol.Accept(r, out int found)) throw new ProtocolException("the engine's message is version " + found);
                        List<Grant> grants = Engine.Protocol.ReadGrants(r);
                        result.Status = ServerFrameStatus.Grants;
                        HandleGrants(pack ?? NoPack.Instance, grants, result);
                        return result;
                    }

                    default:
                        throw new ProtocolException("unknown frame kind " + (byte)kind);
                }
            }
            catch (Exception ex)
            {
                result.Status = ServerFrameStatus.Unreadable;
                result.Why = ex.Message;
                result.Replies.Clear();
                return result;
            }
        }

        private void HandleTake(IQuestPack pack, TakeRequest take, ClientResult result)
        {
            string token = take.Token ?? "";
            if (!_answers.TryGetValue(token, out Answer answer))
            {
                bool ok;
                string reason;
                try
                {
                    ok = pack.TryTake(take.Takes, take.MayGive.Count > 0 ? take.MayGive : null, out reason);
                }
                catch (Exception ex)
                {
                    ok = false;
                    reason = "";
                    result.Why = ex.Message;
                }
                // Display text for the player, cut to the engine's text cap so the server's reader (which refuses a longer one, and with it the
                // whole frame) always hears the answer.
                if (reason != null && reason.Length > QuestRules.MaxReasonChars) reason = reason.Substring(0, QuestRules.MaxReasonChars);
                answer = new Answer { Ok = ok, Reason = ok ? "" : (reason ?? "") };
                Remember(token, answer);
                if (!ok && answer.Reason.Length > 0) result.Said.Add(answer.Reason);
            }

            Answer given = answer;
            result.Replies.Add(w => QuestFrames.WriteTaken(w, token, given.Ok, given.Reason));
        }

        private void Remember(string token, Answer answer)
        {
            _answers[token] = answer;
            _order.Enqueue(token);
            while (_order.Count > RememberTokens) _answers.Remove(_order.Dequeue());
        }

        private static void HandleGrants(IQuestPack pack, List<Grant> grants, ClientResult result)
        {
            var applied = new List<string>();
            foreach (Grant g in grants)
            {
                bool ok;
                try
                {
                    ok = pack.Apply(g, out string _);
                }
                catch (Exception ex)
                {
                    ok = false;
                    result.Why = ex.Message;
                }
                if (ok && !string.IsNullOrEmpty(g.Id)) applied.Add(g.Id);
                else result.NotApplied++;
            }
            result.Applied = applied.Count;
            if (applied.Count > 0) result.Replies.Add(w => QuestFrames.WriteAck(w, applied));
        }

        public void Reset()
        {
            _answers.Clear();
            _order.Clear();
        }
    }
}
