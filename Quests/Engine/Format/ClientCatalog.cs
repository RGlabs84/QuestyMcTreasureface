// Came from VALtimaOnline, Quests/Core/Format/ClientCatalog.cs.
// Changed: namespace; and (2026-12-14) a collect objective carries its quality rule ("quality", "exact") to the client, so the client can count its own pack for it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace QuestMod.Quests.Engine
{
    // THE CLIENT'S VIEW OF THE CATALOG (design section 8.1): what a player's game needs to show quests (titles, texts, what each objective asks,
    // what the rewards are, who the givers are) and nothing it should not decide with. The server builds it as a JSON string and ServerSync carries
    // it to every client; a client reads it with ClientCatalog.Parse. Only quests that are switched on are in it. A secret quest's texts are left
    // out: they arrive with the offer. The hash of the text is the catalog's revision, which every journal carries, so a client that sees a new one
    // knows its copy is old.
    internal sealed class ClientObjective
    {
        internal string Id = "";
        internal string Kind = "";

        /// <summary>The target: a creature, item, piece or pickable prefab, a skill, a place, or a loot token.</summary>
        internal string Target = "";

        /// <summary>The author's own label, when there is one.</summary>
        internal string Label = "";

        /// <summary>For a talk or deliver objective: who it is, in words.</summary>
        internal string Who = "";
        internal int Need = 1;
        internal int Stars;
        internal bool Keep;

        /// <summary>For a collect objective: the quality a stack must have (at least this, or exactly this when Exact). 1 and not exact when the quest says nothing.
        /// Added in this mod (2026-12-14) so the client can count its own pack for the objective (Quests/CollectCounts.cs).</summary>
        internal int Quality = 1;
        internal bool Exact;
    }

    internal sealed class ClientReward
    {
        internal string Kind = "";
        internal string Prefab = "";
        internal string Skill = "";
        internal int Count = 1;
        internal int Quality = 1;
        internal double Amount;
        internal double Chance = 100;

        /// <summary>For a flag or key option of a `choose_one`: the words the player reads (the author's `label:`, else the flag's name).</summary>
        internal string Label = "";
        internal readonly List<ClientReward> Options = new List<ClientReward>();
    }

    internal sealed class ClientQuest
    {
        internal string Id = "";
        internal int Version = 1;
        internal string Title = "";
        internal bool Secret;
        internal string Offer = "";
        internal string Refuse = "";
        internal string Progress = "";
        internal string Complete = "";
        internal string Notice = "";
        internal string Town = "";

        /// <summary>Who wrote the quest (`credit:`), or empty.</summary>
        internal string Credit = "";
        internal string TurnInHint = "";
        internal string TurnInName = "";
        internal string GiverName = "";
        internal bool Any;
        internal int TimeLimitSeconds;
        internal bool AutoComplete;
        internal int Choices;
        internal readonly List<ClientObjective> Objectives = new List<ClientObjective>();
        internal readonly List<ClientReward> Rewards = new List<ClientReward>();

        internal ClientObjective FindObjective(string id)
        {
            foreach (ClientObjective o in Objectives)
                if (o.Id == id) return o;
            return null;
        }
    }

    internal sealed class ClientGiver
    {
        internal string Id = "";
        internal string Name = "";
        internal readonly List<string> Npcs = new List<string>();
        internal readonly List<string> Roles = new List<string>();
    }

    internal sealed class ClientCatalog
    {
        internal const int Version = 1;

        internal static readonly ClientCatalog Empty = new ClientCatalog();

        internal string Revision = "";
        internal readonly List<ClientQuest> Quests = new List<ClientQuest>();
        internal readonly List<ClientGiver> Givers = new List<ClientGiver>();
        internal readonly List<string> FactSkills = new List<string>();
        internal readonly List<string> FactItems = new List<string>();
        internal readonly List<string> FactKeys = new List<string>();
        private readonly Dictionary<string, ClientQuest> _byId = new Dictionary<string, ClientQuest>(StringComparer.Ordinal);

        internal ClientQuest Find(string id) => id != null && _byId.TryGetValue(id, out ClientQuest q) ? q : null;

        internal void Add(ClientQuest q)
        {
            Quests.Add(q);
            _byId[q.Id] = q;
        }

        // ---- build (server) -------------------------------------------------------------------------------------------------------------

        // The JSON text for ServerSync. Sets catalog.Revision.
        internal static string Build(Catalog catalog)
        {
            JObject root = BuildObject(catalog);
            string rev = Hash(root.ToString(Formatting.None));
            root["rev"] = rev;
            catalog.Revision = rev;
            return root.ToString(Formatting.None);
        }

        private static JObject BuildObject(Catalog catalog)
        {
            var root = new JObject { ["v"] = Version };
            var quests = new JArray();
            var skills = new SortedSet<string>(StringComparer.Ordinal);
            var items = new SortedSet<string>(StringComparer.Ordinal);
            var keys = new SortedSet<string>(StringComparer.Ordinal);
            foreach (QuestDef q in catalog.Quests)
            {
                if (!q.Enabled) continue;
                quests.Add(BuildQuest(catalog, q));
                if (q.Requires != null) CollectFacts(q.Requires, skills, items, keys);
            }
            root["quests"] = quests;

            var givers = new JArray();
            foreach (GiverDef g in catalog.Givers)
            {
                var o = new JObject { ["id"] = g.Id, ["name"] = g.DisplayName() };
                var npcs = new JArray();
                foreach (string n in g.Npcs) npcs.Add(n);
                o["npcs"] = npcs;
                var roles = new JArray();
                foreach (RoleRef r in g.Roles) roles.Add(r.ToString());
                o["roles"] = roles;
                givers.Add(o);
            }
            root["givers"] = givers;

            root["facts"] = new JObject { ["skills"] = new JArray(skills), ["items"] = new JArray(items), ["keys"] = new JArray(keys) };
            return root;
        }

        private static void CollectFacts(RequirementDef r, ISet<string> skills, ISet<string> items, ISet<string> keys)
        {
            switch (r.Kind)
            {
                case RequirementKind.Skill:
                case RequirementKind.SkillBelow:
                case RequirementKind.Title:
                    foreach (var kv in r.Levels) skills.Add(kv.Key);
                    break;
                case RequirementKind.HasItem:
                case RequirementKind.NoItem:
                    foreach (var kv in r.Levels) items.Add(kv.Key);
                    break;
                case RequirementKind.PlayerKey:
                case RequirementKind.NoPlayerKey:
                    foreach (string k in r.Names) keys.Add(k);
                    break;
                case RequirementKind.All:
                case RequirementKind.Any:
                    foreach (RequirementDef c in r.Children) CollectFacts(c, skills, items, keys);
                    break;
            }
        }

        private static JObject BuildQuest(Catalog catalog, QuestDef q)
        {
            var o = new JObject { ["id"] = q.Id, ["ver"] = q.Version, ["title"] = q.Title };
            if (q.Secret) o["secret"] = true;
            else
            {
                var text = new JObject();
                if (!string.IsNullOrEmpty(q.Text.Offer)) text["offer"] = q.Text.Offer;
                if (!string.IsNullOrEmpty(q.Text.Refuse)) text["refuse"] = q.Text.Refuse;
                if (!string.IsNullOrEmpty(q.Text.Progress)) text["progress"] = q.Text.Progress;
                if (!string.IsNullOrEmpty(q.Text.Complete)) text["complete"] = q.Text.Complete;
                if (!string.IsNullOrEmpty(q.Text.Notice)) text["notice"] = q.Text.Notice;
                o["text"] = text;
            }
            if (!string.IsNullOrEmpty(q.Town)) o["town"] = q.Town;
            if (!string.IsNullOrEmpty(q.Credit)) o["by"] = q.Credit;
            if (!string.IsNullOrEmpty(q.TurnInHint)) o["hint"] = q.TurnInHint;
            string giver = catalog.GiverNames(q.GiverIds);
            if (giver.Length > 0) o["giver"] = giver;
            string turnIn = catalog.GiverNames(q.EffectiveTurnIn());
            if (turnIn.Length > 0) o["turnIn"] = turnIn;
            if (q.Mode == ObjectiveMode.Any) o["any"] = true;
            if (q.TimeLimitSeconds > 0) o["limit"] = q.TimeLimitSeconds;
            if (q.AutoComplete && !q.HasCollectObjective()) o["auto"] = true;
            int choices = RewardResolver.ChoiceCount(q);
            if (choices > 0) o["choices"] = choices;

            var objectives = new JArray();
            foreach (ObjectiveDef obj in q.Objectives) objectives.Add(BuildObjective(catalog, obj));
            o["objectives"] = objectives;

            var rewards = new JArray();
            foreach (RewardDef r in q.Rewards)
            {
                JObject jr = BuildReward(r);
                if (jr != null) rewards.Add(jr);
            }
            o["rewards"] = rewards;
            return o;
        }

        private static JObject BuildObjective(Catalog catalog, ObjectiveDef obj)
        {
            var o = new JObject { ["id"] = obj.Id, ["kind"] = ObjectiveDef.KindName(obj.Kind), ["need"] = obj.Need };
            string target = obj.Prefab ?? obj.Token ?? obj.Skill ?? obj.Place ?? obj.Area ?? obj.ToArea;
            if (obj.Kind == ObjectiveKind.Loot && obj.Token != null) target = obj.Token;
            if (!string.IsNullOrEmpty(target)) o["target"] = target;
            if (!string.IsNullOrEmpty(obj.Label)) o["label"] = obj.Label;
            if (obj.MinStars > 0) o["stars"] = obj.MinStars;
            if (obj.Keep) o["keep"] = true;
            if (obj.Quality != null) { o["quality"] = obj.Quality.Value; o["exact"] = true; }
            else if (obj.MinQuality != null) o["quality"] = obj.MinQuality.Value;
            if (obj.Target != null && !obj.Target.IsEmpty)
            {
                string who = obj.Target.Giver != null ? catalog.GiverName(obj.Target.Giver) : obj.Target.Npc ?? obj.Target.Role?.ToString() ?? "";
                if (who.Length > 0) o["who"] = who;
            }
            return o;
        }

        // `inChoice`: the reward is one option of a `choose_one`. The player has to SEE every option to choose between them, so there a flag (or key)
        // is listed too, under its label; anywhere else a flag, key or boost is left out of the list. The options keep their order, so the index the
        // player picks is the index the server resolves.
        private static JObject BuildReward(RewardDef r, bool inChoice = false)
        {
            var o = new JObject();
            switch (r.Kind)
            {
                case RewardKind.Item:
                    o["kind"] = "item";
                    o["prefab"] = r.Prefab;
                    o["count"] = r.Count;
                    if (r.Quality > 1) o["quality"] = r.Quality;
                    break;
                case RewardKind.SkillXp:
                    o["kind"] = "skill_xp";
                    o["skill"] = r.Skill;
                    o["amount"] = r.Amount;
                    break;
                case RewardKind.RandomOne:
                case RewardKind.ChooseOne:
                    o["kind"] = r.Kind == RewardKind.RandomOne ? "random" : "choose";
                    var options = new JArray();
                    foreach (RewardDef opt in r.Options)
                    {
                        JObject jo = BuildReward(opt, r.Kind == RewardKind.ChooseOne);
                        if (jo != null) options.Add(jo);
                    }
                    o["options"] = options;
                    break;
                case RewardKind.Flag:
                case RewardKind.PlayerKey:
                    if (!inChoice) return null;   // flags, keys and boosts are not listed (but they are, as a choice)
                    o["kind"] = r.Kind == RewardKind.Flag ? "flag" : "key";
                    o["label"] = !string.IsNullOrEmpty(r.Label) ? r.Label : Humanize(r.Name);
                    break;
                default:
                    // a skill boost (not given in this build): left out of a list of rewards, but as an option of a choice it keeps its place, so the index
                    // the player picks is still the index the server resolves
                    if (!inChoice) return null;
                    o["kind"] = "boost";
                    o["label"] = !string.IsNullOrEmpty(r.Label) ? r.Label : "A skill boost";
                    break;
            }
            if (r.Chance < 100) o["chance"] = r.Chance;
            return o;
        }

        // A flag's name as words, for an option nobody labelled: "sided_with_the_clans" is "Sided with the clans".
        internal static string Humanize(string name)
        {
            string t = (name ?? "").Replace('_', ' ').Replace('-', ' ').Trim();
            return t.Length == 0 ? t : char.ToUpperInvariant(t[0]) + t.Substring(1);
        }

        private static string Hash(string text)
        {
            using (SHA1 sha = SHA1.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                var sb = new StringBuilder();
                for (int i = 0; i < 6; i++) sb.Append(h[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        // ---- parse (client) -------------------------------------------------------------------------------------------------------------

        // Never throws: a catalog that cannot be read is an empty one, and the client shows nothing rather than guessing.
        internal static ClientCatalog Parse(string json)
        {
            var cat = new ClientCatalog();
            if (string.IsNullOrEmpty(json)) return cat;
            try
            {
                JObject root = JObject.Parse(json);
                if (((int?)root["v"] ?? 0) != Version) return cat;
                cat.Revision = (string)root["rev"] ?? "";
                if (root["quests"] is JArray quests)
                    foreach (JToken t in quests) cat.Add(ParseQuest((JObject)t));
                if (root["givers"] is JArray givers)
                {
                    foreach (JToken t in givers)
                    {
                        var g = new ClientGiver { Id = (string)t["id"] ?? "", Name = (string)t["name"] ?? "" };
                        if (t["npcs"] is JArray npcs) foreach (JToken n in npcs) g.Npcs.Add((string)n);
                        if (t["roles"] is JArray roles) foreach (JToken n in roles) g.Roles.Add((string)n);
                        cat.Givers.Add(g);
                    }
                }
                if (root["facts"] is JObject facts)
                {
                    if (facts["skills"] is JArray s) foreach (JToken t in s) cat.FactSkills.Add((string)t);
                    if (facts["items"] is JArray i) foreach (JToken t in i) cat.FactItems.Add((string)t);
                    if (facts["keys"] is JArray k) foreach (JToken t in k) cat.FactKeys.Add((string)t);
                }
            }
            catch (Exception)
            {
                return new ClientCatalog();
            }
            return cat;
        }

        private static ClientQuest ParseQuest(JObject o)
        {
            var q = new ClientQuest
            {
                Id = (string)o["id"] ?? "",
                Version = (int?)o["ver"] ?? 1,
                Title = (string)o["title"] ?? "",
                Secret = (bool?)o["secret"] ?? false,
                Town = (string)o["town"] ?? "",
                Credit = (string)o["by"] ?? "",
                TurnInHint = (string)o["hint"] ?? "",
                GiverName = (string)o["giver"] ?? "",
                TurnInName = (string)o["turnIn"] ?? "",
                Any = (bool?)o["any"] ?? false,
                TimeLimitSeconds = (int?)o["limit"] ?? 0,
                AutoComplete = (bool?)o["auto"] ?? false,
                Choices = (int?)o["choices"] ?? 0
            };
            if (o["text"] is JObject text)
            {
                q.Offer = (string)text["offer"] ?? "";
                q.Refuse = (string)text["refuse"] ?? "";
                q.Progress = (string)text["progress"] ?? "";
                q.Complete = (string)text["complete"] ?? "";
                q.Notice = (string)text["notice"] ?? "";
            }
            if (o["objectives"] is JArray objectives)
            {
                foreach (JToken t in objectives)
                {
                    q.Objectives.Add(new ClientObjective
                    {
                        Id = (string)t["id"] ?? "",
                        Kind = (string)t["kind"] ?? "",
                        Target = (string)t["target"] ?? "",
                        Label = (string)t["label"] ?? "",
                        Who = (string)t["who"] ?? "",
                        Need = (int?)t["need"] ?? 1,
                        Stars = (int?)t["stars"] ?? 0,
                        Keep = (bool?)t["keep"] ?? false,
                        Quality = Math.Max(1, (int?)t["quality"] ?? 1),
                        Exact = (bool?)t["exact"] ?? false
                    });
                }
            }
            if (o["rewards"] is JArray rewards)
                foreach (JToken t in rewards) q.Rewards.Add(ParseReward((JObject)t));
            return q;
        }

        private static ClientReward ParseReward(JObject o)
        {
            var r = new ClientReward
            {
                Kind = (string)o["kind"] ?? "",
                Prefab = (string)o["prefab"] ?? "",
                Skill = (string)o["skill"] ?? "",
                Count = (int?)o["count"] ?? 1,
                Quality = (int?)o["quality"] ?? 1,
                Amount = (double?)o["amount"] ?? 0,
                Chance = (double?)o["chance"] ?? 100,
                Label = (string)o["label"] ?? ""
            };
            if (o["options"] is JArray options)
                foreach (JToken t in options) r.Options.Add(ParseReward((JObject)t));
            return r;
        }
    }
}
