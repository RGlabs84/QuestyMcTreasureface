using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using QuestMod.Quests.Engine;
using UnityEngine;

namespace QuestMod.Quests.Server
{
    // THE GAME-TOUCHING PARTS OF KILL CREDIT (milestone 3), kept thin: every decision is in KillRules.cs, which the offline rig runs.
    // NOT run offline; shown only by a game (a server, and a client that owns a creature that dies).
    //
    // THE FACTS THIS RESTS ON (libs-Tools first, then the 1.0.32 decompile, assembly_valheim):
    //   - Character.OnDeath runs on the machine that OWNS the creature (a player's client, usually), not on a dedicated server
    //     (libs-Tools ROUTED-RPC-SENDER-AND-COMPANION-LINK-FACTS.md section 7; Character.cs:2911, the attacker loop after the
    //     `if (m_nview && !m_nview.IsOwner()) return;` at :2935). Hence a client reports.
    //   - Who hit a creature is a flag on the creature's own ZDO, one per player NAME: key `ZDOVars.s_attackers + playerName` (an int and a
    //     string, so the key is text), set on the first hit by that player (Character.cs:2288-2296; read again in OnDeath, :2940-2943). It is an ordinary ZDO value, so the
    //     server's copy has it as soon as the owner syncs it. The report's list of attackers is therefore not needed for anyone the
    //     server can see; it is only read for the reporter's own "I hit it" (a one-hit kill never syncs its flag).
    //   - The creature is gone when OnDeath ends: `ZNetScene.instance.Destroy(gameObject)` (Character.cs:3002) destroys the
    //     ZDO on its owner (ZNetScene.cs:116-130, ZDOMan.cs:980-986), and the destroy reaches every peer, the server too, as the routed RPC
    //     "DestroyZDO" (ZDOMan.cs:988-1001), whose handler (ZDOMan.cs:1004-1029) raises ZDOMan.m_onZDODestroyed (ZDOMan.cs:82) with the ZDO
    //     still carrying its values, before it is released. That is the server's own sight of a death. A zone unloading does not raise it (BlightedHeart's BarrkBotExport.cs:52-58
    //     says the same, libs-Tools IMPLEMENTATIONS/BarrkBOTExports.md section 6). The last write of the creature's health (0) is NOT
    //     relied on: the ZDO is destroyed on the owner before that write is sent (ZNetScene.cs:116-130), so the server may never see it.
    //   - A ZDOID is built from a user number and an id, and every user number it sees is kept in a table that only grows
    //     (ZDOID.cs:14 and :40-60; `m_userIDs` is private in 1.0.32). A report's numbers are a client's word, so a number the table does not
    //     already hold is refused instead of being added: a hostile report cannot fill the table.
    internal static class KillGame
    {
        // ---- on the machine that owns the creature ---------------------------------------------------------------------------------------

        // A prefix at Priority.Low that honours __runOriginal, and only reads: it never changes the death. Player.OnDeath overrides without
        // calling this one, so a player's death never comes here. Any failure is logged once and never raised.
        [HarmonyPatch(typeof(Character), nameof(Character.OnDeath))]
        internal static class DeathPatch
        {
            private static bool _failed;

            [HarmonyPrefix, HarmonyPriority(Priority.Low)]
            private static void Prefix(Character __instance, bool __runOriginal)
            {
                if (!__runOriginal) return;
                try
                {
                    OnCreatureDeath(__instance);
                }
                catch (Exception ex)
                {
                    if (!_failed) Plugin.Log?.LogWarning($"quests: the kill report failed (non-fatal, logged once). Reason: {ex.Message}");
                    _failed = true;
                }
            }
        }

