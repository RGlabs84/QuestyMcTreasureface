// Ported from VALtimaOnline: TreasureMaps/TreasureServer.cs (Author, the chest, the guardians, the sweep; the reference copy, 2026-12-13).
// Changed: the chest holds no items (its loot is a grant when it is opened); the dig spots are not read from a file but chosen from the world (TreasureSpots.cs, this file
// brings WorldGenerator, ZoneSystem and the ZDO table to it); every decision moved to TreasureBook, which the offline rig runs.
using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using QuestMod.Quests.Engine;
using QuestMod.Quests.Server;
using UnityEngine;

namespace QuestMod.Quests.Treasure
{
    // THE GAME-TOUCHING PARTS OF THE TREASURE MAPS ON THE SERVER, kept thin: every decision is in TreasureBook.cs and TreasureSpots.cs, which the offline rig runs.
    // NOT run offline; shown only by a server. THE FACTS THIS RESTS ON (libs-Tools first, then the 1.0.32 decompile, assembly_valheim; each also in docs/TREASURE-SPOTS.md):
    //   - WorldGenerator.GetBiome(x, z) and GetHeight(x, z) are noise reads that need no loaded zone (WorldGenerator.cs:779, :998;
    //     libs-Tools IMPLEMENTATIONS/MistsofAvalor.md:651, VANILLA-SPAWN-TABLES-AND-BIOME-LOOKUP-FACTS.md). The height is the generated ground, not terraforming.
    //   - ZoneSystem.m_waterLevel is the sea (ZoneSystem.cs:472, 30); m_locationInstances holds every placed location (ZoneSystem.cs:549), its position and radii
    //     (LocationInstance :264, ZoneLocation m_exteriorRadius / m_interiorRadius :191-193); the start is the one named StartTemple.
    //   - A piece a player placed carries its creator's id on its ZDO (ZDOVars.s_creator, ZDOVars.cs:69). The server's ZDOMan holds every object of the world.
    //   - A dedicated server pins its reference position far away, so a chest and a guardian are persistent ZDOs written key by key (as the old mod, and the way an NPC is
    //     authored), and the engine hands each to the nearest client, which builds the object from it. ZDOMan.CreateNewZDO :725, SetDirtySector :745, DestroyZDO :980;
    //     DestroyZDO does nothing for a ZDO this peer does not own, hence the SetOwner first. It QUEUES the id: ZDOMan.Update sends it (SendDestroyed :988, called :871) and
    //     HandleDestroyedZDO takes the object out of m_objectsByID (:1039), so the table holds a removed chest until the next frame.
    //   - The chest and its guardians stand on the LIVE ground (TreasureGround.cs: a dedicated server has no terrain loaded, so it rebuilds the mesh from the generated height and the
    //     zone's stored terrain work), not on WorldGenerator.GetHeight, which the player's own dig has just lowered.
    internal sealed class GameTerrain : ISpotTerrain
    {
        public string BiomeAt(float x, float z)
        {
            switch (WorldGenerator.instance.GetBiome(x, z))
            {
                case Heightmap.Biome.Meadows: return "Meadows";
                case Heightmap.Biome.BlackForest: return "BlackForest";
                case Heightmap.Biome.Swamp: return "Swamp";
                case Heightmap.Biome.Mountain: return "Mountain";
                case Heightmap.Biome.Plains: return "Plains";
                case Heightmap.Biome.Mistlands: return "Mistlands";
                case Heightmap.Biome.AshLands: return "AshLands";
                case Heightmap.Biome.DeepNorth: return "DeepNorth";
                case Heightmap.Biome.Ocean: return "Ocean";
                default: return "Other";
            }
        }

        public float HeightAt(float x, float z) => WorldGenerator.instance.GetHeight(x, z);

        public float WaterLevel => ZoneSystem.instance != null ? ZoneSystem.instance.m_waterLevel : 30f;
    }

    internal sealed class GameTreasureWorld : ITreasureWorld
    {
        private sealed class Pending
        {
            internal float Due;
            internal string ChestId = "";
            internal int Level;
            internal Vector3 At;
            internal long Owner;
        }

        private const float ScanEvery = 300f;   // seconds the buildings and places are kept before they are read again
        private const float CellMetres = 16f;    // one building point per cell

