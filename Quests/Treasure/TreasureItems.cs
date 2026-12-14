// Ported from VALtimaOnline: TreasureMaps/TreasureItems.cs (the reference copy, 2026-12-13).
// Changed: the prefabs are this mod's own (QuestMod_TreasureMap_N, QuestMod_TreasureChest_N); every word a player sees is a 9L token the game's own Localization
// resolves (the mod's words are put into it: QuestLocalization.Apply); the map item carries no custom data (the server holds every fact about a map); the chest holds
// nothing (its loot is a numbered grant when it is opened, TreasureBook.Open), so its Container is only the shape the game already draws and hovers.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace QuestMod.Quests.Treasure
{
    // THE ITEMS AND PREFABS OF THE TREASURE MAPS, registered with the game on every machine (the server needs them to author a chest's object).
    //
    //  - QuestMod_TreasureMap_0 .. 6: seven item prefabs, one per level, each a clone of the game's DeerHide (a map drawn on a hide; the game has no paper), made a
    //    Misc item that does not stack. No new art. They are registered in the ObjectDB (an item the ObjectDB cannot find has no drop prefab: the pack's AddItem by name
    //    finds a grant's item there) and in the ZNetScene (a dropped item is a networked object that every client must be able to build from its ZDO).
    //  - QuestMod_TreasureChest_0 .. 6: seven chest prefabs, one per level, each a clone of a vanilla treasure chest of the level's biome with the parts that make it a
    //    building piece or a map location taken off (Piece, WearNTear, RandomSpawn, Beacon) and TreasureChest on it (the discovery effect, and the open request).
    //
    // The names are permanent once a world has been saved with them (a saved ZDO holds its prefab's hash, and a prefab the game does not register is destroyed on a host):
    // add new ones, never rename or drop these.
    internal static class TreasureItems
    {
        internal const string MapDonor = "DeerHide";
        internal const string DescriptionKey = "qst_tr_map_desc";
        internal const string ChestNameKey = "qst_tr_chest_name";
        private const string NameHead = "$qst_tr_map_";

        // the vanilla chest each level's chest is made from, best first: the game's own treasure chests of the level's biome. Every name is in
        // libs-Tools/1.0/ASSET-DATA/sf_data.json (read 2026-12-13). Level 0 is the game's own buried chest (owner, 2026-12-14); the others are set into the ground the
        // same way (TreasureGame.RaiseChest: TreasureGround.ChestSunkMetres, ChestLeanDegrees), which is where a buried chest's look comes from: its model is the plain
        // Meadows chest's (read from the bundle: the same meshes at the same scale).
        private static readonly string[][] ChestDonors =
        {
            /* 0 Meadows      */ new[] { "TreasureChest_meadows_buried", "TreasureChest_meadows", "TreasureChest_meadows_01", "piece_chest_wood" },
            /* 1 Black Forest */ new[] { "TreasureChest_blackforest", "TreasureChest_meadows", "piece_chest_wood" },
            /* 2 Swamp        */ new[] { "TreasureChest_swamp", "TreasureChest_sunkencrypt", "piece_chest" },
            /* 3 Mountain     */ new[] { "TreasureChest_mountains", "TreasureChest_mountaincave", "piece_chest" },
            /* 4 Plains       */ new[] { "TreasureChest_heath", "TreasureChest_plains_stone", "piece_chest_blackmetal" },
            /* 5 Mistlands    */ new[] { "TreasureChest_dvergrtown", "TreasureChest_dvergrtower", "piece_chest_blackmetal" },
            /* 6 Ashlands     */ new[] { "Morkhalla_ChestAncient", "TreasureChest_ashland_stone", "piece_chest_blackmetal" },
        };

        private static GameObject _box;
        private static readonly GameObject[] Maps = new GameObject[TreasureRules.Levels];
        private static readonly GameObject[] Chests = new GameObject[TreasureRules.Levels];
        private static readonly string[] ChestMade = new string[TreasureRules.Levels];
        private static bool _warnedMap, _builtLogged;
        private static readonly HashSet<int> WarnedChest = new HashSet<int>();

        internal static GameObject MapPrefab(int level) => Maps[TreasureRules.ClampLevel(level)];

        internal static GameObject ChestPrefab(int level) => Chests[TreasureRules.ClampLevel(level)];

        // ---------------------------------------------------------------- registration

        [HarmonyPatch(typeof(ObjectDB), "Awake")]
        internal static class AwakePatch
        {
            private static void Postfix(ObjectDB __instance) => Register(__instance);
        }

        [HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.CopyOtherDB))]
        internal static class CopyPatch
        {
            private static void Postfix(ObjectDB __instance) => Register(__instance);
        }

        [HarmonyPatch(typeof(ZNetScene), "Awake")]
        internal static class SceneAwakePatch
        {
            private static void Postfix(ZNetScene __instance) => Register(__instance);
        }

        // Each world session builds a new ObjectDB (and the menu has its own) and a new ZNetScene: the clones are made once and added to each.
        internal static void Register(ObjectDB db)
        {
            try
            {
                if (db == null || db.m_items == null || db.m_items.Count == 0) return;
                EnsureBuilt(db, ZNetScene.instance);
                bool added = false;
                foreach (GameObject map in Maps)
                {
                    if (map == null) continue;
                    int hash = map.name.GetStableHashCode();
                    // UpdateRegisters adds each item's hash to a dictionary and throws on a second one: never add it twice
                    if (db.m_items.Contains(map) || db.m_items.Any(i => i != null && i.name.GetStableHashCode() == hash)) continue;
                    db.m_items.Add(map);
                    added = true;
                }
                if (added) db.UpdateRegisters();
            }
            catch (Exception e)
            {
                Plugin.Log?.LogError($"treasure: could not register the map items: {e}");
            }
        }

        internal static void Register(ZNetScene zns)
        {
            try
            {
                if (zns == null || zns.m_prefabs == null || zns.m_prefabs.Count == 0) return;
                EnsureBuilt(ObjectDB.instance, zns);
                int added = 0;
                foreach (GameObject go in Maps.Concat(Chests))
                {
                    if (go == null) continue;
                    if (!zns.m_prefabs.Contains(go)) zns.m_prefabs.Add(go);
                    zns.m_namedPrefabs[go.name.GetStableHashCode()] = go;
                    added++;
                }
                Plugin.Log?.LogInfo($"treasure: registered {added} of {TreasureRules.Levels * 2} prefabs with the world's objects ({Maps.Count(m => m != null)} maps, {Chests.Count(c => c != null)} chests)");
            }
            catch (Exception e)
            {
                Plugin.Log?.LogError($"treasure: could not register the treasure prefabs: {e}");
            }
        }

        // ---------------------------------------------------------------- building

        private static GameObject Box()
        {
            if (_box == null)
            {
                _box = new GameObject("QuestMod_TreasurePrefabs");
                _box.SetActive(false);   // under an inactive parent a clone never wakes (no ItemDrop or ZNetView of its own in the world)
                UnityEngine.Object.DontDestroyOnLoad(_box);
            }
            return _box;
        }

        private static GameObject Donor(ObjectDB db, ZNetScene zns, string name)
        {
            GameObject go = db != null ? db.GetItemPrefab(name) : null;
            if (go == null && zns != null) go = zns.GetPrefab(name);
            return go;
        }

        private static void EnsureBuilt(ObjectDB db, ZNetScene zns)
        {
            for (int level = 0; level < TreasureRules.Levels; level++)
            {
                if (Maps[level] == null) Maps[level] = BuildMap(db, zns, level);
                if (Chests[level] == null && zns != null) Chests[level] = BuildChest(zns, level);
            }
            if (!_builtLogged && Maps.All(m => m != null) && Chests.All(c => c != null))
            {
                _builtLogged = true;
                Plugin.Log?.LogInfo($"treasure: the treasure prefabs are built: maps from {MapDonor}; chests from {string.Join(", ", ChestMade)}");
            }
        }

        private static GameObject BuildMap(ObjectDB db, ZNetScene zns, int level)
        {
            GameObject model = Donor(db, zns, MapDonor);
            ItemDrop modelDrop = model != null ? model.GetComponent<ItemDrop>() : null;
            if (modelDrop == null)
            {
                // the main menu's ObjectDB lacks the game's items: the game's own, a moment later, has them
                if (!_warnedMap)
                {
                    _warnedMap = true;
                    Plugin.Log?.LogInfo($"treasure: this ObjectDB ({db?.m_items?.Count ?? 0} items) has no {MapDonor}: the treasure maps wait for one that has");
                }
                return null;
            }
            GameObject go = UnityEngine.Object.Instantiate(model, Box().transform, false);
            go.name = TreasureRules.MapPrefab(level);
            ItemDrop drop = go.GetComponent<ItemDrop>();
            ItemDrop.ItemData.SharedData s = drop.m_itemData.m_shared;
            s.m_name = NameHead + level.ToString(System.Globalization.CultureInfo.InvariantCulture);
            s.m_description = "$" + DescriptionKey;
            s.m_itemType = ItemDrop.ItemData.ItemType.Misc;
            s.m_maxStackSize = 1;
            s.m_maxQuality = 1;
            s.m_weight = 0.1f;
            s.m_value = 0;
            s.m_teleportable = true;
            s.m_questItem = false;
            s.m_variants = 0;
            s.m_useDurability = false;
            drop.m_itemData.m_stack = 1;
            drop.m_itemData.m_quality = 1;
            return go;
        }

        private static GameObject BuildChest(ZNetScene zns, int level)
        {
            GameObject donor = null;
            string made = null;
            foreach (string name in ChestDonors[level])
            {
                GameObject candidate = zns.GetPrefab(name);
                if (candidate == null || candidate.GetComponentInChildren<Container>(true) == null) continue;
                donor = candidate;
                made = name;
                break;
            }
            if (donor == null)
            {
                if (WarnedChest.Add(level)) Plugin.Log?.LogWarning($"treasure: none of {string.Join(", ", ChestDonors[level])} is in this game with a Container: the level {level} chest waits");
                return null;
            }
            GameObject go = UnityEngine.Object.Instantiate(donor, Box().transform, false);
            go.name = TreasureRules.ChestPrefab(level);
            // what makes it a building piece (the hammer can take it down, monsters attack it, the wishbone finds it, a location may leave it out)
            Strip<WearNTear>(go);
            Strip<Piece>(go);
            Strip<RandomSpawn>(go);
            Strip<Beacon>(go);
            Container c = go.GetComponentInChildren<Container>(true);
            c.m_name = "$" + ChestNameKey;
            c.m_discoverStat = PlayerStatType.None;          // the game's chest-found counters are for its own chests
            c.m_privacy = Container.PrivacySetting.Public;   // who may open it is the server's rule (TreasureBook.Open), not the container's
            c.m_checkGuardStone = false;
            c.m_autoDestroyEmpty = false;                    // the chest holds nothing: it goes when the server destroys it
            c.m_defaultItems = new DropTable();
            c.m_destroyedLootPrefab = null;
            go.AddComponent<TreasureChest>();
            ChestMade[level] = made;
            return go;
        }

        private static void Strip<T>(GameObject go) where T : Component
        {
            foreach (T c in go.GetComponentsInChildren<T>(true))
                if (c != null) UnityEngine.Object.DestroyImmediate(c);
        }

        // ---------------------------------------------------------------- what an item is

        /// <summary>The level of a treasure map item (by its drop prefab or its name token), or -1 when the item is not one.</summary>
        internal static int LevelOf(ItemDrop.ItemData item)
        {
            if (item == null || item.m_shared == null) return -1;
            if (item.m_dropPrefab != null)
            {
                int l = TreasureRules.LevelOfPrefab(item.m_dropPrefab.name);
                if (l >= 0) return l;
            }
            string name = item.m_shared.m_name ?? "";
            if (name.Length == NameHead.Length + 1 && name.StartsWith(NameHead, StringComparison.Ordinal))
            {
                int d = name[NameHead.Length] - '0';
                if (d >= 0 && d <= TreasureRules.MaxLevel) return d;
            }
            return -1;
        }
    }
}
