// Ported from VALtimaOnline: TreasureMaps/TreasureRules.cs (the reference copy, 2026-12-13).
// Changed: namespace; the map's data class (MapData, a client-held custom-data string) is gone: the server keeps every fact about a map (TreasureBook.cs);
// the rolls take the engine's IRandom so a test can seed them; the messages became 9L tokens (the Key* constants); the Haven-island rule and the
// compass hint are gone (the spots come from the world itself: TreasureSpots.cs); prefab names are this mod's own.
using System;
using System.Collections.Generic;
using System.Globalization;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Treasure
{
    // THE RULES OF THE TREASURE MAPS, pure: no game type, so the offline rig (tools/quest-offline/TreasureTests.cs, group Z) runs them as they are.
    //
    // What they are (ported from the old VALtimaOnline mod, its names replaced by our own on 2026-12-13): seven levels of map, a chest filled by level, guardians, the one who
    // dug the chest and their party open it, one dig per map, a chest that lasts three hours) with Valheim's items: coins for the gold, gems,
    // the biome's materials for the reagents, meads for the scrolls, and the tier's crafting idols (Upgrader0Armor .. Upgrader7Weapon) for the magic items.
    // A creature's map level is the one of its biome's tier: Meadows 0, Black Forest 1, Swamp 2, Mountain 3, Plains 4, Mistlands 5, Ashlands and Deep North 6; a boss
    // drops one level above its biome's. Item and creature names are Valheim's ObjectDB and ZNetScene names (libs-Tools/1.0/ASSET-DATA/sf_data.json); the game
    // layer skips any the running game does not have, and says so once.
    internal sealed class LootLine
    {
        internal string Item;
        internal int Amount;
        internal int Quality = 1;

        /// <summary>A crafting idol (UO's magic items).</summary>
        internal bool Idol;

        public override string ToString() => $"{Item} x{Amount}" + (Quality > 1 ? $" q{Quality}" : "");
    }

    internal static class TreasureRules
    {
        internal const int MaxLevel = 6;
        internal const int Levels = 7;

        /// <summary>How long after the chest appears its guardians come (owner, 2026-12-14: the chest is there at once, so there is no rise to wait out; UO waited 8 s).</summary>
        internal const double GuardianDelaySeconds = 2.0;

        /// <summary>When the guardians of a chest that appeared at <paramref name="appearedAt"/> are due (the same clock).</summary>
        internal static double GuardianDueAt(double appearedAt) => appearedAt + GuardianDelaySeconds;

        /// <summary>TreasureMap.LootChance: a map drops from 1 in 100 kills.</summary>
        internal const double UoLootChance = 0.01;

        // ---------------------------------------------------------------- words (9L: every one is a token the client draws in its own language)

        // The tokens the server sends and the client draws (Localization/English/English.Treasure.cs). A server never sends a sentence.
        internal const string KeyReadShown = "qst_tr_read_shown";
        internal const string KeyBlank = "qst_tr_blank";
        internal const string KeyOff = "qst_tr_off";
        internal const string KeyDigBegin = "qst_tr_dig_begin";
        internal const string KeyOnTop = "qst_tr_on_top";
        internal const string KeyFound = "qst_tr_found";
        internal const string KeyMoved = "qst_tr_moved";
        internal const string KeyBlocked = "qst_tr_blocked";
        internal const string KeyChestUp = "qst_tr_chest_up";
        internal const string KeyTooFar = "qst_tr_too_far";
        internal const string KeyNoActive = "qst_tr_no_active";
        internal const string KeyNotYours = "qst_tr_not_yours";
        internal const string KeyGuarded = "qst_tr_guarded";
        internal const string KeyGone = "qst_tr_gone";
        internal const string KeyChestFar = "qst_tr_chest_far";
        internal const string KeyOpened = "qst_tr_opened";
        internal const string KeyGotMap = "qst_tr_got_map";
        internal const string KeyCloseMiss = "qst_tr_close_miss";
        internal const string KeyBusy = "qst_tr_busy";

        // The seven names, as UO names them (cliloc 1041510 + level: "plainly" to "ingeniously" drawn, 1063452 "ancient"); and the seven biome names.
        // Whole literals on purpose: tools/check_translations.py finds a token by its whole quoted name, and a name built from a prefix would look unused.
        private static readonly string[] NameKeys = { "qst_tr_map_0", "qst_tr_map_1", "qst_tr_map_2", "qst_tr_map_3", "qst_tr_map_4", "qst_tr_map_5", "qst_tr_map_6" };
        private static readonly string[] BiomeKeys = { "qst_tr_biome_0", "qst_tr_biome_1", "qst_tr_biome_2", "qst_tr_biome_3", "qst_tr_biome_4", "qst_tr_biome_5", "qst_tr_biome_6" };

        internal static string NameKey(int level) => NameKeys[ClampLevel(level)];
        internal static string BiomeKey(int level) => BiomeKeys[ClampLevel(level)];

        // ---------------------------------------------------------------- levels and tiers

        internal static int ClampLevel(int level) => level < 0 ? 0 : level > MaxLevel ? MaxLevel : level;

        /// <summary>The prefab of a level's map item (this mod's own clone of the game's deer hide: TreasureItems.cs).</summary>
        internal static string MapPrefab(int level) => "QuestMod_TreasureMap_" + ClampLevel(level).ToString(CultureInfo.InvariantCulture);

        /// <summary>The prefab of a level's chest (a clone of a vanilla treasure chest of the level's biome).</summary>
        internal static string ChestPrefab(int level) => "QuestMod_TreasureChest_" + ClampLevel(level).ToString(CultureInfo.InvariantCulture);

        /// <summary>The level of a map prefab name, or -1 when it is none of ours.</summary>
        internal static int LevelOfPrefab(string prefab)
        {
            const string head = "QuestMod_TreasureMap_";
            if (prefab == null || !prefab.StartsWith(head, StringComparison.Ordinal) || prefab.Length != head.Length + 1) return -1;
            int d = prefab[head.Length] - '0';
            return d >= 0 && d <= MaxLevel ? d : -1;
        }

        /// <summary>The biome tier a level stands for: level 0 is the Meadows (tier 1), level 6 the Ashlands (tier 7).</summary>
        internal static int TierOfLevel(int level) => ClampLevel(level) + 1;

        /// <summary>Heightmap.Biome names to tiers; the Deep North counts as the last tier. 0 for the ocean and anything unknown.</summary>
        internal static int TierOfBiome(string biome)
        {
            switch (biome)
            {
                case "Meadows": return 1;
                case "BlackForest": return 2;
                case "Swamp": return 3;
                case "Mountain": return 4;
                case "Plains": return 5;
                case "Mistlands": return 6;
                case "AshLands": return 7;
                case "DeepNorth": return 7;
                default: return 0;
            }
        }

        /// <summary>Whether a map of this level may name a spot in this biome (the spot chooser's rule 3).</summary>
        internal static bool BiomeFitsLevel(string biome, int level) => TierOfBiome(biome) == TierOfLevel(level);

        // ---------------------------------------------------------------- guardians (TreasureMap.DigTimer: 3, 0, then 4)

        internal static int GuardianCount(int level)
        {
            level = ClampLevel(level);
            return level == 0 ? 3 : level == 1 ? 0 : 4;
        }

        private static readonly string[][] GuardianPools =
        {
            /* 0 Meadows     */ new[] { "Greyling", "Skeleton_Meadows_noarcher", "Greyling" },
            /* 1 Black Forest*/ new[] { "Greydwarf", "Greydwarf_Elite", "Greydwarf_Shaman", "Skeleton_NoArcher" },
            /* 2 Swamp       */ new[] { "Draugr", "Draugr_Elite", "Wraith", "Skeleton_Swamps_noarcher", "Draugr" },
            /* 3 Mountain    */ new[] { "Wolf", "Fenring", "StoneGolem", "Ulv", "Skeleton_Mountains_noarcher" },
            /* 4 Plains      */ new[] { "Goblin", "GoblinBrute", "GoblinShaman", "Deathsquito", "Goblin" },
            /* 5 Mistlands   */ new[] { "Seeker", "SeekerBrute", "Dverger", "Tick", "Seeker" },
            /* 6 Ashlands    */ new[] { "Charred_Melee", "Charred_Archer", "Charred_Twitcher", "Asksvin", "Charred_Mage" },
        };

        /// <summary>The creatures a level's guardians are drawn from (TreasureMap._spawnTypes, in the tier's own creatures).</summary>
        internal static IReadOnlyList<string> GuardianPool(int level) => GuardianPools[ClampLevel(level)];

        /// <summary>The number of guardians a chest brings: UO's number times the setting, rounded half away from zero.</summary>
        internal static int GuardiansFor(int level, double scale) => (int)Math.Round(GuardianCount(level) * scale, MidpointRounding.AwayFromZero);

        /// <summary>True when a chest of this level will not open while one of its guardians lives: the setting is the highest level locked, -1 locks none.</summary>
        internal static bool GuardiansLock(int level, int lockToLevel) => lockToLevel >= 0 && ClampLevel(level) <= lockToLevel;

        // ---------------------------------------------------------------- which creatures drop maps

        // prefab -> biome tier. Only creatures that can drop a map are here: UO's animals carry none (no boar, deer, bear, wolf cub, lox, seal, hen, hare, moose),
        // and neither does a summon, a dummy or a creature that is tamed. A creature the table does not know (a mod's) takes the tier of the biome it died in
        // (the game layer decides whether it is a monster).
        private static readonly Dictionary<string, int> CreatureTiers = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            // Meadows
            { "Greyling", 1 }, { "Skeleton_Meadows", 1 }, { "Skeleton_Meadows_noarcher", 1 },
            // Black Forest
            { "Greydwarf", 2 }, { "Greydwarf_Elite", 2 }, { "Greydwarf_Shaman", 2 }, { "Troll", 2 }, { "Troll_sleeping", 2 }, { "TentaRoot_wild", 2 },
            { "Skeleton", 2 }, { "Skeleton_NoArcher", 2 }, { "Ghost", 2 }, { "Ghost_sleeping", 2 }, { "Ghost_old", 2 }, { "Skeleton_Hildir", 2 }, { "Skeleton_Hildir_nochest", 2 },
            // Swamp
            { "Draugr", 3 }, { "Draugr_sleeping", 3 }, { "Draugr_Ranged", 3 }, { "Draugr_Ranged_sleeping", 3 }, { "Draugr_Elite", 3 }, { "Draugr_Elite_sleeping", 3 },
            { "Wraith", 3 }, { "Blob", 3 }, { "BlobElite", 3 }, { "Abomination", 3 }, { "Writhan", 3 }, { "Skeleton_Swamps", 3 }, { "Skeleton_Swamps_noarcher", 3 },
            { "Skeleton_Poison", 3 }, { "Surtling", 3 }, { "Serpent", 3 },
            // Mountain
            { "Wolf", 4 }, { "Ulv", 4 }, { "Fenring", 4 }, { "Fenring_Cultist", 4 }, { "Hatchling", 4 }, { "StoneGolem", 4 }, { "BlobFrost", 4 },
            { "Skeleton_Mountains", 4 }, { "Skeleton_Mountains_noarcher", 4 }, { "Fenring_Cultist_Hildir", 4 }, { "Fenring_Cultist_Hildir_nochest", 4 },
            // Plains
            { "Goblin", 5 }, { "GoblinArcher", 5 }, { "GoblinShaman", 5 }, { "GoblinBrute", 5 }, { "GoblinDeepNorth", 5 }, { "Deathsquito", 5 }, { "Unbjorn", 5 },
            { "BlobTar", 5 }, { "GoblinBrute_Hildir", 5 }, { "GoblinShaman_Hildir", 5 }, { "GoblinShaman_Hildir_nochest", 5 }, { "GoblinBruteBros", 5 },
            { "GoblinBruteBros_nochest", 5 },
            // Mistlands
            { "Seeker", 6 }, { "SeekerBrute", 6 }, { "SeekerBrood", 6 }, { "Gjall", 6 }, { "Tick", 6 }, { "Dverger", 6 }, { "DvergerMage", 6 },
            { "DvergerMageFire", 6 }, { "DvergerMageIce", 6 }, { "DvergerMageSupport", 6 }, { "TheHive", 6 }, { "BogWitchKvastur", 6 },
            // Ashlands and the Deep North
            { "Charred_Melee", 7 }, { "Charred_Archer", 7 }, { "Charred_Twitcher", 7 }, { "Charred_Mage", 7 }, { "Charred_Melee_Dyrnwyn", 7 }, { "Asksvin", 7 },
            { "Asksvin_hatchling", 7 }, { "Volture", 7 }, { "BlobLava", 7 }, { "BonemawSerpent", 7 }, { "FallenValkyrie", 7 }, { "Morgen", 7 },
            { "Morgen_NonSleeping", 7 }, { "DvergerAshlands", 7 }, { "Greydwarf_Frozen", 7 }, { "Greydwarf_Shaman_Frozen", 7 }, { "Skeleton_DeepNorth", 7 },
            { "Elaking", 7 }, { "ElakingLantern", 7 }, { "ElakingMole", 7 }, { "JotunWarrior", 7 }, { "JotunWarriorDualWield", 7 }, { "JotunWitch", 7 },
            { "Barka", 7 }, { "TrollFrost", 7 }, { "DvergerDeepNorth", 7 }, { "BlobMork", 7 }, { "Frysling", 7 }, { "FallenWarrior", 7 }, { "Ghost_Void", 7 },
        };

        // a boss's own biome tier; its map is one level above a creature of that tier (the boss of the Meadows drops a level 1 map), at most 6
        private static readonly Dictionary<string, int> BossTiers = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            { "Eikthyr", 1 }, { "gd_king", 2 }, { "Bonemass", 3 }, { "Dragon", 4 }, { "GoblinKing", 5 }, { "SeekerQueen", 6 }, { "Fader", 7 },
            { "FrozenKing_p3", 7 }, { "Hive", 6 },
        };

        // creatures that are plain animals or harmless in UO's terms, named so that the fallback never gives them a map
        private static readonly HashSet<string> NoMaps = new HashSet<string>(StringComparer.Ordinal)
        {
            "Boar", "Boar_piggy", "Chicken", "Hen", "Deer", "Deer_White", "Hare", "Seal", "Seal_Pup", "Moose", "Moose_calf", "Lox", "Lox_Calf", "Wolf_cub",
            "Bjorn", "Bjorn_sleeping", "Bat", "Bat_Swamp", "Neck", "Leech", "Leech_cave", "ShadowPerson", "BlobMorkMini", "FrostWisp", "Mistile",
            "FrozenKing", "FrozenKing_p2", "TrainingDummy", "piece_TrainingDummy", "DvergerTest",
        };

        /// <summary>
        /// The biome tier (1 to 7) of a creature that drops maps, 0 when it never does (an animal, a summon, a dummy), -1 when the table does not know it
        /// (the caller then uses the tier of the biome it died in, for a monster).
        /// </summary>
        internal static int CreatureTier(string prefab)
        {
            if (string.IsNullOrEmpty(prefab)) return 0;
            if (NoMaps.Contains(prefab)) return 0;
            if (CreatureTiers.TryGetValue(prefab, out int t)) return t;
            if (BossTiers.TryGetValue(prefab, out int b)) return b;
            // summons: the Aspect of a boss, a spiritcaller's beast, a staff's root and the like
            if (prefab.StartsWith("Aspect_", StringComparison.Ordinal) || prefab.EndsWith("_spiritcaller", StringComparison.Ordinal)
                || prefab.EndsWith("_Summoned", StringComparison.Ordinal) || prefab.EndsWith("_Friendly", StringComparison.Ordinal)
                || prefab.EndsWith("_aspect", StringComparison.Ordinal) || prefab.EndsWith("_Fader", StringComparison.Ordinal)
                || prefab.StartsWith("staff_", StringComparison.Ordinal) || prefab.StartsWith("Tendril", StringComparison.Ordinal)
                || prefab == "TentaRoot" || prefab == "BlobAspect" || prefab.StartsWith("BDS_", StringComparison.Ordinal))
                return 0;
            return -1;
        }

        internal static bool IsBossPrefab(string prefab) => prefab != null && BossTiers.ContainsKey(prefab);

        /// <summary>The map level a creature of this tier drops: the tier's level, one above it for a boss, at most 6.</summary>
        internal static int LevelForKill(int tier, bool boss) => ClampLevel(boss ? tier : tier - 1);

        /// <summary>
        /// The chance that one kill drops a map. <paramref name="percent"/> is the setting for creatures (UO: 1), <paramref name="bossPercent"/> for bosses.
        /// <paramref name="creatureLevel"/> is Valheim's Character.GetLevel (1 for a creature with no star): each star adds <paramref name="starBonus"/>
        /// of the base chance (a star is a paragon in UO's words, and a paragon pays 40 percent more fame and karma).
        /// </summary>
        internal static double DropChance(double percent, double bossPercent, bool boss, int creatureLevel, double starBonus = 0.4)
        {
            double p = (boss ? bossPercent : percent) / 100.0;
            if (!boss && creatureLevel > 1) p *= 1.0 + starBonus * (creatureLevel - 1);
            return p < 0 ? 0 : p > 1 ? 1 : p;
        }

        // ---------------------------------------------------------------- loot

        private static readonly int[][] CoinRange =
        {
            /* 0 */ new[] { 25, 60 }, /* 1 */ new[] { 100, 200 }, /* 2 */ new[] { 150, 300 }, /* 3 */ new[] { 250, 450 }, /* 4 */ new[] { 350, 600 },
            /* 5 */ new[] { 500, 800 }, /* 6 */ new[] { 700, 1200 },
        };

        // how many stacks of each kind a level's chest holds (UO: gems and reagents grow with the level, so do the magic items)
        private static readonly int[] GemStacks = { 2, 2, 3, 3, 4, 5, 6 };
        private static readonly int[] MaterialStacks = { 2, 3, 3, 4, 4, 5, 5 };
        private static readonly int[] MeadStacks = { 1, 2, 2, 3, 3, 3, 3 };

        private static readonly string[][] GemPools =
        {
            /* 0 */ new[] { "AmberPearl", "Amber" },
            /* 1 */ new[] { "Amber", "AmberPearl", "Ruby" },
            /* 2 */ new[] { "Amber", "AmberPearl", "Ruby", "SilverNecklace" },
            /* 3 */ new[] { "Ruby", "Amber", "AmberPearl", "SilverNecklace", "Crystal" },
            /* 4 */ new[] { "Ruby", "AmberPearl", "SilverNecklace", "Crystal", "Obsidian" },
            /* 5 */ new[] { "Ruby", "SilverNecklace", "GemstoneBlue", "GemstoneGreen", "GemstoneRed" },
            /* 6 */ new[] { "GemstoneRed", "GemstoneBlue", "GemstoneGreen", "Ruby", "SilverNecklace" },
        };

        // the biome's materials (UO's reagents): item:least:most. The tier's arrows are here too, as the game's own chests carry them
        private static readonly string[][] MaterialPools =
        {
            /* 0 Meadows      */ new[] { "Flint:8:20", "Resin:8:20", "LeatherScraps:6:15", "DeerHide:3:8", "Feathers:10:25", "Coal:8:20", "Stone:15:40", "Wood:20:50", "ArrowFlint:10:25" },
            /* 1 Black Forest */ new[] { "Copper:4:10", "Tin:4:10", "Bronze:3:8", "BronzeNails:10:25", "Coal:10:25", "FineWood:10:25", "ElderBark:10:25", "GreydwarfEye:10:25", "TrollHide:2:6", "Root:6:15", "ArrowBronze:10:25" },
            /* 2 Swamp        */ new[] { "Iron:4:10", "IronNails:10:25", "Chain:1:3", "Ooze:6:15", "Bloodbag:6:15", "Guck:4:10", "WitheredBone:4:10", "Entrails:6:15", "SurtlingCore:2:5", "ArrowIron:10:25", "ArrowPoison:10:25" },
            /* 3 Mountain     */ new[] { "Silver:4:10", "WolfPelt:3:8", "WolfFang:3:8", "WolfClaw:3:8", "FreezeGland:4:10", "Obsidian:8:20", "Crystal:3:8", "DragonTear:1:3", "Chain:1:3", "ArrowSilver:10:20", "ArrowObsidian:10:25", "ArrowFrost:10:20" },
            /* 4 Plains       */ new[] { "BlackMetal:3:8", "BlackMetalScrap:3:8", "Flax:10:25", "Barley:10:25", "Tar:6:15", "Needle:4:10", "LoxPelt:2:5", "LinenThread:8:20", "GoblinTotem:2:6", "ArrowNeedle:10:25", "BoltBlackmetal:8:20" },
            /* 5 Mistlands    */ new[] { "Eitr:3:8", "Sap:6:15", "Softtissue:4:10", "YggdrasilWood:6:15", "Carapace:4:10", "Mandible:2:6", "Chitin:4:10", "JuteBlue:4:10", "BlackCore:1:2", "ArrowCarapace:10:25", "BoltCarapace:8:20" },
            /* 6 Ashlands     */ new[] { "FlametalNew:2:5", "CharredBone:4:10", "MoltenCore:1:3", "SulfurStone:4:10", "Grausten:6:15", "CelestialFeather:1:3", "MorgenSinew:1:3", "BonemawSerpentScale:2:6", "ArrowCharred:10:25", "BoltCharred:8:20", "AncientCoin:10:30" },
        };

        // the meads stand in for the scrolls
        private static readonly string[][] MeadPools =
        {
            /* 0 */ new[] { "MeadHealthMinor", "MeadStaminaMinor", "MeadTasty" },
            /* 1 */ new[] { "MeadHealthMinor", "MeadStaminaMinor", "MeadTasty", "MeadPoisonResist" },
            /* 2 */ new[] { "MeadHealthMinor", "MeadStaminaMinor", "MeadPoisonResist", "MeadFrostResist" },
            /* 3 */ new[] { "MeadHealthMedium", "MeadStaminaMedium", "MeadFrostResist", "MeadLightfoot" },
            /* 4 */ new[] { "MeadHealthMedium", "MeadStaminaMedium", "MeadStrength", "MeadLightfoot" },
            /* 5 */ new[] { "MeadHealthMajor", "MeadStaminaMedium", "MeadEitrMinor", "MeadHealthLingering" },
            /* 6 */ new[] { "MeadHealthMajor", "MeadStaminaLingering", "MeadEitrLingering", "MeadHealthLingering", "MeadBzerker" },
        };

        // UO's magic items are the tier's crafting idols. Stacks of them in a chest, by level
        private static readonly int[] IdolStacks = { 1, 2, 2, 3, 3, 4, 4 };

        // the chance that one of the idols is of the next tier up (the game's chests carry those at a tenth of the weight)
        private static readonly double[] IdolBonus = { 0.15, 0.15, 0.15, 0.25, 0.25, 0.25, 0.25 };

        /// <summary>The chance that a chest holds another map: UO's level 0 chest holds a new level 0 map three times in four (TreasureMapChest.Fill), the others none.</summary>
        internal static double ChainChance(int level) => level == 0 ? 0.75 : 0.0;

        // UO's level 6 chest holds one artifact: the ancient gemstones of Mork Halla's chest, which the game gives to nothing else
        private static readonly string[] Artifacts = { "AncientGemstoneBlack", "AncientGemstoneGreen", "AncientGemstoneOrange", "AncientGemstonePurple" };

        internal static string IdolName(int index, bool armour) => "Upgrader" + index.ToString(CultureInfo.InvariantCulture) + (armour ? "Armor" : "Weapon");

        private static int Range(IRandom rng, int least, int most) => least + rng.Next(most - least + 1);

        /// <summary>
        /// Rolls a level's chest. <paramref name="multiplier"/> scales amounts (not the number of stacks); <paramref name="idols"/> turns the idols off;
        /// <paramref name="exists"/> says whether the game has an item (anything it lacks is passed over). Deterministic for a seeded <paramref name="rng"/>.
        /// </summary>
        internal static List<LootLine> RollLoot(int level, IRandom rng, double multiplier, bool idols, Func<string, bool> exists)
        {
            level = ClampLevel(level);
            var lines = new List<LootLine>();
            if (multiplier <= 0) multiplier = 1.0;
            bool Has(string name) => exists == null || exists(name);
            int Scaled(int n) => Math.Max(1, (int)Math.Round(n * multiplier));

            // UO: gold 50 to 100 at level 0, level x 1000 above
            if (Has("Coins"))
                lines.Add(new LootLine { Item = "Coins", Amount = Scaled(Range(rng, CoinRange[level][0], CoinRange[level][1])) });

            // UO: level x 3 gems (2 at level 0)
            string[] gems = GemPools[level];
            for (int i = 0, n = GemStacks[level]; i < n; i++)
            {
                string g = Pick(gems, rng, Has);
                if (g == null) continue;
                bool mineral = g == "Crystal" || g == "Obsidian";
                Add(lines, g, mineral ? Scaled(Range(rng, 2, 5)) : Scaled(Range(rng, 1, 2)));
            }

            // UO: level x 3 stacks of 40 to 60 reagents (12 at level 0)
            string[] materials = MaterialPools[level];
            for (int i = 0, n = MaterialStacks[level]; i < n; i++)
            {
                string spec = Pick(materials, rng, s => Has(s.Substring(0, s.IndexOf(':'))));
                if (spec == null) continue;
                string[] p = spec.Split(':');
                Add(lines, p[0], Scaled(Range(rng, int.Parse(p[1], CultureInfo.InvariantCulture), int.Parse(p[2], CultureInfo.InvariantCulture))));
            }

            // UO: level x 5 scrolls
            string[] meads = MeadPools[level];
            for (int i = 0, n = MeadStacks[level]; i < n; i++)
            {
                string m = Pick(meads, rng, Has);
                if (m == null) continue;
                Add(lines, m, Range(rng, 1, 3));
            }

            // UO: 5, 10, 15, 38, 50, 60 magic items (the SE counts): here a few of the tier's idols, armour or weapon, now and then one of the next tier up
            if (idols)
            {
                for (int i = 0, n = IdolStacks[level]; i < n; i++)
                {
                    int index = level + (rng.NextDouble() < IdolBonus[level] && level < 7 ? 1 : 0);
                    string idol = IdolName(index, rng.Next(2) == 0);
                    if (!Has(idol)) continue;
                    // a stack already there takes one more (one line per kind, as the inventory would stack them)
                    bool merged = false;
                    foreach (LootLine l in lines)
                        if (l.Idol && l.Item == idol) { l.Amount += 1; merged = true; break; }
                    if (!merged) lines.Add(new LootLine { Item = idol, Amount = 1, Idol = true });
                }
            }

            // UO: level 6 adds an artifact
            if (level == MaxLevel)
            {
                string a = Pick(Artifacts, rng, Has);
                if (a != null) lines.Add(new LootLine { Item = a, Amount = 1 });
            }
            return lines;
        }

        // a stack that is already in the list gets more, not a second line (the inventory would stack them anyway)
        private static void Add(List<LootLine> lines, string item, int amount)
        {
            foreach (LootLine l in lines)
                if (!l.Idol && l.Item == item) { l.Amount += amount; return; }
            lines.Add(new LootLine { Item = item, Amount = amount });
        }

        private static string Pick(string[] pool, IRandom rng, Func<string, bool> has)
        {
            if (pool == null || pool.Length == 0) return null;
            for (int tries = 0; tries < 8; tries++)
            {
                string s = pool[rng.Next(pool.Length)];
                if (has(s)) return s;
            }
            foreach (string s in pool)
                if (has(s)) return s;
            return null;
        }

        /// <summary>Every item name the loot tables can ask for (to check them against the game's items).</summary>
        internal static IEnumerable<string> AllLootNames()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal) { "Coins" };
            foreach (string[] pool in GemPools) foreach (string s in pool) seen.Add(s);
            foreach (string[] pool in MaterialPools) foreach (string s in pool) seen.Add(s.Substring(0, s.IndexOf(':')));
            foreach (string[] pool in MeadPools) foreach (string s in pool) seen.Add(s);
            for (int i = 0; i <= 7; i++) { seen.Add(IdolName(i, true)); seen.Add(IdolName(i, false)); }
            foreach (string s in Artifacts) seen.Add(s);
            return seen;
        }

        /// <summary>Every creature name the guardian pools can ask for.</summary>
        internal static IEnumerable<string> AllGuardianNames()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string[] pool in GuardianPools) foreach (string s in pool) seen.Add(s);
            return seen;
        }
    }

    // A small deterministic generator (SplitMix64): the same seed gives the same numbers on every machine and runtime, which System.Random does
    // not promise across runtimes. Used for the spot search and for a chest's loot, so a test can name the exact answer.
    internal sealed class SeededRandom : IRandom
    {
        private ulong _state;

        internal SeededRandom(ulong seed)
        {
            _state = seed;
        }

        internal ulong NextUInt64()
        {
            ulong z = unchecked(_state += 0x9E3779B97F4A7C15UL);
            z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
            z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
            return z ^ (z >> 31);
        }

        /// <summary>A number from 0 (included) to 1 (excluded), from the top 53 bits.</summary>
        public double NextDouble() => (NextUInt64() >> 11) * (1.0 / 9007199254740992.0);

        /// <summary>A whole number from 0 to maxExclusive - 1.</summary>
        public int Next(int maxExclusive) => maxExclusive <= 1 ? 0 : (int)(NextUInt64() % (ulong)maxExclusive);

        /// <summary>The seed of a world's n-th map of a level: three numbers mixed so that a change in any one changes the stream.</summary>
        internal static ulong Seed(long worldSeed, long serial, int level)
        {
            ulong h = 0xCBF29CE484222325UL;
            foreach (long part in new[] { worldSeed, serial, (long)level })
            {
                h = unchecked((h ^ (ulong)part) * 0x100000001B3UL);
                h = unchecked(h ^ (h >> 29));
                h = unchecked(h * 0xBF58476D1CE4E5B9UL);
            }
            return h;
        }
    }
}
