// Came from VALtimaOnline, tools/VALtima.Quests.Tests/LoaderTests.cs.
// Changed: the quest files are JSON; each method is a [Case] (EngineTests.cs); YamlText is JsonText.
using System;
using System.Collections.Generic;
using System.Linq;
using QuestMod.Quests.Engine;

namespace QuestMod.Offline.Engine
{
    // The JSON loader and the compiler: every field, the defaults, chains, and above all the errors, which must name file, line and column and must
    // never drop a word silently (a misspelt condition that vanishes makes a quest unconditional: KG's trap 9).
    internal static class LoaderTests
    {
        [Case]
        private static void ShippedContent()
        {
            T.Section("the shipped Meadowstead quests");
            LoadResult r = Fixtures.LoadShipped();
            T.Eq(r.Catalog.Quests.Count, 3, "three quests");
            T.Eq(r.Catalog.Givers.Count, 3, "three givers");
            T.Eq(r.Diagnostics.Errors, 0, "no errors");
            T.Check(!r.ParseFailed, "the shipped file parses");
            T.Eq(r.Summary.Enabled, 3, "all three are on");

            QuestDef news = r.Catalog.Find("meadowstead_herald_news");
            QuestDef boars = r.Catalog.Find("meadowstead_huntmaster_boars");
            QuestDef hides = r.Catalog.Find("meadowstead_tanner_hides");
            T.Check(news != null && boars != null && hides != null, "the three ids are there");
            if (news == null || boars == null || hides == null) return;

            T.Eq(news.Objectives.Count, 1, "the talk quest has one objective");
            T.Eq(news.Objectives[0].Kind, ObjectiveKind.Talk, "a talk objective");
            T.Eq(news.Objectives[0].Target.Giver, "meadowstead_huntmaster", "it points at the huntmaster's giver");
            T.Eq(news.NextId, "meadowstead_huntmaster_boars", "it hands over to the boar quest");
            T.Eq(news.Handoff, Handoff.Offer, "the hand-over is an offer");
            T.Eq(string.Join(",", news.EffectiveTurnIn()), "meadowstead_huntmaster", "the Huntmaster takes it in");
            T.Eq(string.Join(",", news.GiverIds), "meadowstead_herald", "the herald gives it");

            T.Eq(boars.Objectives[0].Kind, ObjectiveKind.Kill, "a kill objective");
            T.Eq(boars.Objectives[0].Prefab, "Boar", "boars");
            T.Eq(boars.Objectives[0].Need, 5, "five of them");
            T.Check(!boars.Repeat.Never, "it can be taken again");
            T.Eq(boars.Repeat.AfterSeconds, 1800, "after half an hour of real time");
            T.Eq(boars.Requires.Children.Count, 1, "one requirement");
            T.Eq(boars.Requires.Children[0].Kind, RequirementKind.Completed, "the news first");
            T.Eq(boars.Rewards.Count, 2, "coins and skill xp");
            T.Eq(boars.Rewards[0].Prefab, "Coins", "coins are the Coins item");
            T.Eq(boars.Rewards[0].Count, 50, "fifty coins");
            T.Eq(boars.Rewards[1].Kind, RewardKind.SkillXp, "skill xp");

            T.Eq(hides.Objectives[0].Kind, ObjectiveKind.Collect, "a collect objective");
            T.Eq(hides.Objectives[0].Prefab, "DeerHide", "deer hides");
            T.Eq(hides.Repeat.AfterSeconds, 3600, "after an hour");
            T.Eq(hides.Town, "meadowstead", "the file default town applies");
            T.Eq(hides.Visibility, Visibility.Hidden, "hidden by default");
            T.Check(r.Catalog.FindGiver("meadowstead_tanner").NothingText.Contains("racks"), "the giver's own nothing line");   // starter rewrite 2026-12-13
            T.Eq(r.Catalog.FindGiver("meadowstead_herald").Roles[0].ToString(), "Herald@meadowstead", "a role giver");
        }

