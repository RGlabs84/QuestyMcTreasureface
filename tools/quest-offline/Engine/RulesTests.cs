// Came from VALtimaOnline, tools/VALtima.Quests.Tests/RulesTests.cs.
// Changed: the quest files are JSON; each method is a [Case] (EngineTests.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using QuestMod.Quests.Engine;

namespace QuestMod.Offline.Engine
{
    // The rules, with no game: eligibility truth tables, the dialog, accepting, counting kills for two attackers and two quests, repeats on the real
    // clock, the two-step hand-in with its token, rewards with fixed dice, chains and hand-offs, time limits, retiring, version changes, renames.
    internal static class RulesTests
    {
        private const string Givers = "\"givers\": { \"g\": { \"npc\": \"g.npc\" }, \"h\": { \"npc\": \"h.npc\" } }";
        private static readonly NpcInfo G = new NpcInfo { Id = "g.npc", Name = "Gee" };
        private static readonly NpcInfo H = new NpcInfo { Id = "h.npc", Name = "Aitch" };

        // The whole hand-in: step one, and the client's confirmation when the server asks for one.
        private static Outcome Complete(World w, CharacterRecord p, string questId, NpcInfo npc, int choice = 0)
        {
            Outcome o = w.Engine.TurnIn(p, questId, npc, choice, w.Facts);
            if (o.Take != null) return w.Engine.Taken(p, o.Take.Token, true, "", w.Facts);
            return o;
        }

        private static OfferView View(World w, CharacterRecord p, string id) => Eligibility.Check(w.Engine.Catalog, w.Engine.Catalog.Find(id), p, w.Facts, w.Clock.Now);

        private static string Entries(DialogState d) => string.Join(",", d.Entries.Select(e => e.QuestId + ":" + e.State));

        // ---- requirements ---------------------------------------------------------------------------------------------------------------

