using System;
using System.Collections.Generic;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Server
{
    // THE REAL BOOK (PLAN.md milestone 2, first slice): an IQuestBook over the quest engine in Quests\Engine and its store.
    //
    // WHAT THIS SLICE IS. The server's half only, with no game type in it, so the offline rig can run whole quests through it:
    // quest files in, the engine's decisions, the two documents out, and the three things the test book never needed:
    //   - the two-step hand-in (the engine asks the client to take the items; the client answers "taken" or "could not"),
    //   - numbered rewards kept until the client says it applied them,
    //   - a kill credited to a player.
    // WIRED IN since slice 3: QuestServer builds one through QuestSession (Server/QuestSession.cs) when the server's setting Quest Book
    // is Files, over the quest folder and the world's own save file, with the per-character key (q12). Since slice 2 the channel carries
    // a take request, the grants and their answers (Server/QuestChannel.cs), through the IQuestBook methods this class implements.
    //
    // HARD RULE 3. `player` is the key QuestServer made from the connection. A giver is looked up by id in the server's own
    // directory, and (milestone 4) a dialog, an accept and a hand-in need the player within the server-owned reach of that giver: the player's place is
    // the SERVER's own (PlayerPosition, from the character ZDO the server's table says that peer owns) and the giver's is the directory's (a registered
    // person's post or its owner's live answer within 50 m of it; a marked object's own ZDO within 50 m of where it was bound). No place a client sends is used.
    // Where PlayerPosition is null (the offline fixtures) the check is off.
    //
    // WHAT A CLIENT'S "TAKEN" IS WORTH. A player's inventory lives on that player's machine, so "I took five hides out of my
    // pack" is the client's claim and the server cannot verify it. The engine limits what the claim can do: it is only heard
    // for a quest the SERVER already judged ready, against a single-use token the server issued, within a time window.
    // A quest changed hands, for QuestingQuestAPI's three events (QuestAccepted, QuestCompleted, QuestAbandoned). `Player` is the server's key for the character.
    internal sealed class QuestEvent
    {
        internal const string Accepted = "accepted", Completed = "completed", Abandoned = "abandoned";
        internal string Kind = "";
        internal string Player = "";
        internal string QuestId = "";
    }

    internal sealed class EngineQuestBook : IQuestBook, IGiverMarkSource
    {
        private readonly QuestEngine _engine;
        private readonly QuestStore _store;
        private readonly NpcDirectory _npcs;
        private readonly IClock _clock;
        private ClientCatalog _client;

        /// <summary>Goes up every time something the store keeps may have changed (a decision that was accepted, an acknowledgement, a new
        /// catalog, a name). The session saves when it moved: nothing is written for a server nobody is playing on.</summary>
        internal long Revision { get; private set; }

        internal void Touch() => Revision++;

        // Held only while the player is connected.
        private readonly Dictionary<string, string> _talkingTo = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, TakeRequest> _take = new Dictionary<string, TakeRequest>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _denied = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>What the server knows of the world and the player (world keys, skills). Nothing until the game side is wired in.</summary>
        internal IFacts Facts = NoFacts.Instance;

        /// <summary>Where the SERVER places a player (null when it cannot). Null delegate: the range check is off, as in the offline fixtures; QuestServer sets it.</summary>
        internal Func<string, Position?> PlayerPosition;

        /// <summary>The server-owned reach, in metres on the ground (the setting Giver Range).</summary>
        internal Func<float> ReachRange = () => GiverReach.DefaultRange;

        /// <summary>Goes up when the list of givers or their sets changed (GiverDirectory.Version), so a player's marks are worked out again.</summary>
        internal Func<int> DirectoryVersion = () => 0;

        /// <summary>What happened to quests, in order, for QuestingQuestAPI's events. The server drains it from its update (QuestServer): an event is raised only
        /// after the decision was made and recorded. Capped; if nobody drains it the oldest are dropped.</summary>
        internal readonly Queue<QuestEvent> Events = new Queue<QuestEvent>();
        private const int MaxEvents = 2000;

        // `npcs` is the directory the loader's index was made over (QuestSession makes one and hands it to both); without one the book makes its own.
        internal EngineQuestBook(Catalog catalog, QuestStore store, IClock clock, IRandom random, EngineOptions options = null, NpcDirectory npcs = null)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _clock = clock ?? new SystemClock();
            _engine = new QuestEngine(catalog ?? Catalog.Empty, _store, _clock, random ?? new SystemRandom(), options ?? new EngineOptions());
            _npcs = npcs ?? new NpcDirectory(_store);
            _client = ClientCatalog.Parse(ClientCatalog.Build(_engine.Catalog));
        }

        public string Name => "quest files";
        public int QuestCount => _engine.Catalog.EnabledCount;

        internal QuestStore Store => _store;
        internal NpcDirectory Npcs => _npcs;

        private CharacterRecord Rec(string player) => _store.GetOrCreate(player, null, _clock.UtcNow);

        private NpcInfo Talking(string player) =>
            player != null && _talkingTo.TryGetValue(player, out string id) ? _npcs.Find(id) : null;

        // Every decision ends here: a refusal is remembered (for the admin's eyes and the rigs, never sent as a document), and a
        // take request the engine made is held until the client answers it.
        private bool Settle(string player, Outcome o)
        {
            if (o == null) return false;
            if (!o.Ok) { _denied[player] = o.Denied ?? ""; return false; }
            _denied.Remove(player);
            if (o.Take != null) _take[player] = o.Take;
            foreach (Notice n in o.Notices)
            {
                string kind = n.Kind == NoticeKind.Accepted ? QuestEvent.Accepted : n.Kind == NoticeKind.Completed ? QuestEvent.Completed : n.Kind == NoticeKind.Abandoned ? QuestEvent.Abandoned : null;
                if (kind == null || string.IsNullOrEmpty(n.QuestId)) continue;
                if (Events.Count >= MaxEvents) Events.Dequeue();
                Events.Enqueue(new QuestEvent { Kind = kind, Player = player, QuestId = n.QuestId });
            }
            Revision++;
            return true;
        }

        // The reach rule. A refusal is remembered for the admin's eyes and the rigs (LastDenial), never sent: it is silent towards the client like every refusal.
        private bool InReach(string player, NpcInfo npc)
        {
            if (PlayerPosition == null || npc == null) return true;
            Position? at;
            try
            {
                at = PlayerPosition(player);
            }
            catch (Exception)
            {
                at = null;
            }
            ReachVerdict v = GiverReach.Check(at, _npcs.PositionOf(npc), ReachRange());
            if (v == ReachVerdict.Ok) return true;
            _denied[player] = GiverReach.Why(v);
            return false;
        }

        public string JournalJson(string player)
        {
            if (string.IsNullOrEmpty(player)) return null;
            JournalState j = _engine.BuildJournal(Rec(player), _npcs.NameOf);
            // Item counts are the client's to know: the server writes none (null), and the labels carry the need alone.
            return Engine.JournalJson.Build(_client, j, PlainLabeler.Instance, null, 0);
        }

        public string DialogJson(string player)
        {
            NpcInfo npc = Talking(player);
            if (npc == null) return null;
            DialogState d = _engine.BuildDialog(Rec(player), npc, Facts);
            return Engine.DialogJson.Build(_client, d, PlainLabeler.Instance, null, null, null);
        }

        public bool OpenDialog(string player, string giverId)
        {
            if (string.IsNullOrEmpty(player)) return false;
            NpcInfo npc = _npcs.Find(giverId);
            if (npc == null) { _denied[player] = "no such giver"; return false; }
            if (!InReach(player, npc)) return false;
            _talkingTo[player] = npc.Id;
            Settle(player, _engine.Talk(Rec(player), npc, Facts));   // talk objectives move on
            return true;
        }

        public bool CloseDialog(string player)
        {
            return player != null && _talkingTo.Remove(player);
        }

        public bool Accept(string player, string questId)
        {
            if (string.IsNullOrEmpty(player)) return false;
            NpcInfo npc = Talking(player);
            if (!InReach(player, npc)) return false;
            return Settle(player, _engine.Accept(Rec(player), questId, npc, Facts));
        }

        public bool Decline(string player, string questId)
        {
            if (string.IsNullOrEmpty(player) || Talking(player) == null) return false;
            return Settle(player, _engine.Decline(Rec(player), questId, Talking(player)));
        }

        public bool Abandon(string player, string questId)
        {
            if (string.IsNullOrEmpty(player)) return false;
            bool ok = Settle(player, _engine.Abandon(Rec(player), questId));
            if (ok && _take.TryGetValue(player, out TakeRequest t) && t.QuestId == questId) _take.Remove(player);
            return ok;
        }

        // True when the server accepted the hand-in: either the quest is finished now, or (items move) a take request is waiting
        // for the client's answer and the quest is still in progress until Taken says so.
        public bool TurnIn(string player, string questId, int rewardChoice)
        {
            if (string.IsNullOrEmpty(player)) return false;
            _take.Remove(player);
            NpcInfo npc = Talking(player);
            if (!InReach(player, npc)) return false;
            return Settle(player, _engine.TurnIn(Rec(player), questId, npc, rewardChoice, Facts));
        }

        public bool Track(string player, string questId, bool on)
        {
            if (string.IsNullOrEmpty(player)) return false;
            return Settle(player, _engine.Track(Rec(player), questId, on));
        }

        public void Forget(string player)
        {
            if (player == null) return;
            _talkingTo.Remove(player);
            _marks.Remove(player);
            _take.Remove(player);      // the engine keeps the token for its grace window: a late "taken" after a reconnect still counts
            _denied.Remove(player);
        }

        // ---- what the test book never needed ------------------------------------------------------------------------------

        /// <summary>How long before the token's grace window ends the take request is no longer offered. The client answers at once, but
        /// an answer must never arrive after the token died: the items would be gone from the pack and nothing paid (test K18).</summary>
        internal const int OfferMarginSeconds = 30;

        /// <summary>The take request waiting for this player's answer, or null. It stops being offered (and the channel stops resending it)
        /// when the engine's token is gone, spent, replaced, or within OfferMarginSeconds of its grace window ending.</summary>
        public TakeRequest PendingTake(string player)
        {
            if (player == null || !_take.TryGetValue(player, out TakeRequest t)) return null;
            TurnInToken token = Rec(player).TurnIn;
            bool live = token != null && string.Equals(token.Token, t.Token, StringComparison.Ordinal)
                        && (_clock.UtcNow - token.IssuedUtc).TotalSeconds <= _engine.Options.TokenGraceSeconds - OfferMarginSeconds;
            if (live) return t;
            _take.Remove(player);
            return null;
        }

        /// <summary>The client's answer to a take request. Only the token the server issued is heard, once.</summary>
        public bool Taken(string player, string token, bool ok, string reason)
        {
            if (string.IsNullOrEmpty(player)) return false;
            CharacterRecord c = Rec(player);
            bool done = Settle(player, _engine.Taken(c, token, ok, reason, Facts));
            if (c.TurnIn == null) _take.Remove(player);   // the token is spent (or timed out); a wrong token leaves the request standing
            return done;
        }

        /// <summary>The rewards this player has not yet said it applied, oldest first. Sent again until acknowledged.</summary>
        public List<Grant> UnackedGrants(string player) =>
            string.IsNullOrEmpty(player) ? new List<Grant>() : GrantLedger.Unacked(Rec(player));

        /// <summary>The client says it applied these rewards. Returns how many left the ledger; an id twice is not an error.</summary>
        public int Ack(string player, IEnumerable<string> ids)
        {
            if (string.IsNullOrEmpty(player) || ids == null) return 0;
            int acked = _engine.Ack(Rec(player), ids).AckedIds.Count;
            if (acked > 0) Revision++;
            return acked;
        }

        /// <summary>The character's name, for an admin's eyes (the store keeps it in the record). The server read it from the character's own
        /// ZDO; it is never a key and never trusted for anything.</summary>
        internal void Know(string player, string name)
        {
            if (string.IsNullOrEmpty(player) || string.IsNullOrWhiteSpace(name) || name == "...") return;
            CharacterRecord c = _store.GetOrCreate(player, null, _clock.UtcNow);
            if (c.Name == name) return;
            c.Name = name;
            Revision++;
        }

        // At most this many kills credited to one character in this many seconds (the old mod's own numbers, ServerGuards.KillRateLimiter): a
        // wave of forty is honest, a hundred in ten seconds is not a player. Over the rate, a kill is not counted and the record notes it.
        private readonly KillRateLimiter _killRate = new KillRateLimiter(40, 10);

        /// <summary>One kill the SERVER credited to this player (Server/KillRules.cs decides who is credited). True when it moved a quest on.</summary>
        internal bool CreditKill(string player, string prefab, int stars)
        {
            if (string.IsNullOrEmpty(player)) return false;
            CharacterRecord c = Rec(player);
            if (!_killRate.Allow(c, _clock.UtcNow))
            {
                c.NoteAnomaly("kill rate");
                return false;
            }
            Outcome o = _engine.Kill(c, prefab, stars, Facts);
            return o.JournalChanged && Settle(player, o);   // a kill no active quest asks for changes nothing: nothing to save, nothing to push
        }

        // ---- what the givers have for a player (the marks), and what other mods report ---------------------------------------------------------------

        private sealed class MarkCache
        {
            internal long Revision;
            internal int Directory;
            internal DateTime At;
            internal MarkTable Table;
        }

        private readonly Dictionary<string, MarkCache> _marks = new Dictionary<string, MarkCache>(StringComparer.Ordinal);

        /// <summary>A player's table is never worked out twice within this many seconds, and is worked out again at least this often (a cooldown ends, a time limit runs).</summary>
        internal const double MarkMinGapSeconds = 1.0, MarkMaxAgeSeconds = 15.0;

        /// <summary>What each giver has for this player (see GiverMarks). The same answer is returned until a decision, a change of the givers or MarkMaxAgeSeconds moved it.</summary>
        public MarkTable MarksFor(string player)
        {
            if (string.IsNullOrEmpty(player)) return null;
            DateTime now = _clock.UtcNow;
            int dir = DirectoryVersion();
            if (_marks.TryGetValue(player, out MarkCache c))
            {
                double age = (now - c.At).TotalSeconds;
                bool same = c.Revision == Revision && c.Directory == dir && age < MarkMaxAgeSeconds;
                if ((same || age < MarkMinGapSeconds) && age >= 0) return c.Table;
            }

            List<MarkEntry> entries = GiverMarks.Compute(_engine.Catalog, Rec(player), _npcs.All(), Facts, now, _store);
            if (entries.Count > GiverMarks.MaxEntries)
                entries = GiverMarks.Cap(entries, id => _npcs.PositionOf(_npcs.Find(id)), PlayerPosition != null ? PlayerPosition(player) : null);
            var table = new MarkTable(entries);
            _marks[player] = new MarkCache { Revision = Revision, Directory = dir, At = now, Table = table };
            return table;
        }

        /// <summary>QuestingQuestAPI.ReportProgress, after the caller checked WHICH player (the server's own peer id, never a packet's): moves an "outside" objective
        /// of a quest `owner` registered, for a player who has that quest active, never past what it asks. False, and nothing changed, for anything else.</summary>
        internal bool ReportOutside(string owner, string player, string questId, string objectiveId, int amount)
        {
            if (string.IsNullOrEmpty(owner) || string.IsNullOrEmpty(player) || string.IsNullOrEmpty(questId) || string.IsNullOrEmpty(objectiveId) || amount <= 0) return false;
            QuestDef q = _engine.Catalog.Find(questId);
            if (q == null || !q.Enabled || !string.Equals(q.OutsideOwner, owner, StringComparison.Ordinal)) return false;
            CharacterRecord c = _store.Find(player);
            if (c == null) return false;
            return Settle(player, _engine.Outside(c, questId, objectiveId, amount, Facts));
        }

        /// <summary>Why the last request of this player was refused, or "". For an admin and the rigs; never a document.</summary>
        internal string LastDenial(string player) =>
            player != null && _denied.TryGetValue(player, out string why) ? why : "";

        /// <summary>The quest files changed: the engine re-reads them and each player's state is brought in line.</summary>
        internal void ReplaceCatalog(Catalog catalog)
        {
            _engine.Catalog = catalog ?? Catalog.Empty;
            _engine.ApplyCatalogChange(Facts);
            _client = ClientCatalog.Parse(ClientCatalog.Build(_engine.Catalog));
            Revision++;
        }
    }
}