        private static void OnCreatureDeath(Character c)
        {
            if (c == null || c.IsPlayer() || c.IsTamed()) return;
            ZNetView nv = c.GetComponent<ZNetView>();
            if (nv == null || !nv.IsValid() || !nv.IsOwner()) return;
            ZNet net = ZNet.instance;
            if (net == null || ZNetScene.instance == null) return;

            // Only where somebody will use it: a server with the real book credits it itself; a client reports to a server that serves quests.
            bool server = net.IsServer();
            if (server ? !(QuestServer.Book is EngineQuestBook) : !QuestSources.Server.Available) return;

            ZDO zdo = nv.GetZDO();
            GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
            if (prefab == null) return;

            var report = new KillReport
            {
                Prefab = prefab.name,
                Level = c.GetLevel(),
                X = c.transform.position.x,
                Y = c.transform.position.y,
                Z = c.transform.position.z,
                ZdoUser = zdo.m_uid.UserID,
                ZdoId = zdo.m_uid.ID
            };
            foreach (ZNet.PlayerInfo p in net.GetPlayerList())
            {
                if (string.IsNullOrEmpty(p.m_name) || !zdo.GetBool(ZDOVars.s_attackers + p.m_name)) continue;
                report.Attackers.Add(new KillAttacker { Name = p.m_name, CharacterUser = p.m_characterID.UserID, CharacterId = p.m_characterID.ID });
            }
            if (report.Attackers.Count == 0) return;   // nobody hit it: a creature that died of something else

            if (server) QuestServer.ReportKillLocal(report);
            else QuestSources.Server.ReportKill(report);
        }
    }

    // THE SERVER'S SIGHT OF CREATURES AND PLAYERS, for KillRegistry. A creature that exists is read from its ZDO in the server's own table; one that
    // was destroyed is read from a snapshot taken at the moment ZDOMan raised m_onZDODestroyed, kept for KillRules.DeathStaysAnswerableSeconds.
    internal sealed class ServerKillWorld : IKillWorld
    {
        private const int KeepMost = 512;

        private readonly Dictionary<string, CreatureView> _gone = new Dictionary<string, CreatureView>(StringComparer.Ordinal);
        private readonly Queue<string> _goneOrder = new Queue<string>();
        private readonly Dictionary<int, string> _creatures = new Dictionary<int, string>();   // prefab hash to name; "" when it is not a creature
        private ZDOMan _hooked;
        private Action<ZDO> _hook;
        private bool _warnedTable;

        // ZDOID's table of every user number ever seen (private, ZDOID.cs:14). Read, never written.
        private static readonly FieldInfo UserTable = AccessTools.Field(typeof(ZDOID), "m_userIDs");

        public void Attach()
        {
            Detach();
            ZDOMan zm = ZDOMan.instance;
            if (zm == null) return;
            _hook = OnZdoDestroyed;
            zm.m_onZDODestroyed += _hook;
            _hooked = zm;
            if (UserTable == null && !_warnedTable)
            {
                _warnedTable = true;
                Plugin.Log?.LogWarning("quests: this game version has no ZDOID user table the mod can read; kill reports for creatures that still exist are all refused (logged once).");
            }
        }

        public void Detach()
        {
            if (_hooked != null && _hook != null) _hooked.m_onZDODestroyed -= _hook;
            _hooked = null;
            _hook = null;
            _gone.Clear();
            _goneOrder.Clear();
        }

        // ---- IKillWorld ------------------------------------------------------------------------------------------------------------------

        public CreatureView Look(long zdoUser, uint zdoId)
        {
            if (_gone.TryGetValue(KillRules.KeyOf(zdoUser, zdoId), out CreatureView seen)) return seen;

            ZDOMan zm = ZDOMan.instance;
            if (zm == null || !UserKnown(zdoUser)) return null;
            ZDO zdo = zm.GetZDO(new ZDOID(zdoUser, zdoId));
            if (zdo == null || !zdo.IsValid()) return null;
            return IsCreature(zdo.GetPrefab(), out string name) ? Snapshot(zdo, name, false) : null;
        }

        public IEnumerable<PlayerView> Online() => OnlinePlayers();

        public PlayerView Player(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            foreach (PlayerView p in OnlinePlayers())
                if (string.Equals(p.Key, key, StringComparison.Ordinal)) return p;
            return null;
        }

        // ---- what the server sees --------------------------------------------------------------------------------------------------------

        // The death is the SERVER's own sighting: ZDOMan.m_onZDODestroyed reaches every peer, the server included, whoever owned the creature
        // (copied from BlightedHeart: BlightedWorldHeartAI.cs:272-277 and BarrkBotExport.cs, which watch it for the same reason: OnDeath runs only
        // on the creature's owner, usually a player's client).
        private void OnZdoDestroyed(ZDO zdo)
        {
            try
            {
                if (zdo == null || !IsCreature(zdo.GetPrefab(), out string name)) return;
                CreatureView view = Snapshot(zdo, name, true);
                string key = KillRules.KeyOf(zdo.m_uid.UserID, zdo.m_uid.ID);
                double now = Time.realtimeSinceStartup;
                if (!_gone.ContainsKey(key)) _goneOrder.Enqueue(key);
                _gone[key] = view;
                // keep it short: the oldest go when they are past the answerable window, or when there are too many
                while (_goneOrder.Count > 0)
                {
                    string oldest = _goneOrder.Peek();
                    if (_gone.TryGetValue(oldest, out CreatureView o) && now - o.GoneAt <= KillRules.DeathStaysAnswerableSeconds && _goneOrder.Count <= KeepMost) break;
                    _goneOrder.Dequeue();
                    _gone.Remove(oldest);
                }
            }
            catch (Exception)
            {
                // it runs inside the network update: a failure here is a kill not seen, never an error for the game
            }
        }

