using BepInEx.Configuration;

namespace QuestMod.Configuration
{
    // THE TREASURE MAPS' SETTINGS (milestone 5), in a file of their own so the quest settings stay as they were. The old mod's fourteen (VALtimaOnline's section
    // "12 Treasure Maps"), sorted by who owns them (hard rule 4):
    //   SERVER-OWNED, synced through ServerSync and locked (anything that decides what drops, what a dig takes or what a chest holds): the eleven below, and three new ones
    //   for the spot chooser (start clearance, building clearance, tries; docs/TREASURE-SPOTS.md).
    //   LOCAL, never synced (two choices about one player's own screen): Open Map When Read, Pin Icon.
    //   GONE: "Level 0 Maps Name Haven Only" (UO's Haven island; this world has none: the spots come from the world itself).
    // Names and descriptions stay English: they are file keys (9L, trap 6).
    public static partial class QuestConfig
    {
        public const string TreasureSection = "5 - Treasure Maps";

        // ---- server-owned ---------------------------------------------------------------------------------------------------
        public static ConfigEntry<bool> TreasureOn;
        public static ConfigEntry<float> TreasureDropPercent;
        public static ConfigEntry<float> TreasureBossDropPercent;
        public static ConfigEntry<float> TreasureDigDistance;
        public static ConfigEntry<int> TreasureDigBlows;
        public static ConfigEntry<float> TreasureChestMinutes;
        public static ConfigEntry<float> TreasureGuardianScale;
        public static ConfigEntry<int> TreasureLockToLevel;
        public static ConfigEntry<float> TreasureLootScale;
        public static ConfigEntry<bool> TreasureLootIdols;
        public static ConfigEntry<bool> TreasureLog;
        public static ConfigEntry<float> TreasureStartClear;
        public static ConfigEntry<float> TreasureBuildingClear;
        public static ConfigEntry<int> TreasureTries;

        // ---- local ----------------------------------------------------------------------------------------------------------
        public static ConfigEntry<bool> TreasureOpenMap;
        public static ConfigEntry<string> TreasurePinIcon;

        private static void InitTreasure(ConfigFile config)
        {
            TreasureOn = Synced(config, TreasureSection, "Treasure Maps On", true,
                "Treasure maps: a creature killed now and then drops one, reading it marks its spot on your map, a run of blows with a pickaxe or a hoe at the spot raises a chest with guardians, and the chest is opened once, by the one who dug it and their party. The server decides all of it. Off: none of it runs. Needs Quest Book to be Files.");
            TreasureDropPercent = Synced(config, TreasureSection, "Map Drop Chance Percent", 1f,
                "The chance in percent that a creature of a biome tier gives a treasure map of that tier when players kill it. Animals, summons and tamed creatures never do. Each star above one adds 40 percent of this. One chance per creature; the map goes to one of the players credited for the kill.",
                new AcceptableValueRange<float>(0f, 100f));
            TreasureBossDropPercent = Synced(config, TreasureSection, "Boss Map Drop Chance Percent", 25f,
                "The chance in percent that a boss gives a map one level above its biome's. 0 gives bosses no maps.",
                new AcceptableValueRange<float>(0f, 100f));
            TreasureDigDistance = Synced(config, TreasureSection, "Dig Distance", 6f,
                "How far from the spot, in metres, the digger must stand (by the server's own position of them) for a blow to count.",
                new AcceptableValueRange<float>(1f, 40f));
            TreasureDigBlows = Synced(config, TreasureSection, "Dig Blows", 6,
                "How many blows at the spot, each within six seconds of the last and without leaving the place, raise the chest.",
                new AcceptableValueRange<int>(1, 40));
            TreasureChestMinutes = Synced(config, TreasureSection, "Chest Lifetime Minutes", 180f,
                "How long a raised chest stays, in minutes of the world's time, if nobody opens it. An opened chest goes at once.",
                new AcceptableValueRange<float>(1f, 10000f));
            TreasureGuardianScale = Synced(config, TreasureSection, "Guardian Scale", 1f,
                "How many guardians a chest brings, as a multiple of the base count (3 at level 0, none at level 1, 4 above), rounded. 0 brings none.",
                new AcceptableValueRange<float>(0f, 4f));
            TreasureLockToLevel = Synced(config, TreasureSection, "Guardians Lock Chest To Level", 6,
                "A chest of this level or lower will not open while one of its guardians lives. 6 locks every chest; -1 none.",
                new AcceptableValueRange<int>(-1, 6));
            TreasureLootScale = Synced(config, TreasureSection, "Loot Scale", 1f,
                "A multiple of the amounts in a chest (coins, gems, materials, meads). The number of stacks stays.",
                new AcceptableValueRange<float>(0.1f, 10f));
            TreasureLootIdols = Synced(config, TreasureSection, "Loot Includes Idols", true,
                "A chest holds a few of its tier's crafting idols (Upgrader0 to 7, Armor and Weapon): in Valheim 1.0 nearly every recipe consumes one. Off: coins, gems, materials and meads only.");
            TreasureLog = Synced(config, TreasureSection, "Log Treasure Events", false,
                "Log every drop, read, blow, chest and guardian on the server: for testing.");
            TreasureStartClear = Synced(config, TreasureSection, "Spot Start Clearance", 250f,
                "A dig spot is at least this many metres from the world's start (the start temple).",
                new AcceptableValueRange<float>(0f, 2000f));
            TreasureBuildingClear = Synced(config, TreasureSection, "Spot Building Clearance", 150f,
                "A dig spot is at least this many metres from every piece a player placed (every ward and build piece).",
                new AcceptableValueRange<float>(0f, 1000f));
            TreasureTries = Synced(config, TreasureSection, "Spot Search Tries", 1500,
                "How many points the server tries when it looks for a spot for a new map. When none fits (a world without that biome, say) no map is made and the log says why.",
                new AcceptableValueRange<int>(50, 20000));

            TreasureOpenMap = Local(config, "6 - Treasure Map Screen", "Open Map When Read", true,
                "Reading a treasure map opens your large map on its spot.");
            TreasurePinIcon = Local(config, "6 - Treasure Map Screen", "Pin Icon", "Hildir1",
                "The icon of the pin a read map puts on your map: Icon0, Icon1, Icon2, Icon3, Icon4, Hildir1, Hildir2, Hildir3, Boss ... (Minimap.PinType). Takes effect at once.");
        }
    }
}
