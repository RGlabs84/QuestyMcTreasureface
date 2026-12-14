// S35, S36: THE NOTICE BOARD ON A DEDICATED SERVER (milestone 8a), after S34, in the server smoke's real book. No player stands anywhere on a dedicated server, so the
// request is the server's own handler (NoticeBoardNet.Handle) with the caller the connection would be: a peer on the admin list, and one that is not. The client's end to
// end (the command typed, the menu, a real build, a forged board) is phase B in a hosted client session.
using System.Globalization;
using System.Linq;
using QuestMod.Quests.Server;
using UnityEngine;

namespace QuestAutoTest
{
    public partial class AutoTest
    {
        const string N35 = "S35 the notice board's prefab is registered once on the dedicated server (a server that cannot resolve its hash would destroy every saved board)";
        const string N36 = "S36 quest_board_place from an admin's connection makes a bound giver on the server (a persistent object of the board's prefab, the binding in the store); from a connection not on the admin list it is refused and makes nothing";

        static void S35()
        {
            GameObject prefab = NoticeBoardPrefab.Prefab;
            int inList = ZNetScene.instance != null ? ZNetScene.instance.m_prefabs.Count(g => g != null && g.name == NoticeBoardRules.PrefabName) : 0;
            bool byHash = prefab != null && ZNetScene.instance.GetPrefab(NoticeBoardPrefab.Hash) == prefab;
            Check(prefab != null && inList == 1 && byHash && prefab.GetComponent<ZNetView>() != null, N35,
                $"in ZNetScene's list {inList} time(s), by hash {byHash}; built from {NoticeBoardPrefab.Built} ({(NoticeBoardPrefab.Warning.Length > 0 ? NoticeBoardPrefab.Warning : "no warning")})");
        }

        static void S36()
        {
            var store = QuestServer.Session?.Disk?.Store;
            if (store == null) { NotAssessed(N36, "the real book is not running (S13)"); return; }
            const string giver = "s36.board";
            var inv = CultureInfo.InvariantCulture;
            string[] args = { "40", ZoneSystem.instance.GetGroundHeight(new Vector3(40f, 0f, 40f)).ToString("R", inv), "40", "90", giver, "Tanner", "meadowstead", "S36", "board" };
            int boundBefore = store.BoundGivers.Count;
            BoardAnswer no = NoticeBoardNet.Handle(BoardCaller.Peer, false, "a stand-in not on the admin list", NoticeBoardRules.OpPlace, args);
            bool refused = !no.Ok && no.Key == "qst_board_not_admin" && store.BoundGivers.Count == boundBefore && !store.BoundGivers.ContainsKey(giver);
            BoardAnswer yes = NoticeBoardNet.Handle(BoardCaller.Peer, true, "a stand-in on the admin list", NoticeBoardRules.OpPlace, args);
            store.BoundGivers.TryGetValue(giver, out QuestMod.Quests.Engine.BoundGiver b);
            ZDO z = b != null ? ZDOMan.instance.GetZDO(new ZDOID(b.ZdoUser, b.ZdoId)) : null;
            bool made = yes.Ok && b != null && b.Prefab == NoticeBoardRules.PrefabName && z != null && z.IsValid() && z.Persistent && z.GetPrefab() == NoticeBoardPrefab.Hash;
            string seen = $"not listed: ok {no.Ok} '{no.Key}', bindings {boundBefore} -> {store.BoundGivers.Count - (b != null ? 1 : 0)}; listed: ok {yes.Ok} '{yes.Key}', binding {(b == null ? "none" : $"{b.Prefab} {b.ZdoUser}:{b.ZdoId}")}, object {(z != null && z.IsValid() ? $"persistent {z.Persistent}" : "none")}";
            if (b != null)
            {
                BoardAnswer rm = NoticeBoardNet.Handle(BoardCaller.Peer, true, "a stand-in on the admin list", NoticeBoardRules.OpRemove, new[] { b.ZdoUser.ToString(inv), b.ZdoId.ToString(inv) });
                seen += $"; removed again: {rm.Ok}, binding gone {!store.BoundGivers.ContainsKey(giver)}";
            }
            Check(refused && made, N36, seen);
        }
    }
}
