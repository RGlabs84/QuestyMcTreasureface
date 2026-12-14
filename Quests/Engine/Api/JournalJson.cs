// Came from VALtimaOnline, Quests/Core/Api/JournalJson.cs.
// Changed: namespace; and (2026-12-13, 9L) the player-visible English is engine tokens now (EngineText, Localization/English/English.Engine.cs).
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace QuestMod.Quests.Engine
{
    // THE JOURNAL, AS THE FACADE'S JSON (design section 11.3):
    //   { "v": 1, "maxActive": 10, "tracked": "<quest id>" | null,
    //     "active": [ { "id", "title", "state": "active"|"ready"|"retired",
    //                   "giver": { "npc", "name", "town" }, "turnIn": { "npc", "name", "hint" }, "text",
    //                   "objectives": [ { "id", "kind", "label", "have", "need", "done" } ],
    //                   "timeLeftS": number | null, "rewards": [ { "kind", "prefab", "label", "count" } ],
    //                   "credit": "who wrote it" (only when the quest names an author; added with version 1, additive) } ],
    //     "done": [ { "id", "title", "times" } ] }
    // Labels are in the client's language. A retired quest (gone from the files) keeps the title it had when it was accepted and has no objectives
    // to show but its counters; its "text" is the engine's token qst_eng_retired (EngineText), which the client draws in the player's language.
    internal static class JournalJson
    {
        internal static string Build(ClientCatalog cat, JournalState j, ILabeler lab, Func<string, int> itemCount, int elapsedSeconds)
        {
            var root = new JObject
            {
                ["v"] = ApiJson.Version,
                ["maxActive"] = j.MaxActive,
                ["tracked"] = string.IsNullOrEmpty(j.Tracked) ? null : j.Tracked
            };

            var active = new JArray();
            foreach (JournalQuest jq in j.Active)
            {
                // retired: the server says the quest is gone from its files. No view yet: the synced catalog has not reached this client (or is
                // older than the journal), so the counters are shown without labels until it does.
                ClientQuest cq = cat.Find(jq.Id);
                bool retired = jq.State == JournalStates.Retired;
                bool noView = cq == null && !retired;
                var have = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var kv in jq.Objectives) have[kv.Key] = kv.Value;

                var o = new JObject
                {
                    ["id"] = jq.Id,
                    ["title"] = cq != null && !retired ? cq.Title : jq.Title,
                    ["state"] = jq.State,
                    ["giver"] = new JObject { ["npc"] = Nullable(jq.GiverNpc), ["name"] = Nullable(jq.GiverName), ["town"] = Nullable(cq?.Town) },
                    ["turnIn"] = new JObject { ["npc"] = null, ["name"] = Nullable(jq.TurnInName), ["hint"] = Nullable(jq.TurnInHint) },
                    ["text"] = retired ? "qst_eng_retired" : noView ? "" : (cq.Progress.Length > 0 ? cq.Progress : cq.Offer),
                    ["objectives"] = retired || noView ? RawObjectives(jq) : ApiJson.Objectives(cq, have, lab, itemCount, true),
                    ["timeLeftS"] = jq.TimeLeftSeconds < 0 ? null : (JToken)Math.Max(0, jq.TimeLeftSeconds - Math.Max(0, elapsedSeconds)),
                    ["rewards"] = retired || noView ? new JArray() : ApiJson.Rewards(cq.Rewards, lab)
                };
                if (!retired && cq != null && cq.Credit.Length > 0) o["credit"] = cq.Credit;
                active.Add(o);
            }
            root["active"] = active;

            var done = new JArray();
            foreach (JournalDone jd in j.Done)
            {
                ClientQuest cq = cat.Find(jd.Id);
                done.Add(new JObject { ["id"] = jd.Id, ["title"] = cq != null ? cq.Title : jd.Id, ["times"] = jd.Times });
            }
            root["done"] = done;
            return ApiJson.Compact(root);
        }

        private static JToken Nullable(string s) => string.IsNullOrEmpty(s) ? null : (JToken)s;

        private static JArray RawObjectives(JournalQuest jq)
        {
            var arr = new JArray();
            foreach (var kv in jq.Objectives)
                arr.Add(new JObject { ["id"] = kv.Key, ["kind"] = "", ["label"] = kv.Key, ["have"] = kv.Value, ["need"] = kv.Value, ["done"] = false });
            return arr;
        }
    }
}