        private readonly Func<TreasureSettings> _settings;
        private readonly GameTerrain _terrain = new GameTerrain();
        private readonly System.Random _rng = new System.Random();
        private readonly Dictionary<string, ZDOID> _chestZdo = new Dictionary<string, ZDOID>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<ZDOID>> _guards = new Dictionary<string, List<ZDOID>>(StringComparer.Ordinal);
        private readonly List<Pending> _coming = new List<Pending>();
        private readonly HashSet<string> _missing = new HashSet<string>(StringComparer.Ordinal);
        private SpotPointIndex _buildings = new SpotPointIndex();
        private List<SpotCircle> _places = new List<SpotCircle>();
        private SpotPoint _start;
        private float _scannedAt = -1e9f;

        internal GameTreasureWorld(Func<TreasureSettings> settings)
        {
            _settings = settings;
        }

        internal int GuardianCount
        {
            get
            {
                int n = 0;
                foreach (List<ZDOID> list in _guards.Values) n += list.Count;
                return n;
            }
        }

        internal int ComingCount => _coming.Count;
        internal int ChestObjects => _chestZdo.Count;

        private static bool Verbose(TreasureSettings s) => s != null && s.Log;

        // ---------------------------------------------------------------- the spot

        // Reads the places and the players' pieces again when the last read is old. The pieces are the server's own ZDO table (every object of the world),
        // thinned to one point per 16 m cell: a base of ten thousand pieces is a few hundred points.
        private void Refresh()
        {
            float now = Time.realtimeSinceStartup;
            if (now - _scannedAt < ScanEvery) return;
            _scannedAt = now;

            var places = new List<SpotCircle>();
            var start = new SpotPoint(0f, 0f);
            bool foundStart = false;
            ZoneSystem zs = ZoneSystem.instance;
            if (zs != null)
            {
                foreach (ZoneSystem.LocationInstance li in zs.m_locationInstances.Values)
                {
                    if (li.m_location == null) continue;
                    float r = Mathf.Max(li.m_location.m_exteriorRadius, li.m_location.m_interiorRadius);
                    places.Add(new SpotCircle(li.m_position.x, li.m_position.z, r));
                    if (!foundStart && li.m_location.m_prefabName == "StartTemple")
                    {
                        start = new SpotPoint(li.m_position.x, li.m_position.z);
                        foundStart = true;
                    }
                }
            }
            _places = places;
            _start = start;

            var index = new SpotPointIndex();
            var cells = new HashSet<long>();
            if (ZDOMan.instance != null)
            {
                foreach (ZDO z in ZDOMan.instance.m_objectsByID.Values)
                {
                    if (z.GetLong(ZDOVars.s_creator, 0L) == 0L) continue;
                    Vector3 p = z.GetPosition();
                    long cell = ((long)Mathf.FloorToInt(p.x / CellMetres) << 32) ^ (uint)Mathf.FloorToInt(p.z / CellMetres);
                    if (cells.Add(cell)) index.Add(p.x, p.z);
                }
            }
            _buildings = index;
            Plugin.Log?.LogInfo($"treasure: read the world for spots: {places.Count} places, {index.Count} building points, start at {start.X:0} {start.Z:0}{(foundStart ? "" : " (no start temple: the centre)")}");
        }

        public SpotResult FindSpot(int level, ulong seed, IList<SpotPoint> inUse)
        {
            if (WorldGenerator.instance == null) return new SpotResult { Seed = seed };
            Refresh();
            TreasureSettings s = _settings();
            var limits = new SpotLimits { StartClear = s.Spot.StartClear, BuildingClear = s.Spot.BuildingClear, Tries = s.Spot.Tries };
            return SpotChooser.Choose(_terrain, level, seed, _start, _buildings, _places, inUse, limits);
        }

        // ---------------------------------------------------------------- who and where

        public Position? PlayerAt(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            foreach (PlayerView p in ServerKillWorld.OnlinePlayers())
                if (string.Equals(p.Key, key, StringComparison.Ordinal)) return p.At;
            return null;
        }

        internal static PlayerView PlayerOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            foreach (PlayerView p in ServerKillWorld.OnlinePlayers())
                if (string.Equals(p.Key, key, StringComparison.Ordinal)) return p;
            return null;
        }

        public bool ItemExists(string prefab)
        {
            bool ok = ObjectDB.instance != null && ObjectDB.instance.GetItemPrefab(prefab) != null;
            if (!ok && _missing.Add(prefab)) Plugin.Log?.LogWarning($"treasure: the loot table names {prefab}, which this game does not have: it is passed over (logged once)");
            return ok;
        }

