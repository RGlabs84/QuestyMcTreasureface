// Came from VALtimaOnline, Quests/Core/Validate/IGameIndex.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace QuestMod.Quests.Engine
{
    // What the validator needs to know about the game. In the plugin the answers come from the live game (Quests/Game/GameIndex.cs: ZNetScene,
    // ObjectDB, the skills, the NPC list); offline they come from a prefabs.json that `vq dumpprefabs` wrote (JsonGameIndex), or from a test's
    // own lists (SimpleGameIndex). A name the index cannot judge is never an error: when the prefabs are not available yet, nothing is checked.
    [Flags]
    internal enum PrefabKind
    {
        None = 0,
        Character = 1,
        ItemDrop = 2,
        Piece = 4,
        Pickable = 8
    }

    internal interface IGameIndex
    {
        /// <summary>False until the game's prefab tables exist (a dedicated server before its world loads): prefab names are not checked then.</summary>
        bool PrefabsAvailable { get; }

        bool IsPrefab(string name, PrefabKind kind);

        /// <summary>False when the installed skills cannot be listed: a skill name is not checked then.</summary>
        bool SkillsAvailable { get; }

        bool IsSkill(string name);

        /// <summary>True when the NPC list is the whole truth (the NPC module is wired in), so an unknown NPC id is an error and not a warning.</summary>
        bool NpcListIsComplete { get; }

        bool HasNpc(string id);

        bool HasRole(string role, string town);

        bool HasPlace(string name);

        bool HasArea(string name);

        /// <summary>Whether this build can run the objective kind. A kind it cannot is an error: the quest could never be finished.</summary>
        bool IsKindActive(ObjectiveKind kind);
    }

    // An index built from plain lists: the tests', and the one `vq dumpprefabs` output loads into.
    internal sealed class SimpleGameIndex : IGameIndex
    {
        internal bool PrefabsKnown = true;
        internal bool SkillsKnown = true;
        internal bool NpcsComplete;
        internal readonly Dictionary<string, PrefabKind> Prefabs = new Dictionary<string, PrefabKind>(StringComparer.Ordinal);
        internal readonly HashSet<string> Skills = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal readonly List<NpcInfo> Npcs = new List<NpcInfo>();
        internal readonly HashSet<string> Places = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal readonly HashSet<string> Areas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal readonly HashSet<ObjectiveKind> ActiveKinds = new HashSet<ObjectiveKind> { ObjectiveKind.Talk, ObjectiveKind.Kill, ObjectiveKind.Collect };

        public bool PrefabsAvailable => PrefabsKnown;
        public bool SkillsAvailable => SkillsKnown;
        public bool NpcListIsComplete => NpcsComplete;

        public bool IsPrefab(string name, PrefabKind kind) => name != null && Prefabs.TryGetValue(name, out PrefabKind k) && (k & kind) != 0;

        public bool IsSkill(string name) => name != null && Skills.Contains(name);

        public bool HasNpc(string id)
        {
            foreach (NpcInfo n in Npcs)
                if (string.Equals(n.Id, id, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public bool HasRole(string role, string town)
        {
            var r = new RoleRef { Role = role, Town = town };
            foreach (NpcInfo n in Npcs)
                if (r.Matches(n)) return true;
            return false;
        }

        public bool HasPlace(string name) => name != null && Places.Contains(name);

        public bool HasArea(string name) => name != null && Areas.Contains(name);

        public bool IsKindActive(ObjectiveKind kind) => ActiveKinds.Contains(kind);

        // The file `vq dumpprefabs` writes: { "prefabs": { "Boar": ["Character"], "DeerHide": ["ItemDrop"] }, "skills": [...],
        //   "npcs": [ { "id", "role", "town", "name" } ], "places": [...], "areas": [...] }. Missing parts stay "not available".
        internal static SimpleGameIndex FromJson(string json)
        {
            var index = new SimpleGameIndex { PrefabsKnown = false, SkillsKnown = false };
            JObject root = JObject.Parse(json);
            if (root["prefabs"] is JObject prefabs)
            {
                index.PrefabsKnown = true;
                foreach (var p in prefabs.Properties())
                {
                    PrefabKind kind = PrefabKind.None;
                    foreach (JToken t in (JArray)p.Value)
                    {
                        PrefabKind k;
                        if (Enum.TryParse((string)t, true, out k)) kind |= k;
                    }
                    index.Prefabs[p.Name] = kind;
                }
            }
            if (root["skills"] is JArray skills)
            {
                index.SkillsKnown = true;
                foreach (JToken s in skills) index.Skills.Add((string)s);
            }
            if (root["npcs"] is JArray npcs)
            {
                index.NpcsComplete = true;
                foreach (JToken t in npcs)
                    index.Npcs.Add(new NpcInfo { Id = (string)t["id"], Role = (string)t["role"] ?? "", Town = (string)t["town"] ?? "", Name = (string)t["name"] ?? "" });
            }
            if (root["places"] is JArray places)
                foreach (JToken p in places) index.Places.Add((string)p);
            if (root["areas"] is JArray areas)
                foreach (JToken a in areas) index.Areas.Add((string)a);
            return index;
        }
    }
}