        [Case]
        private static void Fields()
        {
            T.Section("every quest field");
            LoadResult r = Fixtures.Load(@"{
  ""givers"": {
    ""g1"": {
      ""npc"": ""some.npc""
    },
    ""g2"": {
      ""role"": ""Healer""
    }
  },
  ""quests"": [
    {
      ""id"": ""full"",
      ""version"": 3,
      ""title"": ""Everything"",
      ""text"": {
        ""offer"": ""o"",
        ""refuse"": ""r"",
        ""progress"": ""p"",
        ""complete"": ""c"",
        ""notice"": ""n""
      },
      ""giver"": [
        ""g1"",
        ""g2""
      ],
      ""turn_in"": ""g2"",
      ""turn_in_hint"": ""Behind the inn"",
      ""auto_complete"": false,
      ""objective_mode"": ""any"",
      ""objectives"": [
        {
          ""id"": ""a"",
          ""kill"": {
            ""creature"": ""Boar"",
            ""count"": 2,
            ""min_stars"": 1,
            ""area"": ""Forest""
          },
          ""label"": ""Two boars""
        },
        {
          ""talk"": {
            ""npc"": ""some.npc""
          }
        }
      ],
      ""requires"": {
        ""completed"": [],
        ""flag"": ""vip""
      },
      ""visibility"": ""locked"",
      ""repeat"": ""never"",
      ""time_limit"": ""1h30m"",
      ""fail_on_death"": true,
      ""rewards"": [
        {
          ""item"": {
            ""prefab"": ""Coins"",
            ""count"": 3,
            ""quality"": 2
          }
        }
      ],
      ""on_accept"": [
        {
          ""message"": ""hello""
        }
      ],
      ""on_complete"": [
        {
          ""set_flag"": ""done""
        }
      ],
      ""on_abandon"": [
        {
          ""clear_flag"": ""done""
        }
      ],
      ""on_fail"": [
        {
          ""notice"": ""failed""
        }
      ],
      ""on_death"": [
        {
          ""notice"": ""died""
        }
      ],
      ""next"": ""second"",
      ""handoff"": ""auto"",
      ""tags"": [
        ""one"",
        ""two""
      ],
      ""town"": ""meadowstead"",
      ""secret"": true,
      ""on_change"": ""restart"",
      ""renamed_from"": [
        ""old_full""
      ],
      ""import"": {
        ""from"": ""kg-10"",
        ""file"": ""Quests/x.cfg"",
        ""line"": 12
      }
    },
    {
      ""id"": ""second"",
      ""title"": ""Second"",
      ""giver"": ""g1"",
      ""talk"": {
        ""giver"": ""g2""
      }
    }
  ]
}");
            QuestDef q = r.Catalog.Find("full");
            T.Check(q != null, "the full quest loads");
            if (q == null)
            {
                foreach (Diagnostic d in r.Diagnostics.Items) Console.WriteLine("    " + d);
                return;
            }
            T.Eq(q.Version, 3, "version");
            T.Eq(q.Text.Offer, "o", "offer text");
            T.Eq(q.Text.Notice, "n", "notice text");
            T.Eq(q.GiverIds.Count, 2, "two givers");
            T.Eq(q.TurnInHint, "Behind the inn", "turn-in hint");
            T.Eq(q.Mode, ObjectiveMode.Any, "any mode");
            T.Eq(q.Objectives.Count, 2, "two objectives");
            T.Eq(q.Objectives[0].MinStars, 1, "min stars");
            T.Eq(q.Objectives[0].Area, "Forest", "area");
            T.Eq(q.Objectives[0].Label, "Two boars", "label");
            T.Eq(q.Objectives[1].Id, "o2", "the second objective gets o2");
            T.Eq(q.Visibility, Visibility.Locked, "locked");
            T.Check(q.Repeat.Never, "never repeats");
            T.Eq(q.TimeLimitSeconds, 5400, "1h30m");
            T.Check(q.FailOnDeath, "fail on death");
            T.Eq(q.Rewards[0].Quality, 2, "item quality");
            T.Eq(q.OnAccept.Count + q.OnComplete.Count + q.OnAbandon.Count + q.OnFail.Count + q.OnDeath.Count, 5, "five action lists");
            T.Eq(q.Handoff, Handoff.Auto, "auto hand-off");
            T.Eq(q.Tags.Count, 2, "tags");
            T.Check(q.Secret, "secret");
            T.Eq(q.OnChange, OnChange.Restart, "on_change");
            T.Eq(q.RenamedFrom[0], "old_full", "renamed_from");
            T.Eq(q.Import["file"], "Quests/x.cfg", "import keeps its fields");
            T.Eq(q.Import["line"], "12", "import line");

            QuestDef second = r.Catalog.Find("second");
            T.Eq(second.Objectives.Count, 1, "an objective written straight into the quest");
            T.Eq(second.Objectives[0].Kind, ObjectiveKind.Talk, "inline talk");
            T.Eq(second.Objectives[0].Id, "o1", "inline objective id");

            LoadResult s = Fixtures.Load(@"{
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""A"",
      ""text"": ""Just the offer"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    }
  ]
}");
            T.Eq(s.Catalog.Find("a").Text.Offer, "Just the offer", "text as a bare string is the offer");
            T.Eq(s.Catalog.Find("a").Objectives[0].Prefab, "Boar", "kill: Boar is one boar");
            T.Eq(s.Catalog.Find("a").Objectives[0].Need, 1, "count defaults to 1");
        }

