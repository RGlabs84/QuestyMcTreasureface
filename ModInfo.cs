namespace QuestMod
{
    // THE ONE PLACE THE MOD'S NAME LIVES.
    //
    // "QuestyMcTreasureface" is the owner's name for the mod (decisions page, question q01, saved 2026-12-13 as a note; until then
    // the working name was "QuestieMcTreasure", which is still the name of the folder the repository sits in). Everything that
    // must carry the name reads it from here: the BepInEx plugin id and display name, the config file (named after the id), the
    // folder for translation overrides, and the ServerSync handshake. Everything else is named neutrally on purpose and does
    // NOT change with the name: the assembly and its namespace (QuestMod), the translation keys (qst_), the window ids
    // (QuestMod.Dialog, QuestMod.Journal), the channel's method names (QuestMod_C2S, QuestMod_S2C), the console commands
    // (quest_*) and the key the pinned quests are saved under.
    //
    // To rename the mod: change Name and Guid here; the rigs read both from this file. Nothing is published yet, so no player
    // has a config file or a saved pin under an older name.
    internal static class ModInfo
    {
        public const string Name = "QuestyMcTreasureface";
        public const string Guid = "wubarrk.questymctreasureface";
        public const string Version = "0.1.1";

        // BepInEx/config/<ConfigFolder>/Translations/<Language>/*.json
        public const string ConfigFolder = Name;
    }
}
