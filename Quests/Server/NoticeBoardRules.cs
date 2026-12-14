using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Server
{
    // THE NOTICE BOARD (ASSET-001, PLAN.md milestone 8a): what the server decides about it, with no game in it, so the offline rig runs every rule.
    //
    // The board is a placed object an admin puts in the world, and it is a quest giver: a bound object, exactly as a sign bound with quest_bind is
    // (BoundGiverRules, GiverMarks, Client/GiverObjects.cs), only with its own model. Two ways in, one rule for both:
    //   - the console command quest_board_place <giver id> [role|-] [town|-] [name...]: the admin's client asks over the quest connection, the SERVER
    //     checks its admin list against that connection, authors the board's ZDO in front of the admin and binds it as that giver;
    //   - the hammer's build menu, shown ONLY to a player the server calls an admin (the owner, 2026-12-14: "Admins only"). The game's own placement
    //     makes the ZDO on the builder's machine, so the SERVER judges every board it sees: one bound already stays; one an admin's game made is bound to
    //     its own default giver (noticeboard.<zdo id>, role Board, so a quest set can name "Board" and every board offers it; an admin changes it with
    //     quest_bind while looking at it, which moves the binding: BoundGiverRules keeps one id per object); any other is removed and never bound.
    // Who is an admin is the server's word: the host of the world, or a connection whose platform id is on adminlist.txt (ZNet.IsAdmin, the same test
    // RPC_RemoteCommand makes, ZNet.cs:3088 and 3156; the host as Peons & Peasants' PlaceCommands.Who, PlaceCommands.cs:203-223). A connection the
    // server cannot name is not an admin.
    internal enum BoardCaller : byte
    {
        Unknown = 0,   // a ZDO whose maker is no longer connected, a packet from a connection the server has no peer for
        Host = 1,      // the world's own game: a dedicated server's console, or the player hosting it
        Peer = 2       // a connected player, judged by the admin list
    }

    internal enum BoardVerdict : byte
    {
        Keep = 0,      // bound already: the server placed it or admitted it before
        Admit = 1,     // an admin's game built it: bind it to its default giver
        Remove = 2     // anyone else's: destroyed, never bound
    }

    internal enum PrefabAdd : byte
    {
        Added = 0,
        AlreadyOurs = 1,
        Collision = 2,   // another object holds the name's hash: never overwritten (a duplicate hash bricks the scene: GuildyMcWarface Kit.cs:36-39)
        Refused = 3
    }

    /// <summary>The server's answer to one request, as a token and its words: the admin's own game draws it in the admin's language.</summary>
    internal sealed class BoardAnswer
    {
        internal bool Ok;
        internal string Key = "";
        internal string[] Words = new string[0];

        internal static BoardAnswer Yes(string key, params string[] words) => new BoardAnswer { Ok = true, Key = key, Words = words ?? new string[0] };
        internal static BoardAnswer No(string key, params string[] words) => new BoardAnswer { Ok = false, Key = key, Words = words ?? new string[0] };
    }

    internal static class NoticeBoardRules
    {
        /// <summary>Permanent from the first release (a saved ZDO holds the hash of this name).</summary>
        internal const string PrefabName = "QuestMod_NoticeBoard";
        /// <summary>The bundle, embedded in QuestMod.dll (QuestMod.csproj; the studio's rule: files are baked into the DLL).</summary>
        internal const string BundleResource = "QuestMod.Assets.questmod_noticeboard";
        internal const string IconName = "icon_QuestMod_NoticeBoard";
        internal const int IconPx = 64;
        internal const string DefaultRole = "Board";
        internal const string DefaultIdHead = "noticeboard.";
        internal const string DefaultName = "Notice board";
        /// <summary>The piece's name and description (9L tokens; the hover reads the name as well).</summary>
        internal const string NameKey = "qst_board_name", DescKey = "qst_board_desc";
        /// <summary>How far ahead of the admin quest_board_place stands the board (its origin; the face is 0.2 m nearer). Inside the use reach.</summary>
        internal const float PlaceAhead = 2.5f;

        // The hand-over's three boxes (art/notice-board/HANDOVER.md): centre x, y, z, size x, y, z. Used only when the art could not be loaded, so a
        // board in the world still stands, is solid and is a giver (and its ZDO is never lost for want of a prefab).
        internal static readonly float[][] Boxes =
        {
            new[] { 0f, 1.155f, 0f, 0.32f, 2.31f, 0.26f },
            new[] { 0f, 0.935f, -0.145f, 1.21f, 1.87f, 0.14f },
            new[] { 0.015f, 0.835f, 0.1415f, 0.87f, 1.67f, 0.047f },
        };

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        internal static bool IsAdmin(BoardCaller who, bool listed) => who == BoardCaller.Host || (who == BoardCaller.Peer && listed);

        internal static string DefaultGiverId(uint zdoId) => DefaultIdHead + zdoId.ToString(Inv);

        internal static bool IdUsable(string id) => !string.IsNullOrEmpty(id) && id.Length <= BoundGiverRules.MaxText && JsonText.IsValidId(id);

        // ---- place (the console command) ---------------------------------------------------------------------------------------------------
        /// <summary>The admin's quest_board_place, on the server. The admin list first, then the giver id, and only then is the object authored (so a refusal
        /// leaves nothing in the world). <paramref name="author"/> makes the ZDO and returns its id { user, id }, or null when the prefab is not registered.</summary>
        internal static BoardAnswer Place(QuestStore store, BoardCaller who, bool listed, string giverId, string role, string town, string name,
            Func<long[]> author, float x, float y, float z)
        {
            if (!IsAdmin(who, listed)) return BoardAnswer.No("qst_board_not_admin");
            if (store == null) return BoardAnswer.No("qst_board_no_book");
            giverId = (giverId ?? "").Trim();
            if (!IdUsable(giverId)) return BoardAnswer.No("qst_board_bad_id", giverId);
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(z) || float.IsInfinity(x) || float.IsInfinity(y) || float.IsInfinity(z)) return BoardAnswer.No("qst_board_bad_place");
            long[] made = author != null ? author() : null;
            if (made == null || made.Length < 2) return BoardAnswer.No("qst_board_not_registered");
            if (!BoundGiverRules.Bind(store, giverId, role, town, name, PrefabName, made[0], unchecked((uint)made[1]), x, y, z, out _))
                return BoardAnswer.No("qst_board_bad_id", giverId);
            return BoardAnswer.Yes("qst_board_placed", giverId);
        }

        // ---- remove (the console command) --------------------------------------------------------------------------------------------------
        /// <summary>The admin's quest_board_remove, on the server, for the object the admin looks at. Only a notice board (by the prefab the SERVER's own table
        /// names), and only for an admin. Every binding on that object is dropped; the caller then destroys the object.</summary>
        internal static BoardAnswer Remove(QuestStore store, BoardCaller who, bool listed, string prefab, long user, uint id, out List<string> dropped)
        {
            dropped = new List<string>();
            if (!IsAdmin(who, listed)) return BoardAnswer.No("qst_board_not_admin");
            if (prefab == null) return BoardAnswer.No("qst_board_unknown_object");
            if (!string.Equals(prefab, PrefabName, StringComparison.Ordinal)) return BoardAnswer.No("qst_board_not_board");
            if (store != null)
                foreach (var kv in new List<KeyValuePair<string, BoundGiver>>(store.BoundGivers))
                    if (kv.Value.ZdoUser == user && kv.Value.ZdoId == id) { store.BoundGivers.Remove(kv.Key); dropped.Add(kv.Key); }
            return BoardAnswer.Yes("qst_board_removed", dropped.Count == 0 ? "-" : string.Join(", ", dropped.ToArray()));
        }

        // ---- the server's look at every board in the world ----------------------------------------------------------------------------------
        internal static bool IsBound(QuestStore store, long user, uint id)
        {
            if (store == null) return false;
            foreach (BoundGiver b in store.BoundGivers.Values)
                if (b.ZdoUser == user && b.ZdoId == id) return true;
            return false;
        }

        /// <summary>Whose game made a board, by what the SERVER saw: the connection that first sent its ZDO (<paramref name="sentBy"/>, noted as the data arrived), never the
        /// session id written inside the ZDO's id, which the sending game chose. A ZDO no connection sent was made on the server itself (the host's own game, or the server's
        /// quest_board_place) when its id carries the server's own session; otherwise nobody the server can name made it. Returns the peer uid to judge, or 0.</summary>
        internal static BoardCaller MakerOf(long zdoUser, long serverSession, long? sentBy, Func<long, bool> peerConnected, out long peerUid)
        {
            peerUid = 0;
            if (sentBy.HasValue)
            {
                if (sentBy.Value != 0 && peerConnected != null && peerConnected(sentBy.Value)) { peerUid = sentBy.Value; return BoardCaller.Peer; }
                return BoardCaller.Unknown;
            }
            return zdoUser == serverSession ? BoardCaller.Host : BoardCaller.Unknown;
        }

        /// <summary>What becomes of a board the server finds: bound stays; unbound and made by an admin's game is admitted; anything else is removed.</summary>
        internal static BoardVerdict Judge(bool bound, BoardCaller maker, bool listed) =>
            bound ? BoardVerdict.Keep : IsAdmin(maker, listed) ? BoardVerdict.Admit : BoardVerdict.Remove;

        /// <summary>An admin's board from the build menu: bound to its own default giver (noticeboard.&lt;zdo id&gt;, role Board, no town). Returns the giver id, or null.</summary>
        internal static string Admit(QuestStore store, long user, uint id, float x, float y, float z)
        {
            if (store == null) return null;
            string giver = DefaultGiverId(id);
            return BoundGiverRules.Bind(store, giver, DefaultRole, "", DefaultName, PrefabName, user, id, x, y, z, out _) ? giver : null;
        }

        // ---- the hammer's build menu ---------------------------------------------------------------------------------------------------------
        /// <summary>The board is in the build table exactly when the server's last word for this player is "admin" (and once); with no word yet, it is not.
        /// Returns true when the table changed.</summary>
        internal static bool MenuFor<T>(IList<T> table, T piece, bool? serverSaysAdmin) where T : class
        {
            if (table == null || piece == null) return false;
            bool want = serverSaysAdmin == true;
            int n = 0;
            for (int i = table.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(table[i], piece)) continue;
                n++;
                if (!want || n > 1) table.RemoveAt(i);
            }
            if (want && n == 0) { table.Add(piece); return true; }
            return want ? n > 1 : n > 0;
        }

        // ---- the prefab table ------------------------------------------------------------------------------------------------------------------
        /// <summary>Adds a prefab to ZNetScene's two tables once: a second call is "already ours", another object under the same hash is never overwritten.</summary>
        internal static PrefabAdd AddOnce<T>(IDictionary<int, T> named, IList<T> list, int hash, T item) where T : class
        {
            if (named == null || list == null || item == null) return PrefabAdd.Refused;
            if (named.TryGetValue(hash, out T existing) && existing != null && !ReferenceEquals(existing, item)) return PrefabAdd.Collision;
            bool had = named.TryGetValue(hash, out existing) && ReferenceEquals(existing, item) && list.Contains(item);
            named[hash] = item;
            if (!list.Contains(item)) list.Add(item);
            return had ? PrefabAdd.AlreadyOurs : PrefabAdd.Added;
        }

        // ---- the embedded bundle ----------------------------------------------------------------------------------------------------------------
        /// <summary>The bundle's bytes from the DLL's own resource, or null with a warning a person can act on. Never throws.</summary>
        internal static byte[] ReadBundle(Func<Stream> open, out string warning)
        {
            warning = "";
            try
            {
                using (Stream s = open != null ? open() : null)
                {
                    if (s == null)
                    {
                        warning = $"the notice board's art ({BundleResource}) is not inside QuestMod.dll: the board stands as plain boxes (solid, a giver, no model). This DLL was built without art\\notice-board\\bundle\\questmod_noticeboard.";
                        return null;
                    }
                    var ms = new MemoryStream();
                    s.CopyTo(ms);
                    byte[] b = ms.ToArray();
                    if (!LooksLikeBundle(b))
                    {
                        warning = $"the notice board's art inside QuestMod.dll is not a Unity bundle ({b.Length} bytes): the board stands as plain boxes (solid, a giver, no model).";
                        return null;
                    }
                    return b;
                }
            }
            catch (Exception e)
            {
                warning = $"the notice board's art could not be read from QuestMod.dll ({e.GetType().Name}: {e.Message}): the board stands as plain boxes (solid, a giver, no model).";
                return null;
            }
        }

        /// <summary>A UnityFS file starts with "UnityFS" and a zero byte.</summary>
        internal static bool LooksLikeBundle(byte[] b) =>
            b != null && b.Length > 64 && b[0] == (byte)'U' && b[1] == (byte)'n' && b[2] == (byte)'i' && b[3] == (byte)'t' && b[4] == (byte)'y' && b[5] == (byte)'F' && b[6] == (byte)'S' && b[7] == 0;

        // ---- the request on the wire (the quest connection, not a routed RPC: the server knows the connection it came in on) -----------------
        internal const string AskRpc = "QuestMod_BoardAsk";
        internal const string AnswerRpc = "QuestMod_BoardAnswer";
        internal const int WireVersion = 1;
        internal const string OpStatus = "status", OpPlace = "place", OpRemove = "remove";
        internal const int MaxArgs = 12;
    }
}
