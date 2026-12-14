// Came from VALtimaOnline, Quests/Core/Api/ApiJson.cs.
// Changed: namespace; and (2026-12-14) a collect objective also carries "item", "quality" and "exact" (additive), so the client can count its own pack for it.
using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace QuestMod.Quests.Engine
{
    // WORDS FROM THE PLAYER'S OWN GAME. The server sends prefab names; what a player reads ("Boar", "Deer Hide", "Clubs") comes from the language the
    // client runs in, so the client labels targets itself (Quests/Game/GameLabeler.cs). This is the one place that asks.
    internal interface ILabeler
    {
        string Creature(string prefab);
        string Item(string prefab);
        string Pickable(string prefab);
        string Piece(string prefab);
        string Skill(string name);
        string Place(string name);
    }

    // Labels that are the names themselves: the tests', and what a facade call gives before the game's tables are up.
    internal sealed class PlainLabeler : ILabeler
    {
        internal static readonly PlainLabeler Instance = new PlainLabeler();

        public string Creature(string prefab) => prefab;
        public string Item(string prefab) => prefab;
        public string Pickable(string prefab) => prefab;
        public string Piece(string prefab) => prefab;
        public string Skill(string name) => name;
        public string Place(string name) => name;
    }

    // THE SHAPES THE FACADE HANDS TO VIKINGOS (design section 11.3, version 1). Built here from the synced catalog and the server's state, so a
    // snapshot test pins them: VikingOS reads these strings by reflection and never compiles against this DLL.
    internal static class ApiJson
    {
        internal const int Version = 1;

        internal static string Label(ClientObjective o, ILabeler lab)
        {
            if (!string.IsNullOrEmpty(o.Label)) return o.Label;
            switch (o.Kind)
            {
                case "kill":
                case "loot":
                    return o.Kind == "loot" && !string.IsNullOrEmpty(o.Target) ? o.Target : lab.Creature(o.Target);
                case "collect":
                case "craft":
                    return lab.Item(o.Target);
                case "deliver":
                    return !string.IsNullOrEmpty(o.Who) ? o.Who : lab.Item(o.Target);
                case "harvest":
                    return lab.Pickable(o.Target);
                case "build":
                    return lab.Piece(o.Target);
                case "talk":
                    return !string.IsNullOrEmpty(o.Who) ? o.Who : o.Target;
                case "reach":
                case "escort":
                    return lab.Place(o.Target);
                case "skill":
                    return lab.Skill(o.Target);
                default:
                    return o.Target;
            }
        }

        // The objectives of a quest as the journal and the dialog show them. `have` for a collect objective is what the player carries now.
        internal static JArray Objectives(ClientQuest q, IDictionary<string, int> have, ILabeler lab, Func<string, int> itemCount, bool counts)
        {
            var arr = new JArray();
            foreach (ClientObjective o in q.Objectives)
            {
                int h = 0;
                if (counts)
                {
                    if (o.Kind == "collect") h = itemCount != null ? Math.Min(itemCount(o.Target), int.MaxValue) : 0;
                    else if (have != null && have.TryGetValue(o.Id, out int v)) h = v;
                }
                arr.Add(new JObject
                {
                    ["id"] = o.Id,
                    ["kind"] = o.Kind,
                    ["label"] = Label(o, lab),
                    ["have"] = counts ? Math.Min(h, o.Need) : 0,
                    ["need"] = o.Need,
                    ["done"] = counts && h >= o.Need
                });
                // A collect objective is settled at the turn-in, so the server writes no count for it (have 0, done false): the items are in the
                // player's own pack, which only the client can read. These three say WHAT to count there: the item prefab, the quality a stack must
                // have, and whether that is exact or "at least" (the same rule the hand-in's take line carries). Additive; a reader that does not
                // know them ignores them. Quests/CollectCounts.cs fills have and done from them on the client.
                if (o.Kind == "collect" && !string.IsNullOrEmpty(o.Target))
                {
                    var last = (JObject)arr[arr.Count - 1];
                    last["item"] = o.Target;
                    last["quality"] = Math.Max(1, o.Quality);
                    if (o.Exact) last["exact"] = true;
                }
            }
            return arr;
        }

        internal static JArray Rewards(IEnumerable<ClientReward> rewards, ILabeler lab)
        {
            var arr = new JArray();
            foreach (ClientReward r in rewards)
            {
                var o = new JObject { ["kind"] = r.Kind };
                switch (r.Kind)
                {
                    case "item":
                        o["prefab"] = r.Prefab;
                        o["label"] = lab.Item(r.Prefab);
                        o["count"] = r.Count;
                        break;
                    case "skill_xp":
                        o["skill"] = r.Skill;
                        o["label"] = lab.Skill(r.Skill);
                        o["amount"] = r.Amount;
                        break;
                    case "random":
                    case "choose":
                        o["options"] = Rewards(r.Options, lab);
                        break;
                    case "flag":
                    case "key":
                    case "boost":
                        o["label"] = r.Label;   // an option of a choose_one that gives no item: the words to choose by
                        break;
                }
                if (r.Chance < 100) o["chance"] = r.Chance;
                arr.Add(o);
            }
            return arr;
        }

        internal static string Compact(JObject o) => o.ToString(Formatting.None);
    }
}