        // A creature the table does not know (a mod's) drops maps only if it is a monster by the game's own factions, at the tier of the biome it died in.
        public int TierOfUnknown(string prefab, Position site, out bool boss)
        {
            boss = false;
            GameObject go = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefab) : null;
            Character known = go != null ? go.GetComponent<Character>() : null;
            if (known == null || !IsMonster(known) || WorldGenerator.instance == null) return 0;
            boss = known.m_boss;
            return TreasureRules.TierOfBiome(WorldGenerator.instance.GetBiome(site.X, site.Z).ToString());
        }

        private static bool IsMonster(Character c)
        {
            if (c.m_health < 40f || c.GetComponent<MonsterAI>() == null) return false;
            switch (c.m_faction)
            {
                case Character.Faction.ForestMonsters:
                case Character.Faction.Undead:
                case Character.Faction.Demon:
                case Character.Faction.MountainMonsters:
                case Character.Faction.SeaMonsters:
                case Character.Faction.PlainsMonsters:
                case Character.Faction.MistlandsMonsters:
                case Character.Faction.Boss:
                case Character.Faction.DeepNorth:
                    return true;
                default:
                    return false;
            }
        }

        // ---------------------------------------------------------------- the chest

        private static float GroundY(float x, float z) => WorldGenerator.instance != null ? WorldGenerator.instance.GetHeight(x, z) : (ZoneSystem.instance != null ? ZoneSystem.instance.m_waterLevel : 30f);

        public bool RaiseChest(ChestRecord chest, int guardians)
        {
            GameObject prefab = TreasureItems.ChestPrefab(chest.Level);
            if (prefab == null || ZNetScene.instance == null || !ZNetScene.instance.HasPrefab(prefab.name.GetStableHashCode()))
            {
                Plugin.Log?.LogWarning($"treasure: the level {chest.Level} chest prefab is not in this game: no chest can be raised");
                return false;
            }
            // the ground as the dig has left it (LiveGround: the zone's stored terrain work, which a dedicated server holds although it has no terrain loaded), else as generated
            float generated = GroundY(chest.X, chest.Z);
            float? live = new LiveGround().TryHeightAt(chest.X, chest.Z);
            float ground = TreasureGround.Pick(generated, live);
            // set into the ground at once, as the game's buried chest is: its foot ChestSunkMetres below the ground, leaning ChestLeanDegrees about its own long axis
            var at = new Vector3(chest.X, TreasureGround.ChestFootHeight(ground), chest.Z);
            Quaternion turned = Quaternion.Euler(0f, (float)(_rng.NextDouble() * 360.0), 0f) * Quaternion.Euler(-TreasureGround.ChestLeanDegrees, 0f, 0f);
            Plugin.Log?.LogInfo($"treasure: the chest of map {chest.Id} is set into the {(live.HasValue ? "live" : "generated")} ground, {ground:0.00} m (generated {generated:0.00} m, live {(live.HasValue ? live.Value.ToString("0.00", CultureInfo.InvariantCulture) : "not readable")}), its foot at {at.y:0.00} m");
            ZDO z = Author(prefab.name, at, turned, k =>
            {
                k.Set(TreasureChest.KeyId, chest.Id);
                k.Set(TreasureChest.KeyLevel, chest.Level);
                k.Set(TreasureChest.KeyRaised, ZNet.instance.GetTime().Ticks);
                k.Set(ZDOVars.s_addedDefaultItems, true);   // the chest's own default loot is none, and must stay none
                return true;
            });
            if (z == null) return false;
            chest.Y = at.y;
            _chestZdo[chest.Id] = z.m_uid;

            if (guardians > 0)
            {
                PlayerView digger = PlayerOf(chest.Digger);
                _coming.Add(new Pending { Due = (float)TreasureRules.GuardianDueAt(Time.realtimeSinceStartup), ChestId = chest.Id, Level = chest.Level, At = at, Owner = digger != null ? digger.Peer : 0L });
            }
            return true;
        }

        public void RemoveChest(ChestRecord chest)
        {
            if (chest == null) return;
            _coming.RemoveAll(p => p.ChestId == chest.Id);
            if (_chestZdo.TryGetValue(chest.Id, out ZDOID uid))
            {
                _chestZdo.Remove(chest.Id);
                Remove(ZDOMan.instance != null ? ZDOMan.instance.GetZDO(uid) : null);
            }
        }

        public bool GuardiansAlive(string chestId)
        {
            foreach (Pending p in _coming)
                if (p.ChestId == chestId) return true;   // they are on their way
            if (!_guards.TryGetValue(chestId, out List<ZDOID> list)) return false;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                ZDO z = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(list[i]) : null;
                if (z == null || !z.IsValid()) list.RemoveAt(i);   // killed
            }
            if (list.Count == 0)
            {
                _guards.Remove(chestId);
                return false;
            }
            return true;
        }

        /// <summary>Authors a persistent ZDO of a prefab: the place, a turn, and keys the caller fills in. Null when the prefab is not registered.</summary>
        private static ZDO Author(string prefab, Vector3 pos, float yaw, Func<ZDO, bool> keys) => Author(prefab, pos, Quaternion.Euler(0f, yaw, 0f), keys);

        private static ZDO Author(string prefab, Vector3 pos, Quaternion rotation, Func<ZDO, bool> keys)
        {
            int hash = prefab.GetStableHashCode();
            if (ZNetScene.instance == null || !ZNetScene.instance.HasPrefab(hash))
            {
                Plugin.Log?.LogWarning($"treasure: prefab {prefab} is not registered: it is skipped");
                return null;
            }
            ZDO z = ZDOMan.instance.CreateNewZDO(pos, hash);
            z.SetPrefab(hash);                                   // CreateNewZDO does not store it
            z.SetPosition(pos);
            z.SetRotation(rotation);
            z.Persistent = true;                                 // ZNetView.Awake does not re-apply the prefab's flag to a ZDO it adopts
            z.Distant = false;
            GameObject go = ZNetScene.instance.GetPrefab(hash);
            ZNetView view = go != null ? go.GetComponent<ZNetView>() : null;
            z.Type = view != null ? view.m_type : ZDO.ObjectType.Default;
            bool ok;
            try
            {
                ok = keys(z);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogError($"treasure: the keys of a {prefab} could not be written: {e}");
                ok = false;
            }
            if (!ok)
            {
                z.SetOwner(ZDOMan.GetSessionID());
                ZDOMan.instance.DestroyZDO(z);
                return null;
            }
            ZDOMan.instance.SetDirtySector(z);
            return z;
        }

        // DestroyZDO does nothing for a ZDO this peer does not own
        private static void Remove(ZDO z)
        {
            if (z == null || !z.IsValid()) return;
            z.SetOwner(ZDOMan.GetSessionID());
            ZDOMan.instance.DestroyZDO(z);
        }

        // ---------------------------------------------------------------- the guardians (TreasureMap.DigTimer, TreasureMap.Spawn)

        /// <summary>Every frame: the chests that appeared TreasureRules.GuardianDelaySeconds ago bring their guardians (a chest that was taken away in the meantime brings none).</summary>
        internal void TickGuardians(TreasureBook book)
        {
            if (_coming.Count == 0) return;
            float now = Time.realtimeSinceStartup;
            for (int i = _coming.Count - 1; i >= 0; i--)
            {
                Pending p = _coming[i];
                if (now < p.Due) continue;
                _coming.RemoveAt(i);
                try
                {
                    if (book.FindChest(p.ChestId) == null) continue;
                    int made = SpawnGuardians(p.ChestId, p.Level, p.At, p.Owner, TreasureRules.GuardiansFor(p.Level, _settings().GuardianScale));
                    if (made > 0 || Verbose(_settings())) Plugin.Log?.LogInfo($"treasure: {made} guardian(s) came for the chest of map {p.ChestId} (level {p.Level})");
                }
                catch (Exception e)
                {
                    Plugin.Log?.LogError($"treasure: the guardians could not come: {e}");
                }
            }
        }

        // owner: the peer (or this process) whose machine runs the guardians' first moves; 0 leaves them to the engine
        internal int SpawnGuardians(string chestId, int level, Vector3 chestAt, long owner, int count)
        {
            IReadOnlyList<string> pool = TreasureRules.GuardianPool(level);
            int made = 0;
            var liveGround = new LiveGround();   // the ground the dig left, remembered for this one coming of the guardians
            Func<float, float, float> ground = (gx0, gz0) => liveGround.HeightAt(gx0, gz0, GroundY(gx0, gz0));
            for (int i = 0; i < count; i++)
            {
                string prefab = pool[_rng.Next(pool.Count)];
                if (ZNetScene.instance == null || !ZNetScene.instance.HasPrefab(prefab.GetStableHashCode())) continue;
                // a ring of five to nine metres on dry ground, else the nearest dry ground within 15 m (SpotChooser.GuardianSpot); a Swamp chest's
                // guardians may stand as low as the chest itself (its 0.3 m margin), every other level's need 0.4 m
                float margin = level == 2 ? Math.Min(0.4f, new SpotLimits().SwampDryMargin) : 0.4f;
                if (!SpotChooser.GuardianSpot(chestAt.x, chestAt.z, ground, _terrain.WaterLevel, margin, () => _rng.NextDouble(), out float x, out float zc)) continue;
                Vector3 pos = new Vector3(x, ground(x, zc) + 0.4f, zc);
                string id = chestId;
                Vector3 home = chestAt;
                ZDO z = Author(prefab, pos, (float)(_rng.NextDouble() * 360.0), k =>
                {
                    k.Set(TreasureChest.KeyGuardian, id);
                    k.Set(TreasureChest.KeyRaised, ZNet.instance.GetTime().Ticks);
                    k.Set("spawnpoint", home);   // BaseAI's own key: where it stands when idle and where it heads back to
                    return true;
                });
                if (z == null) continue;
                // last: the digger's machine runs its first moves (when they are still here), and the engine hands it on when they leave
                if (owner != 0 && (owner == ZNet.GetUID() || ZNet.instance.GetPeer(owner) != null)) z.SetOwner(owner);
                if (!_guards.TryGetValue(chestId, out List<ZDOID> list)) _guards[chestId] = list = new List<ZDOID>();
                list.Add(z.m_uid);
                made++;
            }
            return made;
        }

        /// <summary>Guardians past the chest's lifetime go (a chest that crumbled leaves none standing for ever).</summary>
        internal void SweepGuardians(double lifetimeSeconds)
        {
            if (_guards.Count == 0 || ZNet.instance == null) return;
            DateTime now = ZNet.instance.GetTime();
            foreach (string chestId in new List<string>(_guards.Keys))
            {
                List<ZDOID> list = _guards[chestId];
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    ZDO z = ZDOMan.instance.GetZDO(list[i]);
                    if (z == null || !z.IsValid()) { list.RemoveAt(i); continue; }
                    long ticks = z.GetLong(TreasureChest.KeyRaised, 0L);
                    double age = ticks == 0L ? lifetimeSeconds + 1 : (now - new DateTime(ticks)).TotalSeconds;
                    if (age < lifetimeSeconds) continue;
                    Remove(z);
                    list.RemoveAt(i);
                }
                if (list.Count == 0) _guards.Remove(chestId);
            }
        }

        // ---------------------------------------------------------------- what a world already has

        /// <summary>Finds the chest and guardian objects a restart keeps (their ZDOs are persistent) and removes any chest the book has no record of. Returns (chests, guardians, orphans).</summary>
        internal void Scan(TreasureBook book, out int chests, out int guards, out int orphans)
        {
            chests = guards = orphans = 0;
            _chestZdo.Clear();
            _guards.Clear();
            if (ZDOMan.instance == null) return;
            var chestHashes = new HashSet<int>();
            for (int l = 0; l < TreasureRules.Levels; l++) chestHashes.Add(TreasureRules.ChestPrefab(l).GetStableHashCode());
            var guardHashes = new HashSet<int>();
            foreach (string n in TreasureRules.AllGuardianNames()) guardHashes.Add(n.GetStableHashCode());

            var strays = new List<ZDO>();
            foreach (ZDO z in ZDOMan.instance.m_objectsByID.Values)
            {
                int h = z.GetPrefab();
                if (chestHashes.Contains(h))
                {
                    string id = z.GetString(TreasureChest.KeyId, "");
                    if (id.Length == 0) continue;
                    ChestRecord rec = book.FindChest(id);
                    if (rec == null || rec.Opened) { strays.Add(z); continue; }
                    _chestZdo[id] = z.m_uid;
                    chests++;
                }
                else if (guardHashes.Contains(h))
                {
                    string id = z.GetString(TreasureChest.KeyGuardian, "");
                    if (id.Length == 0) continue;
                    if (!_guards.TryGetValue(id, out List<ZDOID> list)) _guards[id] = list = new List<ZDOID>();
                    list.Add(z.m_uid);
                    guards++;
                }
            }
            foreach (ZDO z in strays) { Remove(z); orphans++; }
        }

        /// <summary>Removes every guardian standing (an admin's clear).</summary>
        internal int ClearGuardians()
        {
            int n = 0;
            foreach (List<ZDOID> list in _guards.Values)
                foreach (ZDOID uid in list)
                {
                    ZDO z = ZDOMan.instance.GetZDO(uid);
                    if (z != null && z.IsValid()) { Remove(z); n++; }
                }
            _guards.Clear();
            _coming.Clear();
            return n;
        }
    }
}
