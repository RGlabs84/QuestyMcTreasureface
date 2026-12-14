using BepInEx.Configuration;
using ServerSync;
using QuestMod.Quests.Server;
using SharedUI;
using UnityEngine;

namespace QuestMod.Configuration
{
    // THE SETTINGS, and who owns each (hard rule 4).
    //
    // SERVER-OWNED, synced through ServerSync and locked by default: anything that decides what quests exist or what a player
    // may do. Today that is five entries: the lock itself, which book the server serves (Quest Book), the test quests'
    // switch (Test Quests, which the rigs flip and which wins over Quest Book), and the two that decide who a kill is credited
    // to (Kill Credit Range, Kill Wait Seconds: milestone 3). Every setting a real quest source brings
    // (caps, cooldowns, rewards) joins them here, never as a local value.
    //
    // LOCAL, never synced: where a player put a window, the journal key, the pinned-quest readout's place and look. They are
    // personal choices about one screen (Menus schema v2.1, rule 3: "Geometry is never synced").
    //
    // Config names and descriptions stay English: they are file keys (9L, trap 6).
    // WHICH BOOK THE SERVER SERVES. Off: none (a client sees "no quests"). Files: the real book, read from the quest folder on
    // the server, with its progress saved beside the world. Test: the three made-up test quests (a fixture; pays nothing,
    // saves nothing). Public only because a public config field's type must be.
    public enum QuestBookMode
    {
        Off = 0,
        Files = 1,
        Test = 2
    }

    public static partial class QuestConfig
    {
        // The handshake. ModRequired is ON: the owner's answer to q09 (saved 2026-12-13) is "one mod, required on both: the
        // server and every client". A client without the mod is refused at the door, and so is a copy of another version
        // (CurrentVersion against the other side's MinimumRequiredVersion, both ways).
        public static readonly ConfigSync Sync = new ConfigSync(ModInfo.Guid)
        {
            DisplayName = ModInfo.Name,
            CurrentVersion = ModInfo.Version,
            MinimumRequiredVersion = ModInfo.Version,
            ModRequired = true
        };

        // ---- server-owned ---------------------------------------------------------------------------------------------------
        public static ConfigEntry<bool> LockConfiguration;
        public static ConfigEntry<QuestBookMode> QuestBook;
        public static ConfigEntry<bool> TestQuests;
        public static ConfigEntry<float> GiverRange;
        public static ConfigEntry<bool> OutsideQuests;
        public static ConfigEntry<int> OutsideCoinCeiling;
        public static ConfigEntry<string> OutsideOwnersOff;
        public static ConfigEntry<float> KillRange;
        public static ConfigEntry<float> KillWait;

        // ---- local ----------------------------------------------------------------------------------------------------------
        public static ConfigEntry<bool> QuestWindowsOn;
        public static ConfigEntry<KeyboardShortcut> JournalKey;
        public static ConfigEntry<float> DialogX, DialogY, JournalX, JournalY;
        public static ConfigEntry<bool> Tracker;
        public static ConfigEntry<float> TrackerX, TrackerY, TrackerScale, TrackerOpacity;