        [Case]
        private static void Requirements()
        {
            T.Section("eligibility: every requirement kind");
            var w = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""done1"",
      ""title"": ""Done One"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""repeat"": {
        ""after"": ""1h""
      }
    },
    {
      ""id"": ""gate"",
      ""title"": ""Gate"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""visibility"": ""locked"",
      ""requires"": {
        ""completed"": ""done1"",
        ""flag"": ""knight"",
        ""no_flag"": ""banned"",
        ""world_key"": ""boss_down""
      }
    },
    {
      ""id"": ""negatives"",
      ""title"": ""Negatives"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""requires"": {
        ""not_completed"": [
          ""done1""
        ],
        ""not_active"": [
          ""gate""
        ],
        ""no_world_key"": [
          ""raid""
        ]
      }
    },
    {
      ""id"": ""facts"",
      ""title"": ""Facts"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""visibility"": ""locked"",
      ""requires"": {
        ""skill"": {
          ""Swords"": 30
        },
        ""player_key"": [
          ""pk""
        ],
        ""has_item"": {
          ""Coins"": 10
        }
      }
    },
    {
      ""id"": ""anyof"",
      ""title"": ""AnyOf"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""visibility"": ""locked"",
      ""requires"": {
        ""any"": [
          {
            ""flag"": ""a""
          },
          {
            ""flag"": ""b""
          }
        ]
      }
    },
    {
      ""id"": ""needs_active"",
      ""title"": ""NeedsActive"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""visibility"": ""locked"",
      ""requires"": {
        ""active"": [
          ""gate""
        ]
      }
    },
    {
      ""id"": ""on_cd"",
      ""title"": ""OnCd"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""visibility"": ""locked"",
      ""requires"": {
        ""on_cooldown"": [
          ""done1""
        ]
      }
    },
    {
      ""id"": ""not_cd"",
      ""title"": ""NotCd"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""visibility"": ""locked"",
      ""requires"": {
        ""completed"": [
          ""done1""
        ],
        ""not_on_cooldown"": [
          ""done1""
        ]
      }
    },
    {
      ""id"": ""obj_done"",
      ""title"": ""ObjDone"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""visibility"": ""locked"",
      ""requires"": {
        ""objectives_done"": [
          ""gate""
        ]
      }
    },
    {
      ""id"": ""below"",
      ""title"": ""Below"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""visibility"": ""locked"",
      ""requires"": {
        ""skill_below"": {
          ""Swords"": 30
        },
        ""no_item"": {
          ""Coins"": 1
        },
        ""no_player_key"": [
          ""bad""
        ]
      }
    }
  ]
}");
            CharacterRecord p = w.Player();
            DateTime now = w.Clock.Now;

            T.Eq(View(w, p, "done1").State, OfferState.Offer, "a quest with no requirements is offered");
            T.Eq(View(w, p, "gate").State, OfferState.Locked, "a locked quest whose requirements fail is shown locked");
            T.Has(View(w, p, "gate").Reason, "Done One", "with the first failing requirement named");
            T.Eq(View(w, p, "negatives").State, OfferState.Offer, "negative requirements pass when nothing is done");

            p.Done["done1"] = new DoneRecord { Count = 1, FirstUtc = now, LastUtc = now };
            T.Eq(View(w, p, "done1").State, OfferState.Cooldown, "a repeatable quest just done waits");
            T.Eq(View(w, p, "done1").SecondsLeft, 3600, "an hour");
            T.Has(View(w, p, "gate").Reason, "knight", "completed passes: the flag is next");
            p.Flags.Add("knight");
            T.Has(View(w, p, "gate").Reason, "boss_down", "the flag passes: the world key is next");
            w.Facts.WorldKeys.Add("boss_down");
            T.Eq(View(w, p, "gate").State, OfferState.Offer, "everything passes: offered");
            p.Flags.Add("banned");
            T.Eq(View(w, p, "gate").State, OfferState.Locked, "no_flag fails while the flag is set");
            p.Flags.Remove("banned");
            w.Facts.WorldKnown = false;
            T.Has(View(w, p, "gate").Reason, "qst_eng_not_checkable", "an unknown world key does not pass");   // 9L 2026-12-13: token, was 'Cannot be checked'
            w.Facts.WorldKnown = true;

            T.Eq(View(w, p, "negatives").State, OfferState.Hidden, "not_completed fails once it is done (hidden: the default visibility)");
            T.Has(View(w, p, "negatives").Reason, "qst_eng_req_not_finished", "and says why");   // 9L 2026-12-13: token, was 'already finished'
            p.Done.Remove("done1");
            w.Facts.WorldKeys.Add("raid");
            T.Eq(View(w, p, "negatives").State, OfferState.Hidden, "no_world_key fails while the key is set");
            w.Facts.WorldKeys.Remove("raid");
            T.Eq(View(w, p, "negatives").State, OfferState.Offer, "and passes when it is not");

            T.Has(View(w, p, "facts").Reason, "pk", "a player key requirement names the key");
            w.Facts.PlayerKeys.Add("pk");
            T.Has(View(w, p, "facts").Reason, "Swords", "then the skill");
            w.Facts.Skills["Swords"] = 30;
            T.Has(View(w, p, "facts").Reason, "Coins", "then the item");
            w.Facts.Items["Coins"] = 10;
            T.Eq(View(w, p, "facts").State, OfferState.Offer, "all client facts pass");
            w.Facts.ClientKnown = false;
            T.Has(View(w, p, "facts").Reason, "qst_eng_not_checkable", "an unknown client fact does not pass");   // 9L 2026-12-13: token, was 'Cannot be checked'
            w.Facts.ClientKnown = true;

            T.Has(View(w, p, "anyof").Reason, "qst_eng_req_any|", "'any' with nothing met");   // 9L 2026-12-13: token, was 'one of'
            p.Flags.Add("b");
            T.Eq(View(w, p, "anyof").State, OfferState.Offer, "'any' with one met");

            T.Eq(View(w, p, "needs_active").State, OfferState.Locked, "'active' fails when the quest is not in progress");
            T.Eq(View(w, p, "obj_done").State, OfferState.Locked, "'objectives_done' fails when not active");
            p.Flags.Add("knight");
            Outcome give = w.Engine.AdminGive(p, "gate", w.Facts);
            T.Check(give.Ok, "the admin starts the gate quest");
            T.Eq(View(w, p, "needs_active").State, OfferState.Offer, "'active' passes while it is in progress");
            T.Eq(View(w, p, "obj_done").State, OfferState.Locked, "'objectives_done' fails until its objective is met");
            w.Engine.Kill(p, "Boar", 0, w.Facts);
            T.Eq(View(w, p, "obj_done").State, OfferState.Offer, "and passes when they are");

            p.Done["done1"] = new DoneRecord { Count = 1, FirstUtc = now, LastUtc = now };
            T.Eq(View(w, p, "on_cd").State, OfferState.Offer, "'on_cooldown' passes while the quest waits to repeat");
            T.Eq(View(w, p, "not_cd").State, OfferState.Locked, "'not_on_cooldown' fails while it does");
            w.Clock.Advance(7200);
            T.Eq(View(w, p, "on_cd").State, OfferState.Locked, "'on_cooldown' fails once the wait is over");
            T.Eq(View(w, p, "not_cd").State, OfferState.Offer, "'not_on_cooldown' passes once it is");

            CharacterRecord q = w.Player("Steam_2:200", "Other");
            w.Facts.Skills.Clear();
            w.Facts.Items.Clear();
            w.Facts.PlayerKeys.Clear();
            T.Eq(View(w, q, "below").State, OfferState.Offer, "skill_below, no_item and no_player_key pass for a newcomer");
            w.Facts.Skills["Swords"] = 40;
            T.Eq(View(w, q, "below").State, OfferState.Locked, "skill_below fails when the skill is high enough");
        }

        // ---- repeats --------------------------------------------------------------------------------------------------------------------

        [Case]
        private static void Repeating()
        {
            T.Section("repeats on the real clock");
            QuestDef Never = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""n"",
      ""title"": ""N"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    }
  ]
}").Catalog.Find("n");
            QuestDef Half = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""h"",
      ""title"": ""H"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""repeat"": {
        ""after"": ""30m""
      }
    }
  ]
}").Catalog.Find("h");
            DateTime t0 = new DateTime(2026, 10, 6, 12, 0, 0, DateTimeKind.Utc);
            var done = new DoneRecord { Count = 1, FirstUtc = t0, LastUtc = t0 };

            T.Eq(Repeats.StateOf(Never, null, t0, out _), RepeatState.NeverDone, "no record: never done");
            T.Eq(Repeats.StateOf(Never, done, t0.AddDays(900), out _), RepeatState.Closed, "a one-time quest never opens again");
            T.Eq(Repeats.StateOf(Half, done, t0.AddSeconds(1), out int left), RepeatState.Waiting, "a repeatable quest waits");
            T.Eq(left, 1799, "the seconds left");
            T.Eq(Repeats.StateOf(Half, done, t0.AddSeconds(1799.5), out left), RepeatState.Waiting, "half a second early still waits");
            T.Eq(left, 1, "and rounds the wait up to a whole second");
            T.Eq(Repeats.StateOf(Half, done, t0.AddSeconds(1800), out left), RepeatState.Available, "to the second, it is open again");
            T.Eq(left, 0, "with nothing left to wait");
            T.Eq(Repeats.NextAvailable(Half, t0), (DateTime?)t0.AddMinutes(30), "the moment recorded at completion");
            T.Check(Repeats.NextAvailable(Never, t0) == null, "none for a one-time quest");

            // the live definition decides: the same record, a quest an author has since changed
            QuestDef reopened = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""n"",
      ""title"": ""N"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""repeat"": {
        ""after"": ""1h""
      }
    }
  ]
}").Catalog.Find("n");
            T.Eq(Repeats.StateOf(reopened, done, t0.AddHours(2), out _), RepeatState.Available, "changing `never` to a delay reopens it for everyone who finished it");
            T.Eq(Repeats.StateOf(Never, done, t0.AddHours(2), out _), RepeatState.Closed, "and changing it back closes it");

            // only the injected real clock moves a cooldown: there is no world clock for an empty server to freeze
            var w = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""h"",
      ""title"": ""H"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar"",
      ""repeat"": {
        ""after"": ""30m""
      }
    }
  ]
}");
            CharacterRecord p = w.Player();
            w.Engine.AdminComplete(p, "h", w.Facts);
            T.Eq(View(w, p, "h").State, OfferState.Cooldown, "just finished: waiting");
            w.Clock.Advance(1799);
            T.Eq(View(w, p, "h").State, OfferState.Cooldown, "29 min 59 s later: still waiting");
            w.Clock.Advance(1);
            T.Eq(View(w, p, "h").State, OfferState.Offer, "30 min later: offered again");
            T.Eq(p.Done["h"].Count, 1, "the count is kept");
        }

        // ---- dialog ---------------------------------------------------------------------------------------------------------------------

        [Case]
        private static void Dialog()
        {
            T.Section("what a giver shows");
            World w = World.Shipped();
            CharacterRecord p = w.Player();

            T.Eq(Entries(w.Engine.BuildDialog(p, Fixtures.Herald, w.Facts)), "meadowstead_herald_news:offer", "the herald offers the news quest");
            DialogState huntmaster = w.Engine.BuildDialog(p, Fixtures.Huntmaster, w.Facts);
            T.Eq(huntmaster.Entries.Count, 0, "the Huntmaster has nothing yet: the boar quest is hidden until the news is done");
            T.Eq(huntmaster.NothingText, w.Options.NothingText, "and says the default 'nothing' line");
            DialogState tanner = w.Engine.BuildDialog(p, Fixtures.Tanner, w.Facts);
            T.Eq(Entries(tanner), "meadowstead_tanner_hides:offer", "the tanner offers hides");
            DialogState oakridge = w.Engine.BuildDialog(p, Fixtures.OtherTanner, w.Facts);
            T.Eq(oakridge.Entries.Count, 0, "a Tanner in Oakridge is not Meadowstead's: the role is bound to the town");
            T.Eq(oakridge.NothingText, w.Options.NothingText, "and has no giver of its own to speak for it");
            T.Has(w.Engine.BuildDialog(p, Fixtures.Herald, w.Facts).NpcName, "Sigrid", "the dialog names the NPC");

            w.Engine.Accept(p, "meadowstead_herald_news", Fixtures.Herald, w.Facts);
            T.Eq(Entries(w.Engine.BuildDialog(p, Fixtures.Herald, w.Facts)), "meadowstead_herald_news:progress", "the giver shows a quest in progress");
            T.Eq(Entries(w.Engine.BuildDialog(p, Fixtures.Huntmaster, w.Facts)), "meadowstead_herald_news:progress", "the turn-in NPC shows it too, in progress until the talk objective is met");
            T.Eq(w.Engine.BuildDialog(p, Fixtures.Herald, w.Facts).NothingText, "", "no 'nothing' line when there are entries");

            w.Engine.Talk(p, Fixtures.Huntmaster, w.Facts);
            T.Eq(Entries(w.Engine.BuildDialog(p, Fixtures.Huntmaster, w.Facts)), "meadowstead_herald_news:report", "after the talk the quest reports back to the Huntmaster");

            // order: report, progress, offer, locked, cooldown
            var w2 = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""a_cool"",
      ""title"": ""Cool"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar"",
      ""repeat"": {
        ""after"": ""1h""
      }
    },
    {
      ""id"": ""b_locked"",
      ""title"": ""Locked"",
      ""giver"": ""g"",
      ""visibility"": ""locked"",
      ""requires"": {
        ""flag"": [
          ""never""
        ]
      },
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    },
    {
      ""id"": ""c_offer"",
      ""title"": ""Offer"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    },
    {
      ""id"": ""d_progress"",
      ""title"": ""Progress"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": {
        ""creature"": ""Boar"",
        ""count"": 2
      }
    },
    {
      ""id"": ""e_report"",
      ""title"": ""Report"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""collect"": ""Wood""
    },
    {
      ""id"": ""f_hidden"",
      ""title"": ""Hidden"",
      ""giver"": ""g"",
      ""requires"": {
        ""flag"": [
          ""never""
        ]
      },
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    }
  ]
}");
            CharacterRecord q = w2.Player();
            w2.Engine.AdminComplete(q, "a_cool", w2.Facts);
            w2.Engine.AdminGive(q, "d_progress", w2.Facts);
            w2.Engine.AdminGive(q, "e_report", w2.Facts);
            DialogState d = w2.Engine.BuildDialog(q, G, w2.Facts);
            T.Eq(Entries(d), "e_report:report,d_progress:progress,c_offer:offer,b_locked:locked,a_cool:cooldown", "report, progress, offer, locked, cooldown; hidden is absent");
            T.Has(d.Entries.First(e => e.State == EntryState.Locked).Reason, "never", "a locked entry has its reason");
            T.Eq(d.Entries.First(e => e.State == EntryState.Cooldown).SecondsLeft, 3600, "a cooldown entry has the time left");

            // two givers bind the same NPC: both lists show
            var w3 = new World(@"{
  ""givers"": {
    ""one"": {
      ""npc"": ""shared""
    },
    ""two"": {
      ""role"": ""Smith""
    }
  },
  ""quests"": [
    {
      ""id"": ""from_one"",
      ""title"": ""One"",
      ""giver"": ""one"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    },
    {
      ""id"": ""from_two"",
      ""title"": ""Two"",
      ""giver"": ""two"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    }
  ]
}");
            DialogState both = w3.Engine.BuildDialog(w3.Player(), new NpcInfo { Id = "shared", Role = "Smith" }, w3.Facts);
            T.Eq(both.Entries.Count, 2, "an NPC that two givers bind offers both their quests");
            var secret = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""s"",
      ""title"": ""Hidden Title"",
      ""giver"": ""g"",
      ""secret"": true,
      ""text"": {
        ""offer"": ""Only with the offer"",
        ""progress"": ""later""
      },
      ""kill"": ""Boar""
    }
  ]
}");
            DialogEntry se = secret.Engine.BuildDialog(secret.Player(), G, secret.Facts).Entries[0];
            T.Check(se.Title == "Hidden Title" && se.Text == "Only with the offer", "a secret quest's title and text travel with the dialog entry");
        }

        [Case]
        private static void RandomOffers()
        {
            T.Section("one offer per talk (a giver in random mode)");
            var w = new World(@"{
  ""givers"": {
    ""r"": {
      ""npc"": ""g.npc"",
      ""offer"": ""random"",
      ""nothing_text"": ""Nothing today""
    }
  },
  ""quests"": [
    {
      ""id"": ""q1"",
      ""title"": ""Q1"",
      ""giver"": ""r"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    },
    {
      ""id"": ""q2"",
      ""title"": ""Q2"",
      ""giver"": ""r"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    },
    {
      ""id"": ""q3"",
      ""title"": ""Q3"",
      ""giver"": ""r"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    },
    {
      ""id"": ""locked"",
      ""title"": ""Locked"",
      ""giver"": ""r"",
      ""visibility"": ""locked"",
      ""requires"": {
        ""flag"": [
          ""never""
        ]
      },
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    }
  ]
}");
            CharacterRecord p = w.Player();
            w.Dice = new ScriptedRandom(0.0);
            T.Eq(Entries(w.Engine.BuildDialog(p, G, w.Facts)), "q1:offer", "one offer: the dice say the first");
            w.Dice = new ScriptedRandom(0.5);
            T.Eq(Entries(w.Engine.BuildDialog(p, G, w.Facts)), "q2:offer", "the dice say the middle one");
            w.Dice = new ScriptedRandom(0.99);
            T.Eq(Entries(w.Engine.BuildDialog(p, G, w.Facts)), "q3:offer", "the dice say the last one");
            T.Check(!w.Engine.BuildDialog(p, G, w.Facts).Entries.Any(e => e.State == EntryState.Locked), "nothing locked is listed in random mode");

            w.Engine.AdminComplete(p, "q1", w.Facts);
            w.Engine.AdminComplete(p, "q2", w.Facts);
            w.Engine.AdminComplete(p, "q3", w.Facts);
            DialogState empty = w.Engine.BuildDialog(p, G, w.Facts);
            T.Eq(empty.Entries.Count, 0, "all done: nothing to offer");
            T.Eq(empty.NothingText, "Nothing today", "the giver's own 'nothing' line");
        }

        // ---- accepting ------------------------------------------------------------------------------------------------------------------

        [Case]
        private static void AcceptRules()
        {
            T.Section("accepting a quest");
            var w = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""A"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    },
    {
      ""id"": ""b"",
      ""title"": ""B"",
      ""giver"": ""h"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    },
    {
      ""id"": ""gated"",
      ""title"": ""Gated"",
      ""giver"": ""g"",
      ""requires"": {
        ""flag"": [
          ""vip""
        ]
      },
      ""visibility"": ""locked"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    },
    {
      ""id"": ""waits"",
      ""title"": ""Waits"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar"",
      ""repeat"": {
        ""after"": ""10m""
      }
    },
    {
      ""id"": ""once"",
      ""title"": ""Once"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    }
  ]
}");
            CharacterRecord p = w.Player();
            Outcome o = w.Engine.Accept(p, "a", G, w.Facts);
            T.Check(o.Ok && p.IsActive("a"), "accept at the giver works");
            T.Check(o.JournalChanged && o.RefreshDialog, "the journal and the dialog change");
            T.Check(o.Notices.Any(n => n.Kind == NoticeKind.Accepted && n.QuestId == "a"), "an accepted notice");
            T.Eq(p.Tracked, "a", "the first quest is tracked");
            T.Check(!w.Engine.Accept(p, "a", G, w.Facts).Ok, "twice is refused");
            T.Has(w.Engine.Accept(p, "b", G, w.Facts).Denied, "qst_eng_not_giver", "the wrong NPC is refused");   // 9L 2026-12-13: token, was 'not who offers'
            T.Check(!w.Engine.Accept(p, "b", null, w.Facts).Ok, "no NPC is refused");
            T.Check(!w.Engine.Accept(p, "nothing", G, w.Facts).Ok, "an unknown quest is refused");
            Outcome gated = w.Engine.Accept(p, "gated", G, w.Facts);
            T.Check(!gated.Ok && gated.Denied.Contains("vip"), "a failing requirement is refused, with its reason");
            p.Flags.Add("vip");
            T.Check(w.Engine.Accept(p, "gated", G, w.Facts).Ok, "and accepted once it passes");

            w.Engine.AdminComplete(p, "waits", w.Facts);
            Outcome wait = w.Engine.Accept(p, "waits", G, w.Facts);
            T.Check(!wait.Ok && wait.Denied.StartsWith("qst_eng_wait|d"), "a quest on cooldown is refused with the wait");   // 9L 2026-12-13: token, was 'wait' (it passed by luck: the token's name holds the word)
            w.Engine.AdminComplete(p, "once", w.Facts);
            T.Has(w.Engine.Accept(p, "once", G, w.Facts).Denied, "qst_eng_done_already", "a finished one-time quest is refused");   // 9L 2026-12-13: token, was 'already done'

            // the most a character may hold
            w.Options.MaxActive = 2;
            CharacterRecord q = w.Player("Steam_3:300", "Third");
            T.Check(w.Engine.Accept(q, "a", G, w.Facts).Ok, "first of two");
            T.Check(w.Engine.Accept(q, "gated", G, new FakeFacts()).Ok == false, "(a gated one needs the flag)");
            q.Flags.Add("vip");
            T.Check(w.Engine.Accept(q, "gated", G, w.Facts).Ok, "second of two");
            Outcome full = w.Engine.Accept(q, "waits", G, w.Facts);
            T.Check(!full.Ok && full.Denied == "qst_eng_too_many|t2", "the third is refused: the active-quest limit");   // 9L 2026-12-13: token, was '2 quests in progress'
            T.Eq(q.Active.Count, 2, "and nothing was added");
            w.Options.MaxActive = 10;

            // a disabled quest cannot be taken
            var bad = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""broken"",
      ""title"": ""B"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""next"": ""ghost""
    }
  ]
}");
            T.Check(!bad.Engine.Accept(bad.Player(), "broken", G, bad.Facts).Ok, "a quest that is switched off is refused");
        }

        // ---- the shipped quests, played through ----------------------------------------------------------------------------------------

        [Case]
        private static void ShippedFlow()
        {
            T.Section("the three Meadowstead quests, played through");
            World w = World.Shipped();
            CharacterRecord p = w.Player();

            // talk: the herald -> the Huntmaster
            T.Check(!w.Engine.Accept(p, "meadowstead_herald_news", Fixtures.Huntmaster, w.Facts).Ok, "the news is not offered by the Huntmaster");
            Outcome accept = w.Engine.Accept(p, "meadowstead_herald_news", Fixtures.Herald, w.Facts);
            T.Check(accept.Ok, "accept the news at the herald");
            Outcome talk = w.Engine.Talk(p, Fixtures.Huntmaster, w.Facts);
            T.Check(talk.Notices.Any(n => n.Kind == NoticeKind.Progress && n.Have == 1 && n.Need == 1), "talking to the Huntmaster counts");
            T.Check(talk.Notices.Any(n => n.Kind == NoticeKind.Ready), "and the quest is ready");
            T.Check(p.Active["meadowstead_herald_news"].Ready, "ready in the record");
            T.Check(!w.Engine.TurnIn(p, "meadowstead_herald_news", Fixtures.Herald, 0, w.Facts).Ok, "the herald does not take it in");
            Outcome step1 = w.Engine.TurnIn(p, "meadowstead_herald_news", Fixtures.Huntmaster, 0, w.Facts);
            T.Check(step1.Ok && step1.Take != null, "the Huntmaster starts the hand-in: coins are items, so the client confirms there is room");
            T.Eq(step1.Take.Takes.Count, 0, "nothing is taken");
            T.Check(step1.Take.MayGive.Any(l => l.Name == "Coins" && l.Count == 10), "the room check covers the ten coins");
            Outcome step3 = w.Engine.Taken(p, step1.Take.Token, true, "", w.Facts);
            T.Check(step3.Ok, "the confirmation completes it");
            T.Check(!p.IsActive("meadowstead_herald_news") && p.HasCompleted("meadowstead_herald_news"), "it is done");
            T.Check(step3.Notices.Any(n => n.Kind == NoticeKind.Completed), "a completed notice");
            T.Check(step3.GrantsChanged, "a grant was made");
            Grant g = GrantLedger.Unacked(p).Single();
            T.Check(g.Lines.Count == 1 && g.Lines[0].Kind == GrantKind.Item && g.Lines[0].Name == "Coins" && g.Lines[0].Count == 10, "ten coins in the ledger");
            T.Check(p.FindOffer("meadowstead_huntmaster_boars") != null, "the boar quest is waiting as an offer");
            T.Eq(Entries(w.Engine.BuildDialog(p, Fixtures.Huntmaster, w.Facts)), "meadowstead_huntmaster_boars:offer", "the Huntmaster offers it at once (the next-quest hand-over), once, not twice");

            // kill
            T.Check(w.Engine.Accept(p, "meadowstead_huntmaster_boars", Fixtures.Huntmaster, w.Facts).Ok, "accept the boars");
            for (int i = 0; i < 4; i++) w.Engine.Kill(p, "Boar", 0, w.Facts);
            T.Check(!p.Active["meadowstead_huntmaster_boars"].Ready, "four boars are not enough");
            Outcome last = w.Engine.Kill(p, "Boar", 0, w.Facts);
            T.Check(last.Notices.Any(n => n.Kind == NoticeKind.Ready), "the fifth makes it ready");
            Outcome boars = Complete(w, p, "meadowstead_huntmaster_boars", Fixtures.Huntmaster);
            T.Check(boars.Ok && p.HasCompleted("meadowstead_huntmaster_boars"), "handed in");
            Grant boarGrant = GrantLedger.Unacked(p).Last();
            T.Check(boarGrant.Lines.Any(l => l.Kind == GrantKind.Item && l.Count == 50) && boarGrant.Lines.Any(l => l.Kind == GrantKind.SkillXp && l.Name == "Swords"), "fifty coins and Swords experience");
            T.Eq(Entries(w.Engine.BuildDialog(p, Fixtures.Huntmaster, w.Facts)), "meadowstead_huntmaster_boars:cooldown", "it waits half an hour before it is offered again");
            w.Clock.Advance(1800);
            T.Eq(Entries(w.Engine.BuildDialog(p, Fixtures.Huntmaster, w.Facts)), "meadowstead_huntmaster_boars:offer", "and then it is");

            // collect, with a refused first attempt
            T.Check(w.Engine.Accept(p, "meadowstead_tanner_hides", Fixtures.Tanner, w.Facts).Ok, "accept the hides");
            T.Check(p.Active["meadowstead_tanner_hides"].Ready, "a quest of only collect objectives is ready at once: the items are checked at the hand-in");
            Outcome try1 = w.Engine.TurnIn(p, "meadowstead_tanner_hides", Fixtures.Tanner, 0, w.Facts);
            T.Check(try1.Take != null && try1.Take.Takes.Count == 1, "the hand-in asks the client for the hides");
            T.Check(try1.Take.Takes[0].Name == "DeerHide" && try1.Take.Takes[0].Count == 5 && !try1.Take.Takes[0].Keep, "five deer hides, taken (not kept)");
            Outcome refused = w.Engine.Taken(p, try1.Take.Token, false, "You only have 3 Deer Hide", w.Facts);
            T.Check(!refused.Ok && refused.Denied.Contains("only have 3"), "the client could not hand them in: refused with its reason");
            T.Check(p.IsActive("meadowstead_tanner_hides") && p.TurnIn == null, "the quest is still active and the token is spent");
            T.Check(Complete(w, p, "meadowstead_tanner_hides", Fixtures.Tanner).Ok && p.HasCompleted("meadowstead_tanner_hides"), "a second attempt works");
            T.Eq(p.Done["meadowstead_tanner_hides"].Count, 1, "done once");
            T.Eq(Entries(w.Engine.BuildDialog(p, Fixtures.Tanner, w.Facts)), "meadowstead_tanner_hides:cooldown", "and waits an hour");
            T.Eq(w.Engine.BuildDialog(p, Fixtures.Tanner, w.Facts).Entries[0].SecondsLeft, 3600, "exactly");
        }

        // ---- kills ----------------------------------------------------------------------------------------------------------------------

        [Case]
        private static void Kills()
        {
            T.Section("counting kills");
            var w = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""one"",
      ""title"": ""One"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": {
        ""creature"": ""Boar"",
        ""count"": 3
      }
    },
    {
      ""id"": ""two"",
      ""title"": ""Two"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": {
        ""creature"": ""Boar"",
        ""count"": 2
      }
    },
    {
      ""id"": ""starred"",
      ""title"": ""Starred"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": {
        ""creature"": ""Boar"",
        ""count"": 1,
        ""min_stars"": 2
      }
    },
    {
      ""id"": ""neck"",
      ""title"": ""Neck"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": {
        ""creature"": ""Neck"",
        ""count"": 1
      }
    },
    {
      ""id"": ""double"",
      ""title"": ""Double"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""objectives"": [
        {
          ""id"": ""first"",
          ""kill"": {
            ""creature"": ""Greydwarf"",
            ""count"": 2
          }
        },
        {
          ""id"": ""second"",
          ""kill"": {
            ""creature"": ""Greydwarf"",
            ""count"": 2
          }
        }
      ]
    },
    {
      ""id"": ""either"",
      ""title"": ""Either"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""objective_mode"": ""any"",
      ""objectives"": [
        {
          ""id"": ""boar"",
          ""kill"": {
            ""creature"": ""Boar"",
            ""count"": 9
          }
        },
        {
          ""id"": ""neck"",
          ""kill"": {
            ""creature"": ""Neck"",
            ""count"": 1
          }
        }
      ]
    }
  ]
}");
            CharacterRecord p = w.Player();
            foreach (string id in new[] { "one", "two", "starred", "neck", "double" }) w.Engine.Accept(p, id, G, w.Facts);

            Outcome none = w.Engine.Kill(w.Player("Steam_9:9", "Idle"), "Boar", 0, w.Facts);
            T.Check(!none.JournalChanged && none.Notices.Count == 0, "a kill with no active quest changes nothing");

            Outcome k1 = w.Engine.Kill(p, "Boar", 0, w.Facts);
            T.Eq(p.Active["one"].Counter("o1"), 1, "one kill credits the first quest that wants boars");
            T.Eq(p.Active["two"].Counter("o1"), 1, "and the second: every active quest that wants it");
            T.Eq(p.Active["starred"].Counter("o1"), 0, "a one-star objective ignores a no-star boar");
            T.Eq(p.Active["neck"].Counter("o1"), 0, "a necks quest ignores boars");
            T.Eq(k1.Notices.Count(n => n.Kind == NoticeKind.Progress), 2, "two progress notices");
            T.Check(k1.JournalChanged, "the journal changed");

            Outcome kill2 = w.Engine.Kill(p, "Boar", 3, w.Facts);
            T.Eq(p.Active["starred"].Counter("o1"), 1, "a three-star boar counts for the two-star objective");
            T.Check(p.Active["starred"].Ready, "which finishes it");
            T.Eq(p.Active["one"].Counter("o1"), 2, "and the others");
            T.Check(p.Active["two"].Ready, "the second quest is ready after its second boar");
            T.Eq(kill2.Notices.Count(n => n.Kind == NoticeKind.Ready), 2, "two ready notices for that one kill");
            Outcome kill3 = w.Engine.Kill(p, "Boar", 0, w.Facts);
            T.Check(p.Active["one"].Ready && kill3.Notices.Count(n => n.Kind == NoticeKind.Ready && n.QuestId == "one") == 1, "the first quest is ready after its third");
            T.Check(!kill3.Notices.Any(n => n.QuestId == "two" || n.QuestId == "starred"), "a finished objective sends no more notices");
            Outcome kill4 = w.Engine.Kill(p, "Boar", 0, w.Facts);
            T.Eq(p.Active["two"].Counter("o1"), 2, "a counter never passes its need");
            T.Eq(p.Active["one"].Counter("o1"), 3, "not even by a kill that every quest has already had enough of");
            T.Check(kill4.Notices.Count == 0 && !kill4.JournalChanged, "and such a kill changes nothing");
            T.Eq(w.Engine.Kill(p, "boar", 0, w.Facts).Notices.Count, 0, "prefab names are exact: 'boar' is not 'Boar'");

            w.Engine.Kill(p, "Greydwarf", 0, w.Facts);
            T.Check(p.Active["double"].Counter("first") == 1 && p.Active["double"].Counter("second") == 0, "two objectives for one creature: one objective per quest per kill");
            w.Engine.Kill(p, "Greydwarf", 0, w.Facts);
            w.Engine.Kill(p, "Greydwarf", 0, w.Facts);
            T.Check(p.Active["double"].Counter("first") == 2 && p.Active["double"].Counter("second") == 1, "the first is full: the next kill goes to the second");
            T.Check(!p.Active["double"].Ready, "ready only when all are met");
            w.Engine.Kill(p, "Greydwarf", 0, w.Facts);
            T.Check(p.Active["double"].Ready, "ready when all are met");

            w.Engine.Accept(p, "either", G, w.Facts);
            T.Check(!p.Active["either"].Ready, "'any' mode: nothing met yet");
            w.Engine.Kill(p, "Neck", 0, w.Facts);
            T.Check(p.Active["either"].Ready, "'any' mode: one objective is enough");

            // a retired quest does not count
            w.Engine.Catalog = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""other"",
      ""title"": ""O"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    }
  ]
}").Catalog;
            int before = p.Active["one"].Counter("o1");
            w.Engine.Kill(p, "Boar", 0, w.Facts);
            T.Eq(p.Active["one"].Counter("o1"), before, "a quest that left the files stops counting");
        }

        [Case]
        private static void KillCreditRules()
        {
            T.Section("who is credited for a kill");
            var pos = new Dictionary<long, Position?>
            {
                [1] = new Position(0, 0, 0),        // attacker, next to the kill
                [2] = new Position(100, 0, 0),      // attacker, too far to be credited
                [3] = new Position(90, 0, 0),       // in 1's party, 90 m away
                [4] = new Position(150, 0, 0),      // in 1's party, too far
                [5] = new Position(0, 0, 60),       // attacker, near
                [6] = null,                         // attacker who left
                [7] = new Position(30, 500, 0)      // far above: height is ignored
            };
            var site = new Position(10, 0, 0);
            Position? Where(long id) => pos.TryGetValue(id, out Position? p) ? p : null;
            IEnumerable<long> NoParty(long id) => new[] { id };
            IEnumerable<long> Party(long id) => id == 1 ? new long[] { 1, 3, 4 } : new[] { id };

            List<long> r = KillCredit.Resolve(new long[] { 1 }, NoParty, Where, site, 64, 100);
            T.Eq(string.Join(",", r), "1", "one attacker next to the kill");
            r = KillCredit.Resolve(new long[] { 1, 5 }, NoParty, Where, site, 64, 100);
            T.Eq(string.Join(",", r), "1,5", "two attackers are both credited");
            r = KillCredit.Resolve(new long[] { 1, 2 }, NoParty, Where, site, 64, 100);
            T.Eq(string.Join(",", r), "1", "an attacker too far away is not");
            r = KillCredit.Resolve(new long[] { 6, 1 }, NoParty, Where, site, 64, 100);
            T.Eq(string.Join(",", r), "1", "an attacker who is not online is not");
            r = KillCredit.Resolve(new long[] { 1 }, Party, Where, site, 64, 100);
            T.Eq(string.Join(",", r), "1,3", "the party within 100 m is credited too; the one 150 m away is not");
            r = KillCredit.Resolve(new long[] { 1, 3 }, Party, Where, site, 64, 100);
            T.Eq(string.Join(",", r), "1,3", "a member who is also an attacker is credited once");
            r = KillCredit.Resolve(new long[] { 2 }, Party, Where, site, 64, 100);
            T.Eq(r.Count, 0, "a party is credited only through an attacker who qualifies");
            r = KillCredit.Resolve(new long[] { 1 }, id => throw new InvalidOperationException("party provider broke"), Where, site, 64, 100);
            T.Eq(string.Join(",", r), "1", "a party provider that throws does not cost the attacker their credit");
            r = KillCredit.Resolve(new long[] { 1 }, id => null, Where, site, 64, 100);
            T.Eq(string.Join(",", r), "1", "a party provider that returns nothing is the player alone");
            r = KillCredit.Resolve(new long[] { 7 }, NoParty, Where, site, 64, 100);
            T.Eq(string.Join(",", r), "7", "height is ignored: a player on a cliff above is next to it");
            r = KillCredit.Resolve(new long[] { 5 }, NoParty, Where, site, 49, 100);
            T.Eq(r.Count, 0, "a smaller radius leaves the 60 m attacker out");
            r = KillCredit.Resolve(new long[] { 5 }, NoParty, Where, site, 61, 100);
            T.Eq(r.Count, 1, "and a larger one takes him in");

            // two attackers, two quests: each attacker's own quests move, and only theirs
            var w = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""boars"",
      ""title"": ""B"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": {
        ""creature"": ""Boar"",
        ""count"": 2
      }
    },
    {
      ""id"": ""necks"",
      ""title"": ""N"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Neck""
    }
  ]
}");
            CharacterRecord a = w.Player("Steam_1:1", "A"), b = w.Player("Steam_2:2", "B");
            w.Engine.Accept(a, "boars", G, w.Facts);
            w.Engine.Accept(b, "boars", G, w.Facts);
            w.Engine.Accept(b, "necks", G, w.Facts);
            foreach (CharacterRecord c in new[] { a, b }) w.Engine.Kill(c, "Boar", 0, w.Facts);
            T.Check(a.Active["boars"].Counter("o1") == 1 && b.Active["boars"].Counter("o1") == 1, "both attackers count the boar");
            T.Eq(b.Active["necks"].Counter("o1"), 0, "and the necks quest is untouched");
            w.Engine.Kill(a, "Boar", 0, w.Facts);
            T.Check(a.Active["boars"].Ready && !b.Active["boars"].Ready, "a boar one player kills alone credits only that player");
        }

        // ---- collecting -----------------------------------------------------------------------------------------------------------------

        [Case]
        private static void CollectTurnIn()
        {
            T.Section("the hand-in: what is asked of the client");
            var w = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""items"",
      ""title"": ""Items"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""objectives"": [
        {
          ""collect"": {
            ""item"": ""DeerHide"",
            ""count"": 5
          }
        },
        {
          ""collect"": {
            ""item"": ""Wood"",
            ""count"": 20,
            ""keep"": true
          }
        },
        {
          ""collect"": {
            ""item"": ""LeatherScraps"",
            ""count"": 2,
            ""quality"": 2
          }
        },
        {
          ""collect"": {
            ""item"": ""Coins"",
            ""count"": 7,
            ""min_quality"": 3
          }
        }
      ],
      ""rewards"": [
        {
          ""random_one"": [
            {
              ""item"": ""Coins""
            },
            {
              ""item"": {
                ""prefab"": ""Wood"",
                ""count"": 4
              }
            }
          ]
        },
        {
          ""skill_xp"": {
            ""skill"": ""Swords"",
            ""amount"": 1
          }
        }
      ]
    },
    {
      ""id"": ""nothing"",
      ""title"": ""Nothing"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""talk"": {
        ""npc"": ""h.npc""
      },
      ""rewards"": [
        {
          ""skill_xp"": {
            ""skill"": ""Swords"",
            ""amount"": 1
          }
        },
        {
          ""flag"": ""brave""
        }
      ]
    }
  ]
}");
            CharacterRecord p = w.Player();
            w.Engine.Accept(p, "items", G, w.Facts);
            Outcome o = w.Engine.TurnIn(p, "items", G, 0, w.Facts);
            T.Check(o.Take != null, "a hand-in is asked for");
            T.Eq(o.Take.Takes.Count, 4, "four items");
            T.Check(o.Take.Takes[0].Count == 5 && !o.Take.Takes[0].Keep && !o.Take.Takes[0].Exact, "plain: take five");
            T.Check(o.Take.Takes[1].Keep, "keep: true is checked, not taken");
            T.Check(o.Take.Takes[2].Exact && o.Take.Takes[2].Quality == 2, "quality: exactly 2");
            T.Check(!o.Take.Takes[3].Exact && o.Take.Takes[3].Quality == 3, "min_quality: at least 3");
            T.Eq(o.Take.MayGive.Count, 2, "the room check covers every item a random pick could give");
            T.Check(o.Take.MayGive.Any(l => l.Name == "Coins") && o.Take.MayGive.Any(l => l.Name == "Wood" && l.Count == 4), "coins or four wood");
            T.Check(p.TurnIn != null && p.TurnIn.QuestId == "items" && p.TurnIn.Takes.Count == 4, "the token is kept in the record");

            // no items to hand in and no item reward: no client step at all
            w.Engine.Accept(p, "nothing", G, w.Facts);
            w.Engine.Talk(p, H, w.Facts);
            Outcome direct = w.Engine.TurnIn(p, "nothing", G, 0, w.Facts);
            T.Check(direct.Ok && direct.Take == null && p.HasCompleted("nothing"), "a quest with no items completes at once");
            T.Check(p.Flags.Contains("brave"), "and its flag reward is set on the server");
            T.Check(GrantLedger.Unacked(p).Any(g => g.QuestId == "nothing" && g.Lines.Single().Kind == GrantKind.SkillXp), "its skill experience is in the ledger");
        }

        [Case]
        private static void Tokens()
        {
            T.Section("hand-in tokens: single use, expiry, late confirmation");
            var w = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""items"",
      ""title"": ""Items"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""collect"": {
        ""item"": ""Wood"",
        ""count"": 3
      },
      ""rewards"": [
        {
          ""coins"": 5
        }
      ]
    },
    {
      ""id"": ""second"",
      ""title"": ""Second"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""collect"": {
        ""item"": ""Wood"",
        ""count"": 3
      }
    }
  ]
}");
            CharacterRecord p = w.Player();
            w.Engine.Accept(p, "items", G, w.Facts);

            w.Dice = new ScriptedRandom(0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8);
            Outcome o = w.Engine.TurnIn(p, "items", G, 0, w.Facts);
            string token = o.Take.Token;
            // Assertion changed 2026-12-13 with the token itself: 16 bytes as hex from the cryptographic generator (was 8 hex digits from the dice).
            T.Check(token.StartsWith("t-") && token.Length == 34, "a token looks like t- and 32 hex digits");

            T.Check(!w.Engine.Taken(p, "t-nonsense", true, "", w.Facts).Ok, "a wrong token is refused");
            T.Check(p.TurnIn != null, "and the real token still stands");
            T.Check(!w.Engine.Taken(p, "", true, "", w.Facts).Ok, "an empty token is refused");

            Outcome again = w.Engine.TurnIn(p, "items", G, 0, w.Facts);
            T.Check(again.Take.Token != token, "a new hand-in makes a new token");
            T.Check(!w.Engine.Taken(p, token, true, "", w.Facts).Ok, "and the old one no longer works");
            T.Check(!p.HasCompleted("items"), "nothing was completed by the stale token");

            Outcome done = w.Engine.Taken(p, again.Take.Token, true, "", w.Facts);
            T.Check(done.Ok && p.HasCompleted("items"), "the current token completes the quest");
            T.Check(!w.Engine.Taken(p, again.Take.Token, true, "", w.Facts).Ok, "a token works once");
            T.Eq(p.Done["items"].Count, 1, "the quest was counted once");

            // a confirmation lost to a disconnect arrives at the next join: still good within the grace window
            w.Engine.Accept(p, "second", G, w.Facts);
            w.Clock.Advance(1000);
            Outcome t2 = w.Engine.TurnIn(p, "second", G, 0, w.Facts);
            w.Clock.Advance(300);   // five minutes later: the client confirms from its saved pending token
            T.Check(w.Engine.Taken(p, t2.Take.Token, true, "", w.Facts).Ok && p.HasCompleted("second"), "a late confirmation within the grace window completes the quest");

            // after the grace window it is refused
            var w2 = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""items"",
      ""title"": ""Items"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""collect"": {
        ""item"": ""Wood"",
        ""count"": 3
      }
    }
  ]
}");
            CharacterRecord q = w2.Player();
            w2.Engine.Accept(q, "items", G, w2.Facts);
            Outcome t3 = w2.Engine.TurnIn(q, "items", G, 0, w2.Facts);
            w2.Clock.Advance(601);
            Outcome late = w2.Engine.Taken(q, t3.Take.Token, true, "", w2.Facts);
            T.Check(!late.Ok && late.Denied == "qst_eng_handin_late", "after ten minutes the confirmation is refused");   // 9L 2026-12-13: token, was 'took too long'
            T.Check(q.TurnIn == null && !q.HasCompleted("items") && q.IsActive("items"), "the token is gone and the quest is still active");

            // the tick drops a token nobody confirmed
            Outcome t4 = w2.Engine.TurnIn(q, "items", G, 0, w2.Facts);
            w2.Clock.Advance(700);
            w2.Engine.Tick(q, w2.Facts);
            T.Check(q.TurnIn == null, "a token nobody confirmed is dropped by the tick");

            // abandoning the quest cancels its token
            Outcome t5 = w2.Engine.TurnIn(q, "items", G, 0, w2.Facts);
            w2.Engine.Abandon(q, "items");
            T.Check(q.TurnIn == null, "abandoning cancels the hand-in");
            T.Check(!w2.Engine.Taken(q, t5.Take.Token, true, "", w2.Facts).Ok, "and its token is useless");

            // the client says no
            w2.Engine.Accept(q, "items", G, w2.Facts);
            Outcome t6 = w2.Engine.TurnIn(q, "items", G, 0, w2.Facts);
            Outcome no = w2.Engine.Taken(q, t6.Take.Token, false, "Your pack is full", w2.Facts);
            T.Check(!no.Ok && no.Denied == "Your pack is full" && q.TurnIn == null && q.IsActive("items"), "'no' is refused with the client's own words, and the token is spent");
            T.Check(!w2.Engine.Taken(q, t6.Take.Token, true, "", w2.Facts).Ok && q.IsActive("items") && !q.HasCompleted("items"),
                "a refused token cannot be confirmed afterwards: 'no' and then 'yes' with the same token completes nothing");
        }

        // ---- rewards --------------------------------------------------------------------------------------------------------------------

        [Case]
        private static void RewardRules()
        {
            T.Section("rewards with fixed dice");
            var defs = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""r"",
      ""title"": ""R"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""rewards"": [
        {
          ""chance"": 50,
          ""item"": ""Wood""
        },
        {
          ""chance"": 100,
          ""coins"": 1
        },
        {
          ""random_one"": [
            {
              ""item"": {
                ""prefab"": ""Wood"",
                ""count"": 5
              },
              ""weight"": 3
            },
            {
              ""coins"": 9,
              ""weight"": 1
            }
          ]
        },
        {
          ""choose_one"": [
            {
              ""item"": ""LeatherScraps""
            },
            {
              ""skill_xp"": {
                ""skill"": ""Swords"",
                ""amount"": 2
              }
            }
          ]
        },
        {
          ""flag"": ""lucky""
        },
        {
          ""player_key"": ""boon""
        }
      ]
    }
  ]
}").Catalog.Find("r");
            ResolvedRewards Roll(int choice, params double[] dice) => RewardResolver.Resolve(defs.Rewards, new ScriptedRandom(dice), choice);

            ResolvedRewards a = Roll(0, 0.30, 0.0);
            T.Check(a.Lines.Any(l => l.Name == "Wood" && l.Count == 1), "a 50 % reward is given when the roll is under 50 (0.30)");
            T.Check(a.Lines.Any(l => l.Name == "Coins"), "a 100 % reward is always given");
            T.Check(a.Lines.Any(l => l.Name == "Wood" && l.Count == 5), "random_one: a low roll picks the heavy first option (weight 3 of 4)");
            T.Check(a.Lines.Any(l => l.Name == "LeatherScraps"), "choose_one: option 0");
            T.Check(a.Flags.Contains("lucky"), "a flag reward is a flag, not a grant line");
            T.Check(a.Lines.Any(l => l.Kind == GrantKind.KeyAdd && l.Name == "boon"), "a player key is a grant line");

            ResolvedRewards b = Roll(1, 0.70, 0.99, 0.0);
            T.Check(!b.Lines.Any(l => l.Name == "Wood" && l.Count == 1), "a 50 % reward is not given when the roll is 0.70");
            T.Check(b.Lines.Any(l => l.Name == "Coins" && l.Count == 9), "random_one: a high roll picks the light second option");
            T.Check(b.Lines.Any(l => l.Kind == GrantKind.SkillXp && l.Name == "Swords" && l.Amount == 2), "choose_one: option 1");
            T.Check(!b.Lines.Any(l => l.Name == "LeatherScraps"), "and not option 0");

            ResolvedRewards edge = Roll(0, 0.0, 0.75);
            T.Check(edge.Lines.Any(l => l.Name == "Coins" && l.Count == 9), "random_one: a roll of 0.75 lands exactly on the second option (3 of 4)");
            ResolvedRewards just = Roll(0, 0.0, 0.7499);
            T.Check(just.Lines.Any(l => l.Name == "Wood" && l.Count == 5), "and just below it on the first");
            T.Eq(Roll(7, 0.0).Lines.Count(l => l.Kind == GrantKind.SkillXp || l.Name == "LeatherScraps"), 0, "an out-of-range choice gives nothing (the turn-in refuses it first)");

            // a hand-in needs a choice
            var w = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""pick"",
      ""title"": ""P"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar"",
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
      ]
    }
  ]
}");
            CharacterRecord p = w.Player();
            w.Engine.Accept(p, "pick", G, w.Facts);
            w.Engine.Kill(p, "Boar", 0, w.Facts);
            T.Has(w.Engine.TurnIn(p, "pick", G, 0 - 1, w.Facts).Denied, "qst_eng_choose_first", "a hand-in with no choice is refused");   // 9L 2026-12-13: token, was 'Choose'
            T.Has(w.Engine.TurnIn(p, "pick", G, 2, w.Facts).Denied, "qst_eng_choose_first", "an out-of-range choice is refused");   // 9L 2026-12-13: token, was 'Choose'
            Outcome ok = w.Engine.TurnIn(p, "pick", G, 1, w.Facts);
            T.Check(ok.Take != null && ok.Take.MayGive.Count == 1 && ok.Take.MayGive[0].Name == "Coins", "the room check covers only the chosen reward");
            T.Check(w.Engine.Taken(p, ok.Take.Token, true, "", w.Facts).Ok, "completed");
            T.Check(GrantLedger.Unacked(p).Single().Lines.Single().Name == "Coins", "and the chosen reward is what was granted");
            T.Eq(w.Engine.BuildDialog(w.Player("Steam_5:5", "Newcomer"), G, w.Facts).Entries.Single().Choices, 2, "the dialog says there are two to choose from");
        }

        // ---- chains ---------------------------------------------------------------------------------------------------------------------

        [Case]
        private static void ChainRules()
        {
            T.Section("chains and hand-offs");
            var w = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""first"",
      ""title"": ""First"",
      ""giver"": ""g"",
      ""turn_in"": ""h"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar"",
      ""next"": ""second""
    },
    {
      ""id"": ""second"",
      ""title"": ""Second"",
      ""giver"": ""h"",
      ""requires"": {
        ""completed"": [
          ""first""
        ]
      },
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar"",
      ""next"": ""third"",
      ""handoff"": ""auto""
    },
    {
      ""id"": ""third"",
      ""title"": ""Third"",
      ""giver"": ""g"",
      ""requires"": {
        ""completed"": [
          ""second""
        ]
      },
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar"",
      ""next"": ""fourth"",
      ""handoff"": ""none""
    },
    {
      ""id"": ""fourth"",
      ""title"": ""Fourth"",
      ""giver"": ""g"",
      ""requires"": {
        ""completed"": [
          ""third""
        ]
      },
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar"",
      ""next"": ""gated""
    },
    {
      ""id"": ""gated"",
      ""title"": ""Gated"",
      ""giver"": ""g"",
      ""requires"": {
        ""completed"": [
          ""fourth""
        ],
        ""flag"": [
          ""vip""
        ]
      },
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    }
  ]
}");
            CharacterRecord p = w.Player();
            w.Engine.Accept(p, "first", G, w.Facts);
            w.Engine.Kill(p, "Boar", 0, w.Facts);
            Outcome done = w.Engine.TurnIn(p, "first", H, 0, w.Facts);
            T.Check(done.Ok && p.HasCompleted("first"), "first is handed in at its turn-in NPC");
            ChainOffer offer = p.FindOffer("second");
            T.Check(offer != null && offer.AtGiver == "h", "the next quest waits at the NPC who took the last one in");
            T.Eq(Entries(w.Engine.BuildDialog(p, H, w.Facts)), "second:offer", "that NPC offers it at once");
            T.Check(w.Engine.Decline(p, "second", H).Ok && p.FindOffer("second") != null, "a refused offer waits there");

            T.Check(w.Engine.Accept(p, "second", H, w.Facts).Ok, "it can be accepted at the NPC");
            T.Check(p.FindOffer("second") == null, "and the offer is gone");

            w.Engine.Kill(p, "Boar", 0, w.Facts);
            w.Engine.TurnIn(p, "second", H, 0, w.Facts);
            T.Check(p.HasCompleted("second"), "second is done");
            // second says handoff: auto, so the third is started for the player
            T.Check(p.IsActive("third"), "'handoff: auto' starts the next quest for the player");
            T.Check(p.FindOffer("third") == null, "with no offer left waiting");

            w.Engine.Kill(p, "Boar", 0, w.Facts);
            w.Engine.TurnIn(p, "third", G, 0, w.Facts);
            T.Check(p.HasCompleted("third") && p.FindOffer("fourth") == null && !p.IsActive("fourth"), "'handoff: none' does nothing: the fourth must be taken from its giver");
            T.Eq(Entries(w.Engine.BuildDialog(p, G, w.Facts)), "fourth:offer", "and it is there to take");

            w.Engine.Accept(p, "fourth", G, w.Facts);
            w.Engine.Kill(p, "Boar", 0, w.Facts);
            w.Engine.TurnIn(p, "fourth", G, 0, w.Facts);
            T.Check(p.HasCompleted("fourth") && p.FindOffer("gated") == null, "a next quest the player does not qualify for is not offered");

            // auto hand-off respects the limit
            var full = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""A"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar"",
      ""next"": ""b"",
      ""handoff"": ""auto""
    },
    {
      ""id"": ""b"",
      ""title"": ""B"",
      ""giver"": ""g"",
      ""requires"": {
        ""completed"": [
          ""a""
        ]
      },
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    },
    {
      ""id"": ""x"",
      ""title"": ""X"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    }
  ]
}");
            full.Options.MaxActive = 1;
            CharacterRecord q = full.Player();
            full.Engine.Accept(q, "a", G, full.Facts);
            full.Engine.AdminGive(q, "x", full.Facts);   // an admin may go over the limit
            full.Engine.Kill(q, "Boar", 0, full.Facts);
            full.Engine.TurnIn(q, "a", G, 0, full.Facts);
            T.Check(q.HasCompleted("a") && !q.IsActive("b"), "an automatic hand-off still respects the most quests a player may hold");

            // a hand-off to a quest that is switched off or gone
            w.Engine.Catalog = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""first"",
      ""title"": ""F"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    }
  ]
}").Catalog;
            CharacterRecord r = w.Player("Steam_7:7", "Seven");
            r.ChainOffers.Add(new ChainOffer { QuestId = "vanished", AtGiver = "h" });
            Dictionary<string, Outcome> changed = w.Engine.ApplyCatalogChange(w.Facts);
            T.Check(r.ChainOffers.Count == 0 && changed.ContainsKey(r.Key), "an offer for a quest that left the files is dropped at the reload");
        }

        // ---- time limits ----------------------------------------------------------------------------------------------------------------

        [Case]
        private static void TimeLimits()
        {
            T.Section("time limits");
            var w = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""timed"",
      ""title"": ""Timed"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": {
        ""creature"": ""Boar"",
        ""count"": 3
      },
      ""time_limit"": ""10m"",
      ""on_fail"": [
        {
          ""set_flag"": ""failed_once""
        },
        {
          ""message"": ""Too slow""
        }
      ]
    }
  ]
}");
            CharacterRecord p = w.Player();
            w.Engine.Accept(p, "timed", G, w.Facts);
            T.Check(p.Active["timed"].ExpiresUtc == w.Clock.Now.AddMinutes(10), "the deadline is set at accept, in real time");
            w.Clock.Advance(599);
            T.Check(!w.Engine.Tick(p, w.Facts).JournalChanged, "a second before the deadline nothing happens");
            w.Clock.Advance(1);
            Outcome o = w.Engine.Tick(p, w.Facts);
            T.Check(!p.IsActive("timed") && o.Notices.Any(n => n.Kind == NoticeKind.Failed && n.QuestId == "timed"), "at the deadline the quest fails");
            T.Check(o.JournalChanged && o.RefreshDialog, "the journal and the dialog change");
            T.Check(p.Flags.Contains("failed_once"), "its on_fail actions ran");
            T.Check(GrantLedger.Unacked(p).Any(g => g.Lines.Any(l => l.Kind == GrantKind.Message && l.Name == "Too slow")), "a message in on_fail travels in a grant");
            T.Check(!p.HasCompleted("timed") && w.Engine.Accept(p, "timed", G, w.Facts).Ok, "a failed quest can be taken again at once: no cooldown");
            T.Eq(w.Engine.BuildJournal(p, null).Active.Single().TimeLeftSeconds, 600, "the journal shows the time left");
            w.Clock.Advance(100);
            T.Eq(w.Engine.BuildJournal(p, null).Active.Single().TimeLeftSeconds, 500, "counting down");
        }

        // ---- retiring -------------------------------------------------------------------------------------------------------------------

        [Case]
        private static void Retiring()
        {
            T.Section("a quest that leaves the files");
            var w = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""old"",
      ""title"": ""Old Quest"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": {
        ""creature"": ""Boar"",
        ""count"": 3
      },
      ""on_abandon"": [
        {
          ""set_flag"": ""abandoned_old""
        }
      ]
    },
    {
      ""id"": ""finished"",
      ""title"": ""Finished"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    }
  ]
}");
            CharacterRecord p = w.Player();
            w.Engine.Accept(p, "old", G, w.Facts);
            w.Engine.Kill(p, "Boar", 0, w.Facts);
            w.Engine.AdminComplete(p, "finished", w.Facts);

            w.Engine.Catalog = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""finished"",
      ""title"": ""Finished"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    },
    {
      ""id"": ""needs_old"",
      ""title"": ""Needs"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""requires"": {
        ""completed"": [
          ""finished""
        ]
      }
    }
  ]
}").Catalog;
            JournalQuest jq = w.Engine.BuildJournal(p, null).Active.Single();
            T.Eq(jq.State, JournalStates.Retired, "the journal shows it as retired");
            T.Eq(jq.Title, "Old Quest", "with the title it had");
            T.Check(jq.Objectives.Count == 1 && jq.Objectives[0].Value == 1, "and its counters");
            w.Engine.Kill(p, "Boar", 0, w.Facts);
            T.Eq(p.Active["old"].Counter("o1"), 1, "it no longer counts kills");
            T.Check(!w.Engine.TurnIn(p, "old", G, 0, w.Facts).Ok, "it cannot be handed in");
            T.Eq(w.Engine.BuildDialog(p, G, w.Facts).Entries.Count(e => e.QuestId == "old"), 0, "no giver lists it");
            T.Check(p.HasCompleted("finished"), "done records still count");
            T.Eq(View(w, p, "needs_old").State, OfferState.Offer, "so a quest that requires a finished one is still offered");
            Outcome ab = w.Engine.Abandon(p, "old");
            T.Check(ab.Ok && !p.IsActive("old"), "it can be abandoned");
            T.Check(!p.Flags.Contains("abandoned_old"), "and no action of a quest that is gone runs");
        }

        // ---- a new version --------------------------------------------------------------------------------------------------------------

        [Case]
        private static void VersionChanges()
        {
            T.Section("a quest whose objectives changed (on_change)");
            string Quest(string onChange, int version, string objectives) =>
                "{ " + Givers + ", \"quests\": [ { \"id\": \"q\", \"title\": \"Q " + version + "\", \"version\": " + version + ", \"giver\": \"g\", \"text\": { \"offer\": \"x\" }, \"on_change\": \""
                + onChange + "\", \"objectives\": [ " + objectives + " ], \"rewards\": [ { \"coins\": 7 } ] } ] }";
            const string v1 = "{ \"id\": \"boars\", \"kill\": { \"creature\": \"Boar\", \"count\": 5 } }, { \"id\": \"necks\", \"kill\": { \"creature\": \"Neck\", \"count\": 2 } }";
            const string v2 = "{ \"id\": \"boars\", \"kill\": { \"creature\": \"Boar\", \"count\": 3 } }, { \"id\": \"trolls\", \"kill\": { \"creature\": \"Greydwarf\", \"count\": 4 } }";

            CharacterRecord Prepare(World w)
            {
                CharacterRecord c = w.Player();
                w.Engine.Accept(c, "q", G, w.Facts);
                for (int i = 0; i < 4; i++) w.Engine.Kill(c, "Boar", 0, w.Facts);
                w.Engine.Kill(c, "Neck", 0, w.Facts);
                return c;
            }

            // keep
            var wk = new World(Quest("keep", 1, v1));
            CharacterRecord k = Prepare(wk);
            wk.Engine.Catalog = Fixtures.Load(Quest("keep", 2, v2)).Catalog;
            Dictionary<string, Outcome> r = wk.Engine.ApplyCatalogChange(wk.Facts);
            T.Check(r.ContainsKey(k.Key), "the character is told");
            T.Eq(k.Active["q"].Version, 2, "the version moves on");
            T.Eq(k.Active["q"].Counter("boars"), 3, "keep: progress is cut down to the new count (4 of 5 becomes 3 of 3)");
            T.Eq(k.Active["q"].Counter("trolls"), 0, "keep: a new objective starts at 0");
            T.Check(!k.Active["q"].Objectives.ContainsKey("necks"), "keep: a removed objective is dropped");
            T.Check(!k.Active["q"].Ready, "ready is worked out again (the trolls are still to do)");
            T.Eq(k.Active["q"].Title, "Q 2", "and the stored title follows");

            // restart
            var wr = new World(Quest("restart", 1, v1));
            CharacterRecord rs = Prepare(wr);
            wr.Engine.Catalog = Fixtures.Load(Quest("restart", 2, v2)).Catalog;
            wr.Engine.ApplyCatalogChange(wr.Facts);
            T.Check(rs.Active["q"].Counter("boars") == 0 && rs.Active["q"].Counter("trolls") == 0, "restart: everything goes back to 0");

            // complete
            var wc = new World(Quest("complete", 1, v1));
            CharacterRecord cp = Prepare(wc);
            wc.Engine.Catalog = Fixtures.Load(Quest("complete", 2, v2)).Catalog;
            Dictionary<string, Outcome> rc = wc.Engine.ApplyCatalogChange(wc.Facts);
            T.Check(!cp.IsActive("q") && cp.HasCompleted("q"), "complete: the quest is counted as finished");
            T.Check(GrantLedger.Unacked(cp).Any(g => g.Lines.Any(l => l.Name == "Coins" && l.Count == 7)), "and its reward is granted");
            T.Check(rc[cp.Key].Notices.Any(n => n.Kind == NoticeKind.Info), "the player is told");

            // abandon
            var wa = new World(Quest("abandon", 1, v1));
            CharacterRecord ab = Prepare(wa);
            wa.Engine.Catalog = Fixtures.Load(Quest("abandon", 2, v2)).Catalog;
            Dictionary<string, Outcome> ra = wa.Engine.ApplyCatalogChange(wa.Facts);
            T.Check(!ab.IsActive("q") && !ab.HasCompleted("q"), "abandon: it is removed, with no cooldown and no credit");
            T.Check(ra[ab.Key].Notices.Any(n => n.Kind == NoticeKind.Info && n.Text.StartsWith("qst_eng_changed_removed|")), "and the player is told");   // 9L 2026-12-13: token, was 'removed' (it passed by luck: the token's name holds the word)

            // an unchanged version touches nothing
            var wn = new World(Quest("keep", 1, v1));
            CharacterRecord same = Prepare(wn);
            wn.Engine.Catalog = Fixtures.Load(Quest("keep", 1, v1)).Catalog;
            T.Eq(wn.Engine.ApplyCatalogChange(wn.Facts).Count, 0, "the same version: nobody is touched");
            T.Eq(same.Active["q"].Counter("boars"), 4, "and progress stays");
        }

        // ---- renames --------------------------------------------------------------------------------------------------------------------

        [Case]
        private static void Renames()
        {
            T.Section("renamed quests keep their records");
            var w = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""old_name"",
      ""title"": ""Old"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    },
    {
      ""id"": ""old_done"",
      ""title"": ""Done"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar"",
      ""repeat"": {
        ""after"": ""1h""
      }
    }
  ]
}");
            CharacterRecord p = w.Player();
            w.Engine.Accept(p, "old_name", G, w.Facts);
            w.Engine.Kill(p, "Boar", 0, w.Facts);
            w.Engine.AdminComplete(p, "old_done", w.Facts);
            p.Done["new_done"] = new DoneRecord { Count = 2, FirstUtc = w.Clock.Now.AddDays(-9), LastUtc = w.Clock.Now.AddDays(-8) };
            p.ChainOffers.Add(new ChainOffer { QuestId = "old_done", AtGiver = "g" });
            p.Tracked = "old_name";

            w.Engine.Catalog = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""new_name"",
      ""title"": ""New"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar"",
      ""renamed_from"": [
        ""old_name""
      ]
    },
    {
      ""id"": ""new_done"",
      ""title"": ""Done"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar"",
      ""renamed_from"": [
        ""old_done""
      ],
      ""repeat"": {
        ""after"": ""1h""
      }
    }
  ]
}").Catalog;
            w.Engine.ApplyCatalogChange(w.Facts);
            T.Check(!p.IsActive("old_name") && p.IsActive("new_name"), "an active quest moves to its new id");
            T.Eq(p.Active["new_name"].Id, "new_name", "its record's own id follows");
            T.Eq(p.Active["new_name"].Counter("o1"), 1, "with its progress");
            T.Eq(p.Tracked, "new_name", "and the tracked quest follows");
            T.Check(!p.Done.ContainsKey("old_done") && p.Done["new_done"].Count == 3, "done records move and merge: 2 + 1 = 3");
            T.Eq(p.Done["new_done"].FirstUtc, w.Clock.Now.AddDays(-9), "the earliest first time is kept");
            T.Check(p.ChainOffers.Single().QuestId == "new_done", "a waiting offer follows too");

            // validator: renamed_from naming a live quest is an error
            LoadResult bad = Fixtures.Load(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""A"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""renamed_from"": [
        ""b""
      ]
    },
    {
      ""id"": ""b"",
      ""title"": ""B"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    }
  ]
}");
            T.Check(bad.Diagnostics.Items.Any(d => d.Severity == Severity.Error && d.Message.Contains("renamed_from")), "renamed_from naming a quest that exists is an error");
        }

        // ---- abandoning -----------------------------------------------------------------------------------------------------------------

        [Case]
        private static void Abandoning()
        {
            T.Section("abandoning");
            var w = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""A"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar"",
      ""on_abandon"": [
        {
          ""set_flag"": ""gave_up""
        }
      ]
    },
    {
      ""id"": ""b"",
      ""title"": ""B"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    }
  ]
}");
            CharacterRecord p = w.Player();
            w.Engine.Accept(p, "a", G, w.Facts);
            w.Engine.Accept(p, "b", G, w.Facts);
            T.Eq(p.Tracked, "a", "a is tracked");
            Outcome o = w.Engine.Abandon(p, "a");
            T.Check(o.Ok && !p.IsActive("a") && o.JournalChanged, "abandoned");
            T.Check(o.Notices.Any(n => n.Kind == NoticeKind.Abandoned), "with a notice");
            T.Check(p.Flags.Contains("gave_up"), "on_abandon ran");
            T.Eq(p.Tracked, "b", "the tracker moves to the other quest");
            T.Check(!p.HasCompleted("a"), "it was not counted as done");
            T.Check(w.Engine.Accept(p, "a", G, w.Facts).Ok, "and can be taken again at once: no cooldown");
            T.Check(!w.Engine.Abandon(p, "a-zzz").Ok, "abandoning a quest you are not on is refused");
            T.Check(w.Engine.Track(p, "b", true).Ok && p.Tracked == "b", "tracking");
            T.Check(!w.Engine.Track(p, "nope", true).Ok, "tracking a quest you are not on is refused");
            w.Engine.Track(p, "b", false);
            T.Check(p.Tracked == null, "untracking");
        }

        // ---- admin ----------------------------------------------------------------------------------------------------------------------

        [Case]
        private static void AdminOps()
        {
            T.Section("admin operations");
            var w = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""gated"",
      ""title"": ""Gated"",
      ""giver"": ""g"",
      ""requires"": {
        ""flag"": [
          ""never""
        ]
      },
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar"",
      ""rewards"": [
        {
          ""coins"": 3
        }
      ]
    },
    {
      ""id"": ""broken"",
      ""title"": ""Broken"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""next"": ""ghost""
    }
  ]
}");
            CharacterRecord p = w.Player();
            T.Check(w.Engine.AdminGive(p, "gated", w.Facts).Ok && p.IsActive("gated"), "give ignores the gates");
            T.Check(!w.Engine.AdminGive(p, "gated", w.Facts).Ok, "but not twice");
            T.Check(!w.Engine.AdminGive(p, "nothing", w.Facts).Ok, "an unknown quest is refused");
            Outcome broken = w.Engine.AdminGive(p, "broken", w.Facts);
            T.Check(!broken.Ok && broken.Denied.Contains("switched off"), "a switched-off quest is refused, with the reason");
            T.Check(w.Engine.AdminComplete(p, "gated", w.Facts).Ok && p.HasCompleted("gated"), "complete finishes it, rewards and all");
            T.Check(GrantLedger.Unacked(p).Any(g => g.Lines.Any(l => l.Name == "Coins" && l.Count == 3)), "with its grant");
            T.Check(w.Engine.AdminReset(p, "gated").Ok && !p.HasCompleted("gated"), "reset forgets it");
            T.Check(!w.Engine.AdminReset(p, "gated").Ok, "and says so when there is nothing to forget");
            w.Engine.AdminGive(p, "gated", w.Facts);
            w.Engine.AdminResetAll(p);
            T.Check(p.Active.Count == 0 && p.Done.Count == 0, "reset all");
            w.Engine.AdminFlag(p, "x", true);
            T.Check(p.Flags.Contains("x"), "set a flag");
            w.Engine.AdminFlag(p, "x", false);
            T.Check(!p.Flags.Contains("x"), "clear it");
        }

        // ---- actions --------------------------------------------------------------------------------------------------------------------

        [Case]
        private static void ActionRules()
        {
            T.Section("actions");
            var w = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""starter"",
      ""title"": ""Starter"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar"",
      ""on_accept"": [
        {
          ""set_flag"": ""started""
        },
        {
          ""give_quest"": ""gated""
        },
        {
          ""give_quest"": {
            ""id"": ""forced"",
            ""force"": true
          }
        },
        {
          ""give_quest"": ""plain""
        },
        {
          ""message"": ""Off you go""
        },
        {
          ""add_player_key"": ""scout""
        },
        {
          ""give_item"": {
            ""prefab"": ""Wood"",
            ""count"": 2
          }
        },
        {
          ""add_pin"": {
            ""place"": ""Gate""
          }
        }
      ],
      ""on_complete"": [
        {
          ""complete_quest"": ""plain""
        },
        {
          ""abandon_quest"": ""forced""
        },
        {
          ""clear_flag"": ""started""
        },
        {
          ""notice"": ""Well done""
        }
      ]
    },
    {
      ""id"": ""gated"",
      ""title"": ""Gated"",
      ""giver"": ""g"",
      ""requires"": {
        ""flag"": [
          ""never""
        ]
      },
      ""kill"": ""Boar""
    },
    {
      ""id"": ""forced"",
      ""title"": ""Forced"",
      ""giver"": ""g"",
      ""requires"": {
        ""flag"": [
          ""never""
        ]
      },
      ""kill"": ""Boar""
    },
    {
      ""id"": ""plain"",
      ""title"": ""Plain"",
      ""giver"": ""g"",
      ""kill"": ""Boar""
    }
  ]
}");
            CharacterRecord p = w.Player();
            Outcome o = w.Engine.Accept(p, "starter", G, w.Facts);
            T.Check(p.Flags.Contains("started"), "set_flag runs at once");
            T.Check(!p.IsActive("gated"), "give_quest respects the target's gates");
            T.Check(p.IsActive("forced"), "give_quest with force: true does not");
            T.Check(p.IsActive("plain"), "give_quest to an eligible quest starts it");
            Grant g = GrantLedger.Unacked(p).Single();
            T.Check(g.Lines.Any(l => l.Kind == GrantKind.Message && l.Name == "Off you go"), "a message travels in the grant");
            T.Check(g.Lines.Any(l => l.Kind == GrantKind.KeyAdd && l.Name == "scout"), "a player key too");
            T.Check(g.Lines.Any(l => l.Kind == GrantKind.Item && l.Name == "Wood" && l.Count == 2), "and an item");
            T.Eq(g.QuestId, "starter", "all from the quest that ran them");

            w.Engine.Kill(p, "Boar", 0, w.Facts);
            Outcome done = Complete(w, p, "starter", G);
            T.Check(!p.IsActive("plain") && p.HasCompleted("plain"), "complete_quest finishes another active quest");
            T.Check(!p.IsActive("forced") && !p.HasCompleted("forced"), "abandon_quest removes one without credit");
            T.Check(!p.Flags.Contains("started"), "clear_flag runs");
            T.Check(done.Notices.Any(n => n.Kind == NoticeKind.Info && n.Text == "Well done"), "a notice action says its text at once");

            // actions that start each other do not run for ever
            var sb = new System.Text.StringBuilder("{ " + Givers + ", \"quests\": [ ");
            for (int i = 1; i <= 8; i++)
                sb.Append($"{{ \"id\": \"q{i}\", \"title\": \"Q{i}\", \"giver\": \"g\", \"kill\": \"Boar\", \"on_accept\": [ {{ \"give_quest\": \"q{i + 1}\" }} ] }}, ");
            sb.Append("{ \"id\": \"q9\", \"title\": \"Q9\", \"giver\": \"g\", \"kill\": \"Boar\" } ] }");
            var chain = new World(sb.ToString());
            CharacterRecord c = chain.Player();
            Outcome started = chain.Engine.AdminGive(c, "q1", chain.Facts);
            T.Check(c.IsActive("q1") && c.IsActive("q5"), "a few levels of give_quest run");
            T.Check(!c.IsActive("q9"), "but not all the way down");
            T.Check(started.Log.Any(l => l.Contains("too deep")), "and the stop is logged");

            // two quests that complete each other
            var loop = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""a"",
      ""title"": ""A"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""on_complete"": [
        {
          ""complete_quest"": ""b""
        }
      ]
    },
    {
      ""id"": ""b"",
      ""title"": ""B"",
      ""giver"": ""g"",
      ""kill"": ""Boar"",
      ""on_complete"": [
        {
          ""complete_quest"": ""a""
        }
      ]
    }
  ]
}");
            CharacterRecord l = loop.Player();
            loop.Engine.AdminGive(l, "a", loop.Facts);
            loop.Engine.AdminGive(l, "b", loop.Facts);
            loop.Engine.AdminComplete(l, "a", loop.Facts);
            T.Check(l.HasCompleted("a") && l.HasCompleted("b") && l.Active.Count == 0, "two quests that complete each other settle, each once");
            T.Eq(l.Done["a"].Count, 1, "a was counted once");
        }

        [Case]
        private static void AutoAccept()
        {
            T.Section("quests that start by themselves");
            var w = new World(@"{
  ""givers"": {
    ""g"": {
      ""npc"": ""g.npc""
    },
    ""h"": {
      ""npc"": ""h.npc""
    }
  },
  ""quests"": [
    {
      ""id"": ""welcome"",
      ""title"": ""Welcome"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar"",
      ""auto_accept"": ""first_spawn""
    },
    {
      ""id"": ""gated"",
      ""title"": ""Gated"",
      ""requires"": {
        ""flag"": [
          ""vip""
        ]
      },
      ""kill"": ""Boar"",
      ""auto_accept"": ""first_spawn""
    },
    {
      ""id"": ""manual"",
      ""title"": ""Manual"",
      ""giver"": ""g"",
      ""text"": {
        ""offer"": ""x""
      },
      ""kill"": ""Boar""
    }
  ]
}");
            CharacterRecord p = w.Player();
            Outcome o = w.Engine.AutoAcceptFirstSpawn(p, w.Facts);
            T.Check(p.IsActive("welcome") && !p.IsActive("gated") && !p.IsActive("manual"), "only the eligible first_spawn quest starts");
            T.Check(o.JournalChanged, "the journal changes");
            T.Eq(w.Engine.AutoAcceptFirstSpawn(p, w.Facts).Notices.Count, 0, "a second spawn starts nothing again");
            w.Engine.AdminComplete(p, "welcome", w.Facts);
            w.Engine.AutoAcceptFirstSpawn(p, w.Facts);
            T.Check(!p.IsActive("welcome"), "a finished one-time quest is not started again");
            p.Flags.Add("vip");
            w.Engine.AutoAcceptFirstSpawn(p, w.Facts);
            T.Check(p.IsActive("gated"), "and a gate that opens later lets the quest start");
        }

        // ---- the journal ----------------------------------------------------------------------------------------------------------------

        [Case]
        private static void Journal()
        {
            T.Section("the journal");
            World w = World.Shipped();
            CharacterRecord p = w.Player();
            w.Engine.Accept(p, "meadowstead_herald_news", Fixtures.Herald, w.Facts);
            w.Engine.Accept(p, "meadowstead_tanner_hides", Fixtures.Tanner, w.Facts);
            JournalState j = w.Engine.BuildJournal(p, id => id == "meadowstead.herald" ? "Sigrid the Herald" : id);
            T.Eq(j.Active.Count, 2, "two active quests");
            T.Eq(j.MaxActive, 10, "ten at most");
            T.Eq(j.Tracked, "meadowstead_herald_news", "the first is tracked");
            JournalQuest news = j.Active.First(q => q.Id == "meadowstead_herald_news");
            T.Eq(news.State, JournalStates.Active, "active");
            T.Eq(news.GiverName, "Sigrid the Herald", "the giver's name from the NPC list");
            T.Eq(news.TurnInName, "The Huntmaster", "who takes it in");
            T.Eq(j.Active.First(q => q.Id == "meadowstead_tanner_hides").State, JournalStates.Ready, "a collect-only quest is ready at once");
            T.Eq(news.TimeLeftSeconds, -1, "no time limit");
            w.Engine.Talk(p, Fixtures.Huntmaster, w.Facts);
            T.Eq(w.Engine.BuildJournal(p, null).Active.First(q => q.Id == "meadowstead_herald_news").State, JournalStates.Ready, "ready after the talk");

            w.Engine.AdminComplete(p, "meadowstead_huntmaster_boars", w.Facts);
            JournalState after = w.Engine.BuildJournal(p, null);
            JournalDone done = after.Done.Single(d => d.Id == "meadowstead_huntmaster_boars");
            T.Check(done.Times == 1 && done.CooldownSeconds == 1800, "the done list shows the times and the wait");
            w.Clock.Advance(1800);
            T.Eq(w.Engine.BuildJournal(p, null).Done.Single(d => d.Id == "meadowstead_huntmaster_boars").CooldownSeconds, -1, "and no wait once it is over");
        }

        // ---- vq why ---------------------------------------------------------------------------------------------------------------------

        [Case]
        private static void Why()
        {
            T.Section("vq why");
            World w = World.Shipped();
            CharacterRecord p = w.Player();
            string hidden = w.Engine.Why(p, "meadowstead_huntmaster_boars", w.Facts);
            T.Has(hidden, "[FAIL]", "a hidden quest shows the requirement that fails");
            T.Has(hidden, "completed: meadowstead_herald_news", "and names it");
            T.Has(hidden, "offer state: Hidden", "and the offer state");
            T.Has(hidden, "givers:", "the givers are listed");
            w.Engine.Accept(p, "meadowstead_herald_news", Fixtures.Herald, w.Facts);
            string active = w.Engine.Why(p, "meadowstead_herald_news", w.Facts);
            T.Has(active, "ACTIVE", "an active quest says so");
            T.Has(active, "meet: ", "with its objectives");
            T.Has(w.Engine.Why(p, "no_such", w.Facts), "No quest called", "an unknown id");
            w.Engine.AdminComplete(p, "meadowstead_herald_news", w.Facts);
            T.Has(w.Engine.Why(p, "meadowstead_herald_news", w.Facts), "Closed", "a finished one-time quest is closed");
            T.Has(w.Engine.Why(p, "meadowstead_herald_news", w.Facts), "finished 1x", "and the count");
        }
    }
}
