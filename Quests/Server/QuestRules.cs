using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Server
{
    // What a client may ask the server. One byte on the wire.
    internal enum QuestRequest : byte
    {
        Hello = 1,          // "I have just arrived": the server closes any dialog left from before, and answers with the documents
        Refresh = 2,        // "send me the documents again" (a time limit counts down on the server)
        OpenDialog = 3,
        CloseDialog = 4,
        Accept = 5,
        Decline = 6,
        Abandon = 7,
        TurnIn = 8,
        Track = 9,
        TestAdvance = 10,   // the test book only: move an objective on by one
        Taken = 11,         // the answer to a take request: "I took the items" or "I could not" (protocol 2; the body is the engine's Taken message)
        Ack = 12,           // "I applied these rewards" (protocol 2; the body is the engine's list of grant ids)
        Kill = 13,          // "a creature I own just died" (protocol 2, added with milestone 3; the body is the engine's KillReport). A pointer the server checks, never a fact: see KillRules.cs
        Treasure = 20       // a treasure map's request (protocol 2, added with milestone 5; the body is Treasure/TreasureFrames.cs: read a map, a blow of the pick, open a chest). Numbers 20 to 29 are the treasure maps'
    }

    internal enum KeyStatus
    {
        NoPlatform,
        NotReady,
        Ready
    }

    internal struct KeyResult
    {
        public KeyStatus Status;
        public string Key;
    }

    // THE SERVER'S RULES THAT NEED NO GAME: who a player is, what a request does to a book, and how many requests a player
    // may send. Pure, so the offline checks (tools/quest-offline) run them against the built DLL.
    internal static class QuestRules
    {
        // 2 since milestone 2, slice 2: the server can ask the client to take items (a take request) and send numbered rewards
        // (grants), and the client answers with Taken and Ack. A peer speaking 1 is refused: the first byte of every frame, in both
        // directions, is this number, and a frame that does not start with it is dropped before anything else is read.
        public const byte Protocol = 2;

        // The two method names on the connection. Neutral on purpose: they do not carry the mod's name.
        public const string ClientToServer = "QuestMod_C2S";
        public const string ServerToClient = "QuestMod_S2C";

        // The key the host's own player has in a single-player or hosted world, where there is no connection to prove anything
        // and nothing to prove: the player and the server are one program. Used with the test book; with the real book the host's own
        // player is keyed like anyone else (platform id of the local account and the local character's id), so q12 holds for the host too.
        public const string LocalPlayer = "local";

        public const int MaxIdLength = 240;          // the same cap the reader puts on an id (QuestJson.MaxShort)
        // The longest reason a client may give for "I could not": the engine's own text cap (Engine/Net/Protocol.cs, MaxText), which its reader
        // enforces too. The reason is DISPLAY TEXT from the client's pack in that player's language: it is never parsed and never a key.
        public const int MaxReasonChars = 4000;
        public const int MaxTokenLength = 128;       // a hand-in token is 34 characters; anything longer is not one

        public const int MaxDocumentChars = 400000;  // a document longer than this is not sent; the reader would cut it anyway

        // WHO A PLAYER IS, ON THE SERVER (hard rule 3). The key is made from the CONNECTION: the platform id the socket itself
        // reports (ZNetPeer.m_socket.GetHostName(), the id vanilla tests against the ban and admin lists: ZNet.cs:1005, 3010).
        // It is never taken from a packet. A routed RPC's sender id is whatever the client wrote
        // (libs-Tools/ROUTED-RPC-SENDER-AND-COMPANION-LINK-FACTS.md, section 1), and the character id a peer reports is its own
        // claim too (ZNet.RPC_CharacterID, ZNet.cs:2118), so neither can be a key. A connection with no platform id gets no key
        // and is served nothing. The test book keys by this alone; the real book splits it per character (CharacterKeyOf, owner's q12).
        public static string PlayerKeyOf(string platformId)
        {
            if (string.IsNullOrWhiteSpace(platformId)) return null;
            string id = platformId.Trim();
            return id.Length > 128 ? null : "p:" + id;
        }

        // WHO A CHARACTER IS, ON THE SERVER (owner's answer q12: progress belongs to the character). The key is the connection's platform
        // id (above) plus the character's own id, "p:<platform id>:<character id>".
        //
        // WHAT A CLIENT CAN AND CANNOT CLAIM. The platform id comes from the SOCKET, so a client cannot choose it: it is the account
        // the server's own handshake let in. The character id is read from the character's ZDO (the id vanilla writes into it,
        // ZDOVars.s_playerID), and WHICH character an account plays is that account's own business. A client may therefore name
        // any character id it likes (it can make a new character, or play another of its own), and the only thing that buys it is
        // a record under ITS OWN platform id: "p:<its platform id>:<any id>". Another account's records all start with that other
        // account's platform id, which no client can write. So one account can reach exactly its own characters' records and
        // never another account's, whatever it claims. (The ids are safe to join with ':': the character id is always the last part and
        // always a whole number, which can be negative: vanilla makes it as a string hash plus a random number, Utils.GenerateUID, so
        // zero is the only value that means "not set". Read from the right, "p:Steam_1:23" and a platform id that itself contains ':'
        // can never collide.)
        //
        // Null when there is no platform id or no character id (zero is vanilla's "not set").
        public static string CharacterKeyOf(string platformId, long characterId)
        {
            string account = PlayerKeyOf(platformId);
            if (account == null || characterId == 0) return null;
            return account + ":" + characterId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // The character id a connection may use, from what the SERVER holds. `peerUid` is the connection's own id (ZNetPeer.m_uid, set by
        // the server). The character ZDOID a peer reports is the peer's OWN claim (ZNet.RPC_CharacterID, ZNet.cs:2118, stores any id the
        // client sends), so the ZDO that id names is used only when the server's own record says THIS peer owns it (ZDO.GetOwner() is the
        // owning peer's uid). A peer that points at somebody else's character gets 0, which is "not ready": no key, no answer.
        public static long CharacterIdFrom(long peerUid, long zdoOwner, long playerId)
        {
            if (peerUid == 0 || zdoOwner != peerUid || playerId == 0) return 0;
            return playerId;
        }

        // What a connection is, before anything it asked is answered.
        //   NoPlatform: the socket has no platform id: served nothing (as before).
        //   NotReady:   the platform id is there but the character is not known yet (its ZDO arrives after the peer is otherwise ready:
        //               ZNet.RPC_CharacterID, libs-Tools/PLAYER-IDENTITY-FACTS.md section 7). The request is NOT applied and NOT answered:
        //               the wire has no "not ready" frame and does not need one, because the client asks again (a Hello every 5 seconds,
        //               ServerQuestSource.AskEvery) until a state arrives. No state changes meanwhile.
        //   Ready:      Key is the key to serve.
        public static KeyResult Resolve(string platformId, long characterId, bool perCharacter)
        {
            string account = PlayerKeyOf(platformId);
            if (account == null) return new KeyResult { Status = KeyStatus.NoPlatform };
            if (!perCharacter) return new KeyResult { Status = KeyStatus.Ready, Key = account };
            string key = CharacterKeyOf(platformId, characterId);
            return key == null ? new KeyResult { Status = KeyStatus.NotReady } : new KeyResult { Status = KeyStatus.Ready, Key = key };
        }

        // What one request does. True when the book changed (or when there is simply something to answer: Hello, Refresh).
        // False is a refusal, and a refusal is not an error: the documents sent back are just unchanged. Nothing in here
        // trusts the request: the book checks every id and every state for itself.
        public static bool Apply(IQuestBook book, string player, QuestRequest kind, string id, int arg)
        {
            if (book == null || string.IsNullOrEmpty(player)) return false;
            if (id != null && id.Length > MaxIdLength) return false;

            switch (kind)
            {
                case QuestRequest.Hello:
                    book.CloseDialog(player);
                    return true;
                case QuestRequest.Refresh:
                    return true;
                case QuestRequest.OpenDialog:
                    return book.OpenDialog(player, id);
                case QuestRequest.CloseDialog:
                    return book.CloseDialog(player);
                case QuestRequest.Accept:
                    return book.Accept(player, id);
                case QuestRequest.Decline:
                    return book.Decline(player, id);
                case QuestRequest.Abandon:
                    return book.Abandon(player, id);
                case QuestRequest.TurnIn:
                    return book.TurnIn(player, id, arg);
                case QuestRequest.Track:
                    return book.Track(player, id, arg != 0);
                case QuestRequest.TestAdvance:
                    return book is TestQuestBook test && test.Advance(player);
                default:
                    return false;   // Taken, Ack and Kill carry more than an id and a number: they go through the channel's own cases
            }
        }

        // The client's answer to a take request. HARD RULE 2: this is a CLAIM the server cannot verify, because a player's
        // inventory lives on the player's machine ("I took five hides" may be a lie). What limits it is the engine, not this
        // method: the book only hears it for a quest the server already judged ready, against the single-use token the server
        // issued to THIS player, inside the grace window, and the key `player` comes from the connection (so another player's
        // token is useless). A client that lies gains exactly what it could already do by not playing the quest honestly,
        // and a client that tells the truth and arrives late loses its items (the engine says so: tests K9, K16, K18).
        public static bool Taken(IQuestBook book, string player, string token, bool ok, string reason)
        {
            if (book == null || string.IsNullOrEmpty(player)) return false;
            if (string.IsNullOrEmpty(token) || token.Length > MaxTokenLength) return false;
            if (reason == null) reason = "";
            if (reason.Length > MaxReasonChars) reason = reason.Substring(0, MaxReasonChars);
            return book.Taken(player, token, ok, reason);
        }

        // The client's acknowledgement of rewards it applied. The book only drops ids that are THIS player's own and still owed,
        // so another player's ids, made-up ids and an id twice change nothing. Returns how many left the ledger.
        public static int Ack(IQuestBook book, string player, IList<string> ids)
        {
            if (book == null || string.IsNullOrEmpty(player) || ids == null || ids.Count == 0) return 0;
            var own = new List<string>(ids.Count);
            foreach (string id in ids)
                if (!string.IsNullOrEmpty(id) && id.Length <= MaxIdLength) own.Add(id);
            return own.Count == 0 ? 0 : book.Ack(player, own);
        }
    }

    // How many requests one player may send: at most `max` in any `window` seconds. A client that sends more is not kicked
    // and not answered; the extra requests are dropped. A window's own clicks are a handful a minute and the refresh is one
    // every ten seconds, so the cap is far from anything a real player does.
    internal sealed class RequestBudget
    {
        private readonly int _max;
        private readonly double _window;
        private readonly Func<double> _now;
        private readonly Dictionary<string, Queue<double>> _sent = new Dictionary<string, Queue<double>>(StringComparer.Ordinal);

        public RequestBudget(int max, double windowSeconds, Func<double> now)
        {
            _max = max;
            _window = windowSeconds;
            _now = now;
        }

        public bool Allow(string player)
        {
            if (string.IsNullOrEmpty(player)) return false;
            if (!_sent.TryGetValue(player, out Queue<double> times)) _sent[player] = times = new Queue<double>();

            double now = _now();
            while (times.Count > 0 && now - times.Peek() >= _window) times.Dequeue();
            if (times.Count >= _max) return false;

            times.Enqueue(now);
            return true;
        }

        public void Forget(string player)
        {
            if (player != null) _sent.Remove(player);
        }

        public void Clear() => _sent.Clear();
    }
}