        public static void Init(ConfigFile config)
        {
            LockConfiguration = Synced(config, "1 - Server", "Lock Configuration", true,
                "If on, the server's settings in this section apply to every player and only an admin can change them.");
            Sync.AddLockingConfigEntry(LockConfiguration);

            // The default is Files (Server/ServeRules.DefaultBook): the mod's whole purpose is the quests an admin's files describe,
            // and a server that installs it and does nothing else serves the starter set it writes into the quest folder. Off is
            // for a server that carries the mod only because the handshake requires it of every client.
            QuestBook = Synced(config, "1 - Server", "Quest Book", ServeRules.DefaultBook,
                "Which quests this server serves. Files: the quests in BepInEx/config/" + ModInfo.ConfigFolder + "/quests (every .json file there; a starter set is written there the first time), with each character's progress saved beside the world as <world>.questmod.json. Off: no quests at all. Test: three made-up test quests, for testing only. Changes apply live. Only the server's value counts.");

            TestQuests = Synced(config, "1 - Server", "Test Quests", false,
                "FOR TESTING ONLY. If on, the server offers three made-up test quests from a test giver that the console command quest_test opens, whatever Quest Book says. They pay nothing: a reward is shown and never given. Their text is English only. Leave it off on a real server.");

            // Milestone 4 (givers). The reach is the server's own rule: the server places both the player and the giver, and a request from farther is refused.
            GiverRange = Synced(config, "1 - Server", "Giver Range", GiverReach.DefaultRange,
                "How close, in metres on the ground, a player must be to a quest giver to open its dialog, accept a quest at it or hand one in. The server measures it from where IT places the player and the giver; nothing a client says about a place is used. Default 8 m: the game lets a player use something up to 5 m from the eyes, and 3 m more are slack for lag. Only the server's value counts.",
                new AcceptableValueRange<float>(GiverReach.MinRange, GiverReach.MaxRange));
            OutsideQuests = Synced(config, "1 - Server", "Outside Quests", true,
                "If on, quests that other mods register through QuestingQuestAPI are offered. Off: none of them are, whoever registered them. Takes effect when the quests are next read (a reload, or within a few seconds of a change).");
            OutsideCoinCeiling = Synced(config, "1 - Server", "Outside Quest Coin Ceiling", OutsideLimits.DefaultCoinCeiling,
                "The most coins one quest that another mod registered may pay in all. A registered quest may pay coins only (anything else its mod gives itself when it hears the quest was completed); one above this is switched off and the reason is logged with the mod's name. 0: registered quests pay nothing.",
                new AcceptableValueRange<int>(0, 100000));
            OutsideOwnersOff = Synced(config, "1 - Server", "Outside Quest Owners Off", "",
                "The names of mods whose registered quests are switched off, separated by commas (the name a mod registers under appears in the server's log, 'outside:<name>'). Empty: none are off.");

            KillRange = Synced(config, "1 - Server", "Kill Credit Range", (float)KillRules.DefaultRange,
                "How close, in metres on the ground, a player must be to where a creature died to be credited with the kill. Every connected player the server places this close is credited, whether they hit it or not (the owner's rule: \"radius from death\", like BlightedHeart). Default 100 m, as BlightedHeart and LordsLadies use.",
                new AcceptableValueRange<float>(5f, 300f));
            KillWait = Synced(config, "1 - Server", "Kill Wait Seconds", (float)KillRules.DefaultWait,
                "A kill is counted only once the server has seen the creature go. A report for a creature that is still there waits this many seconds to see it go, and is then dropped. Only the server's value counts.",
                new AcceptableValueRange<float>(1f, 30f));

            InitTreasure(config);   // the treasure maps' settings (QuestConfig.Treasure.cs)

            QuestWindowsOn = Local(config, "2 - Windows", "Quest Windows", true,
                "Draw the quest giver's dialog, the journal and the pinned quests. Turn it off to hide them all. Applies live.");
            JournalKey = Local(config, "2 - Windows", "Journal Key", new KeyboardShortcut(KeyCode.J),
                "Opens and closes the quest journal. In the journal, tick a quest to pin it to your screen. Applies live.");

            DialogX = Local(config, "3 - Window Positions", "Quest Dialog X", -1f,
                "Where the quest giver's dialog was left, in pixels from the left. -1 opens it in the middle. Drag the window by any empty part to move it: this only remembers the spot.");
            DialogY = Local(config, "3 - Window Positions", "Quest Dialog Y", -1f,
                "Where the quest giver's dialog was left, in pixels from the top. -1 opens it in the middle.");
            JournalX = Local(config, "3 - Window Positions", "Quest Journal X", -1f,
                "Where the journal was left, in pixels from the left. -1 opens it in the middle.");
            JournalY = Local(config, "3 - Window Positions", "Quest Journal Y", -1f,
                "Where the journal was left, in pixels from the top. -1 opens it in the middle.");

            Tracker = Local(config, "4 - Pinned Quests", "Pinned Quests On Screen", true,
                "Show the quests you ticked in the journal on your screen: each one's name, its objectives and how far along they are.");
            TrackerX = Local(config, "4 - Pinned Quests", "Pinned Quests X", 0.985f,
                "Where the right edge of the pinned quests sits, as a fraction of the screen's width. Drag it while the cursor is free: this only remembers the spot.");
            TrackerY = Local(config, "4 - Pinned Quests", "Pinned Quests Y", 0.30f,
                "Where the top of the pinned quests sits, as a fraction of the screen's height.");
            TrackerScale = Local(config, "4 - Pinned Quests", "Pinned Quests Size", 1f,
                "How big the pinned quests are drawn.", new AcceptableValueRange<float>(0.5f, 3f));
            TrackerOpacity = Local(config, "4 - Pinned Quests", "Pinned Quests Opacity", 0.45f,
                "How solid the panel behind the pinned quests is. 0 draws no panel, only the text; 1 is as solid as a window.", new AcceptableValueRange<float>(0f, 1f));
        }

        private static ConfigEntry<T> Synced<T>(ConfigFile config, string section, string key, T value, string description, AcceptableValueBase range = null)
        {
            ConfigEntry<T> entry = config.Bind(section, key, value, new ConfigDescription(description + " [Synced with the server]", range));
            Sync.AddConfigEntry(entry).SynchronizedConfig = true;
            return entry;
        }

        private static ConfigEntry<T> Local<T>(ConfigFile config, string section, string key, T value, string description, AcceptableValueBase range = null)
        {
            ConfigEntry<T> entry = config.Bind(section, key, value, new ConfigDescription(description + " [Yours alone, not synced]", range));
            Sync.AddConfigEntry(entry).SynchronizedConfig = false;
            return entry;
        }

        // The shared gilt frame, built with its own defaults (Njord's call: HUD/NjordWindow.cs, Draw). Call at the top of
        // every OnGUI pass that draws with it.
        public static void ApplyTheme() => GiltFrameTheme.EnsureBuilt(GiltFrameTheme.Gold);
    }
}