        private CreatureView Snapshot(ZDO zdo, string name, bool gone)
        {
            var view = new CreatureView
            {
                Gone = gone,
                GoneAt = gone ? Time.realtimeSinceStartup : 0.0,
                Prefab = name,
                Stars = Math.Max(0, zdo.GetInt(ZDOVars.s_level, 1) - 1),
                OwnerPeer = zdo.GetOwner()
            };
            Vector3 at = zdo.GetPosition();
            view.Site = new Position(at.x, at.y, at.z);
            foreach (PlayerView p in OnlinePlayers())
                if (!string.IsNullOrEmpty(p.Name) && zdo.GetBool(ZDOVars.s_attackers + p.Name)) view.Attackers.Add(p.Key);
            return view;
        }

        private bool IsCreature(int prefabHash, out string name)
        {
            if (!_creatures.TryGetValue(prefabHash, out name))
            {
                GameObject go = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefabHash) : null;
                name = go != null && go.GetComponent<Character>() != null && go.GetComponent<global::Player>() == null ? go.name : "";
                if (go != null || ZNetScene.instance != null) _creatures[prefabHash] = name;
            }
            return name.Length > 0;
        }

        private static bool UserKnown(long user)
        {
            try
            {
                return UserTable != null && UserTable.GetValue(null) is List<long> table && table.Contains(user);
            }
            catch (Exception)
            {
                return false;
            }
        }

        // The connected players as the server knows them from its own tables: the key and character from the socket and the character's
        // ZDO (ServerGame.KeyOf), the name the server was told at the handshake, and where the character is, read from the ZDO the server's own
        // table says that peer owns. The host's own player is one of them in a world a player hosts.
        internal static List<PlayerView> OnlinePlayers()
        {
            var list = new List<PlayerView>();
            ZNet net = ZNet.instance;
            if (net == null) return list;

            foreach (ZNetPeer peer in net.GetPeers())
            {
                try
                {
                    if (peer == null || !peer.IsReady() || peer.m_socket == null) continue;
                    KeyResult key = ServerGame.KeyOf(peer, true, out string _);
                    if (key.Status != KeyStatus.Ready) continue;
                    list.Add(new PlayerView
                    {
                        Key = key.Key,
                        Name = peer.m_playerName ?? "",
                        Peer = peer.m_uid,
                        CharUser = peer.m_characterID.UserID,
                        CharId = peer.m_characterID.ID,
                        At = PositionOf(peer)
                    });
                }
                catch (Exception)
                {
                }
            }

            try
            {
                global::Player me = global::Player.m_localPlayer;
                if (!net.IsDedicated() && net.IsServer() && me != null)
                {
                    KeyResult key = ServerGame.LocalKeyOf(out string _);
                    if (key.Status == KeyStatus.Ready)
                    {
                        ZDOID id = me.GetZDOID();
                        Vector3 at = me.transform.position;
                        list.Add(new PlayerView { Key = key.Key, Name = me.GetPlayerName(), Peer = ZNet.GetUID(), CharUser = id.UserID, CharId = id.ID, At = new Position(at.x, at.y, at.z) });
                    }
                }
            }
            catch (Exception)
            {
            }
            return list;
        }

        // The character ZDO's position, and only when the server's own table says THIS peer owns that ZDO (a peer cannot point at another's).
        private static Position? PositionOf(ZNetPeer peer)
        {
            if (peer.m_characterID.IsNone() || ZDOMan.instance == null) return null;
            ZDO zdo = ZDOMan.instance.GetZDO(peer.m_characterID);
            if (zdo == null || !zdo.IsValid() || zdo.GetOwner() != peer.m_uid) return null;
            Vector3 v = zdo.GetPosition();
            return new Position(v.x, v.y, v.z);
        }
    }
}
