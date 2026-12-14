using System;
using System.Collections.Generic;
using QuestMod.Quests.Server;

namespace QuestMod.Quests.Client
{
    // THE CLIENT'S COPY OF WHAT EACH GIVER HAS FOR THE LOCAL PLAYER, and nothing more. The server works the table out (Server/GiverMarks.cs) and sends it
    // whenever it changes; this keeps the last one and answers QuestingQuestAPI's lookups from it (HasWork, MarkFor, HoverLine, UseVerb, Talk). It decides
    // nothing: a giver that is not in the table has nothing for this player as far as this machine can say, and a giver that IS in it still has to pass the
    // server's own checks when the player talks to it (the reach, the quest's rules).
    //
    // Pure and game-free (no Unity type), so the offline rig drives it as it is. Lookups are dictionary reads: no allocation, never a throw. Everything is on
    // Unity's main thread.
    internal static class GiverClient
    {
        private static Dictionary<string, byte> _kinds = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<ZKey, string> ByZdo = new Dictionary<ZKey, string>();
        private static string _signature = MarkTable.EmptySignature;
        private static int _readyCount;   // how many people the server's table calls ready (kind 2): the refinement has nothing to do when there are none

        /// <summary>Goes up every time the table changed (a different giver, or a different kind for one). QuestingQuestAPI raises MarksChanged when it moves.</summary>
        internal static int Revision { get; private set; }

        /// <summary>Revision, plus one bit for "the pack now lowers the ready marks" (MarkRefine). The stamp QuestingQuestAPI raises MarksChanged from: the marks a lookup answers also move when
        /// the player picks the hides up, with no new table from the server.</summary>
        internal static int RefinedRevision => Revision * 2 + (_readyCount > 0 && MarkRefine.LowersReady() ? 1 : 0);

        internal static int Count => _kinds.Count;

        /// <summary>The server sent a table: it replaces the old one whole. Returns true when it differs from what this client held.</summary>
        internal static bool Apply(List<MarkEntry> entries)
        {
            entries = entries ?? new List<MarkEntry>();
            string sig = MarkTable.SignatureOf(entries);
            if (string.Equals(sig, _signature, StringComparison.Ordinal)) return false;
            _signature = sig;

            var kinds = new Dictionary<string, byte>(entries.Count, StringComparer.OrdinalIgnoreCase);
            ByZdo.Clear();
            int ready = 0;
            foreach (MarkEntry e in entries)
            {
                kinds[e.Id] = e.Kind;
                if (e.Kind == GiverKind.Ready) ready++;
                if (e.HasZdo) ByZdo[new ZKey(e.ZdoUser, e.ZdoId)] = e.Id;
            }
            _kinds = kinds;
            _readyCount = ready;
            Revision++;
            return true;
        }

        /// <summary>The world ended (or the server went): nothing is known any more.</summary>
        internal static void Clear()
        {
            if (_kinds.Count == 0 && ByZdo.Count == 0)
            {
                _signature = MarkTable.EmptySignature;
                return;
            }
            _kinds = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
            ByZdo.Clear();
            _signature = MarkTable.EmptySignature;
            _readyCount = 0;
            MarkRefine.Clear();
            Revision++;
        }

        /// <summary>The server's own word for a giver (GiverKind.None for one the table does not hold), as it was sent.</summary>
        internal static byte ServerKindOf(string giverId)
        {
            if (giverId == null) return GiverKind.None;
            return _kinds.TryGetValue(giverId, out byte kind) ? kind : GiverKind.None;
        }

        /// <summary>What this client says a giver has for the player: the server's kind, except that a READY one is shown as in progress while the counted journal proves no quest the player
        /// holds can make any person truly ready (MarkRefine: the pack is short of a collect step the server settles only at the hand-in). Never raised, never invented, nothing sent; the server
        /// still decides at the hand-in. GiverKind.None (0) for a giver the table does not hold. MarkFor, HoverLine and UseVerb all answer from this.</summary>
        internal static byte KindOf(string giverId)
        {
            byte kind = ServerKindOf(giverId);
            return kind == GiverKind.Ready && MarkRefine.LowersReady() ? GiverKind.Progress : kind;
        }

        /// <summary>The API's mark number: 0 none, 1 offer, 2 ready, 3 in progress.</summary>
        internal static int MarkOf(string giverId) => GiverKind.Mark(KindOf(giverId));

        internal static bool HasWork(string giverId) => GiverKind.HasWork(KindOf(giverId));

        /// <summary>QuestingQuestAPI.Talk, with the two facts that need the game handed in: whether the quest windows are drawing and the server is serving, and how a
        /// request is sent. True only when this giver has something for this player by the server's last table AND the request was sent; nothing is sent otherwise.
        /// The server then decides (reach, the giver, the quests).</summary>
        internal static bool Talk(string giverId, bool windowsReady, Func<string, bool> send)
        {
            if (!windowsReady || string.IsNullOrEmpty(giverId) || giverId.Length > QuestRules.MaxIdLength || !HasWork(giverId)) return false;
            return send(giverId);
        }

        /// <summary>The giver id of a placed object (a marked object) by its ZDO id, or null: only objects that have something for this player are listed.</summary>
        internal static string IdOfZdo(long user, uint id) => ByZdo.TryGetValue(new ZKey(user, id), out string giver) ? giver : null;

        private readonly struct ZKey : IEquatable<ZKey>
        {
            private readonly long _user;
            private readonly uint _id;

            internal ZKey(long user, uint id)
            {
                _user = user;
                _id = id;
            }

            public bool Equals(ZKey other) => _user == other._user && _id == other._id;
            public override bool Equals(object obj) => obj is ZKey other && Equals(other);
            public override int GetHashCode() => unchecked((int)_user * 397 ^ (int)(_user >> 32) * 31 ^ (int)_id);
        }
    }
}
