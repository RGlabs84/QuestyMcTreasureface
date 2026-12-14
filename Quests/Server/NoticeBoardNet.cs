using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace QuestMod.Quests.Server
{
    // THE NOTICE BOARD'S REQUESTS AND THE SERVER'S WATCH (the rules are NoticeBoardRules').
    //
    // THE WIRE. A request rides the player's own connection (a method registered on the peer's ZRpc when it connects, like the quest channel, QuestServer.cs:656-675),
    // so the server knows which connection asked and tests THAT connection's platform id against its admin list (ZNet.IsAdmin, ZNet.cs:3088). Not a routed RPC: a routed
    // RPC's sender id is whatever the client wrote (libs-Tools ROUTED-RPC-SENDER-AND-COMPANION-LINK-FACTS.md section 1). On the host the request is handled at once, as
    // the host's own. The answer is a token and its words: the admin's game draws it in the admin's language (console and the centre of the screen).
    //   status                       is this player an admin? (asked on joining and every 15 s; every answer carries it) -> the build menu
    //   place x y z yaw id role town name   quest_board_place: the board at that spot, turned to that yaw, bound as that giver
    //   remove user id               quest_board_remove: the board with that ZDO id, and its binding
    //
    // THE WATCH (server only, every 2 s): every board ZDO in the world is judged (NoticeBoardRules.Judge). Bound: kept. Unbound and made by an admin's game (the build
    // menu: the ZDO's id carries the session of the game that made it, ZDOMan.CreateNewZDO, ZDOMan.cs:725): bound to its default giver. Anything else, a board forged by a
    // player who is not an admin: destroyed (the server takes it over first: DestroyZDO only acts for its owner) and never bound.
    [HarmonyPatch]
    internal static class NoticeBoardNet
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static float _nextAsk, _nextWatch;
        private static readonly List<ZDO> Found = new List<ZDO>();
        private static int _scanIndex;
        private static bool _scanning;

        /// <summary>How many boards the watch admitted and removed in this world (for the log and the rigs).</summary>
        internal static int Admitted, Removed;
        internal static string LastRemoved = "";

        // ---- the connection ------------------------------------------------------------------------------------------------------------------
        /// <summary>From QuestServer.NewConnectionPatch: the server listens for requests, a client for answers.</summary>
        internal static void OnNewConnection(ZNet net, ZNetPeer peer)
        {
            if (net.IsServer()) peer.m_rpc.Register<ZPackage>(NoticeBoardRules.AskRpc, OnAsk);
            else peer.m_rpc.Register<ZPackage>(NoticeBoardRules.AnswerRpc, OnAnswer);
        }

        private static ZPackage Pack(string op, params string[] args)
        {
            var pkg = new ZPackage();
            pkg.Write(NoticeBoardRules.WireVersion);
            pkg.Write(op);
            pkg.Write(args.Length);
            foreach (string a in args) pkg.Write(a ?? "");
            return pkg;
        }

        /// <summary>A client's request. On the host it is handled here and now, as the host's.</summary>
        internal static bool Ask(string op, params string[] args)
        {
            ZNet net = ZNet.instance;
            if (net == null) return false;
            if (net.IsServer())
            {
                BoardAnswer a = Handle(BoardCaller.Host, true, "the host", op, args);
                Show(op, a, true);
                return true;
            }
            ZRpc rpc = net.GetServerRPC();
            if (rpc == null) return false;
            rpc.Invoke(NoticeBoardRules.AskRpc, Pack(op, args));
            return true;
        }

        // ---- the server's half ---------------------------------------------------------------------------------------------------------------
        private static void OnAsk(ZRpc rpc, ZPackage pkg)
        {
            string op = "?";
            try
            {
                if (ZNet.instance == null || !ZNet.instance.IsServer() || pkg.ReadInt() != NoticeBoardRules.WireVersion) return;
                op = pkg.ReadString();
                int n = pkg.ReadInt();
                if (n < 0 || n > NoticeBoardRules.MaxArgs) return;
                var args = new string[n];
                for (int i = 0; i < n; i++) args[i] = pkg.ReadString();
                ZNetPeer peer = ZNet.instance.GetPeer(rpc);
                string host = peer?.m_socket?.GetHostName();
                BoardCaller who = peer == null || string.IsNullOrEmpty(host) ? BoardCaller.Unknown : BoardCaller.Peer;
                bool listed = who == BoardCaller.Peer && ZNet.instance.IsAdmin(host);
                BoardAnswer a = Handle(who, listed, peer != null ? $"{peer.m_playerName} ({host})" : "an unknown connection", op, args);
                var back = new ZPackage();
                back.Write(NoticeBoardRules.WireVersion);
                back.Write(op);
                back.Write(a.Ok);
                back.Write(NoticeBoardRules.IsAdmin(who, listed));
                back.Write(a.Key ?? "");
                back.Write(a.Words.Length);
                foreach (string w in a.Words) back.Write(w ?? "");
                rpc.Invoke(NoticeBoardRules.AnswerRpc, back);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogError($"notice board: a {op} request could not be handled (non-fatal). Reason: {e}");
            }
        }

        private static float F(string[] a, int i) => i < a.Length && float.TryParse(a[i], NumberStyles.Float, Inv, out float v) ? v : float.NaN;
        private static string S(string[] a, int i) => i < a.Length ? a[i] ?? "" : "";
        private static string Untoken(string s) => s == null || s == "-" ? "" : s;

        /// <summary>One request, decided on the server. Every refusal and every change is logged in English with who asked.</summary>
        internal static BoardAnswer Handle(BoardCaller who, bool listed, string whoText, string op, string[] args)
        {
            QuestSession session = QuestServer.Session;
            BoardAnswer a;
            switch (op)
            {
                case NoticeBoardRules.OpStatus:
                    return BoardAnswer.Yes("");
                case NoticeBoardRules.OpPlace:
                {
                    float x = F(args, 0), y = F(args, 1), z = F(args, 2), yaw = F(args, 3);
                    string name = args.Length > 7 ? string.Join(" ", args, 7, args.Length - 7).Trim() : "";
                    a = NoticeBoardRules.Place(session?.Disk?.Store, who, listed, S(args, 4), Untoken(S(args, 5)), Untoken(S(args, 6)), name,
                        () => Author(new Vector3(x, y, z), float.IsNaN(yaw) ? 0f : yaw), x, y, z);
                    if (a.Ok) session.MarkChanged();
                    break;
                }
                case NoticeBoardRules.OpRemove:
                {
                    long user = long.TryParse(S(args, 0), NumberStyles.Integer, Inv, out long u) ? u : 0;
                    uint id = uint.TryParse(S(args, 1), NumberStyles.Integer, Inv, out uint i) ? i : 0;
                    ZDO zdo = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(new ZDOID(user, id)) : null;
                    string prefab = null;
                    if (zdo != null && zdo.IsValid()) prefab = zdo.GetPrefab() == NoticeBoardPrefab.Hash ? NoticeBoardRules.PrefabName : (ZNetScene.instance?.GetPrefab(zdo.GetPrefab())?.name ?? "?");
                    a = NoticeBoardRules.Remove(session?.Disk?.Store, who, listed, prefab, user, id, out List<string> dropped);
                    if (a.Ok)
                    {
                        if (dropped.Count > 0) session?.MarkChanged();
                        Destroy(zdo);
                    }
                    break;
                }
                default:
                    a = BoardAnswer.No("qst_board_unknown_request", op ?? "");
                    break;
            }
            string line = $"notice board: {op} from {whoText} (admin {NoticeBoardRules.IsAdmin(who, listed)}): {(a.Ok ? "done" : "refused")}, {QText.En(a.Key, a.Words)}";
            if (a.Ok) Plugin.Log?.LogInfo(line); else Plugin.Log?.LogWarning(line);
            return a;
        }

        // A persistent ZDO of the board, written by the server (TreasureGame.Author's way, TreasureGame.cs:281-316). Its +z points the way the admin looks, so its
        // face (-z, the hand-over) looks back at the admin.
        private static long[] Author(Vector3 pos, float yaw)
        {
            int hash = NoticeBoardPrefab.Hash;
            if (ZNetScene.instance == null || !ZNetScene.instance.HasPrefab(hash) || ZDOMan.instance == null) return null;
            ZDO z = ZDOMan.instance.CreateNewZDO(pos, hash);
            z.SetPrefab(hash);                                   // CreateNewZDO does not store it
            z.SetPosition(pos);
            z.SetRotation(Quaternion.Euler(0f, yaw, 0f));
            z.Persistent = true;                                 // ZNetView.Awake does not re-apply the prefab's flag to a ZDO it adopts
            z.Distant = false;
            z.Type = ZDO.ObjectType.Default;
            ZDOMan.instance.SetDirtySector(z);
            return new[] { z.m_uid.UserID, (long)z.m_uid.ID };
        }

        // DestroyZDO does nothing for a ZDO this peer does not own (TreasureGame.cs:318-324)
        private static void Destroy(ZDO z)
        {
            if (z == null || !z.IsValid() || ZDOMan.instance == null) return;
            z.SetOwner(ZDOMan.GetSessionID());
            ZDOMan.instance.DestroyZDO(z);
        }

        // ---- the watch ---------------------------------------------------------------------------------------------------------------------
        /// <summary>From Plugin.Update on a server: a few sectors a frame, every board judged once a sweep (about every 2 s).</summary>
        internal static void ServerTick()
        {
            ZNet net = ZNet.instance;
            if (net == null || !net.IsServer() || ZDOMan.instance == null || ZNetScene.instance == null || NoticeBoardPrefab.Prefab == null) return;
            if (!_scanning)
            {
                if (Time.time < _nextWatch) return;
                _scanning = true;
                _scanIndex = 0;
                Found.Clear();
            }
            if (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(NoticeBoardRules.PrefabName, Found, ref _scanIndex)) return;
            _scanning = false;
            _nextWatch = Time.time + 2f;
            QuestSession session = QuestServer.Session;
            var store = session?.Disk?.Store;
            foreach (ZDO z in Found)
            {
                if (z == null || !z.IsValid()) continue;
                long user = z.m_uid.UserID;
                uint id = z.m_uid.ID;
                bool bound = NoticeBoardRules.IsBound(store, user, id);
                if (bound) continue;
                bool listed = false; string who;
                long? sentBy = MadeBy.TryGetValue(z.m_uid, out long s) ? s : (long?)null;
                BoardCaller maker = NoticeBoardRules.MakerOf(user, ZDOMan.GetSessionID(), sentBy, uid => net.GetPeer(uid) != null, out long peerUid);
                if (maker == BoardCaller.Host) who = "the host";
                else if (maker == BoardCaller.Peer)
                {
                    ZNetPeer peer = net.GetPeer(peerUid);
                    string host = peer?.m_socket?.GetHostName();
                    if (string.IsNullOrEmpty(host)) maker = BoardCaller.Unknown;
                    listed = maker == BoardCaller.Peer && net.IsAdmin(host);
                    who = $"{peer?.m_playerName} ({host}, the connection that sent it{(peerUid != user ? $"; the object's id claims session {user}" : "")})";
                }
                else who = sentBy.HasValue ? $"a connection that has left (session {sentBy.Value})" : $"session {user}, which no connection sent";
                BoardVerdict v = NoticeBoardRules.Judge(false, maker, listed);
                Vector3 at = z.GetPosition();
                if (v == BoardVerdict.Admit)
                {
                    if (store == null) continue;   // the quest book is not running: it is judged again when it is
                    string giver = NoticeBoardRules.Admit(store, user, id, at.x, at.y, at.z);
                    if (giver == null) continue;
                    session.MarkChanged();
                    Admitted++;
                    Plugin.Log?.LogInfo($"notice board: one built from the menu by {who} at {at.x:0.0},{at.z:0.0} is bound as '{giver}' (role {NoticeBoardRules.DefaultRole}; an admin rebinds it with quest_bind while looking at it).");
                }
                else if (v == BoardVerdict.Remove)
                {
                    Destroy(z);
                    Removed++;
                    LastRemoved = $"{user}:{id}";
                    Plugin.Log?.LogWarning($"notice board: refused one placed by {who} at {at.x:0.0},{at.z:0.0}: not an admin of this server. It was removed and is no giver.");
                }
            }
            // what was noted about other objects, or about boards now judged, is not kept
            if (MadeBy.Count > 0)
            {
                var drop = new List<ZDOID>();
                foreach (var kv in MadeBy)
                {
                    ZDO z = ZDOMan.instance.GetZDO(kv.Key);
                    if (z == null || !z.IsValid() || z.GetPrefab() != NoticeBoardPrefab.Hash || NoticeBoardRules.IsBound(store, kv.Key.UserID, kv.Key.ID)) drop.Add(kv.Key);
                }
                foreach (ZDOID id in drop) MadeBy.Remove(id);
            }
        }

        // ---- who sent a ZDO (server only) ----------------------------------------------------------------------------------------------------
        // The session id inside a ZDO's id is written by the game that made it, so it proves nothing. While the server reads a connection's ZDO data
        // (ZDOMan.RPC_ZDOData: a ZDO it does not know is made by CreateNewZDO(ZDOID, Vector3, int), ZDOMan.cs:735) it notes that connection for every new id.
        // The watch judges a board by that connection (NoticeBoardRules.MakerOf). The same idea as AwayFromHome 1.0.19's routed-RPC sender
        // (libs-Tools ROUTED-RPC-SENDER-AND-COMPANION-LINK-FACTS.md section 1): the connection, not the claim.
        private static ZRpc _zdoSender;
        private static readonly Dictionary<ZDOID, long> MadeBy = new Dictionary<ZDOID, long>();

        [HarmonyPatch(typeof(ZDOMan), "RPC_ZDOData")]
        internal static class ZdoDataPatch
        {
            [HarmonyPrefix]
            private static void Prefix(ZRpc rpc) => _zdoSender = rpc;

            [HarmonyFinalizer]
            private static void Finalizer() => _zdoSender = null;
        }

        [HarmonyPatch(typeof(ZDOMan), "CreateNewZDO", new[] { typeof(ZDOID), typeof(Vector3), typeof(int) })]
        internal static class CreatePatch
        {
            [HarmonyPostfix]
            private static void Postfix(ZDOID uid)
            {
                try
                {
                    if (_zdoSender == null || ZNet.instance == null || !ZNet.instance.IsServer()) return;
                    ZNetPeer p = ZNet.instance.GetPeer(_zdoSender);
                    MadeBy[uid] = p != null ? p.m_uid : 0L;
                }
                catch { }
            }
        }

        // ---- the client's half -------------------------------------------------------------------------------------------------------------
        /// <summary>From Plugin.Update on a game with a player: asks the server, now and then, whether this player is an admin.</summary>
        internal static void ClientTick()
        {
            if (ZNet.instance == null) { if (NoticeBoardMenu.ServerSaysAdmin != null) NoticeBoardMenu.Forget(); _nextAsk = 0f; return; }
            if (Player.m_localPlayer == null || Time.time < _nextAsk) return;
            _nextAsk = Time.time + 15f;
            Ask(NoticeBoardRules.OpStatus);
        }

        private static void OnAnswer(ZRpc rpc, ZPackage pkg)
        {
            try
            {
                if (pkg.ReadInt() != NoticeBoardRules.WireVersion) return;
                string op = pkg.ReadString();
                bool ok = pkg.ReadBool();
                bool admin = pkg.ReadBool();
                string key = pkg.ReadString();
                int n = pkg.ReadInt();
                if (n < 0 || n > NoticeBoardRules.MaxArgs) return;
                var words = new string[n];
                for (int i = 0; i < n; i++) words[i] = pkg.ReadString();
                NoticeBoardMenu.ServerSaysAdmin = admin;
                NoticeBoardMenu.Apply();
                Show(op, new BoardAnswer { Ok = ok, Key = key, Words = words }, admin);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning($"notice board: an answer from the server could not be read (non-fatal). Reason: {e.Message}");
            }
        }

        /// <summary>The last answer this game was given (op, ok, the line as shown), for the console and the rigs.</summary>
        internal static string LastAnswer = "";

        private static void Show(string op, BoardAnswer a, bool admin)
        {
            NoticeBoardMenu.ServerSaysAdmin = admin;
            NoticeBoardMenu.Apply();
            if (string.IsNullOrEmpty(a.Key)) return;
            string text = QText.L(a.Key, a.Words);
            LastAnswer = $"{op} {(a.Ok ? "ok" : "refused")}: {text}";
            try { global::Console.instance?.Print(text); } catch { }
            try { if (!Plugin.Headless) MessageHud.instance?.ShowMessage(MessageHud.MessageType.Center, text); } catch { }
            Plugin.Log?.LogInfo($"notice board: the server answered {op}: {QText.En(a.Key, a.Words)}");
        }

        // ---- the console commands (console text and the log stay English; every answer a player reads is a qst_ token) ---------------------
        private static bool _registered;
        internal static void RegisterNow() => Register();

        [HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
        [HarmonyPostfix]
        private static void Register()
        {
            if (_registered) return;
            _registered = true;
            try
            {
                new Terminal.ConsoleCommand("quest_board_place",
                    "<giver id> [role|-] [town|-] [name...] - ADMIN: a notice board in front of you, facing you, bound as that giver (the server checks its admin list). Example: quest_board_place meadowstead.tanner Tanner meadowstead Tilda the Tanner",
                    delegate (Terminal.ConsoleEventArgs args) { RunPlace(args); });
                new Terminal.ConsoleCommand("quest_board_remove",
                    "ADMIN: removes the notice board you are looking at, and its giver binding.",
                    delegate (Terminal.ConsoleEventArgs args) { RunRemove(args); });
                Plugin.Log?.LogInfo("console commands quest_board_place / quest_board_remove registered.");
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"could not register the notice board's console commands (non-fatal). Reason: {ex}");
            }
        }

        private static void Say(Terminal.ConsoleEventArgs args, string key, params object[] words)
        {
            string text = QText.L(key, words);
            try { args.Context?.AddString(text); } catch { }
            Plugin.Log?.LogInfo("notice board: " + QText.En(key, words));
        }

        private static void RunPlace(Terminal.ConsoleEventArgs args)
        {
            if (args.Length < 2) { Say(args, "qst_board_usage_place"); return; }
            Player p = Player.m_localPlayer;
            if (ZNet.instance == null || p == null) { Say(args, "qst_board_no_player"); return; }
            Vector3 fwd = p.transform.forward; fwd.y = 0f;
            fwd = fwd.sqrMagnitude < 1e-4f ? Vector3.forward : fwd.normalized;
            Vector3 at = p.transform.position + fwd * NoticeBoardRules.PlaceAhead;
            if (ZoneSystem.instance != null && ZoneSystem.instance.GetGroundHeight(at, out float ground)) at.y = ground;
            float yaw = Quaternion.LookRotation(fwd).eulerAngles.y;
            string name = args.Length > 4 ? string.Join(" ", args.Args, 4, args.Args.Length - 4) : "";
            bool sent = Ask(NoticeBoardRules.OpPlace, at.x.ToString("R", Inv), at.y.ToString("R", Inv), at.z.ToString("R", Inv), yaw.ToString("R", Inv),
                args[1], args.Length > 2 ? args[2] : "-", args.Length > 3 ? args[3] : "-", name);
            if (!sent) Say(args, "qst_board_not_sent");
            else if (!ZNet.instance.IsServer()) Say(args, "qst_board_sent");
        }

        private static void RunRemove(Terminal.ConsoleEventArgs args)
        {
            Player p = Player.m_localPlayer;
            if (ZNet.instance == null || p == null) { Say(args, "qst_board_no_player"); return; }
            GameObject h = p.GetHoverObject();
            ZNetView view = h != null ? h.GetComponentInParent<ZNetView>() : null;
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            if (zdo == null || view.GetComponent<NoticeBoard>() == null) { Say(args, "qst_board_look"); return; }
            bool sent = Ask(NoticeBoardRules.OpRemove, zdo.m_uid.UserID.ToString(Inv), zdo.m_uid.ID.ToString(Inv));
            if (!sent) Say(args, "qst_board_not_sent");
            else if (!ZNet.instance.IsServer()) Say(args, "qst_board_sent");
        }

        /// <summary>The world ended: nothing is known any more.</summary>
        internal static void Reset()
        {
            _scanning = false;
            _scanIndex = 0;
            Found.Clear();
            MadeBy.Clear();
            _nextWatch = 0f;
            Admitted = 0;
            Removed = 0;
            LastRemoved = "";
        }
    }
}