        [Case]
        private static void Defaults()
        {
            T.Section("file defaults");
            LoadResult r = Fixtures.Load(@"{
  ""defaults"": {
    ""town"": ""oakridge"",
    ""visibility"": ""locked"",
    ""repeat"": {
      ""after"": ""10m""
    }
  },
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
      ""kill"": ""Boar""
    },
    {
      ""id"": ""b"",
      ""title"": ""B"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""town"": ""meadowstead"",
      ""visibility"": ""always"",
      ""repeat"": ""never""
    }
  ]
}");
            QuestDef a = r.Catalog.Find("a");
            QuestDef b = r.Catalog.Find("b");
            T.Eq(a.Town, "oakridge", "a default fills an absent field");
            T.Eq(a.Visibility, Visibility.Locked, "a default visibility");
            T.Eq(a.Repeat.AfterSeconds, 600, "a default repeat");
            T.Eq(b.Town, "meadowstead", "the quest's own value wins");
            T.Eq(b.Visibility, Visibility.Always, "own visibility wins");
            T.Check(b.Repeat.Never, "own repeat wins");

            LoadResult bad = Fixtures.Load(@"{
  ""defaults"": {
    ""id"": ""x"",
    ""titel"": ""y""
  },
  ""quests"": []
}");
            T.Check(bad.Diagnostics.Items.Any(d => d.Severity == Severity.Error && d.Message.Contains("'id' cannot be a default")), "a default cannot supply an id");
            T.Check(bad.Diagnostics.Items.Any(d => d.Message.Contains("'titel'")), "an unknown default is named");
        }

        [Case]
        private static void UnknownWords()
        {
            T.Section("unknown words are errors");
            LoadResult r = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""x""
    }
  },
  ""quests"": [
    {
      ""id"": ""typo"",
      ""title"": ""T"",
      ""giverr"": ""g"",
      ""kill"": ""Boar""
    },
    {
      ""id"": ""cond"",
      ""title"": ""C"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""requires"": {
        ""complete"": [
          ""typo""
        ]
      }
    },
    {
      ""id"": ""obj"",
      ""title"": ""O"",
      ""giver"": ""g"",
      ""objectives"": [
        {
          ""kil"": {
            ""creature"": ""Boar""
          }
        }
      ]
    }
  ]
}");
            T.Check(r.Diagnostics.Items.Any(d => d.Severity == Severity.Error && d.QuestId == "typo" && d.Message.Contains("'giverr'") && d.Message.Contains("did you mean 'giver'")), "a misspelt quest field is an error with a suggestion");
            T.Check(r.Diagnostics.Items.Any(d => d.Severity == Severity.Error && d.QuestId == "cond" && d.Message.Contains("'complete'") && d.Message.Contains("did you mean 'completed'")), "a misspelt condition is an error, not an unconditional quest");
            T.Check(r.Diagnostics.Items.Any(d => d.Severity == Severity.Error && d.QuestId == "obj" && d.Message.Contains("an objective needs one of")), "an objective with no known kind is an error");
            T.Check(!r.Catalog.Find("typo").Enabled && !r.Catalog.Find("cond").Enabled, "a quest with such an error is switched off");

            LoadResult none = Fixtures.Load(@"{
  ""quests"": [
    {
      ""id"": ""x"",
      ""title"": ""X"",
      ""giver"": ""g""
    }
  ]
}");
            T.Check(none.Diagnostics.Items.Any(d => d.Message.Contains("no objectives")), "a quest without objectives is an error");
            LoadResult two = Fixtures.Load(@"{
  ""quests"": [
    {
      ""id"": ""x"",
      ""title"": ""X"",
      ""objectives"": [
        {
          ""kill"": ""Boar"",
          ""collect"": ""Wood""
        }
      ]
    }
  ]
}");
            T.Check(two.Diagnostics.Items.Any(d => d.Message.Contains("only one kind")), "an objective takes one kind only");
            LoadResult both = Fixtures.Load(@"{
  ""quests"": [
    {
      ""id"": ""x"",
      ""title"": ""X"",
      ""kill"": ""Boar"",
      ""objectives"": [
        {
          ""collect"": ""Wood""
        }
      ]
    }
  ]
}");
            T.Check(both.Diagnostics.Errors > 0, "'objectives' and an inline objective together is an error");
            LoadResult number = Fixtures.Load(@"{
  ""quests"": [
    {
      ""id"": ""x"",
      ""title"": ""X"",
      ""kill"": {
        ""creature"": ""Boar"",
        ""count"": ""many""
      }
    }
  ]
}");
            T.Check(number.Diagnostics.Items.Any(d => d.Message.Contains("'count' must be a whole number")), "a count must be a number");
            LoadResult zero = Fixtures.Load(@"{
  ""quests"": [
    {
      ""id"": ""x"",
      ""title"": ""X"",
      ""kill"": {
        ""creature"": ""Boar"",
        ""count"": 0
      }
    }
  ]
}");
            T.Check(zero.Diagnostics.Items.Any(d => d.Message.Contains("between 1 and")), "a count of 0 is refused");
        }

        [Case]
        private static void ErrorPositions()
        {
            T.Section("errors name file, line and column");
            string json = "{\n  \"quests\": [\n    { \"id\": \"x\", \"title\": \"X\",\n      \"gvier\": \"g\",\n      \"kill\": \"Boar\" }\n  ]\n}\n";
            LoadResult r = Fixtures.Load(json, null, "meadowstead/x.json");
            Diagnostic d = r.Diagnostics.Items.FirstOrDefault(x => x.Message.Contains("'gvier'"));
            T.Check(d != null, "the typo is reported");
            if (d != null)
            {
                T.Eq(d.File, "meadowstead/x.json", "the file");
                T.Eq(d.Line, 4, "the line");
                T.Eq(d.Column, 7, "the column");
                T.Has(d.ToString(), "meadowstead/x.json(4,7)", "the printed form");
            }

            LoadResult dup = Fixtures.Load("{\n  \"a\": 1,\n  \"a\": 2\n}\n", null, "d.json");
            Diagnostic dd = dup.Diagnostics.Items.FirstOrDefault();
            T.Check(dd != null && dd.Line == 3 && dd.Message.Contains("not valid JSON") && dd.Message.Contains("'a' appears twice"), "a duplicate key is a JSON error at its line: " + dd);

            LoadResult comma = Fixtures.Load("{\n  \"quests\": [\n    { \"id\": \"x\"\n      \"title\": \"bad\" }\n  ]\n}\n", null, "i.json");
            Diagnostic di = comma.Diagnostics.Items.FirstOrDefault();
            T.Check(di != null && di.Line == 4 && di.Message.Contains("','"), "a missing comma names its line and says so: " + di);

            // a value's place is where it starts, whatever it is; a name written with an escape or after a comment too
            const string values = "{\n \"quests\": [ { \"id\": \"x\", \"title\": \"X \\\"q\\\"\", \"giver\": \"g\",\n   \"kill\": { \"creature\": \"Boar\", \"count\":   \"many\" },\n   /* c */ \"time_limit\": 1.5e400, \"secret\": maybe } ] }";
            LoadResult v = Fixtures.Load(values, null, "v.json");
            Diagnostic unread = v.Diagnostics.Items.FirstOrDefault();
            T.Check(unread != null && unread.Line == 4 && unread.Message.Contains("not valid JSON"), "a value that is no value names its line: " + unread);
            LoadResult v2 = Fixtures.Load(values.Replace("1.5e400, \"secret\": maybe", "\"soon\", \"secret\": 7"), null, "v.json");
            Diagnostic count = v2.Diagnostics.Items.FirstOrDefault(x => x.Message.Contains("'count'"));
            T.Check(count != null && count.Line == 3 && count.Column == 45, "a quoted value's column is its opening quote: " + count);
            Diagnostic limit = v2.Diagnostics.Items.FirstOrDefault(x => x.Message.Contains("'time_limit'"));
            T.Check(limit != null && limit.Line == 4 && limit.Column == 26, "a value after a comment: " + limit);
            Diagnostic secret = v2.Diagnostics.Items.FirstOrDefault(x => x.Message.Contains("'secret'"));
            T.Check(secret != null && secret.Line == 4 && secret.Column == 44, "a number's column: " + secret);
        }

        [Case]
        private static void RootForms()
        {
            T.Section("the forms a file's root can take");
            LoadResult list = Fixtures.Load(@"[
  {
    ""id"": ""a"",
    ""title"": ""A"",
    ""giver"": ""g"",
    ""kill"": ""Boar""
  },
  {
    ""id"": ""b"",
    ""title"": ""B"",
    ""giver"": ""g"",
    ""kill"": ""Boar""
  }
]");
            T.Eq(list.Catalog.Quests.Count, 2, "a root list of quests");

            LoadResult chainRoot = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""x""
    }
  },
  ""chain"": ""arc"",
  ""giver"": ""g"",
  ""steps"": [
    {
      ""id"": ""s1"",
      ""title"": ""S1"",
      ""kill"": ""Boar""
    },
    {
      ""id"": ""s2"",
      ""title"": ""S2"",
      ""kill"": ""Boar""
    }
  ]
}");
            T.Eq(chainRoot.Catalog.Quests.Count, 2, "a chain written at the root");
            T.Eq(chainRoot.Diagnostics.Errors, 0, "with no errors: " + string.Join("; ", chainRoot.Diagnostics.Items.Where(x => x.Severity == Severity.Error).Select(x => x.ToString())));

            LoadResult inList = Fixtures.Load(@"{
  ""quests"": [
    {
      ""chain"": ""arc"",
      ""giver"": ""g"",
      ""steps"": [
        {
          ""id"": ""s1"",
          ""title"": ""S1"",
          ""kill"": ""Boar""
        }
      ]
    },
    {
      ""id"": ""plain"",
      ""title"": ""P"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    }
  ]
}");
            T.Eq(inList.Catalog.Quests.Count, 2, "a chain inside quests");

            LoadResult chains = Fixtures.Load(@"{
  ""chains"": [
    {
      ""chain"": ""arc"",
      ""giver"": ""g"",
      ""steps"": [
        {
          ""id"": ""s1"",
          ""title"": ""S1"",
          ""kill"": ""Boar""
        }
      ]
    }
  ]
}");
            T.Eq(chains.Catalog.Quests.Count, 1, "a chains list");

            LoadResult multi = Fixtures.Load("{\"quests\":[{\"id\":\"a\",\"title\":\"A\",\"giver\":\"g\",\"kill\":\"Boar\"}]}\n{\"quests\":[{\"id\":\"b\",\"title\":\"B\",\"giver\":\"g\",\"kill\":\"Boar\"}]}\n");
            T.Check(multi.ParseFailed && multi.Diagnostics.Items.Any(d => d.Line == 2 && d.Message.Contains("more after the end")), "a second value in one file is an error at its line, never silently dropped");

            LoadResult empty = Fixtures.Load("// nothing here\n");
            T.Eq(empty.Catalog.Quests.Count, 0, "an empty file is fine");
            T.Eq(empty.Diagnostics.Errors, 0, "and not an error");
            T.Eq(Fixtures.Load("").Diagnostics.Errors, 0, "nor is a file with nothing at all");

            LoadResult easy = Fixtures.Load("// mine\n{ /* one */ \"quests\": [ { \"id\": \"a\", \"title\": \"A\", \"giver\": \"g\", \"kill\": \"Boar\", }, ], }\n// end\n");
            T.Check(easy.Catalog.Quests.Count == 1 && !easy.ParseFailed, "comments and a comma after the last entry are allowed");

            LoadResult format = Fixtures.Load(@"{
  ""format"": 2,
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""A"",
      ""kill"": ""Boar""
    }
  ]
}");
            T.Check(format.Diagnostics.Items.Any(d => d.Message.Contains("format 2")) && format.Catalog.Quests.Count == 0, "another format is refused with a message");

            LoadResult bom = Fixtures.Load("\uFEFF{\"quests\":[{\"id\":\"a\",\"title\":\"A\",\"giver\":\"g\",\"kill\":\"Boar\"}]}");
            T.Eq(bom.Catalog.Quests.Count, 1, "a byte order mark is ignored");

            LoadResult rootScalar = Fixtures.Load("\"just text\"");
            T.Check(rootScalar.Diagnostics.Errors > 0 && !rootScalar.ParseFailed, "a file that is one text is an error");
            T.Check(Fixtures.Load("just text\n").ParseFailed, "and one that is not JSON at all fails the load");
        }

        [Case]
        private static void Chains()
        {
            T.Section("chains");
            LoadResult r = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""x""
    }
  },
  ""quests"": [
    {
      ""chain"": ""arc"",
      ""giver"": ""g"",
      ""requires"": {
        ""flag"": [
          ""ready""
        ]
      },
      ""steps"": [
        {
          ""id"": ""s1"",
          ""title"": ""S1"",
          ""kill"": ""Boar""
        },
        {
          ""id"": ""s2"",
          ""title"": ""S2"",
          ""kill"": ""Boar"",
          ""requires"": {
            ""flag"": [
              ""extra""
            ]
          }
        },
        {
          ""id"": ""s3"",
          ""title"": ""S3"",
          ""kill"": ""Boar"",
          ""handoff"": ""none""
        }
      ]
    }
  ]
}");
            QuestDef s1 = r.Catalog.Find("s1"), s2 = r.Catalog.Find("s2"), s3 = r.Catalog.Find("s3");
            T.Eq(s1.NextId, "s2", "step 1 hands over to step 2");
            T.Eq(s2.NextId, "s3", "step 2 hands over to step 3");
            T.Eq(s1.Handoff, Handoff.Offer, "the chain's hand-over is an offer");
            T.Eq(s1.GiverIds[0], "g", "the chain's giver is every step's giver");
            T.Eq(s1.ChainId, "arc", "chain id");
            T.Eq(s2.ChainIndex, 1, "chain index");
            T.Check(s1.Requires != null && s1.Requires.Children.Any(c => c.Kind == RequirementKind.Flag), "the chain's requires gates the first step");
            T.Check(s2.Requires.Children.Any(c => c.Kind == RequirementKind.Completed && c.Names[0] == "s1"), "step 2 requires step 1");
            T.Check(s2.Requires.Children.Any(c => c.Kind == RequirementKind.Flag || (c.Kind == RequirementKind.All && c.Children.Any(x => x.Kind == RequirementKind.Flag))), "and keeps its own requirement");
            T.Check(!s2.Requires.Children.Any(c => c.Kind == RequirementKind.Flag && c.Names.Contains("ready")), "the chain's gate is for the first step only");
            T.Eq(s3.Visibility, Visibility.Hidden, "steps stay hidden until their turn");
            T.Eq(r.Diagnostics.Errors, 0, "no errors");
            T.Eq(r.Catalog.Quests.Count, 3, "three steps, three quests");

            LoadResult noSteps = Fixtures.Load(@"{
  ""chain"": ""arc"",
  ""giver"": ""g""
}");
            T.Check(noSteps.Diagnostics.Items.Any(d => d.Message.Contains("'steps'")), "a chain without steps is an error");
            LoadResult noId = Fixtures.Load(@"{
  ""chain"": ""arc"",
  ""steps"": [
    {
      ""title"": ""nameless"",
      ""kill"": ""Boar""
    }
  ]
}");
            T.Check(noId.Diagnostics.Items.Any(d => d.Message.Contains("needs an 'id'")), "a step without an id is an error");
        }

        [Case]
        private static void Repeats()
        {
            T.Section("repeat forms (real time)");
            QuestDef Of(string repeat)
            {
                LoadResult r = Fixtures.Load("{\"quests\":[{\"id\":\"q\",\"title\":\"Q\",\"giver\":\"g\",\"kill\":\"Boar\",\"repeat\":" + repeat + "}]}");
                return r.Catalog.Find("q");
            }
            T.Check(Of("\"never\"").Repeat.Never, "never");
            T.Eq(Of("{ \"after\": \"30m\" }").Repeat.AfterSeconds, 1800, "after 30m");
            T.Eq(Of("{ \"after\": 0 }").Repeat.AfterSeconds, 0, "after 0 is at once");
            T.Eq(Of("{ \"game_days\": 2 }").Repeat.AfterSeconds, 3600, "two KG days are an hour of real time (30 real minutes a day)");
            T.Eq(Of("{ \"game_days\": 0.5 }").Repeat.AfterSeconds, 900, "half a KG day");
            T.Eq(Of("\"5m\"").Repeat.AfterSeconds, 300, "a bare duration");
            T.Check(Of("{ \"after\": \"1h\", \"game_days\": 1 }").Repeat.Never, "both forms at once is an error (and stays one-time)");

            LoadResult bad = Fixtures.Load(@"{
  ""quests"": [
    {
      ""id"": ""q"",
      ""title"": ""Q"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""repeat"": {
        ""aftr"": ""5m""
      }
    }
  ]
}");
            T.Check(bad.Diagnostics.Items.Any(d => d.Message.Contains("'aftr'") && d.Message.Contains("did you mean 'after'")), "a misspelt repeat field is named");
            T.Check(Fixtures.Load(@"{
  ""quests"": [
    {
      ""id"": ""q"",
      ""title"": ""Q"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    }
  ]
}").Catalog.Find("q").Repeat.Never, "no repeat means one-time");
        }

        [Case]
        private static void Durations()
        {
            T.Section("durations");
            void D(string text, int expected)
            {
                bool ok = JsonText.TryDuration(text, out int s);
                T.Check(ok && s == expected, $"duration '{text}' = {expected} s (got {(ok ? s.ToString() : "no")})");
            }
            D("30s", 30);
            D("5m", 300);
            D("2h", 7200);
            D("1d", 86400);
            D("1h30m", 5400);
            D("90", 90);
            D("1.5h", 5400);
            D("1h 30m", 5400);
            T.Check(!JsonText.TryDuration("soon", out _), "'soon' is not a duration");
            T.Check(!JsonText.TryDuration("1h30", out _), "'1h30' is ambiguous and refused");
            T.Check(!JsonText.TryDuration("-5m", out _), "a negative duration is refused");
            T.Check(!JsonText.TryDuration("", out _), "an empty duration is refused");
        }

        [Case]
        private static void Givers()
        {
            T.Section("givers");
            LoadResult r = Fixtures.Load(@"{
  ""givers"": {
    ""by_npc"": {
      ""npc"": ""a.b""
    },
    ""by_npcs"": {
      ""npcs"": [
        ""a.c"",
        ""a.d""
      ]
    },
    ""by_role"": {
      ""role"": ""Healer@meadowstead""
    },
    ""any_town"": {
      ""role"": ""Healer""
    },
    ""both"": {
      ""npc"": ""a.e"",
      ""role"": ""Smith@oakridge""
    },
    ""todo"": {
      ""name"": ""Someone"",
      ""offers"": [
        ""q1""
      ],
      ""npc"": ""TODO""
    },
    ""random"": {
      ""role"": ""Herald"",
      ""offer"": ""random"",
      ""nothing_text"": ""Nope""
    },
    ""empty"": null
  },
  ""quests"": [
    {
      ""id"": ""q1"",
      ""title"": ""Q1"",
      ""kill"": ""Boar""
    },
    {
      ""id"": ""q2"",
      ""title"": ""Q2"",
      ""giver"": ""by_npc"",
      ""kill"": ""Boar""
    }
  ]
}");
            T.Eq(r.Catalog.FindGiver("by_npcs").Npcs.Count, 2, "a list of npcs");
            T.Eq(r.Catalog.FindGiver("by_role").Roles[0].Town, "meadowstead", "role at a town");
            T.Check(r.Catalog.FindGiver("any_town").Roles[0].Town == null, "a role with no town is every town");
            T.Check(r.Catalog.FindGiver("both").Npcs.Count == 1 && r.Catalog.FindGiver("both").Roles.Count == 1, "npc and role together");
            T.Check(r.Catalog.FindGiver("todo").Unbound, "npc: TODO is an unbound giver");
            T.Check(r.Diagnostics.Items.Any(d => d.Severity == Severity.Warning && d.Message.Contains("'todo'") && d.Message.Contains("TODO")), "an unbound giver is a warning");
            T.Eq(r.Catalog.FindGiver("random").Offer, OfferMode.Random, "offer: random");
            T.Check(r.Catalog.FindGiver("empty").Unbound, "a giver with nothing is unbound");
            T.Check(r.Catalog.Find("q1").GiverIds.Contains("todo"), "a giver's offers: list gives the quest that giver");

            var healer = new NpcInfo { Id = "x", Role = "healer", Town = "MEADOWSTEAD" };
            T.Check(r.Catalog.FindGiver("by_role").Matches(healer), "a role matches regardless of case");
            T.Check(!r.Catalog.FindGiver("by_role").Matches(new NpcInfo { Id = "y", Role = "Healer", Town = "oakridge" }), "the town must match");
            T.Check(r.Catalog.FindGiver("any_town").Matches(new NpcInfo { Id = "y", Role = "Healer", Town = "oakridge" }), "no town means any");
            T.Check(!r.Catalog.FindGiver("todo").Matches(healer), "an unbound giver matches nobody");
            T.Check(r.Catalog.FindGiver("by_npc").Matches(new NpcInfo { Id = "A.B" }), "an npc id matches regardless of case");

            LoadResult badRole = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""role"": ""@x""
    }
  }
}");
            T.Check(badRole.Diagnostics.Errors > 0, "a role with no name is an error");
            LoadResult offersMissing = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""a"",
      ""offers"": [
        ""nothere""
      ]
    }
  }
}");
            T.Check(offersMissing.Diagnostics.Items.Any(d => d.Severity == Severity.Error && d.Message.Contains("'nothere'")), "offers: naming a quest that does not exist is an error");
        }

        [Case]
        private static void Ids()
        {
            T.Section("ids");
            LoadResult upper = Fixtures.Load(@"{
  ""quests"": [
    {
      ""id"": ""Bad_Id"",
      ""title"": ""B"",
      ""kill"": ""Boar""
    }
  ]
}");
            T.Check(upper.Diagnostics.Items.Any(d => d.Message.Contains("is not allowed")), "an upper case id is refused");
            T.Eq(upper.Catalog.Quests.Count, 0, "and the quest is not loaded");
            LoadResult noId = Fixtures.Load(@"{
  ""quests"": [
    {
      ""title"": ""B"",
      ""kill"": ""Boar""
    }
  ]
}");
            T.Check(noId.Diagnostics.Items.Any(d => d.Message.Contains("needs an 'id'")), "a quest without an id is refused");
            LoadResult dup = Fixtures.Load(@"{
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""A"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    },
    {
      ""id"": ""a"",
      ""title"": ""A2"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    }
  ]
}");
            T.Check(dup.Diagnostics.Items.Any(d => d.Severity == Severity.Error && d.Message.Contains("already defined")), "a duplicate id in one layer is an error");
            T.Eq(dup.Catalog.Find("a").Title, "A", "the first one stays");
            LoadResult longId = Fixtures.Load("{\"quests\":[{\"id\":\"" + new string('a', 81) + "\",\"title\":\"L\",\"kill\":\"Boar\"}]}");
            T.Check(longId.Diagnostics.Errors > 0, "an id over 80 characters is refused");
            T.Check(JsonText.IsValidId("meadowstead.huntmaster-1_a"), "dots, dashes and underscores are fine");
            T.Check(!JsonText.IsValidId("has space") && !JsonText.IsValidId(""), "spaces and nothing are not");
        }

        [Case]
        private static void Rewards()
        {
            T.Section("reward forms");
            LoadResult r = Fixtures.Load(@"{
  ""quests"": [
    {
      ""id"": ""q"",
      ""title"": ""Q"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""rewards"": [
        {
          ""coins"": 25
        },
        {
          ""item"": ""DeerHide""
        },
        {
          ""item"": {
            ""prefab"": ""Wood"",
            ""count"": 20
          }
        },
        {
          ""skill_xp"": {
            ""skill"": ""Swords"",
            ""amount"": 2.5
          }
        },
        {
          ""flag"": ""brave""
        },
        {
          ""player_key"": ""defeated_x""
        },
        {
          ""chance"": 25,
          ""item"": ""LeatherScraps""
        },
        {
          ""random_one"": [
            {
              ""item"": ""Wood"",
              ""weight"": 3
            },
            {
              ""coins"": 5,
              ""weight"": 1
            }
          ]
        },
        {
          ""choose_one"": [
            {
              ""item"": ""Coins""
            },
            {
              ""item"": ""Wood""
            }
          ]
        }
      ]
    }
  ]
}");
            QuestDef q = r.Catalog.Find("q");
            T.Eq(q.Rewards.Count, 9, "nine rewards");
            T.Eq(q.Rewards[0].Count, 25, "coins");
            T.Eq(q.Rewards[1].Prefab, "DeerHide", "a bare item");
            T.Eq(q.Rewards[2].Count, 20, "an item count");
            T.Eq(q.Rewards[3].Amount, 2.5, "skill xp amount");
            T.Eq(q.Rewards[4].Kind, RewardKind.Flag, "a flag");
            T.Eq(q.Rewards[5].Kind, RewardKind.PlayerKey, "a player key");
            T.Eq(q.Rewards[6].Chance, 25.0, "a chance");
            T.Eq(q.Rewards[7].Options.Count, 2, "random_one options");
            T.Eq(q.Rewards[7].Options[0].Weight, 3.0, "a weight");
            T.Eq(q.Rewards[8].Kind, RewardKind.ChooseOne, "choose_one");
            T.Eq(RewardResolver.ChoiceCount(q), 2, "two choices");

            LoadResult bad = Fixtures.Load(@"{
  ""quests"": [
    {
      ""id"": ""q"",
      ""title"": ""Q"",
      ""kill"": ""Boar"",
      ""rewards"": [
        {
          ""coinz"": 5
        },
        {
          ""coins"": ""lots""
        },
        {
          ""coins"": 5,
          ""item"": ""Wood""
        }
      ]
    }
  ]
}");
            T.Check(bad.Diagnostics.Items.Count(d => d.Severity == Severity.Error) >= 3, "bad rewards are errors, not skipped");
        }

        [Case]
        private static void Actions()
        {
            T.Section("action forms");
            LoadResult r = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""x""
    }
  },
  ""quests"": [
    {
      ""id"": ""q"",
      ""title"": ""Q"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""on_complete"": [
        {
          ""message"": ""Well done""
        },
        {
          ""notice"": ""Noted""
        },
        {
          ""give_quest"": ""other""
        },
        {
          ""give_quest"": {
            ""id"": ""other"",
            ""force"": true
          }
        },
        {
          ""set_flag"": ""a""
        },
        {
          ""clear_flag"": ""b""
        },
        {
          ""add_player_key"": ""k1""
        },
        {
          ""player_key_remove"": ""k2""
        },
        {
          ""give_item"": {
            ""prefab"": ""Wood"",
            ""count"": 4
          }
        },
        {
          ""complete_quest"": ""other""
        },
        {
          ""abandon_quest"": ""other""
        },
        {
          ""add_pin"": {
            ""place"": ""Gate"",
            ""name"": ""The Gate""
          }
        },
        {
          ""ping"": ""Gate""
        },
        {
          ""spawn"": {
            ""creature"": ""Boar"",
            ""stars"": 2,
            ""near"": ""player""
          }
        },
        {
          ""teleport"": {
            ""at"": [
              10,
              20
            ]
          }
        }
      ]
    },
    {
      ""id"": ""other"",
      ""title"": ""O"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    }
  ]
}");
            QuestDef q = r.Catalog.Find("q");
            T.Eq(q.OnComplete.Count, 15, "fifteen actions");
            T.Eq(q.OnComplete[3].Force, true, "force");
            T.Eq(q.OnComplete[6].Kind, ActionKind.PlayerKeyAdd, "add_player_key is the Oathbound name for player_key_add");
            T.Check(!q.OnComplete[11].IsActive && !q.OnComplete[14].IsActive, "pins and teleports are not run in this build");
            T.Check(r.Diagnostics.Items.Any(d => d.Severity == Severity.Warning && d.Message.Contains("'add_pin'")), "an action that is not run yet is a warning, not an error");
            T.Check(q.Enabled, "and the quest stays on" + (q.Enabled ? "" : ": " + string.Join("; ", r.Diagnostics.Items.Where(d => d.Severity == Severity.Error).Select(d => d.ToString()))));

            LoadResult bad = Fixtures.Load(@"{
  ""quests"": [
    {
      ""id"": ""q"",
      ""title"": ""Q"",
      ""kill"": ""Boar"",
      ""on_accept"": [
        {
          ""mesage"": ""hi""
        },
        {
          ""set_flag"": """"
        }
      ]
    }
  ]
}");
            T.Check(bad.Diagnostics.Errors >= 2, "a misspelt or empty action is an error");
        }

        [Case]
        private static void Requirements()
        {
            T.Section("requirement forms");
            LoadResult r = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""x""
    }
  },
  ""quests"": [
    {
      ""id"": ""q"",
      ""title"": ""Q"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""requires"": {
        ""completed"": ""a"",
        ""not_completed"": [
          ""b"",
          ""c""
        ],
        ""active"": ""d"",
        ""on_cooldown"": ""e"",
        ""flag"": ""f"",
        ""no_flag"": ""g"",
        ""world_key"": ""wk"",
        ""player_key"": ""pk"",
        ""skill"": {
          ""Swords"": 30,
          ""Bows"": 10
        },
        ""skill_below"": {
          ""Mining"": 50
        },
        ""has_item"": {
          ""Coins"": 100
        },
        ""title"": {
          ""skill"": ""Blacksmithing"",
          ""tier"": ""Bondi""
        },
        ""season"": ""Winter"",
        ""any"": [
          {
            ""flag"": ""x""
          },
          {
            ""completed"": [
              ""y""
            ]
          }
        ],
        ""all"": [
          {
            ""flag"": ""z""
          }
        ]
      }
    }
  ]
}");
            RequirementDef req = r.Catalog.Find("q").Requires;
            T.Check(req != null && req.Kind == RequirementKind.All, "requires is an All node");
            int Count(RequirementKind k) => req.Children.Count(c => c.Kind == k);
            T.Eq(Count(RequirementKind.Completed), 1, "completed");
            T.Eq(req.Children.First(c => c.Kind == RequirementKind.NotCompleted).Names.Count, 2, "a list");
            T.Eq(req.Children.First(c => c.Kind == RequirementKind.Skill).Levels.Count, 2, "skill levels");
            T.Eq(req.Children.First(c => c.Kind == RequirementKind.Title).Levels[0].Value, 60, "Bondi is level 60");   // tier rename 2026-12-13: was Journeyman
            T.Eq(req.Children.First(c => c.Kind == RequirementKind.Season).Text, "winter", "season in lower case");
            T.Eq(req.Children.First(c => c.Kind == RequirementKind.Any).Children.Count, 2, "any has two entries");
            T.Check(Count(RequirementKind.All) == 1, "an explicit all list");
            T.Check(!r.Diagnostics.Items.Any(d => d.Severity == Severity.Error && d.QuestId == "q" && !d.Message.Contains("does not exist")), "no reader errors: " + string.Join("; ", r.Diagnostics.Items.Where(d => d.Severity == Severity.Error && d.QuestId == "q" && !d.Message.Contains("does not exist")).Select(d => d.ToString())));

            LoadResult tier = Fixtures.Load(@"{
  ""quests"": [
    {
      ""id"": ""q"",
      ""title"": ""Q"",
      ""kill"": ""Boar"",
      ""requires"": {
        ""title"": {
          ""skill"": ""Mining"",
          ""tier"": ""Wizard""
        }
      }
    }
  ]
}");
            T.Check(tier.Diagnostics.Items.Any(d => d.Message.Contains("'tier'")), "an unknown tier word is named");
            T.Check(TierWordIs("Hus Carl", 80) && TierWordIs("huscarl", 80) && TierWordIs("Thrall", 30), "tier words, spaced or not");   // tier rename 2026-12-13: was Grand Master/Neophyte
        }

        private static bool TierWordIs(string word, int expected) => QuestParser.TryTierLevel(word, out int level) && level == expected;

        [Case]
        private static void SyntaxErrors()
        {
            T.Section("a file that is not JSON");
            var sources = new List<QuestSource>
            {
                new QuestSource("good.json", @"{
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""A"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    }
  ]
}"),
                new QuestSource("bad.json", "{\n  \"quests\": [\n    { \"id\": [ \"unclosed\"\n")
            };
            LoadResult r = QuestLoader.Load(sources, Fixtures.Index());
            T.Check(r.ParseFailed, "a file that is not JSON fails the load (the caller keeps the old catalog)");
            T.Check(r.Diagnostics.Items.Any(d => d.File == "bad.json" && d.Line > 0), "and names the file and a line");
            T.Eq(r.Catalog.Quests.Count, 1, "the other file still compiles on its own");
            LoadResult ok = QuestLoader.Load(new[] { sources[0] }, Fixtures.Index());
            T.Check(!ok.ParseFailed, "a load with only good files does not fail");
        }

        [Case]
        private static void Layers()
        {
            T.Section("layers: the server's files over the shipped ones");
            var sources = new List<QuestSource>
            {
                new QuestSource("shipped/a.json", @"{
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""Shipped"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    }
  ]
}", 0),
                new QuestSource("config/a.json", @"{
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""Mine"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    }
  ]
}", 1),
                new QuestSource("config/b.json", @"{
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""Twice"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    }
  ]
}", 1)
            };
            LoadResult r = QuestLoader.Load(sources, Fixtures.Index());
            T.Eq(r.Catalog.Find("a").Title, "Mine", "a higher layer replaces a lower one");
            T.Check(r.Diagnostics.Items.Any(d => d.Severity == Severity.Info && d.Message.Contains("replaces the quest 'a'")), "and says so");
            T.Check(r.Diagnostics.Items.Any(d => d.Severity == Severity.Error && d.Message.Contains("already defined")), "two in the same layer is still an error");
            T.Eq(r.Catalog.Quests.Count, 1, "one quest");
        }
    }
}
