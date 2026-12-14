// Came from VALtimaOnline, Quests/Core/Api/DialogJson.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace QuestMod.Quests.Engine
{
    // A GIVER'S DIALOG, AS THE FACADE'S JSON (design section 11.3):
    //   { "v": 1, "npc": { "id", "name", "role", "town" }, "playerTitle": string | null, "nothingText": string | null,
    //     "entries": [ { "quest", "state": "offer"|"progress"|"report"|"locked"|"cooldown", "title", "text", "refuse",
    //                    "objectives": [ ... ], "rewards": [ ... ], "choice": bool, "choices": n,
    //                    "credit": "who wrote it" (only when the quest names an author; added with version 1, additive),
    //                    "reason": "..." (locked), "timeLeftS": n (cooldown) } ] }
    // "reason" and "nothingText" are plain text a quest file wrote, OR an engine token (EngineText: "qst_eng_<name>|<args>") that the client draws in
    // the player's language; a skin that shows them must pass them through EngineText.Resolve (the API's own getters already do).
    // `choice` says the player picks one of `choices` rewards when reporting back (the facade's TurnIn takes the index). The rewards list then holds
    // one entry of kind "choose" whose "options" are in the order of that index, so the index a skin sends is the position it drew the option at. An
    // option is an item or a skill as before, or (added with version 1, additive) kind "flag", "key" or "boost" with just a "label": a side to take.
    internal static class DialogJson
    {
        internal static string Build(ClientCatalog cat, DialogState d, ILabeler lab, Func<string, int> itemCount, string playerTitle, Func<string, IDictionary<string, int>> haveOf)
        {
            var root = new JObject
            {
                ["v"] = ApiJson.Version,
                ["npc"] = new JObject { ["id"] = d.NpcId, ["name"] = d.NpcName, ["role"] = d.NpcRole, ["town"] = d.NpcTown },
                ["playerTitle"] = string.IsNullOrEmpty(playerTitle) ? null : (JToken)playerTitle,
                ["nothingText"] = string.IsNullOrEmpty(d.NothingText) ? null : (JToken)d.NothingText
            };

            var entries = new JArray();
            foreach (DialogEntry e in d.Entries)
            {
                ClientQuest cq = cat.Find(e.QuestId);
                string title = !string.IsNullOrEmpty(e.Title) ? e.Title : cq != null ? cq.Title : e.QuestId;
                var o = new JObject { ["quest"] = e.QuestId, ["state"] = e.State, ["title"] = title };

                switch (e.State)
                {
                    case EntryState.Locked:
                        o["reason"] = e.Reason ?? "";
                        break;
                    case EntryState.Cooldown:
                        o["timeLeftS"] = e.SecondsLeft;
                        break;
                    default:
                        string text = !string.IsNullOrEmpty(e.Text) ? e.Text
                            : cq == null ? ""
                            : e.State == EntryState.Offer ? cq.Offer
                            : e.State == EntryState.Report ? (cq.Complete.Length > 0 ? cq.Complete : cq.Progress)
                            : cq.Progress;
                        o["text"] = text;
                        if (e.State == EntryState.Offer && cq != null && cq.Refuse.Length > 0) o["refuse"] = cq.Refuse;
                        if (cq != null)
                        {
                            o["objectives"] = ApiJson.Objectives(cq, haveOf != null ? haveOf(e.QuestId) : null, lab, itemCount, true);
                            o["rewards"] = ApiJson.Rewards(cq.Rewards, lab);
                            if (cq.Credit.Length > 0) o["credit"] = cq.Credit;
                        }
                        else
                        {
                            o["objectives"] = new JArray();
                            o["rewards"] = new JArray();
                        }
                        o["choice"] = e.Choices > 0;
                        if (e.Choices > 0) o["choices"] = e.Choices;
                        break;
                }
                entries.Add(o);
            }
            root["entries"] = entries;
            return ApiJson.Compact(root);
        }
    }
}
