using System;
using System.Collections.Generic;
using HarmonyLib;
using QuestMod.Quests.Engine;
using Splatform;
using UnityEngine;

namespace QuestMod.Quests.Server
{
    // THE GAME-TOUCHING PARTS OF SERVING THE REAL BOOK, kept thin: every decision is in ServeRules, QuestRules and QuestSession, which the
    // offline rig runs. This file only reads what the game knows (who a connection is, what prefabs exist, which object is which) and
    // hooks the world's save. NOT run offline; shown only by a server.
    internal static class ServerGame
    {
        // ---- who a connection is -----------------------------------------------------------------------------------------------------

        // The key and the character's name for one connected peer. The platform id is the socket's (never a packet's); the character is the
        // ZDO the peer's `m_characterID` names ONLY IF the server's own table says that peer owns it (QuestRules.CharacterIdFrom). Libs-Tools:
        // PLAYER-IDENTITY-FACTS.md sections 1, 2 and 7 (s_playerID on the character ZDO is the id that lasts; ZDOID.UserID is a session;
        // m_characterID arrives after the peer is ready). Decompile 1.0.32: ZNet.cs:2118 (RPC_CharacterID stores the client's claim),
        // ZNet.cs:1005 and 3088 (the socket's host name is what the ban and admin lists test).
        internal static KeyResult KeyOf(ZNetPeer peer, bool perCharacter, out string characterName)
        {
            characterName = null;
            string platform = peer != null && peer.m_socket != null ? peer.m_socket.GetHostName() : null;
            if (!perCharacter) return QuestRules.Resolve(platform, 0, false);

            long characterId = 0;
            try
            {
                if (peer != null && peer.IsReady() && !peer.m_characterID.IsNone() && ZDOMan.instance != null)
                {
                    ZDO zdo = ZDOMan.instance.GetZDO(peer.m_characterID);
                    if (zdo != null && zdo.IsValid())
                    {
                        characterId = QuestRules.CharacterIdFrom(peer.m_uid, zdo.GetOwner(), zdo.GetLong(ZDOVars.s_playerID, 0L));
                        if (characterId != 0) characterName = zdo.GetString(ZDOVars.s_playerName, "");
                    }
                }
            }
            catch (Exception)
            {
                characterId = 0;   // a character that cannot be read is a character not known yet
            }
            return QuestRules.Resolve(platform, characterId, true);
        }

        // The host's own player in a world it hosts. A dedicated server has none (its own profile is a placeholder:
        // PLAYER-IDENTITY-FACTS.md section 5), and neither has a host that has not spawned yet.
        internal static KeyResult LocalKeyOf(out string characterName)
        {
            characterName = null;
            try
            {
                ZNet net = ZNet.instance;
                Player me = Player.m_localPlayer;
                if (net == null || !net.IsServer() || net.IsDedicated() || me == null) return new KeyResult { Status = KeyStatus.NotReady };
                string platform = PlatformManager.DistributionPlatform.LocalUser.PlatformUserID.ToString();   // as UserInfo.GetLocalUser (UserInfo.cs:11)
                KeyResult key = QuestRules.Resolve(platform, me.GetPlayerID(), true);
                if (key.Status == KeyStatus.Ready) characterName = me.GetPlayerName();
                return key;
            }
            catch (Exception)
            {
                return new KeyResult { Status = KeyStatus.NotReady };
            }
        }

        // ---- the world ---------------------------------------------------------------------------------------------------------------------

        // The prefab tables and the zone system exist only once the world has loaded: the first read of the quest files (which checks prefab names
        // against them) waits for that.
        internal static bool WorldReady()
        {
            ZNet net = ZNet.instance;
            return net != null && net.IsServer() && ZNet.World != null && ZNetScene.instance != null && ObjectDB.instance != null
                   && ObjectDB.instance.m_items != null && ObjectDB.instance.m_items.Count > 0 && ZoneSystem.instance != null && ZDOMan.instance != null;
        }

        // The root folder the world's own folder sits in (worlds_local on a dedicated server and for a local world). A world kept in Steam
        // Cloud has its quest file here too: it is a local file and does not sync (the game's own cloud files go through its cloud API).
        internal static string WorldsRoot() => SaveSystem.GetWorldsSaveRootPath(FileHelpers.FileSource.Local);

        internal static string WorldName(World world) => !string.IsNullOrEmpty(world.m_worldName) ? world.m_worldName : world.m_name;

        // ---- an admin binds the object ZDO (id user:id) --------------------------------------------------------------------------------

        // What the SERVER knows about the object: it looks it up in its own ZDO table and reads the prefab and the place from there. What the
        // admin's client said is only "this ZDO id".
        internal static bool TryDescribeObject(long zdoUser, uint zdoId, out string prefab, out Vector3 position)
        {
            prefab = "";
            position = Vector3.zero;
            if (ZDOMan.instance == null) return false;
            ZDO zdo = ZDOMan.instance.GetZDO(new ZDOID(zdoUser, zdoId));
            if (zdo == null || !zdo.IsValid()) return false;
            position = zdo.GetPosition();
            GameObject go = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(zdo.GetPrefab()) : null;
            prefab = go != null ? go.name : "";
            return true;
        }
    }

