// Came from VALtimaOnline, Quests/Core/State/QuestStore.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // A giver that is not an NPC of the NPC module but a placed object an admin bound (`vq bind`): the stand-in the first slice runs on, and an
    // admin tool afterwards. The server keeps this table, not the object's ZDO: a client can write any ZDO, and the server must decide for itself
    // what is a giver. The ZDO also carries the id (the client reads it for its hover prompt), but only this table counts.
    internal sealed class BoundGiver
    {
        internal string NpcId;
        internal string Role = "";
        internal string Town = "";
        internal string Name = "";
        internal string Prefab = "";

        /// <summary>The object's ZDOID: it keeps its id for as long as it exists in the world.</summary>
        internal long ZdoUser;
        internal uint ZdoId;

        /// <summary>Where the object stood when it was bound: the position the server uses when the object is not loaded.</summary>
        internal float X;
        internal float Y;
        internal float Z;

        internal NpcInfo ToNpc() => new NpcInfo { Id = NpcId, Role = Role, Town = Town, Name = string.IsNullOrEmpty(Name) ? NpcId : Name, X = X, Y = Y, Z = Z, HasPosition = true };
    }

    // EVERYTHING THE QUEST SYSTEM KEEPS FOR ONE WORLD: the characters' progress and the bound givers. One file per world (StoreFile.cs).
    internal sealed class QuestStore
    {
        internal const int FormatVersion = 1;

        internal string World = "";
        internal long WorldUid;
        internal string CatalogRev = "";
        internal DateTime SavedUtc;

        internal readonly Dictionary<string, CharacterRecord> Characters = new Dictionary<string, CharacterRecord>(StringComparer.Ordinal);
        internal readonly Dictionary<string, BoundGiver> BoundGivers = new Dictionary<string, BoundGiver>(StringComparer.OrdinalIgnoreCase);

        internal CharacterRecord Find(string key) => key != null && Characters.TryGetValue(key, out CharacterRecord c) ? c : null;

        internal CharacterRecord GetOrCreate(string key, string name, DateTime now)
        {
            if (!Characters.TryGetValue(key, out CharacterRecord c))
            {
                c = new CharacterRecord(key) { FirstSeenUtc = now };
                Characters[key] = c;
            }
            if (!string.IsNullOrEmpty(name)) c.Name = name;
            c.LastSeenUtc = now;
            return c;
        }

        // The characters whose name matches (case-insensitive): for `vq status <player>` and the like.
        internal List<CharacterRecord> FindByName(string name)
        {
            var list = new List<CharacterRecord>();
            foreach (CharacterRecord c in Characters.Values)
                if (string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) list.Add(c);
            return list;
        }
    }
}
