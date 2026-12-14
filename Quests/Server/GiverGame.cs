using System;
using System.Collections.Generic;
using QuestMod.Configuration;
using QuestMod.Quests.Engine;
using UnityEngine;

namespace QuestMod.Quests.Server
{
    // THE GAME-TOUCHING PARTS OF THE GIVERS, kept thin (milestone 4): where the server places a player and a marked object, which connected player a peer id
    // names, and the per-second chores (say what is new, raise the API's events). Every decision is in GiverReach, GiverDirectory, GiverRegistry,
    // EngineQuestBook and OutsideQuests, which the offline rig runs. NOT run offline; shown only by a server. Libs-Tools first, then the decompile:
    // PLAYER-IDENTITY-FACTS.md sections 1, 2 and 7 (the character ZDO and its owner), ServerGame.KeyOf and KillGame.PositionOf (the same reads, already written).
    internal static class GiverGame
    {
        /// <summary>Where the SERVER places a player: the position of the character ZDO that peer's own record says it owns (a peer cannot point at another's), or the
        /// host's own player. Null when it cannot. Never a place a client reported.</summary>
        internal static Position? PlayerPosition(string key)
        {
            try
            {
                ZNet net = ZNet.instance;
                if (net == null || string.IsNullOrEmpty(key)) return null;

                if (!net.IsDedicated() && key == QuestServer.LocalPlayerKey() && Player.m_localPlayer != null)
                {
                    Vector3 v = Player.m_localPlayer.transform.position;
                    return new Position(v.x, v.y, v.z);
                }

                foreach (KeyValuePair<long, string> kv in QuestServer.PeerKeys)
                {
                    if (kv.Value != key) continue;
                    ZNetPeer peer = net.GetPeer(kv.Key);
                    if (peer == null || peer.m_characterID.IsNone() || ZDOMan.instance == null) return null;
                    ZDO zdo = ZDOMan.instance.GetZDO(peer.m_characterID);
                    if (zdo == null || !zdo.IsValid() || zdo.GetOwner() != peer.m_uid) return null;
                    Vector3 p = zdo.GetPosition();
                    return new Position(p.x, p.y, p.z);
                }
            }
            catch (Exception)
            {
            }
            return null;
        }

        /// <summary>Where a marked object stands now by the server's own ZDO table, when that is within GiverRegistry.LiveDriftMetres of where it was bound (a client that
        /// owns the ZDO can write its position; it cannot carry a giver more than that); otherwise null and the bind-time place stands.</summary>
        internal static Position? BoundPosition(BoundGiver b)
        {
            try
            {
                if (b == null || ZDOMan.instance == null) return null;
                ZDO zdo = ZDOMan.instance.GetZDO(new ZDOID(b.ZdoUser, b.ZdoId));
                if (zdo == null || !zdo.IsValid()) return null;
                Vector3 v = zdo.GetPosition();
                float dx = v.x - b.X, dz = v.z - b.Z;
                if (dx * dx + dz * dz > GiverRegistry.LiveDriftMetres * GiverRegistry.LiveDriftMetres) return null;
                return new Position(v.x, v.y, v.z);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>The server's key for a connected player named by the server's own peer id (ZNetPeer.m_uid): never a number from a packet. Null for nobody.</summary>
        internal static string KeyOfPeerUid(long uid)
        {
            if (uid == 0) return null;
            if (QuestServer.PeerKeys.TryGetValue(uid, out string key)) return key;
            ZNet net = ZNet.instance;
            if (net != null && !net.IsDedicated() && uid == ZNet.GetUID()) return QuestServer.LocalPlayerKey();
            return null;
        }

        internal static long PeerUidOfKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            foreach (KeyValuePair<long, string> kv in QuestServer.PeerKeys)
                if (kv.Value == key) return kv.Key;
            ZNet net = ZNet.instance;
            if (net != null && !net.IsDedicated() && key == QuestServer.LocalPlayerKey()) return ZNet.GetUID();
            return 0;
        }

        // ---- the server's side of the API -------------------------------------------------------------------------------------------------

        /// <summary>Whether this process is a server, for the API members that only a server may use (RegisterAreas): a dedicated server (no graphics device) at any time, even
        /// before a world exists; otherwise a process whose game is running a world as its server (a host). A client, or a game with no world yet, is not. Never throws.
        /// The offline rig swaps it to stand in for a server.</summary>
        internal static Func<bool> IsServerProcess = () =>
        {
            try
            {
                return Plugin.Headless || QuestServer.IsServer;
            }
            catch (Exception)
            {
                return false;
            }
        };

        /// <summary>QuestingQuestAPI.ReportProgress. Runs only on a server with the real book on; the player is named by the server's own peer id, and the book checks that
        /// the quest is this owner's, that the player has it, and that the task is an outside one.</summary>
        internal static bool Report(string owner, long peerUid, string questId, string taskId, int amount)
        {
            QuestSession session = QuestServer.Session;
            if (session == null || !QuestServer.IsServer) return false;
            if (!GiverChores.Report(session.Book, session.Outside, KeyOfPeerUid, owner, peerUid, questId, taskId, amount)) return false;
            QuestServer.PushState(new HashSet<string>(StringComparer.Ordinal) { KeyOfPeerUid(peerUid) });
            return true;
        }

        // ---- every second, while the real book is on ---------------------------------------------------------------------------------------

        /// <summary>Says what is new about the givers and the quest sets (once each), and raises the API's quest events for what the book decided since the last call.
        /// The events are raised here, from the server's update, never inside the decision.</summary>
        internal static void Tick(QuestSession session)
        {
            if (session == null) return;

            if (session.GiversMoved())
            {
                foreach (string line in session.GiverNews())
                {
                    if (line.StartsWith("WARNING: ", StringComparison.Ordinal)) Plugin.Log?.LogWarning("quests: " + line.Substring(9));
                    else Plugin.Log?.LogInfo("quests: " + line);
                }
            }

            GiverChores.RaiseEvents(session.Book.Events, PeerUidOfKey, QuestingQuestAPI.RaiseQuestEvent);
        }

        /// <summary>The session just opened: the server's own tables are put behind the book.</summary>
        internal static void Attach(QuestSession session)
        {
            if (session == null) return;
            session.Book.PlayerPosition = PlayerPosition;
            session.Book.ReachRange = () => QuestConfig.GiverRange != null ? QuestConfig.GiverRange.Value : GiverReach.DefaultRange;
            session.Book.Npcs.BoundPosition = BoundPosition;
            GiverHub.Instance.Givers.Log = line => Plugin.Log?.LogWarning("quests: " + line);
            GiverHub.Instance.Areas.Log = line => Plugin.Log?.LogWarning("quests: " + line);
            GiverHub.Instance.Outside.Log = line => Plugin.Log?.LogWarning("quests: " + line);
        }

        /// <summary>The settings read when the quests load.</summary>
        internal static OutsideLimits LimitsNow() => new OutsideLimits
        {
            Enabled = QuestConfig.OutsideQuests == null || QuestConfig.OutsideQuests.Value,
            CoinCeiling = QuestConfig.OutsideCoinCeiling != null ? QuestConfig.OutsideCoinCeiling.Value : OutsideLimits.DefaultCoinCeiling,
            OffOwners = OutsideLimits.ParseOwners(QuestConfig.OutsideOwnersOff != null ? QuestConfig.OutsideOwnersOff.Value : "")
        };
    }
}
