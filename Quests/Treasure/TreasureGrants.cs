using System;
using System.Collections.Generic;
using QuestMod.Quests.Engine;
using QuestMod.Quests.Server;

namespace QuestMod.Quests.Treasure
{
    // HOW A MAP OR A CHEST'S LOOT REACHES A PLAYER: as numbered grants in the character's reward ledger (the engine's GrantLedger), exactly as a quest's reward does. The
    // server writes the ledger and sends the grants again until the player's own pack says it applied them (client-owned inventory: this never touches an inventory).
    // Pure of the game: the offline rig runs it over a real EngineQuestBook.
    internal static class TreasureGrants
    {
        /// <summary>A grant is read by the client with at most this many lines (Protocol.ReadLines reads at most 64); a few fewer, to be safe.</summary>
        internal const int LinesPerGrant = 60;

        /// <summary>The ledger tags (a grant's QuestId): which map or chest a grant came from.</summary>
        internal static string MapTag(string mapId) => "treasure:map:" + mapId;
        internal static string ChestTag(string chestId) => "treasure:chest:" + chestId;

        /// <summary>
        /// A roll of loot as grants' worth of lines: one line per stack the game's own pack can hold (a count over the item's stack size is split), in groups that fit one grant.
        /// <paramref name="maxStack"/> is the item's stack size (ObjectDB); a function that answers 1 or less gives one line per piece.
        /// </summary>
        internal static List<List<GrantLine>> Split(IList<LootLine> loot, Func<string, int> maxStack)
        {
            var lines = new List<GrantLine>();
            foreach (LootLine l in loot)
            {
                int max = Math.Max(1, maxStack != null ? maxStack(l.Item) : 1);
                int left = Math.Max(1, l.Amount);
                while (left > 0)
                {
                    int n = Math.Min(left, max);
                    lines.Add(new GrantLine { Kind = GrantKind.Item, Name = l.Item, Count = n, Quality = Math.Max(1, l.Quality) });
                    left -= n;
                }
            }
            var groups = new List<List<GrantLine>>();
            for (int i = 0; i < lines.Count; i += LinesPerGrant) groups.Add(lines.GetRange(i, Math.Min(LinesPerGrant, lines.Count - i)));
            return groups;
        }

        internal static bool Give(EngineQuestBook book, string player, string tag, List<GrantLine> lines)
        {
            if (book == null || string.IsNullOrEmpty(player) || lines == null || lines.Count == 0) return false;
            DateTime now = DateTime.UtcNow;
            CharacterRecord c = book.Store.GetOrCreate(player, null, now);
            GrantLedger.Create(c, tag, lines, now);
            book.Touch();
            return true;
        }

        /// <summary>A map as a one-line grant: one item of the level's map prefab.</summary>
        internal static bool GiveMap(EngineQuestBook book, string player, MapRecord map) =>
            map != null && Give(book, player, MapTag(map.Id), new List<GrantLine> { new GrantLine { Kind = GrantKind.Item, Name = TreasureRules.MapPrefab(map.Level), Count = 1 } });

        /// <summary>A chest's loot as grants. All or nothing: with no book, nothing is written.</summary>
        internal static bool GiveLoot(EngineQuestBook book, string player, string chestId, IList<LootLine> loot, Func<string, int> maxStack)
        {
            if (book == null || string.IsNullOrEmpty(player) || loot == null) return false;
            List<List<GrantLine>> groups = Split(loot, maxStack);
            if (groups.Count == 0) return false;
            foreach (List<GrantLine> g in groups)
                if (!Give(book, player, ChestTag(chestId), g)) return false;
            return true;
        }
    }
}