    // WHAT THE LOADER ASKS THE GAME. Prefab names are checked against the live prefab tables (ZNetScene and ObjectDB), so a collect of a prefab
    // that has no ItemDrop is an error at load and not a quest that can never finish. Taken from the old mod's GameIndex (reference copy
    // _ref-VALtimaOnline-quests-2026-12-13, Quests\Game\GameIndex.cs), with one change: the Smoothbrain title skills are not known here.
    internal sealed class GameIndex : IGameIndex
    {
        private readonly NpcDirectory _npcs;
        private Dictionary<string, PrefabKind> _prefabs;

        internal GameIndex(NpcDirectory npcs)
        {
            _npcs = npcs;
        }

        public bool PrefabsAvailable => ZNetScene.instance != null && ObjectDB.instance != null && ObjectDB.instance.m_items != null && ObjectDB.instance.m_items.Count > 0;

        public bool IsPrefab(string name, PrefabKind kind)
        {
            if (name == null) return false;
            EnsurePrefabs();
            return _prefabs.TryGetValue(name, out PrefabKind k) && (k & kind) != 0;
        }

        private void EnsurePrefabs()
        {
            if (_prefabs != null) return;
            var map = new Dictionary<string, PrefabKind>(StringComparer.Ordinal);
            if (ZNetScene.instance != null && ZNetScene.instance.m_prefabs != null)
                foreach (GameObject go in ZNetScene.instance.m_prefabs) Add(map, go);
            if (ObjectDB.instance != null && ObjectDB.instance.m_items != null)
                foreach (GameObject go in ObjectDB.instance.m_items) Add(map, go);
            _prefabs = map;
        }

        private static void Add(Dictionary<string, PrefabKind> map, GameObject go)
        {
            if (go == null) return;
            PrefabKind k = PrefabKind.None;
            if (go.GetComponent<Character>() != null) k |= PrefabKind.Character;
            if (go.GetComponent<ItemDrop>() != null) k |= PrefabKind.ItemDrop;
            if (go.GetComponent<Piece>() != null) k |= PrefabKind.Piece;
            if (go.GetComponent<Pickable>() != null) k |= PrefabKind.Pickable;
            if (k == PrefabKind.None) return;
            map.TryGetValue(go.name, out PrefabKind old);
            map[go.name] = old | k;
        }

        public bool SkillsAvailable => true;

        public bool IsSkill(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return Enum.TryParse(name, true, out Skills.SkillType type) && type != Skills.SkillType.None && Enum.IsDefined(typeof(Skills.SkillType), type);
        }

        // The npc list is the whole truth only when an npc module says so (milestone 4): until then an unknown giver is a warning, because
        // an admin may bind an object to it later.
        public bool NpcListIsComplete => false;

        public bool HasNpc(string id) => _npcs.Find(id) != null;

        public bool HasRole(string role, string town)
        {
            var r = new RoleRef { Role = role, Town = town };
            foreach (NpcInfo n in _npcs.All())
                if (r.Matches(n)) return true;
            return false;
        }

        public bool HasPlace(string name) => false;

        public bool HasArea(string name) => false;

        public bool IsKindActive(ObjectiveKind kind) => ServeRules.IsKindActive(kind);
    }

    // THE SERVER'S FACTS: what it can read for itself. A world key is read from the world. A player's skills, player keys and item counts are
    // facts the player's own game would have to report (self-declared; not built yet), so a requirement that needs one does not pass and says so.
    internal sealed class ServerFacts : IFacts
    {
        internal static readonly ServerFacts Instance = new ServerFacts();

        public bool? WorldKey(string key)
        {
            ZoneSystem zs = ZoneSystem.instance;
            return zs == null ? (bool?)null : zs.GetGlobalKey(key);
        }

        public int? SkillLevel(string skill) => null;
        public bool? PlayerKey(string key) => null;
        public int? ItemCount(string prefab) => null;
        public string Season => null;
    }

    // THE WORLD'S SAVE, TWO HOOKS. The quest file is written when the world is, so the two are never far apart:
    //   ZNet.Save(sync, ...) is the one method behind the periodic save (every 30 minutes), the console's save, the host's "save" and the
    //   save inside Shutdown (decompile 1.0.32, ZNet.cs:1401; Shutdown(save) at ZNet.cs:649 calls Save(sync: true)).
    //   ZNet.Shutdown is the end of the world on a dedicated server and on a host (Game.Shutdown, Game.cs:421).
    // The quest file is written AFTER vanilla's own save was started (a postfix); when vanilla skips the save (a load error, the
    // DontSaveWorld session flag) the quest file is written all the same: the character's progress is worth keeping either way.
    [HarmonyPatch(typeof(ZNet), nameof(ZNet.Save))]
    internal static class QuestSavePatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            try
            {
                QuestServer.OnWorldSave();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"quests: saving with the world failed (the quest file is written again at the next save). Reason: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(ZNet), nameof(ZNet.Shutdown))]
    internal static class QuestShutdownPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            try
            {
                QuestServer.OnShutdown();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"quests: the final save failed. Reason: {ex.Message}");
            }
        }
    }
}
