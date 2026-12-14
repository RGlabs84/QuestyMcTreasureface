// Came from VALtimaOnline, Quests/Core/Model/TownAlias.cs.
// Changed: namespace only; the old two-copies-of-every-town rule (a second world that mirrored each town under another name) is removed
// (the owner's decision of 2026-12-13, d05, with the starter-quest rewrite): a town is matched by its name alone.
using System;

namespace QuestMod.Quests.Engine
{
    // A quest names the town it was written for ("Healer@meadowstead"); an NPC offers or takes it only when it stands in that town. Plain
    // case-insensitive matching: nothing maps one town onto another.
    internal static class TownAlias
    {
        /// <summary>Whether an NPC standing in <paramref name="npcTown"/> counts as standing in <paramref name="questTown"/>.</summary>
        internal static bool Same(string questTown, string npcTown)
        {
            return string.Equals(questTown, npcTown, StringComparison.OrdinalIgnoreCase);
        }
    }
}
