// Came from VALtimaOnline, Quests/Core/Format/QuestParser.cs.
// Changed: reads JSON tokens through QuestFileReader.cs in place of YAML nodes (types and the reading of a word's text);
// the error texts that showed a YAML form show the JSON form. The grammar, the fields and every rule are as they were.
using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace QuestMod.Quests.Engine
{
    // READS ONE QUEST (and its objectives, requirements, rewards and actions) FROM A JSON BLOCK. The grammar is the one of
    // docs/research/2026-10-06-npcs-quests/quest-system-base.md section 4, which the KG converter (Quests/Core/Import/Kg, another agent's work)
    // writes to as well: named fields only, so order does not matter, and any word the reader does not know is an error with a "did you mean",
    // never a silent drop. Problems are added to the context's diagnostics and reading goes on, so one run reports everything wrong in a file.
    internal static class QuestParser
    {
        // The quest fields a file's `defaults:` block (or a chain) may fill in. Never id, title, text or objectives.
        internal static readonly HashSet<string> DefaultableKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "town", "visibility", "giver", "turn_in", "turn_in_hint", "repeat", "tags", "secret", "objective_mode", "on_change", "handoff",
            "time_limit", "fail_on_death", "requires", "auto_complete", "version", "auto_accept",
            "on_accept", "on_complete", "on_abandon", "on_fail", "on_death", "rewards", "credit"
        };

        private static readonly string[] ObjectiveKinds =
            { "talk", "kill", "collect", "deliver", "loot", "craft", "harvest", "build", "reach", "skill", "escort", "outside" };

        private static readonly string[] RewardKinds =
            { "item", "coins", "skill_xp", "skill_boost", "flag", "player_key", "random_one", "choose_one" };

        private static readonly string[] ActionKinds =
        {
            "message", "notice", "add_pin", "ping", "give_quest", "set_flag", "clear_flag", "player_key_add", "player_key_remove",
            "add_player_key", "remove_player_key", "give_item", "take_item", "complete_quest", "abandon_quest", "spawn", "teleport"
        };

        // The level words the `title: { skill, tier }` requirement accepts: the requirement is `skill >= the tier's level`.
        // Our own Norse ladder (2026-12-13; the owner's d05 took the old skill-title ladder out with the other borrowed names). A quest file
        // written with the old words is converted by tools\quest-convert, not read here.
        private static readonly KeyValuePair<string, int>[] Tiers =
        {
            new KeyValuePair<string, int>("thrall", 30), new KeyValuePair<string, int>("freedman", 40), new KeyValuePair<string, int>("karl", 50), new KeyValuePair<string, int>("bondi", 60), new KeyValuePair<string, int>("drengr", 70), new KeyValuePair<string, int>("huscarl", 80), new KeyValuePair<string, int>("hersir", 90), new KeyValuePair<string, int>("thane", 100), new KeyValuePair<string, int>("jarl", 110), new KeyValuePair<string, int>("einherjar", 120)
        };

        internal static bool TryTierLevel(string word, out int level)
        {
            string w = (word ?? "").Replace(" ", "").Replace("-", "").ToLowerInvariant();
            foreach (var t in Tiers)
            {
                if (t.Key == w)
                {
                    level = t.Value;
                    return true;
                }
            }
            level = 0;
            return false;
        }

        // ---- the quest ------------------------------------------------------------------------------------------------------------------

        // `map` is the quest's block; its fallback (the file's defaults, a chain's settings) is already set. Null when the quest has no usable id.
        internal static QuestDef ReadQuest(JsonMap map, JsonContext ctx, string layerName)
        {
            string id = map.TakeString("id");
            JToken idNode = map.KeyNode("id") ?? map.Node;
            if (id == null)
            {
                ctx.Error(map.Node, "a quest needs an 'id'");
                return null;
            }
            id = id.Trim();
            ctx.QuestId = id;
            if (!JsonText.IsValidId(id))
            {
                ctx.Error(idNode, $"the id '{id}' is not allowed: use lower case letters, digits, underscore, dot and minus (at most 80)");
                ctx.QuestId = null;
                return null;
            }

            var q = new QuestDef { Id = id, Pos = ctx.Pos(map.Node), Layer = layerName };
            q.Version = map.TakeInt("version", 1, 1000000) ?? 1;
            q.Title = map.TakeString("title");
            if (string.IsNullOrWhiteSpace(q.Title))
            {
                ctx.Warn(map.Node, "the quest has no 'title'; its id is shown instead");
                q.Title = id;
            }

            JToken textNode = map.Take("text");
            if (textNode != null) q.Text = ReadText(textNode, ctx);

            q.GiverIds = IdList(map.TakeStringList("giver"));
            q.TurnInIds = IdList(map.TakeStringList("turn_in"));
            q.TurnInHint = map.TakeString("turn_in_hint");
            q.AutoComplete = map.TakeBool("auto_complete") ?? false;

            ReadObjectives(map, q, ctx);

            string mode = map.TakeString("objective_mode");
            if (mode != null)
            {
                switch (mode.Trim().ToLowerInvariant())
                {
                    case "all": q.Mode = ObjectiveMode.All; break;
                    case "any": q.Mode = ObjectiveMode.Any; break;
                    default: ctx.Error(map.Node, $"'objective_mode' must be all or any, not '{mode}'"); break;
                }
            }

            JToken requires = map.Take("requires");
            if (requires != null) q.Requires = ReadRequires(requires, ctx, "'requires'");

            string vis = map.TakeString("visibility");
            if (vis != null)
            {
                switch (vis.Trim().ToLowerInvariant())
                {
                    case "hidden": q.Visibility = Visibility.Hidden; break;
                    case "locked": q.Visibility = Visibility.Locked; break;
                    case "always": q.Visibility = Visibility.Always; break;
                    default: ctx.Error(map.Node, $"'visibility' must be hidden, locked or always, not '{vis}'"); break;
                }
            }

            if (map.TakePresent("repeat", out JToken repeat)) q.Repeat = ReadRepeat(repeat, ctx);
            q.TimeLimitSeconds = map.TakeDuration("time_limit") ?? 0;
            q.FailOnDeath = map.TakeBool("fail_on_death") ?? false;

            JToken rewards = map.Take("rewards");
            if (rewards != null) q.Rewards = ReadRewards(rewards, ctx, "'rewards'");

            q.OnAccept = ReadActionsAt(map, "on_accept", ctx);
            q.OnComplete = ReadActionsAt(map, "on_complete", ctx);
            q.OnAbandon = ReadActionsAt(map, "on_abandon", ctx);
            q.OnFail = ReadActionsAt(map, "on_fail", ctx);
            q.OnDeath = ReadActionsAt(map, "on_death", ctx);

            string next = map.TakeString("next");
            if (!string.IsNullOrWhiteSpace(next)) q.NextId = next.Trim();
            string handoff = map.TakeString("handoff");
            if (handoff != null)
            {
                switch (handoff.Trim().ToLowerInvariant())
                {
                    case "offer": q.Handoff = Handoff.Offer; break;
                    case "auto": q.Handoff = Handoff.Auto; break;
                    case "none": case "false": q.Handoff = Handoff.None; break;
                    default: ctx.Error(map.Node, $"'handoff' must be offer, auto or none, not '{handoff}'"); break;
                }
            }

            if (map.TakePresent("auto_accept", out JToken auto) && auto != null && !JsonText.IsNull(auto)) ReadAutoAccept(auto, q, ctx);

            q.Tags = map.TakeStringList("tags") ?? new List<string>();
            q.Town = map.TakeString("town");
            q.Secret = map.TakeBool("secret") ?? false;
            string credit = map.TakeString("credit");
            if (!string.IsNullOrWhiteSpace(credit)) q.Credit = credit.Trim();

            string onChange = map.TakeString("on_change");
            if (onChange != null)
            {
                switch (onChange.Trim().ToLowerInvariant())
                {
                    case "keep": q.OnChange = OnChange.Keep; break;
                    case "restart": q.OnChange = OnChange.Restart; break;
                    case "complete": q.OnChange = OnChange.Complete; break;
                    case "abandon": q.OnChange = OnChange.Abandon; break;
                    default: ctx.Error(map.Node, $"'on_change' must be keep, restart, complete or abandon, not '{onChange}'"); break;
                }
            }

            q.RenamedFrom = IdList(map.TakeStringList("renamed_from"));

            JToken import = map.Take("import");
            if (import != null) ReadImport(import, q, ctx);

            return q;
        }

        private static List<string> IdList(List<string> words)
        {
            var list = new List<string>();
            if (words == null) return list;
            foreach (string w in words)
            {
                string t = (w ?? "").Trim();
                if (t.Length > 0 && !list.Contains(t)) list.Add(t);
            }
            return list;
        }

        private static QuestText ReadText(JToken node, JsonContext ctx)
        {
            var text = new QuestText();
            if (node is JValue s)
            {
                text.Offer = JsonText.Of(s);
                return text;
            }
            JsonMap m = JsonMap.Of(node, ctx, "'text'");
            if (m == null) return text;
            text.Offer = m.TakeString("offer");
            text.Refuse = m.TakeString("refuse");
            text.Progress = m.TakeString("progress");
            text.Complete = m.TakeString("complete");
            text.Notice = m.TakeString("notice");
            m.Finish("the quest's text");
            return text;
        }

        private static RepeatDef ReadRepeat(JToken node, JsonContext ctx)
        {
            if (node == null || JsonText.IsNull(node)) return new RepeatDef();
            if (node is JValue s)
            {
                string v = (JsonText.Of(s) ?? "").Trim();
                if (v.Length == 0 || string.Equals(v, "never", StringComparison.OrdinalIgnoreCase) || string.Equals(v, "once", StringComparison.OrdinalIgnoreCase))
                    return new RepeatDef();
                if (JsonText.TryDuration(v, out int secs)) return RepeatDef.After(secs);
                ctx.Error(node, $"'repeat' must be never or a block such as {{ \"after\": \"30m\" }}, not '{v}'");
                return new RepeatDef();
            }
            JsonMap m = JsonMap.Of(node, ctx, "'repeat'");
            if (m == null) return new RepeatDef();
            int? after = m.TakeDuration("after");
            double? days = m.TakeDouble("game_days", 0, 100000);
            bool? never = m.TakeBool("never");
            m.Finish("'repeat'");
            if (never == true) return new RepeatDef();
            if (after != null && days != null)
            {
                ctx.Error(node, "'repeat' takes 'after' or 'game_days', not both");
                return new RepeatDef();
            }
            if (after != null) return RepeatDef.After(after.Value);
            if (days != null)
            {
                // a KG in-game day is 30 real minutes (the user's answer, Q2: "Real time")
                double secs = days.Value * RepeatDef.SecondsPerGameDay;
                return RepeatDef.After(secs > int.MaxValue ? int.MaxValue : (int)Math.Round(secs));
            }
            ctx.Error(node, "'repeat' needs 'after' (a duration such as 30m) or 'game_days', or write \"repeat\": \"never\"");
            return new RepeatDef();
        }

        private static void ReadAutoAccept(JToken node, QuestDef q, JsonContext ctx)
        {
            if (node is JValue s)
            {
                string v = (JsonText.Of(s) ?? "").Trim().ToLowerInvariant();
                if (v == "first_spawn") q.AutoAccept = AutoAccept.FirstSpawn;
                else if (v == "none" || v == "false" || v.Length == 0) q.AutoAccept = AutoAccept.None;
                else ctx.Error(node, $"'auto_accept' must be first_spawn or {{ \"enter_area\": \"<area>\" }}, not '{v}'");
                return;
            }
            JsonMap m = JsonMap.Of(node, ctx, "'auto_accept'");
            if (m == null) return;
            string area = m.TakeString("enter_area");
            m.Finish("'auto_accept'");
            if (area == null)
            {
                ctx.Error(node, "'auto_accept' must be first_spawn or { \"enter_area\": \"<area>\" }");
                return;
            }
            q.AutoAccept = AutoAccept.EnterArea;
            q.AutoAcceptArea = area.Trim();
        }

        private static void ReadImport(JToken node, QuestDef q, JsonContext ctx)
        {
            JsonMap m = JsonMap.Of(node, ctx, "'import'");
            if (m == null) return;
            foreach (string key in m.Keys)
            {
                JToken v = m.Take(key);
                var s = v as JValue;
                q.Import[key] = s != null ? JsonText.Of(s) : "";
            }
        }

        // ---- objectives -----------------------------------------------------------------------------------------------------------------

        private static void ReadObjectives(JsonMap map, QuestDef q, JsonContext ctx)
        {
            JToken list = map.Take("objectives");
            List<string> inline = map.PresentOf(ObjectiveKinds);

            if (list != null && inline.Count > 0)
                ctx.Error(map.KeyNode(inline[0]) ?? map.Node, $"a quest has either 'objectives' or one objective written straight into it ('{inline[0]}'), not both");

            if (list == null && inline.Count > 0)
            {
                if (inline.Count > 1)
                    ctx.Error(map.KeyNode(inline[1]) ?? map.Node, "several objectives need an 'objectives' list; only one can be written straight into the quest");
                var o = new ObjectiveDef { Id = "o1", Pos = ctx.Pos(map.KeyNode(inline[0]) ?? map.Node) };
                ObjectiveDef.TryParseKind(inline[0], out o.Kind);
                ReadKindBody(inline[0], map.Take(inline[0]), o, ctx);
                q.Objectives.Add(o);
                return;
            }

            if (list == null)
            {
                ctx.Error(map.Node, "the quest has no objectives: add an 'objectives' list");
                return;
            }

            var seq = list as JArray;
            if (seq == null)
            {
                ctx.Error(list, $"'objectives' must be a list, not {JsonMap.Describe(list)}");
                return;
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            int index = 0;
            foreach (JToken item in seq)
            {
                index++;
                JsonMap om = JsonMap.Of(item, ctx, "an objective");
                if (om == null) continue;
                string oid = om.TakeString("id");
                string label = om.TakeString("label");
                List<string> kinds = om.PresentOf(ObjectiveKinds);
                if (kinds.Count != 1)
                {
                    ctx.Error(item, kinds.Count == 0
                        ? "an objective needs one of: " + string.Join(", ", ObjectiveKinds)
                        : "an objective takes only one kind, not " + string.Join(" and ", kinds));
                    om.Finish("an objective");
                    continue;
                }
                var o = new ObjectiveDef { Id = oid != null ? oid.Trim() : "o" + index.ToString(CultureInfo.InvariantCulture), Label = label, Pos = ctx.Pos(item) };
                ObjectiveDef.TryParseKind(kinds[0], out o.Kind);
                if (!JsonText.IsValidId(o.Id)) ctx.Error(om.KeyNode("id") ?? item, $"the objective id '{o.Id}' is not allowed: use lower case letters, digits, underscore, dot and minus");
                else if (!ids.Add(o.Id)) ctx.Error(om.KeyNode("id") ?? item, $"two objectives of this quest are called '{o.Id}'");
                ReadKindBody(kinds[0], om.Take(kinds[0]), o, ctx);
                om.Finish("an objective");
                q.Objectives.Add(o);
            }
            if (q.Objectives.Count == 0 && seq.Count == 0) ctx.Error(list, "the quest has no objectives: the list is empty");
        }

        private static void ReadKindBody(string kind, JToken body, ObjectiveDef o, JsonContext ctx)
        {
            if (body == null)
            {
                ctx.Error(null, $"'{kind}' needs its fields");
                return;
            }
            switch (o.Kind)
            {
                case ObjectiveKind.Talk:
                    o.Target = ReadTarget(body, ctx, "'talk'");
                    break;
                case ObjectiveKind.Kill:
                    ReadKill(body, o, ctx);
                    break;
                case ObjectiveKind.Collect:
                    ReadCollect(body, o, ctx, "collect", "a collect objective");
                    break;
                case ObjectiveKind.Craft:
                    ReadCollect(body, o, ctx, "craft", "a craft objective");
                    break;
                case ObjectiveKind.Deliver:
                    ReadDeliver(body, o, ctx);
                    break;
                case ObjectiveKind.Loot:
                    ReadLoot(body, o, ctx);
                    break;
                case ObjectiveKind.Harvest:
                    ReadCounted(body, o, ctx, "pickable", "a harvest objective");
                    break;
                case ObjectiveKind.Build:
                    ReadCounted(body, o, ctx, "piece", "a build objective");
                    break;
                case ObjectiveKind.Reach:
                    ReadReach(body, o, ctx);
                    break;
                case ObjectiveKind.Skill:
                    ReadSkill(body, o, ctx);
                    break;
                case ObjectiveKind.Escort:
                    ReadEscort(body, o, ctx);
                    break;
                case ObjectiveKind.Outside:
                    ReadOutside(body, o, ctx);
                    break;
            }
        }

        // Who a talk or deliver points at: a giver id (a bare word), or { giver | npc | role }.
        private static TargetRef ReadTarget(JToken node, JsonContext ctx, string what)
        {
            var t = new TargetRef();
            if (node is JValue s)
            {
                string v = (JsonText.Of(s) ?? "").Trim();
                if (v.Length == 0) ctx.Error(node, $"{what} needs somebody to talk to");
                else t.Giver = v;
                return t;
            }
            JsonMap m = JsonMap.Of(node, ctx, what);
            if (m == null) return t;
            string giver = m.TakeString("giver");
            string npc = m.TakeString("npc");
            string role = m.TakeString("role");
            m.Finish(what);
            int n = (giver != null ? 1 : 0) + (npc != null ? 1 : 0) + (role != null ? 1 : 0);
            if (n != 1)
            {
                ctx.Error(node, $"{what} needs exactly one of giver, npc or role");
                return t;
            }
            if (giver != null) t.Giver = giver.Trim();
            else if (npc != null) t.Npc = npc.Trim();
            else
            {
                if (RoleRef.TryParse(role, out RoleRef r)) t.Role = r;
                else ctx.Error(node, $"the role '{role}' is not understood: write Role@town (for example Herald@meadowstead) or just Role");
            }
            return t;
        }

        // An objective only another mod can move: `outside: 5`, or `outside: { count: 5 }`. The words it shows are the objective's own `label`.
        private static void ReadOutside(JToken node, ObjectiveDef o, JsonContext ctx)
        {
            if (node is JValue s)
            {
                if (int.TryParse((JsonText.Of(s) ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n >= 1 && n <= 100000) o.Count = n;
                else ctx.Error(node, "an outside objective's count must be a whole number from 1 to 100000");
                return;
            }
            JsonMap m = JsonMap.Of(node, ctx, "'outside'");
            if (m == null) return;
            o.Count = m.TakeInt("count", 1, 100000) ?? 1;
            m.Finish("an outside objective");
        }

        private static void ReadKill(JToken node, ObjectiveDef o, JsonContext ctx)
        {
            if (node is JValue s)
            {
                o.Prefab = (JsonText.Of(s) ?? "").Trim();
                return;
            }
            JsonMap m = JsonMap.Of(node, ctx, "'kill'");
            if (m == null) return;
            o.Prefab = (m.TakeString("creature") ?? "").Trim();
            if (o.Prefab.Length == 0) ctx.Error(node, "a kill objective needs a 'creature' (the prefab name, for example Boar)");
            o.Count = m.TakeInt("count", 1, 100000) ?? 1;
            o.MinStars = m.TakeInt("min_stars", 0, 10) ?? 0;
            o.Area = m.TakeString("area");
            m.Finish("a kill objective");
        }

        private static void ReadCollect(JToken node, ObjectiveDef o, JsonContext ctx, string key, string what)
        {
            if (node is JValue s)
            {
                o.Prefab = (JsonText.Of(s) ?? "").Trim();
                return;
            }
            JsonMap m = JsonMap.Of(node, ctx, "'" + key + "'");
            if (m == null) return;
            o.Prefab = (m.TakeString("item") ?? "").Trim();
            if (o.Prefab.Length == 0) ctx.Error(node, $"{what} needs an 'item' (the prefab name, for example DeerHide)");
            o.Count = m.TakeInt("count", 1, 100000) ?? 1;
            o.Quality = m.TakeInt("quality", 1, 10);
            o.MinQuality = m.TakeInt("min_quality", 1, 10);
            o.Keep = m.TakeBool("keep") ?? false;
            m.Finish(what);
        }

        private static void ReadCounted(JToken node, ObjectiveDef o, JsonContext ctx, string key, string what)
        {
            if (node is JValue s)
            {
                o.Prefab = (JsonText.Of(s) ?? "").Trim();
                return;
            }
            JsonMap m = JsonMap.Of(node, ctx, what);
            if (m == null) return;
            o.Prefab = (m.TakeString(key) ?? "").Trim();
            if (o.Prefab.Length == 0) ctx.Error(node, $"{what} needs a '{key}' (the prefab name)");
            o.Count = m.TakeInt("count", 1, 100000) ?? 1;
            m.Finish(what);
        }

        private static void ReadDeliver(JToken node, ObjectiveDef o, JsonContext ctx)
        {
            JsonMap m = JsonMap.Of(node, ctx, "'deliver'");
            if (m == null) return;
            JToken to = m.Take("to");
            if (to == null) ctx.Error(node, "a deliver objective needs 'to' (who it goes to)");
            else o.Target = ReadTarget(to, ctx, "'to'");
            o.Parcel = m.TakeString("parcel");
            string item = m.TakeString("item");
            int? count = m.TakeInt("count", 1, 100000);
            m.Finish("a deliver objective");
            if (item != null) o.Prefab = item.Trim();
            if (count != null) o.Count = count.Value;
            if (o.Parcel == null && o.Prefab == null) ctx.Error(node, "a deliver objective needs a 'parcel' (text) or an 'item'");
        }

        private static void ReadLoot(JToken node, ObjectiveDef o, JsonContext ctx)
        {
            JsonMap m = JsonMap.Of(node, ctx, "'loot'");
            if (m == null) return;
            o.Prefab = (m.TakeString("from") ?? "").Trim();
            if (o.Prefab.Length == 0) ctx.Error(node, "a loot objective needs 'from' (the creature that drops it)");
            o.Token = m.TakeString("token");
            if (string.IsNullOrWhiteSpace(o.Token)) ctx.Error(node, "a loot objective needs a 'token' (the name of what is gathered)");
            o.Count = m.TakeInt("count", 1, 100000) ?? 1;
            o.Chance = m.TakeDouble("chance", 0, 100) ?? 100;
            o.ChancePerStar = m.TakeDouble("chance_per_star", 0, 100) ?? 0;
            o.MinStars = m.TakeInt("min_stars", 0, 10) ?? 0;
            m.Finish("a loot objective");
        }

        private static void ReadReach(JToken node, ObjectiveDef o, JsonContext ctx)
        {
            JsonMap m = JsonMap.Of(node, ctx, "'reach'");
            if (m == null) return;
            o.Place = m.TakeString("place");
            o.Area = m.TakeString("area");
            JToken at = m.Take("at");
            if (at != null)
            {
                var seq = at as JArray;
                var nums = new List<double>();
                if (seq != null)
                    foreach (JToken item in seq)
                        if (item is JValue si && JsonText.TryDouble(JsonText.Of(si), out double d)) nums.Add(d);
                if (seq == null || nums.Count != seq.Count || (nums.Count != 2 && nums.Count != 3))
                    ctx.Error(at, "'at' must be [x, z] (or [x, y, z]) in metres");
                else
                {
                    o.AtX = nums[0];
                    o.AtZ = nums[nums.Count - 1];
                }
            }
            o.Radius = m.TakeDouble("radius", 1, 100000) ?? 0;
            string name = m.TakeString("name");
            if (name != null && o.Label == null) o.Label = name;
            m.TakeBool("pin");
            o.StaySeconds = m.TakeDuration("stay") ?? 0;
            m.Finish("a reach objective");
            int n = (o.Place != null ? 1 : 0) + (o.Area != null ? 1 : 0) + (o.AtX != null ? 1 : 0);
            if (n != 1) ctx.Error(node, "a reach objective needs exactly one of 'place', 'area' or 'at'");
            if (o.AtX != null && o.Radius <= 0) ctx.Error(node, "a reach objective with 'at' needs a 'radius'");
        }

        private static void ReadSkill(JToken node, ObjectiveDef o, JsonContext ctx)
        {
            JsonMap m = JsonMap.Of(node, ctx, "'skill'");
            if (m == null) return;
            o.Skill = (m.TakeString("skill") ?? "").Trim();
            if (o.Skill.Length == 0) ctx.Error(node, "a skill objective needs a 'skill'");
            o.Level = m.TakeInt("level", 1, 1000) ?? 0;
            if (o.Level <= 0) ctx.Error(node, "a skill objective needs a 'level'");
            m.Finish("a skill objective");
        }

        private static void ReadEscort(JToken node, ObjectiveDef o, JsonContext ctx)
        {
            JsonMap m = JsonMap.Of(node, ctx, "'escort'");
            if (m == null) return;
            o.NpcTemplate = m.TakeString("npc_template");
            o.ToArea = m.TakeString("to");
            m.TakeDuration("time_limit");
            m.Finish("an escort objective");
            if (string.IsNullOrWhiteSpace(o.ToArea)) ctx.Error(node, "an escort objective needs 'to' (an area)");
        }

        // ---- requirements ---------------------------------------------------------------------------------------------------------------

        private static readonly string[] ListRequirements =
        {
            "completed", "not_completed", "active", "not_active", "on_cooldown", "not_on_cooldown", "objectives_done", "not_objectives_done",
            "flag", "no_flag", "world_key", "no_world_key", "player_key", "no_player_key"
        };

        private static RequirementKind ListKind(string key)
        {
            switch (key)
            {
                case "completed": return RequirementKind.Completed;
                case "not_completed": return RequirementKind.NotCompleted;
                case "active": return RequirementKind.Active;
                case "not_active": return RequirementKind.NotActive;
                case "on_cooldown": return RequirementKind.OnCooldown;
                case "not_on_cooldown": return RequirementKind.NotOnCooldown;
                case "objectives_done": return RequirementKind.ObjectivesDone;
                case "not_objectives_done": return RequirementKind.NotObjectivesDone;
                case "flag": return RequirementKind.Flag;
                case "no_flag": return RequirementKind.NoFlag;
                case "world_key": return RequirementKind.WorldKey;
                case "no_world_key": return RequirementKind.NoWorldKey;
                case "player_key": return RequirementKind.PlayerKey;
                default: return RequirementKind.NoPlayerKey;
            }
        }

        // A `requires:` block: every entry must pass. Returns an All node (never null for a readable block).
        internal static RequirementDef ReadRequires(JToken node, JsonContext ctx, string what)
        {
            JsonMap m = JsonMap.Of(node, ctx, what);
            var all = new RequirementDef { Kind = RequirementKind.All, Pos = ctx.Pos(node) };
            if (m == null) return all;

            foreach (string key in ListRequirements)
            {
                JToken v = m.Take(key);
                if (v == null) continue;
                var r = new RequirementDef { Kind = ListKind(key), Pos = ctx.Pos(m.KeyNode(key)) };
                r.Names = JsonMap.ReadStringList(v, key, ctx);
                for (int i = 0; i < r.Names.Count; i++) r.Names[i] = (r.Names[i] ?? "").Trim();
                if (r.Names.Count == 0) ctx.Error(v, $"'{key}' needs at least one name");
                all.Children.Add(r);
            }

            ReadLevelRequirement(m, "skill", RequirementKind.Skill, all, ctx);
            ReadLevelRequirement(m, "skill_below", RequirementKind.SkillBelow, all, ctx);
            ReadLevelRequirement(m, "has_item", RequirementKind.HasItem, all, ctx);
            ReadLevelRequirement(m, "no_item", RequirementKind.NoItem, all, ctx);

            JToken title = m.Take("title");
            if (title != null)
            {
                JsonMap tm = JsonMap.Of(title, ctx, "'title'");
                if (tm != null)
                {
                    string skill = (tm.TakeString("skill") ?? "").Trim();
                    string tier = tm.TakeString("tier");
                    int? level = tm.TakeInt("level", 1, 1000);
                    tm.Finish("a title requirement");
                    int resolved = level ?? 0;
                    if (level == null)
                    {
                        if (tier == null || !TryTierLevel(tier, out resolved)) ctx.Error(title, $"'title' needs a 'tier' that is one of Thrall, Freedman, Karl, Bondi, Drengr, Huscarl, Hersir, Thane, Jarl, Einherjar (not '{tier}')");
                    }
                    if (skill.Length == 0) ctx.Error(title, "'title' needs a 'skill'");
                    else if (resolved > 0)
                    {
                        var r = new RequirementDef { Kind = RequirementKind.Title, Pos = ctx.Pos(m.KeyNode("title")) };
                        r.Levels.Add(new KeyValuePair<string, int>(skill, resolved));
                        all.Children.Add(r);
                    }
                }
            }

            string season = m.TakeString("season");
            if (season != null) all.Children.Add(new RequirementDef { Kind = RequirementKind.Season, Text = season.Trim().ToLowerInvariant(), Pos = ctx.Pos(m.KeyNode("season")) });

            ReadGroup(m, "any", RequirementKind.Any, all, ctx);
            ReadGroup(m, "all", RequirementKind.All, all, ctx);

            m.Finish(what);
            return all;
        }

        private static void ReadLevelRequirement(JsonMap m, string key, RequirementKind kind, RequirementDef into, JsonContext ctx)
        {
            JToken v = m.Take(key);
            if (v == null) return;
            JsonMap lm = JsonMap.Of(v, ctx, "'" + key + "'");
            if (lm == null) return;
            var r = new RequirementDef { Kind = kind, Pos = ctx.Pos(m.KeyNode(key)) };
            foreach (string name in lm.Keys)
            {
                string text = lm.TakeString(name);
                if (text == null || !JsonText.TryInt(text, out int n) || n < 0) ctx.Error(lm.KeyNode(name), $"'{key}' gives '{name}' a whole number, not '{text}'");
                else r.Levels.Add(new KeyValuePair<string, int>(name.Trim(), n));
            }
            if (r.Levels.Count == 0) ctx.Error(v, $"'{key}' needs at least one entry");
            into.Children.Add(r);
        }

        private static void ReadGroup(JsonMap m, string key, RequirementKind kind, RequirementDef into, JsonContext ctx)
        {
            JToken v = m.Take(key);
            if (v == null) return;
            var seq = v as JArray;
            if (seq == null)
            {
                ctx.Error(v, $"'{key}' must be a list of requirement blocks");
                return;
            }
            var group = new RequirementDef { Kind = kind, Pos = ctx.Pos(m.KeyNode(key)) };
            foreach (JToken item in seq)
                group.Children.Add(ReadRequires(item, ctx, "a requirement in '" + key + "'"));
            if (group.Children.Count == 0) ctx.Error(v, $"'{key}' needs at least one entry");
            into.Children.Add(group);
        }

        // ---- rewards --------------------------------------------------------------------------------------------------------------------

        internal static List<RewardDef> ReadRewards(JToken node, JsonContext ctx, string what)
        {
            var list = new List<RewardDef>();
            if (node is JArray seq)
            {
                foreach (JToken item in seq)
                {
                    RewardDef r = ReadReward(item, ctx);
                    if (r != null) list.Add(r);
                }
                return list;
            }
            RewardDef one = ReadReward(node, ctx);
            if (one != null) list.Add(one);
            return list;
        }

        private static RewardDef ReadReward(JToken node, JsonContext ctx)
        {
            JsonMap m = JsonMap.Of(node, ctx, "a reward");
            if (m == null) return null;
            List<string> kinds = m.PresentOf(RewardKinds);
            double chance = m.TakeDouble("chance", 0, 100) ?? 100;
            double weight = m.TakeDouble("weight", 0, 1000000) ?? 1;
            string label = m.TakeString("label");
            if (kinds.Count != 1)
            {
                ctx.Error(node, kinds.Count == 0 ? "a reward needs one of: " + string.Join(", ", RewardKinds) : "a reward takes only one kind, not " + string.Join(" and ", kinds));
                m.Finish("a reward");
                return null;
            }

            var r = new RewardDef { Pos = ctx.Pos(node), Chance = chance, Weight = weight, Label = string.IsNullOrWhiteSpace(label) ? null : label.Trim() };
            JToken body = m.Take(kinds[0]);
            switch (kinds[0])
            {
                case "item":
                    r.Kind = RewardKind.Item;
                    ReadItemReward(body, r, ctx);
                    break;
                case "coins":
                    r.Kind = RewardKind.Item;
                    r.Prefab = RewardDef.CoinsPrefab;
                    if (body is JValue cs && JsonText.TryInt(JsonText.Of(cs), out int coins) && coins >= 1 && coins <= 10000000) r.Count = coins;
                    else ctx.Error(body ?? node, "'coins' must be a whole number of coins");
                    break;
                case "skill_xp":
                    r.Kind = RewardKind.SkillXp;
                    ReadSkillReward(body, r, ctx, false);
                    break;
                case "skill_boost":
                    r.Kind = RewardKind.SkillBoost;
                    ReadSkillReward(body, r, ctx, true);
                    break;
                case "flag":
                    r.Kind = RewardKind.Flag;
                    r.Name = JsonText.Of(body)?.Trim();
                    if (string.IsNullOrEmpty(r.Name)) ctx.Error(body ?? node, "'flag' needs a flag name");
                    break;
                case "player_key":
                    r.Kind = RewardKind.PlayerKey;
                    r.Name = JsonText.Of(body)?.Trim();
                    if (string.IsNullOrEmpty(r.Name)) ctx.Error(body ?? node, "'player_key' needs a key name");
                    break;
                case "random_one":
                case "choose_one":
                    r.Kind = kinds[0] == "random_one" ? RewardKind.RandomOne : RewardKind.ChooseOne;
                    var seq = body as JArray;
                    if (seq == null) ctx.Error(body ?? node, $"'{kinds[0]}' must be a list of rewards");
                    else
                        foreach (JToken item in seq)
                        {
                            RewardDef option = ReadReward(item, ctx);
                            if (option != null) r.Options.Add(option);
                        }
                    if (seq != null && r.Options.Count == 0) ctx.Error(body, $"'{kinds[0]}' needs at least one reward");
                    break;
            }
            m.Finish("a reward");
            return r;
        }

        private static void ReadItemReward(JToken body, RewardDef r, JsonContext ctx)
        {
            if (body is JValue s)
            {
                r.Prefab = (JsonText.Of(s) ?? "").Trim();
                if (r.Prefab.Length == 0) ctx.Error(body, "'item' needs a prefab name");
                return;
            }
            JsonMap m = JsonMap.Of(body, ctx, "'item'");
            if (m == null) return;
            r.Prefab = (m.TakeString("prefab") ?? "").Trim();
            if (r.Prefab.Length == 0) ctx.Error(body, "an item reward needs a 'prefab'");
            r.Count = m.TakeInt("count", 1, 10000000) ?? 1;
            r.Quality = m.TakeInt("quality", 1, 10) ?? 1;
            m.Finish("an item reward");
        }

        private static void ReadSkillReward(JToken body, RewardDef r, JsonContext ctx, bool boost)
        {
            JsonMap m = JsonMap.Of(body, ctx, boost ? "'skill_boost'" : "'skill_xp'");
            if (m == null) return;
            r.Skill = (m.TakeString("skill") ?? "").Trim();
            if (r.Skill.Length == 0) ctx.Error(body, "a skill reward needs a 'skill'");
            if (boost)
            {
                r.Percent = m.TakeDouble("percent", 1, 1000) ?? 0;
                r.Minutes = m.TakeInt("minutes", 1, 100000) ?? 0;
                if (r.Percent <= 0 || r.Minutes <= 0) ctx.Error(body, "a skill_boost needs 'percent' and 'minutes'");
                m.Finish("a skill_boost reward");
            }
            else
            {
                r.Amount = m.TakeDouble("amount", 0.01, 100000) ?? 0;
                if (r.Amount <= 0) ctx.Error(body, "a skill_xp reward needs an 'amount'");
                m.Finish("a skill_xp reward");
            }
        }

        // ---- actions --------------------------------------------------------------------------------------------------------------------

        private static List<ActionDef> ReadActionsAt(JsonMap map, string key, JsonContext ctx)
        {
            JToken node = map.Take(key);
            return node == null ? new List<ActionDef>() : ReadActions(node, ctx, "'" + key + "'");
        }

        internal static List<ActionDef> ReadActions(JToken node, JsonContext ctx, string what)
        {
            var list = new List<ActionDef>();
            if (node is JArray seq)
            {
                foreach (JToken item in seq)
                {
                    ActionDef a = ReadAction(item, ctx);
                    if (a != null) list.Add(a);
                }
                return list;
            }
            ActionDef one = ReadAction(node, ctx);
            if (one != null) list.Add(one);
            return list;
        }

        private static ActionDef ReadAction(JToken node, JsonContext ctx)
        {
            JsonMap m = JsonMap.Of(node, ctx, "an action");
            if (m == null) return null;
            List<string> kinds = m.PresentOf(ActionKinds);
            if (kinds.Count != 1)
            {
                ctx.Error(node, kinds.Count == 0 ? "an action needs one of: " + string.Join(", ", ActionKinds) : "an action takes only one kind, not " + string.Join(" and ", kinds));
                m.Finish("an action");
                return null;
            }
            string name = kinds[0] == "add_player_key" ? "player_key_add" : kinds[0] == "remove_player_key" ? "player_key_remove" : kinds[0];
            ActionDef.TryParseKind(name, out ActionKind kind);
            var a = new ActionDef { Kind = kind, Pos = ctx.Pos(node) };
            JToken body = m.Take(kinds[0]);
            m.Finish("an action");

            switch (kind)
            {
                case ActionKind.Message:
                case ActionKind.Notice:
                    a.Text = JsonText.Of(body);
                    if (string.IsNullOrEmpty(a.Text)) ctx.Error(body ?? node, $"'{name}' needs the text to show");
                    break;
                case ActionKind.SetFlag:
                case ActionKind.ClearFlag:
                case ActionKind.PlayerKeyAdd:
                case ActionKind.PlayerKeyRemove:
                    a.Text = JsonText.Of(body)?.Trim();
                    if (string.IsNullOrEmpty(a.Text)) ctx.Error(body ?? node, $"'{name}' needs a name");
                    break;
                case ActionKind.GiveQuest:
                case ActionKind.CompleteQuest:
                case ActionKind.AbandonQuest:
                    ReadQuestRef(body, a, ctx, name);
                    break;
                case ActionKind.GiveItem:
                case ActionKind.TakeItem:
                    ReadActionItem(body, a, ctx, name);
                    break;
                default:
                    ReadPlaceBody(body, a, ctx, name);
                    break;
            }
            return a;
        }

        private static void ReadQuestRef(JToken body, ActionDef a, JsonContext ctx, string name)
        {
            if (body is JValue s)
            {
                a.Text = (JsonText.Of(s) ?? "").Trim();
                if (a.Text.Length == 0) ctx.Error(body, $"'{name}' needs a quest id");
                return;
            }
            JsonMap m = JsonMap.Of(body, ctx, "'" + name + "'");
            if (m == null) return;
            a.Text = (m.TakeString("id") ?? "").Trim();
            a.Force = m.TakeBool("force") ?? false;
            m.Finish("'" + name + "'");
            if (a.Text.Length == 0) ctx.Error(body, $"'{name}' needs a quest 'id'");
        }

        private static void ReadActionItem(JToken body, ActionDef a, JsonContext ctx, string name)
        {
            if (body is JValue s)
            {
                a.Prefab = (JsonText.Of(s) ?? "").Trim();
                return;
            }
            JsonMap m = JsonMap.Of(body, ctx, "'" + name + "'");
            if (m == null) return;
            a.Prefab = (m.TakeString("prefab") ?? "").Trim();
            a.Count = m.TakeInt("count", 1, 10000000) ?? 1;
            m.Finish("'" + name + "'");
            if (a.Prefab.Length == 0) ctx.Error(body, $"'{name}' needs a 'prefab'");
        }

        // add_pin, ping, spawn, teleport: place by name or coordinates. Read so the file is understood; not run in this build.
        private static void ReadPlaceBody(JToken body, ActionDef a, JsonContext ctx, string name)
        {
            if (body is JValue s)
            {
                a.Place = (JsonText.Of(s) ?? "").Trim();
                return;
            }
            JsonMap m = JsonMap.Of(body, ctx, "'" + name + "'");
            if (m == null) return;
            a.Place = m.TakeString("place");
            a.Label = m.TakeString("name");
            a.Prefab = m.TakeString("creature");
            a.Stars = m.TakeInt("stars", 0, 10) ?? 0;
            m.TakeString("near");
            JToken at = m.Take("at");
            if (at is JArray seq)
            {
                var nums = new List<double>();
                foreach (JToken item in seq)
                    if (item is JValue si && JsonText.TryDouble(JsonText.Of(si), out double d)) nums.Add(d);
                if (nums.Count >= 2)
                {
                    a.AtX = nums[0];
                    a.AtZ = nums[nums.Count - 1];
                }
            }
            m.TakeBool("allow_ore");
            m.Finish("'" + name + "'");
        }
    }
}
