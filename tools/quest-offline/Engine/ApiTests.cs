// Came from VALtimaOnline, tools/VALtima.Quests.Tests/ApiTests.cs.
// Changed: the quest files are JSON; each method is a [Case] (EngineTests.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using QuestMod.Quests.Engine;

namespace QuestMod.Offline.Engine
{
    // The facade's JSON (design section 11.3), pinned as text so VikingOS's reader is pinned with it, the synced client catalog, and the words of
    // a notice.
    internal static class ApiTests
    {
        private static ClientCatalog ShippedClient(out World w)
        {
            w = World.Shipped();
            return ClientCatalog.Parse(ClientCatalog.Build(w.Catalog));
        }

        [Case]
        private static void CatalogSync()
        {
            T.Section("the synced client catalog");
            World w = World.Shipped();
            string json = ClientCatalog.Build(w.Catalog);
            T.Check(json.Length > 200 && json.Length < 20000, "a few kilobytes for three quests (" + json.Length + " bytes)");
            T.Check(w.Catalog.Revision.Length == 12, "the revision is twelve hex digits");
            string rev = w.Catalog.Revision;
            T.Eq(ClientCatalog.Build(World.Shipped().Catalog), json, "the same quests give the same text");
            T.Eq(World.Shipped().Catalog.Revision.Length, 12, "and a revision");

            ClientCatalog cat = ClientCatalog.Parse(json);
            T.Eq(cat.Revision, rev, "the revision travels in the text");
            T.Eq(cat.Quests.Count, 3, "three quests");
            ClientQuest boars = cat.Find("meadowstead_huntmaster_boars");
            T.Check(boars != null && boars.Title == "Boars in the Barley", "a quest and its title");
            T.Check(boars.Offer.StartsWith("The boars have been") && boars.Progress.StartsWith("Five boars") && boars.Complete.StartsWith("Five boars and") && boars.Refuse.StartsWith("As you like"), "its four texts");   // starter rewrite 2026-12-13
            T.Check(boars.Objectives.Count == 1 && boars.Objectives[0].Kind == "kill" && boars.Objectives[0].Target == "Boar" && boars.Objectives[0].Need == 5, "its objective");
            T.Check(boars.Rewards.Count == 2 && boars.Rewards[0].Kind == "item" && boars.Rewards[0].Prefab == "Coins" && boars.Rewards[0].Count == 50 && boars.Rewards[1].Kind == "skill_xp", "its rewards");
            T.Eq(boars.GiverName, "The Huntmaster", "who gives it");
            T.Eq(boars.Town, "meadowstead", "its town");
            T.Eq(cat.Find("meadowstead_herald_news").Objectives[0].Who, "The Huntmaster", "a talk objective says whom to talk to");
            T.Eq(cat.Find("meadowstead_tanner_hides").Objectives[0].Kind, "collect", "the collect objective");
            T.Eq(cat.Givers.Count, 3, "three givers");
            T.Check(cat.Givers.Any(g => g.Id == "meadowstead_herald" && g.Roles.Contains("Herald@meadowstead")), "with their roles");

            // a different text is a different revision
            LoadResult changed = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""x""
    }
  },
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""One"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    }
  ]
}");
            LoadResult changed2 = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""x""
    }
  },
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""Two"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    }
  ]
}");
            T.Check(changed.Catalog.Revision != changed2.Catalog.Revision && changed.Catalog.Revision.Length == 12, "a changed title changes the revision");

            // quests that are switched off are not sent; secret ones are sent without their texts
            LoadResult mixed = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""x""
    }
  },
  ""quests"": [
    {
      ""id"": ""off"",
      ""title"": ""Off"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""next"": ""ghost"",
      ""text"": {
        ""offer"": ""nope""
      }
    },
    {
      ""id"": ""secret"",
      ""title"": ""Secret"",
      ""giver"": ""g"",
      ""secret"": true,
      ""text"": {
        ""offer"": ""hidden offer"",
        ""progress"": ""hidden progress""
      },
      ""kill"": ""Boar""
    },
    {
      ""id"": ""open"",
      ""title"": ""Open"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""shown offer""
      },
      ""requires"": {
        ""skill"": {
          ""Swords"": 10
        },
        ""player_key"": [
          ""pk""
        ],
        ""has_item"": {
          ""Coins"": 5
        }
      },
      ""kill"": ""Boar""
    }
  ]
}");
            ClientCatalog mc = ClientCatalog.Parse(ClientCatalog.Build(mixed.Catalog));
            T.Check(mc.Find("off") == null, "a quest that is switched off is not sent");
            T.Check(mc.Find("secret") != null && mc.Find("secret").Secret && mc.Find("secret").Offer == "" && mc.Find("secret").Progress == "", "a secret quest is sent without its texts");
            T.Check(mc.Find("open").Offer == "shown offer", "an ordinary quest keeps them");
            T.Check(mc.FactSkills.Contains("Swords") && mc.FactKeys.Contains("pk") && mc.FactItems.Contains("Coins"), "the client facts the catalog refers to are listed");

            // reading never throws
            T.Eq(ClientCatalog.Parse("not json").Quests.Count, 0, "unreadable text is an empty catalog");
            T.Eq(ClientCatalog.Parse("").Quests.Count, 0, "so is nothing");
            T.Eq(ClientCatalog.Parse("{ \"v\": 99, \"quests\": [ { \"id\": \"x\" } ] }").Quests.Count, 0, "so is a catalog of another version");
            T.Eq(ClientCatalog.Parse("{ \"v\": 1, \"quests\": [ 5 ] }").Quests.Count, 0, "so is a malformed one");
        }

        private static string Pretty(string json) => JToken.Parse(json).ToString(Newtonsoft.Json.Formatting.Indented);

        [Case]
        private static void JournalSnapshot()
        {
            T.Section("the journal's JSON, pinned");
            ClientCatalog cat = ShippedClient(out World w);
            CharacterRecord p = w.Player();
            w.Engine.Accept(p, "meadowstead_herald_news", Fixtures.Herald, w.Facts);
            w.Engine.Accept(p, "meadowstead_tanner_hides", Fixtures.Tanner, w.Facts);
            w.Engine.Talk(p, Fixtures.Huntmaster, w.Facts);
            w.Engine.AdminComplete(p, "meadowstead_huntmaster_boars", w.Facts);
            JournalState journal = w.Engine.BuildJournal(p, id => id == "meadowstead.herald" ? "Sigrid the Herald" : id == "meadowstead.tanner" ? "Tove the Tanner" : id);

            string json = JournalJson.Build(cat, journal, PlainLabeler.Instance, prefab => prefab == "DeerHide" ? 3 : 0, 0);
            JObject root = JObject.Parse(json);
            T.Eq((int)root["v"], 1, "version 1");
            T.Eq((int)root["maxActive"], 10, "maxActive");
            T.Eq((string)root["tracked"], "meadowstead_herald_news", "tracked");
            JArray active = (JArray)root["active"];
            T.Eq(active.Count, 2, "two active quests");

            JObject news = (JObject)active.First(a => (string)a["id"] == "meadowstead_herald_news");
            T.Eq((string)news["title"], "News for the Huntmaster", "title");
            T.Eq((string)news["state"], "ready", "state: ready after the talk");
            T.Eq((string)news["giver"]["npc"], "meadowstead.herald", "giver npc");
            T.Eq((string)news["giver"]["name"], "Sigrid the Herald", "giver name");
            T.Eq((string)news["giver"]["town"], "meadowstead", "giver town");
            T.Check(news["turnIn"]["npc"].Type == JTokenType.Null, "the turn-in NPC is null: any NPC of that giver takes it");
            T.Eq((string)news["turnIn"]["name"], "The Huntmaster", "turn-in name");
            T.Check(news["turnIn"]["hint"].Type == JTokenType.Null, "no hint");
            T.Eq((string)news["text"], "The Huntmaster keeps to the hunting lodge at the edge of the meadow. Go and tell him the Herald sent you.", "the progress text");   // starter rewrite 2026-12-13
            JObject o0 = (JObject)news["objectives"][0];
            T.Check((string)o0["id"] == "meet" && (string)o0["kind"] == "talk" && (string)o0["label"] == "The Huntmaster" && (int)o0["have"] == 1 && (int)o0["need"] == 1 && (bool)o0["done"], "a talk objective: done");
            T.Check(news["timeLeftS"].Type == JTokenType.Null, "timeLeftS is null with no limit");
            JObject r0 = (JObject)news["rewards"][0];
            T.Check((string)r0["kind"] == "item" && (string)r0["prefab"] == "Coins" && (string)r0["label"] == "Coins" && (int)r0["count"] == 10, "a reward: item, prefab, label, count");

            JObject hides = (JObject)active.First(a => (string)a["id"] == "meadowstead_tanner_hides");
            JObject h0 = (JObject)hides["objectives"][0];
            T.Check((string)h0["kind"] == "collect" && (string)h0["label"] == "DeerHide" && (int)h0["have"] == 3 && (int)h0["need"] == 5 && !(bool)h0["done"], "a collect objective: have is what the player carries (3 of 5), not done");
            string full = JournalJson.Build(cat, journal, PlainLabeler.Instance, prefab => 99, 0);
            T.Check((bool)JObject.Parse(full)["active"].First(a => (string)a["id"] == "meadowstead_tanner_hides")["objectives"][0]["done"] && (int)JObject.Parse(full)["active"].First(a => (string)a["id"] == "meadowstead_tanner_hides")["objectives"][0]["have"] == 5, "with enough in the pack it is done, and have never passes need");

            JArray done = (JArray)root["done"];
            T.Check(done.Count == 1 && (string)done[0]["id"] == "meadowstead_huntmaster_boars" && (string)done[0]["title"] == "Boars in the Barley" && (int)done[0]["times"] == 1, "the done list: id, title, times");

            // the exact text, so a reader can rely on it
            const string expected = "{\"v\":1,\"maxActive\":10,\"tracked\":\"meadowstead_herald_news\",\"active\":["
                + "{\"id\":\"meadowstead_herald_news\",\"title\":\"News for the Huntmaster\",\"state\":\"ready\","
                + "\"giver\":{\"npc\":\"meadowstead.herald\",\"name\":\"Sigrid the Herald\",\"town\":\"meadowstead\"},"
                + "\"turnIn\":{\"npc\":null,\"name\":\"The Huntmaster\",\"hint\":null},"
                + "\"text\":\"The Huntmaster keeps to the hunting lodge at the edge of the meadow. Go and tell him the Herald sent you.\","   // starter rewrite 2026-12-13
                + "\"objectives\":[{\"id\":\"meet\",\"kind\":\"talk\",\"label\":\"The Huntmaster\",\"have\":1,\"need\":1,\"done\":true}],"
                + "\"timeLeftS\":null,\"rewards\":[{\"kind\":\"item\",\"prefab\":\"Coins\",\"label\":\"Coins\",\"count\":10}]},"
                + "{\"id\":\"meadowstead_tanner_hides\",\"title\":\"Hides for the Drying Racks\",\"state\":\"ready\","
                + "\"giver\":{\"npc\":\"meadowstead.tanner\",\"name\":\"Tove the Tanner\",\"town\":\"meadowstead\"},"
                + "\"turnIn\":{\"npc\":null,\"name\":\"The Tanner\",\"hint\":null},"
                + "\"text\":\"Five hides, no fewer. You will find the deer grazing out on the open meadow.\","   // starter rewrite 2026-12-13
                + "\"objectives\":[{\"id\":\"hides\",\"kind\":\"collect\",\"label\":\"DeerHide\",\"have\":3,\"need\":5,\"done\":false,\"item\":\"DeerHide\",\"quality\":1}],"
                + "\"timeLeftS\":null,\"rewards\":[{\"kind\":\"item\",\"prefab\":\"Coins\",\"label\":\"Coins\",\"count\":40}]}],"
                + "\"done\":[{\"id\":\"meadowstead_huntmaster_boars\",\"title\":\"Boars in the Barley\",\"times\":1}]}";
            T.Check(json == expected, "the journal's exact text" + (json == expected ? "" : "\n--- got ---\n" + json));

            // a time limit counts down from when the journal arrived
            var timed = new JournalState { MaxActive = 10 };
            timed.Active.Add(new JournalQuest { Id = "meadowstead_herald_news", Title = "T", State = JournalStates.Active, TimeLeftSeconds = 600 });
            T.Eq((int)JObject.Parse(JournalJson.Build(cat, timed, PlainLabeler.Instance, null, 0))["active"][0]["timeLeftS"], 600, "timeLeftS as received");
            T.Eq((int)JObject.Parse(JournalJson.Build(cat, timed, PlainLabeler.Instance, null, 100))["active"][0]["timeLeftS"], 500, "100 s later");
            T.Eq((int)JObject.Parse(JournalJson.Build(cat, timed, PlainLabeler.Instance, null, 9999))["active"][0]["timeLeftS"], 0, "never below 0");

            // a retired quest keeps its title and has nothing else to show; a quest the client has no view of yet shows its counters
            var odd = new JournalState { MaxActive = 10 };
            var retired = new JournalQuest { Id = "gone", Title = "Old Quest", State = JournalStates.Retired };
            retired.Objectives.Add(new KeyValuePair<string, int>("o1", 2));
            odd.Active.Add(retired);
            var unseen = new JournalQuest { Id = "new_quest", Title = "New Quest", State = JournalStates.Active };
            unseen.Objectives.Add(new KeyValuePair<string, int>("o1", 1));
            odd.Active.Add(unseen);
            JArray oddActive = (JArray)JObject.Parse(JournalJson.Build(cat, odd, PlainLabeler.Instance, null, 0))["active"];
            T.Check((string)oddActive[0]["state"] == "retired" && (string)oddActive[0]["title"] == "Old Quest" && (string)oddActive[0]["text"] == "qst_eng_retired", "a retired quest says so");   // 9L 2026-12-13: token, was 'no longer available'
            T.Check((string)oddActive[1]["state"] == "active" && (string)oddActive[1]["title"] == "New Quest" && (int)oddActive[1]["objectives"][0]["have"] == 1, "a quest not in the client's catalog yet is still listed with its counters");
            T.Eq(JObject.Parse(JournalJson.Build(cat, new JournalState(), PlainLabeler.Instance, null, 0))["tracked"].Type, JTokenType.Null, "nothing tracked is null");
        }

        [Case]
        private static void DialogSnapshot()
        {
            T.Section("a giver's dialog JSON, pinned");
            ClientCatalog cat = ShippedClient(out World w);
            CharacterRecord p = w.Player();
            DialogState offer = w.Engine.BuildDialog(p, Fixtures.Herald, w.Facts);
            string json = DialogJson.Build(cat, offer, PlainLabeler.Instance, id => 0, "Seasoned Hunter", null);
            const string expected = "{\"v\":1,\"npc\":{\"id\":\"meadowstead.herald\",\"name\":\"Sigrid the Herald\",\"role\":\"Herald\",\"town\":\"meadowstead\"},"
                + "\"playerTitle\":\"Seasoned Hunter\",\"nothingText\":null,\"entries\":[{\"quest\":\"meadowstead_herald_news\",\"state\":\"offer\","
                + "\"title\":\"News for the Huntmaster\",\"text\":\"Welcome to Meadowstead, traveller. The Huntmaster is short of hands this season, and my legs are too old to carry word to the lodge. "   // starter rewrite 2026-12-13
                + "Would you go and tell him the Herald sent you?\",\"refuse\":\"No trouble. I will find another pair of boots for it.\","   // starter rewrite 2026-12-13
                + "\"objectives\":[{\"id\":\"meet\",\"kind\":\"talk\",\"label\":\"The Huntmaster\",\"have\":0,\"need\":1,\"done\":false}],"
                + "\"rewards\":[{\"kind\":\"item\",\"prefab\":\"Coins\",\"label\":\"Coins\",\"count\":10}],\"choice\":false}]}";
            T.Check(json == expected, "an offer's exact text" + (json == expected ? "" : "\n--- got ---\n" + json));

            JObject nothing = JObject.Parse(DialogJson.Build(cat, w.Engine.BuildDialog(p, Fixtures.Huntmaster, w.Facts), PlainLabeler.Instance, null, null, null));
            T.Check(nothing["playerTitle"].Type == JTokenType.Null, "no title: null");
            T.Eq((string)nothing["nothingText"], w.Options.NothingText, "nothing to offer: the giver says so");
            T.Eq(((JArray)nothing["entries"]).Count, 0, "and has no entries");

            // report, locked, cooldown
            var w2 = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""rep"",
      ""title"": ""Report"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""o"",
        ""progress"": ""p"",
        ""complete"": ""Well done""
      },
      ""rewards"": [
        {
          ""choose_one"": [
            {
              ""item"": ""Wood""
            },
            {
              ""item"": ""Coins""
            }
          ]
        }
      ],
      ""talk"": {
        ""npc"": ""g.npc""
      }
    },
    {
      ""id"": ""lock"",
      ""title"": ""Locked"",
      ""giver"": ""g"",
      ""visibility"": ""locked"",
      ""requires"": {
        ""flag"": [
          ""vip""
        ]
      },
      ""text"": {
        ""offer"": ""o""
      },
      ""kill"": ""Boar""
    },
    {
      ""id"": ""cool"",
      ""title"": ""Cool"",
      ""giver"": ""g"",
      ""repeat"": {
        ""after"": ""1h""
      },
      ""text"": {
        ""offer"": ""o""
      },
      ""kill"": ""Boar""
    }
  ]
}");
            ClientCatalog cat2 = ClientCatalog.Parse(ClientCatalog.Build(w2.Catalog));
            CharacterRecord q = w2.Player();
            var g = new NpcInfo { Id = "g.npc", Name = "Gee" };
            w2.Engine.Accept(q, "rep", g, w2.Facts);
            w2.Engine.Talk(q, g, w2.Facts);
            w2.Engine.AdminComplete(q, "cool", w2.Facts);
            JArray entries = (JArray)JObject.Parse(DialogJson.Build(cat2, w2.Engine.BuildDialog(q, g, w2.Facts), PlainLabeler.Instance, null, null, null))["entries"];
            JObject rep = (JObject)entries.First(e => (string)e["quest"] == "rep");
            T.Check((string)rep["state"] == "report" && (string)rep["text"] == "Well done" && (bool)rep["choice"] && (int)rep["choices"] == 2, "a report entry: the completion text, and a reward choice");
            T.Check(((JArray)rep["rewards"])[0]["kind"].ToString() == "choose" && ((JArray)rep["rewards"])[0]["options"].Count() == 2, "the choice lists its options");
            JObject lk = (JObject)entries.First(e => (string)e["quest"] == "lock");
            T.Check((string)lk["state"] == "locked" && ((string)lk["reason"]).Contains("vip") && lk["text"] == null, "a locked entry: the reason and no text");
            JObject cd = (JObject)entries.First(e => (string)e["quest"] == "cool");
            T.Check((string)cd["state"] == "cooldown" && (int)cd["timeLeftS"] == 3600, "a cooldown entry: the time left");
        }

        // A label is the player's own language: the same journal read by two clients in two languages differs only in its labels.
        private sealed class Shouting : ILabeler
        {
            public string Creature(string prefab) => prefab.ToUpperInvariant();
            public string Item(string prefab) => "item:" + prefab;
            public string Pickable(string prefab) => prefab;
            public string Piece(string prefab) => prefab;
            public string Skill(string name) => "skill:" + name;
            public string Place(string name) => name;
        }

        [Case]
        private static void Languages()
        {
            T.Section("labels come from the client");
            ClientCatalog cat = ShippedClient(out World w);
            CharacterRecord p = w.Player();
            w.Engine.AdminGive(p, "meadowstead_huntmaster_boars", w.Facts);
            JournalState journal = w.Engine.BuildJournal(p, null);
            JObject plain = JObject.Parse(JournalJson.Build(cat, journal, PlainLabeler.Instance, null, 0));
            JObject loud = JObject.Parse(JournalJson.Build(cat, journal, new Shouting(), null, 0));
            T.Eq((string)plain["active"][0]["objectives"][0]["label"], "Boar", "plain: Boar");
            T.Eq((string)loud["active"][0]["objectives"][0]["label"], "BOAR", "another client's own word for it");
            T.Eq((string)loud["active"][0]["rewards"][0]["label"], "item:Coins", "reward labels too");
            T.Eq((string)loud["active"][0]["rewards"][1]["label"], "skill:Swords", "skill rewards");
            plain["active"][0]["objectives"][0]["label"] = "x";
            loud["active"][0]["objectives"][0]["label"] = "x";
            plain["active"][0]["rewards"][0]["label"] = "x";
            loud["active"][0]["rewards"][0]["label"] = "x";
            plain["active"][0]["rewards"][1]["label"] = "x";
            loud["active"][0]["rewards"][1]["label"] = "x";
            T.Check(JToken.DeepEquals(plain, loud), "nothing but the labels differs");

            LoadResult authored = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""x""
    }
  },
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""A"",
      ""giver"": ""g"",
      ""objectives"": [
        {
          ""kill"": {
            ""creature"": ""Boar"",
            ""count"": 2
          },
          ""label"": ""Two fine boars""
        }
      ]
    }
  ]
}");
            ClientCatalog ac = ClientCatalog.Parse(ClientCatalog.Build(authored.Catalog));
            T.Eq(ApiJson.Label(ac.Find("a").Objectives[0], new Shouting()), "Two fine boars", "an author's own label wins over the client's");
        }

        [Case]
        private static void Notices()
        {
            T.Section("what a notice says");
            ClientCatalog cat = ShippedClient(out _);
            string Say(string kind, string quest = "meadowstead_huntmaster_boars", string objective = "", int have = 0, int need = 0, string text = "")
                => NoticeText.Format(new Notice { Kind = kind, QuestId = quest, ObjectiveId = objective, Have = have, Need = need, Text = text }, cat, PlainLabeler.Instance);

            T.Eq(Say(NoticeKind.Accepted), "Quest accepted: Boars in the Barley", "accepted");
            T.Eq(Say(NoticeKind.Progress, objective: "boars", have: 3, need: 5), "Boar: 3/5", "progress: the objective's label and the count");
            T.Eq(Say(NoticeKind.Ready), "Boars in the Barley: ready to hand in to The Huntmaster", "ready: and to whom");
            T.Eq(Say(NoticeKind.Completed), "Quest complete: Boars in the Barley", "completed");
            T.Eq(Say(NoticeKind.Failed), "Quest failed: Boars in the Barley", "failed");
            T.Eq(Say(NoticeKind.Abandoned), "Quest abandoned: Boars in the Barley", "abandoned");
            T.Eq(Say(NoticeKind.Info, quest: "", text: "The quest changed."), "The quest changed.", "info is its own text");
            T.Eq(Say(NoticeKind.Admin, quest: "", text: "reloaded"), "reloaded", "an admin notice too");
            T.Eq(Say(NoticeKind.Accepted, quest: "unknown_id"), "Quest accepted: unknown_id", "an id the client does not know is shown as it is");
        }
    }
}
