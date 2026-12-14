// Came from VALtimaOnline, tools/VALtima.Quests.Tests/ValidatorTests.cs.
// Changed: the quest files are JSON; each method is a [Case] (EngineTests.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using QuestMod.Quests.Engine;

namespace QuestMod.Offline.Engine
{
    // The validator: an id named anywhere that does not exist is an ERROR (never a silent pass), a quest with an error is switched off and so is
    // everything that requires it, a name is checked against the game, and warnings never switch anything off.
    internal static class ValidatorTests
    {
        private static bool Errs(LoadResult r, string questId, string part) =>
            r.Diagnostics.Items.Any(d => d.Severity == Severity.Error && d.QuestId == questId && d.Message.Contains(part));

        [Case]
        private static void Unknown()
        {
            T.Section("an unknown id is an error");
            LoadResult r = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""x""
    }
  },
  ""quests"": [
    {
      ""id"": ""req"",
      ""title"": ""R"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""requires"": {
        ""completed"": [
          ""ghost""
        ]
      }
    },
    {
      ""id"": ""nxt"",
      ""title"": ""N"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""next"": ""ghost""
    },
    {
      ""id"": ""act"",
      ""title"": ""A"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""on_complete"": [
        {
          ""give_quest"": ""ghost""
        }
      ]
    },
    {
      ""id"": ""giv"",
      ""title"": ""G"",
      ""giver"": ""nobody"",
      ""kill"": ""Boar""
    },
    {
      ""id"": ""ti"",
      ""title"": ""T"",
      ""giver"": ""g"",
      ""turn_in"": ""nobody"",
      ""kill"": ""Boar""
    },
    {
      ""id"": ""tk"",
      ""title"": ""K"",
      ""giver"": ""g"",
      ""talk"": {
        ""giver"": ""nobody""
      }
    },
    {
      ""id"": ""self"",
      ""title"": ""S"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""next"": ""self""
    }
  ]
}");
            T.Check(Errs(r, "req", "'ghost'"), "requires: an unknown quest is an error");
            T.Check(Errs(r, "nxt", "'next'"), "next: an unknown quest is an error");
            T.Check(Errs(r, "act", "give_quest"), "give_quest: an unknown quest is an error");
            T.Check(Errs(r, "giv", "giver 'nobody'"), "an unknown giver is an error");
            T.Check(Errs(r, "ti", "turn_in giver 'nobody'"), "an unknown turn_in giver is an error");
            T.Check(Errs(r, "tk", "giver 'nobody'"), "a talk target that is an unknown giver is an error");
            T.Check(Errs(r, "self", "itself"), "next naming the quest itself is an error");
            foreach (string id in new[] { "req", "nxt", "act", "giv", "ti", "tk", "self" })
                T.Check(!r.Catalog.Find(id).Enabled, $"'{id}' is switched off");
            T.Check(r.Catalog.Find("req").DisabledReason.Contains("errors"), "the reason says why");
        }

        [Case]
        private static void Dependents()
        {
            T.Section("what requires a quest that is off is off");
            LoadResult r = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""x""
    }
  },
  ""quests"": [
    {
      ""id"": ""broken"",
      ""title"": ""B"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""next"": ""ghost""
    },
    {
      ""id"": ""after_broken"",
      ""title"": ""AB"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""requires"": {
        ""completed"": [
          ""broken""
        ]
      }
    },
    {
      ""id"": ""after_after"",
      ""title"": ""AA"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""requires"": {
        ""all"": [
          {
            ""completed"": [
              ""after_broken""
            ]
          }
        ]
      }
    },
    {
      ""id"": ""unrelated"",
      ""title"": ""U"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    },
    {
      ""id"": ""either"",
      ""title"": ""E"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""requires"": {
        ""any"": [
          {
            ""completed"": [
              ""broken""
            ]
          },
          {
            ""flag"": [
              ""x""
            ]
          }
        ]
      }
    },
    {
      ""id"": ""negative"",
      ""title"": ""Neg"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""requires"": {
        ""not_completed"": [
          ""broken""
        ]
      }
    }
  ]
}");
            T.Check(!r.Catalog.Find("broken").Enabled, "the broken quest is off");
            T.Check(!r.Catalog.Find("after_broken").Enabled, "a quest that requires it is off");
            T.Check(!r.Catalog.Find("after_after").Enabled, "and the one that requires that");
            T.Check(r.Catalog.Find("after_broken").DisabledReason.Contains("'broken'"), "and says which quest it waits for");
            T.Check(r.Catalog.Find("unrelated").Enabled, "an unrelated quest stays on");
            T.Check(r.Catalog.Find("either").Enabled, "an 'any' with another way in stays on");
            T.Check(r.Catalog.Find("negative").Enabled, "'not_completed' of a broken quest stays on");
            T.Eq(r.Summary.Enabled, 3, "three are on");
            T.Eq(r.Summary.Quests, 6, "of six");
        }

        [Case]
        private static void Prefabs()
        {
            T.Section("names are checked against the game");
            LoadResult r = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""x""
    }
  },
  ""quests"": [
    {
      ""id"": ""notcreature"",
      ""title"": ""A"",
      ""giver"": ""g"",
      ""kill"": ""DeerHide""
    },
    {
      ""id"": ""notitem"",
      ""title"": ""B"",
      ""giver"": ""g"",
      ""collect"": {
        ""item"": ""Boar""
      }
    },
    {
      ""id"": ""rewardprefab"",
      ""title"": ""C"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""rewards"": [
        {
          ""item"": {
            ""prefab"": ""NoSuchThing""
          }
        }
      ]
    },
    {
      ""id"": ""fine"",
      ""title"": ""D"",
      ""giver"": ""g"",
      ""objectives"": [
        {
          ""kill"": ""Boar""
        },
        {
          ""collect"": {
            ""item"": ""DeerHide""
          }
        }
      ],
      ""rewards"": [
        {
          ""coins"": 5
        }
      ]
    }
  ]
}");
            T.Check(Errs(r, "notcreature", "'DeerHide' is not a creature"), "a kill of an item is an error");
            T.Check(Errs(r, "notitem", "'Boar' is not a item"), "a collect of a creature is an error");
            T.Check(Errs(r, "rewardprefab", "'NoSuchThing'"), "a reward item must exist");
            T.Check(r.Catalog.Find("fine").Enabled, "a valid quest is on");

            var blind = Fixtures.Index();
            blind.PrefabsKnown = false;
            LoadResult unchecked1 = Fixtures.Load(@"{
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
      ""kill"": ""DeerHide""
    }
  ]
}", blind);
            T.Check(unchecked1.Catalog.Find("a").Enabled, "with no prefab tables (a server before its world loads) nothing is checked");
        }

        [Case]
        private static void Kinds()
        {
            T.Section("objective kinds this build cannot run");
            LoadResult r = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""x""
    }
  },
  ""quests"": [
    {
      ""id"": ""craft"",
      ""title"": ""C"",
      ""giver"": ""g"",
      ""craft"": {
        ""item"": ""Wood"",
        ""count"": 2
      }
    },
    {
      ""id"": ""reach"",
      ""title"": ""R"",
      ""giver"": ""g"",
      ""reach"": {
        ""at"": [
          10,
          20
        ],
        ""radius"": 5
      }
    },
    {
      ""id"": ""anycollect"",
      ""title"": ""A"",
      ""giver"": ""g"",
      ""objective_mode"": ""any"",
      ""objectives"": [
        {
          ""collect"": ""Wood""
        },
        {
          ""kill"": ""Boar""
        }
      ]
    }
  ]
}");
            T.Check(Errs(r, "craft", "craft objective") && !r.Catalog.Find("craft").Enabled, "a craft objective is an error in this build");
            T.Check(Errs(r, "reach", "reach objective"), "so is reach");
            T.Check(Errs(r, "anycollect", "objective_mode: any"), "'any' with a collect objective is an error");

            var wider = Fixtures.Index();
            wider.ActiveKinds.Add(ObjectiveKind.Craft);
            LoadResult ok = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""x""
    }
  },
  ""quests"": [
    {
      ""id"": ""craft"",
      ""title"": ""C"",
      ""giver"": ""g"",
      ""craft"": {
        ""item"": ""Wood"",
        ""count"": 2
      }
    }
  ]
}", wider);
            T.Check(ok.Catalog.Find("craft").Enabled, "a build that runs craft accepts it");
        }

        [Case]
        private static void Npcs()
        {
            T.Section("NPCs: an error when the list is complete, a warning when it is not");
            const string yaml = @"{
  ""givers"": {
    ""by_id"": {
      ""npc"": ""ghost.npc""
    },
    ""by_role"": {
      ""role"": ""Ghost@nowhere""
    }
  },
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""A"",
      ""giver"": ""by_id"",
      ""talk"": {
        ""npc"": ""other.ghost""
      }
    }
  ]
}";
            LoadResult open = Fixtures.Load(yaml);
            T.Check(open.Catalog.Find("a").Enabled, "no NPC list: the quest stays on");
            T.Check(open.Diagnostics.Items.Count(d => d.Severity == Severity.Warning && d.Message.Contains("may not be")) >= 2, "with warnings");

            var complete = Fixtures.Index();
            complete.NpcsComplete = true;
            complete.Npcs.Add(new NpcInfo { Id = "real.npc", Role = "Healer", Town = "meadowstead" });
            LoadResult closed = Fixtures.Load(yaml, complete);
            T.Check(!closed.Catalog.Find("a").Enabled, "a complete NPC list: an unknown NPC switches the quest off");
            T.Check(closed.Diagnostics.Items.Any(d => d.Severity == Severity.Error && d.Message.Contains("'ghost.npc'")), "naming the NPC");

            LoadResult known = Fixtures.Load(@"{
  ""givers"": {
    ""h"": {
      ""role"": ""Healer@meadowstead""
    }
  },
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""A"",
      ""giver"": ""h"",
      ""talk"": {
        ""npc"": ""real.npc""
      }
    }
  ]
}", complete);
            T.Check(known.Catalog.Find("a").Enabled && known.Diagnostics.Errors == 0, "known NPCs and roles pass");
        }

        [Case]
        private static void Cycles()
        {
            T.Section("a quest that requires itself");
            LoadResult r = Fixtures.Load(@"{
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
      ""kill"": ""Boar"",
      ""requires"": {
        ""completed"": [
          ""b""
        ]
      }
    },
    {
      ""id"": ""b"",
      ""title"": ""B"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""requires"": {
        ""completed"": [
          ""c""
        ]
      }
    },
    {
      ""id"": ""c"",
      ""title"": ""C"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""requires"": {
        ""completed"": [
          ""a""
        ]
      }
    },
    {
      ""id"": ""d"",
      ""title"": ""D"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""requires"": {
        ""completed"": [
          ""a""
        ]
      }
    },
    {
      ""id"": ""loner"",
      ""title"": ""L"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""requires"": {
        ""completed"": [
          ""loner""
        ]
      }
    }
  ]
}");
            T.Check(Errs(r, "a", "requires itself") && Errs(r, "b", "requires itself") && Errs(r, "c", "requires itself"), "every quest on the loop is an error");
            T.Check(Errs(r, "loner", "requires itself"), "a quest that requires itself directly too");
            T.Check(!r.Catalog.Find("d").Enabled, "and what requires the loop is off");
        }

        [Case]
        private static void Orphans()
        {
            T.Section("warnings that switch nothing off");
            LoadResult r = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""x""
    }
  },
  ""quests"": [
    {
      ""id"": ""nobody"",
      ""title"": ""N"",
      ""kill"": ""Boar""
    },
    {
      ""id"": ""handed"",
      ""title"": ""H"",
      ""kill"": ""Boar""
    },
    {
      ""id"": ""first"",
      ""title"": ""F"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""next"": ""handed""
    },
    {
      ""id"": ""notext"",
      ""title"": ""T"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    },
    {
      ""id"": ""auto"",
      ""title"": ""Auto"",
      ""kill"": ""Boar"",
      ""auto_accept"": ""first_spawn""
    },
    {
      ""id"": ""area"",
      ""title"": ""Area"",
      ""giver"": ""g"",
      ""kill"": {
        ""creature"": ""Boar"",
        ""area"": ""Forest""
      }
    }
  ]
}");
            T.Check(r.Diagnostics.Items.Any(d => d.Severity == Severity.Warning && d.QuestId == "nobody" && d.Message.Contains("nobody offers")), "a quest nobody offers is a warning");
            T.Check(!r.Diagnostics.Items.Any(d => d.QuestId == "handed" && d.Message.Contains("nobody offers")), "a quest another quest hands over to is not an orphan");
            T.Check(!r.Diagnostics.Items.Any(d => d.QuestId == "auto" && d.Message.Contains("nobody offers")), "nor an auto-accepted one");
            T.Check(r.Diagnostics.Items.Any(d => d.Severity == Severity.Warning && d.QuestId == "notext" && d.Message.Contains("text.offer")), "no offer text is a warning");
            T.Check(r.Diagnostics.Items.Any(d => d.Severity == Severity.Warning && d.QuestId == "area" && d.Message.Contains("not enforced")), "a kill area is not enforced yet: a warning");
            T.Check(r.Catalog.Find("nobody").Enabled && r.Catalog.Find("area").Enabled, "warnings never switch anything off");
        }

        [Case]
        private static void Skills()
        {
            T.Section("skills");
            LoadResult r = Fixtures.Load(@"{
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
      ""kill"": ""Boar"",
      ""requires"": {
        ""skill"": {
          ""Lockpicking"": 10
        }
      },
      ""rewards"": [
        {
          ""skill_xp"": {
            ""skill"": ""Archery"",
            ""amount"": 1
          }
        }
      ]
    }
  ]
}");
            T.Check(r.Diagnostics.Items.Count(d => d.Severity == Severity.Warning && d.Message.Contains("is not defined here")) == 2, "an unknown skill is a warning (the mod may be missing)");
            T.Check(r.Catalog.Find("a").Enabled, "and the quest stays on");
            var none = Fixtures.Index();
            none.SkillsKnown = false;
            LoadResult blindSkills = Fixtures.Load(@"{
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
      ""kill"": ""Boar"",
      ""requires"": {
        ""skill"": {
          ""Lockpicking"": 10
        }
      }
    }
  ]
}", none);
            T.Check(!blindSkills.Diagnostics.Items.Any(d => d.Message.Contains("is not defined here")), "with no skill list a skill name is not checked");
        }

        [Case]
        private static void Reports()
        {
            T.Section("reports");
            LoadResult r = Fixtures.LoadShipped();
            T.Has(r.Summary.ToString(), "3 quests, 3 givers, 0 errors", "the summary line");
            T.Check(r.Diagnostics.Warnings >= 3, "the shipped roles have no NPC yet: warnings, not errors");

            var sources = new List<QuestSource> { new QuestSource("a.json", @"{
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
      ""kill"": ""Boar"",
      ""requires"": {
        ""completed"": [
          ""ghost""
        ]
      }
    }
  ]
}") };
            LoadResult withError = QuestLoader.Load(sources, Fixtures.Index());
            List<Diagnostic> forA = withError.Diagnostics.For("a");
            T.Check(forA.Count > 0 && forA.All(d => d.QuestId == "a"), "diagnostics can be asked for by quest");
            T.Check(withError.Diagnostics.HasErrorFor("a") && !withError.Diagnostics.HasErrorFor("zzz"), "and an error asked for by quest");
        }

        [Case]
        private static void PrefabFile()
        {
            T.Section("the prefab file `vq dumpprefabs` writes");
            string json = @"{ ""prefabs"": { ""Boar"": [""Character""], ""DeerHide"": [""ItemDrop""], ""Both"": [""Character"", ""ItemDrop""] },
                              ""skills"": [""Swords""], ""npcs"": [ { ""id"": ""a.b"", ""role"": ""Healer"", ""town"": ""meadowstead"", ""name"": ""X"" } ], ""places"": [""Gate""], ""areas"": [""Meadowstead""] }";
            SimpleGameIndex index = SimpleGameIndex.FromJson(json);
            T.Check(index.IsPrefab("Boar", PrefabKind.Character) && !index.IsPrefab("Boar", PrefabKind.ItemDrop), "a prefab and its kinds");
            T.Check(index.IsPrefab("Both", PrefabKind.Character) && index.IsPrefab("Both", PrefabKind.ItemDrop), "a prefab with two");
            T.Check(index.IsSkill("swords") && index.HasNpc("A.B") && index.HasRole("healer", "meadowstead") && index.HasPlace("gate") && index.HasArea("meadowstead"), "skills, npcs, places and areas");
            T.Check(index.NpcListIsComplete && index.PrefabsAvailable && index.SkillsAvailable, "what the file lists is taken as known");
            SimpleGameIndex partial = SimpleGameIndex.FromJson("{ \"skills\": [\"Swords\"] }");
            T.Check(!partial.PrefabsAvailable && partial.SkillsAvailable && !partial.NpcListIsComplete, "what it leaves out stays unchecked");
        }
    }
}
