using System;
using System.Collections.Generic;
using System.Text;

namespace QuestMod.Quests
{
    // The checks for the quest reader that need no game: the facade's pinned JSON (copied from the VALtimaOnline repo's ApiTests, which pins
    // the exact text the facade produces), the cases its additions introduced (credit, label-only choice options), and documents that are
    // wrong in every way a document can be. Pure C#, so it runs three places: in the offline harness while the reader is written, from
    // quest_check in the game, and nowhere else.
    //
    // The two pinned documents are quoted, not paraphrased. If the peer changes the facade's text, their own test fails first; this copy
    // then tells us whether the reader still agrees with the old text, which is the half of the contract only we can check.
    internal static class QuestSelfTest
    {
        // ApiTests.JournalSnapshot's `expected`: two ready quests, one tracked, one finished.
        private const string PinnedJournal =
            "{\"v\":1,\"maxActive\":10,\"tracked\":\"meadowstead_herald_news\",\"active\":["
            + "{\"id\":\"meadowstead_herald_news\",\"title\":\"News for the Huntmaster\",\"state\":\"ready\","
            + "\"giver\":{\"npc\":\"meadowstead.herald\",\"name\":\"Sigrid the Herald\",\"town\":\"meadowstead\"},"
            + "\"turnIn\":{\"npc\":null,\"name\":\"The Huntmaster\",\"hint\":null},"
            + "\"text\":\"The Huntmaster keeps to the hunting lodge at the edge of the meadow. Go and tell him the Herald sent you.\","
            + "\"objectives\":[{\"id\":\"meet\",\"kind\":\"talk\",\"label\":\"The Huntmaster\",\"have\":1,\"need\":1,\"done\":true}],"
            + "\"timeLeftS\":null,\"rewards\":[{\"kind\":\"item\",\"prefab\":\"Coins\",\"label\":\"Coins\",\"count\":10}]},"
            + "{\"id\":\"meadowstead_tanner_hides\",\"title\":\"Hides for the Drying Racks\",\"state\":\"ready\","
            + "\"giver\":{\"npc\":\"meadowstead.tanner\",\"name\":\"Tove the Tanner\",\"town\":\"meadowstead\"},"
            + "\"turnIn\":{\"npc\":null,\"name\":\"The Tanner\",\"hint\":null},"
            + "\"text\":\"Five hides, no fewer. You will find the deer grazing out on the open meadow.\","
            + "\"objectives\":[{\"id\":\"hides\",\"kind\":\"collect\",\"label\":\"DeerHide\",\"have\":3,\"need\":5,\"done\":false}],"
            + "\"timeLeftS\":null,\"rewards\":[{\"kind\":\"item\",\"prefab\":\"Coins\",\"label\":\"Coins\",\"count\":40}]}],"
            + "\"done\":[{\"id\":\"meadowstead_huntmaster_boars\",\"title\":\"Boars in the Barley\",\"times\":1}]}";

        // ApiTests.DialogSnapshot's `expected`: an offer, with the player's title.
        private const string PinnedOffer =
            "{\"v\":1,\"npc\":{\"id\":\"meadowstead.herald\",\"name\":\"Sigrid the Herald\",\"role\":\"Herald\",\"town\":\"meadowstead\"},"
            + "\"playerTitle\":\"Seasoned Hunter\",\"nothingText\":null,\"entries\":[{\"quest\":\"meadowstead_herald_news\",\"state\":\"offer\","
            + "\"title\":\"News for the Huntmaster\",\"text\":\"Welcome to Meadowstead, traveller. The Huntmaster is short of hands this season, and my legs are too old to carry word to the lodge. "
            + "Would you go and tell him the Herald sent you?\",\"refuse\":\"No trouble. I will find another pair of boots for it.\","
            + "\"objectives\":[{\"id\":\"meet\",\"kind\":\"talk\",\"label\":\"The Huntmaster\",\"have\":0,\"need\":1,\"done\":false}],"
            + "\"rewards\":[{\"kind\":\"item\",\"prefab\":\"Coins\",\"label\":\"Coins\",\"count\":10}],\"choice\":false}]}";

        // A giver with nothing to offer: no entries, no title, a line to say instead.
        private const string NothingToOffer =
            "{\"v\":1,\"npc\":{\"id\":\"meadowstead.huntmaster\",\"name\":\"The Huntmaster\",\"role\":\"Huntmaster\",\"town\":\"meadowstead\"},"
            + "\"playerTitle\":null,\"nothingText\":\"I have no work for you today.\",\"entries\":[]}";

        // The shapes ApiTests builds with a second world: a report with a choice of two items, a locked entry, a cooldown entry; and the
        // peer's 2026-10-11 additions: "credit", and a choice whose options are sides to take (kind flag, a label and nothing else).
        private const string MixedDialog =
            "{\"v\":1,\"npc\":{\"id\":\"g.npc\",\"name\":\"Gee\",\"role\":\"\",\"town\":\"\"},\"playerTitle\":null,\"nothingText\":null,\"entries\":["
            + "{\"quest\":\"rep\",\"state\":\"report\",\"title\":\"Report\",\"text\":\"Well done\",\"objectives\":[],"
            + "\"rewards\":[{\"kind\":\"choose\",\"options\":[{\"kind\":\"item\",\"prefab\":\"Wood\",\"label\":\"Wood\",\"count\":10},{\"kind\":\"item\",\"prefab\":\"Coins\",\"label\":\"Coins\",\"count\":5}]}],"
            + "\"choice\":true,\"choices\":2},"
            + "{\"quest\":\"lock\",\"state\":\"locked\",\"title\":\"Locked\",\"reason\":\"You need the flag vip.\"},"
            + "{\"quest\":\"cool\",\"state\":\"cooldown\",\"title\":\"Cool\",\"timeLeftS\":3600},"
            + "{\"quest\":\"tribes_i001e_the_tribes_united\",\"state\":\"report\",\"title\":\"The Tribes United\",\"text\":\"Choose a side.\",\"credit\":\"Nomadicwar\","
            + "\"objectives\":[{\"id\":\"o\",\"kind\":\"talk\",\"label\":\"The King's Astronomer\",\"have\":1,\"need\":1,\"done\":true}],"
            + "\"rewards\":[{\"kind\":\"choose\",\"options\":[{\"kind\":\"flag\",\"label\":\"Stand with the clans\"},{\"kind\":\"key\",\"label\":\"Take the key\"},{\"kind\":\"boost\",\"label\":\"Stand with the fire-priests\"}]}],"
            + "\"choice\":true,\"choices\":3}]}";

        // What ApiTests builds for a retired quest and one the client has no view of yet (counters only), plus a timed quest with an author, a
        // reward under 100 percent, a random reward and a reward kind that does not exist yet.
        private const string OddJournal =
            "{\"v\":1,\"maxActive\":10,\"tracked\":null,\"active\":["
            + "{\"id\":\"gone\",\"title\":\"Old Quest\",\"state\":\"retired\",\"giver\":{\"npc\":null,\"name\":null,\"town\":null},\"turnIn\":{\"npc\":null,\"name\":null,\"hint\":null},"
            + "\"text\":\"This quest is no longer available. You can abandon it.\",\"objectives\":[{\"id\":\"o1\",\"kind\":\"\",\"label\":\"o1\",\"have\":2,\"need\":2,\"done\":false}],"
            + "\"timeLeftS\":null,\"rewards\":[]},"
            + "{\"id\":\"timed\",\"title\":\"Against the Clock\",\"state\":\"active\",\"giver\":{\"npc\":\"x\",\"name\":\"X\",\"town\":\"t\"},"
            + "\"turnIn\":{\"npc\":null,\"name\":\"Y\",\"hint\":\"the north gate\"},\"text\":\"Hurry\","
            + "\"objectives\":[{\"id\":\"a\",\"kind\":\"kill\",\"label\":\"Boar\",\"have\":1,\"need\":5,\"done\":false}],\"timeLeftS\":600,"
            + "\"rewards\":[{\"kind\":\"item\",\"prefab\":\"Coins\",\"label\":\"Coins\",\"count\":3,\"chance\":25},"
            + "{\"kind\":\"random\",\"options\":[{\"kind\":\"item\",\"prefab\":\"Wood\",\"label\":\"Wood\",\"count\":1},{\"kind\":\"skill_xp\",\"skill\":\"Swords\",\"label\":\"Swords\",\"amount\":50}]},"
            + "{\"kind\":\"mystery\"}],\"credit\":\"Nomadicwar\"}],\"done\":[]}";

        private static int _failed;
        private static int _passed;
        private static Action<string> _say;

        private static void Check(string what, bool ok, string detail = null)
        {
            if (ok) _passed++; else _failed++;
            _say((ok ? "  ok    " : "  FAIL  ") + what + (!ok && detail != null ? "  (" + detail + ")" : ""));
        }

        // Returns the number of failed checks.
        public static int Run(Action<string> say)
        {
            _say = say;
            _failed = 0;
            _passed = 0;

            // The checks compare the windows' words with their English text, whatever language the game is in (9L: a developer check).
            QuestText.EnglishOnly = true;
            try
            {
                Journal();
                Dialog();
                Text();
                Pins();
                Hostile();
            }
            finally
            {
                QuestText.EnglishOnly = false;
            }

            say($"questcheck (offline): {_passed} passed, {_failed} failed");
            return _failed;
        }

        // ---- the journal ---------------------------------------------------------------------------------------------------------------

        private static void Journal()
        {
            _say("questcheck: the journal");

            bool ok = QuestJson.TryParseJournal(PinnedJournal, out QuestJournal j, out string error);
            Check("the pinned journal is read", ok && j != null, error);
            if (!ok) return;

            Check("two active quests, ten allowed", j.Active.Count == 2 && j.MaxActive == 10);
            Check("the tracked quest is named and found", j.Tracked == "meadowstead_herald_news" && j.TrackedQuest != null && j.TrackedQuest.Title == "News for the Huntmaster");

            JournalQuest news = j.Find("meadowstead_herald_news");
            Check("a quest's id, title, state", news != null && news.Id == "meadowstead_herald_news" && news.Title == "News for the Huntmaster" && news.State == "ready" && news.IsReady);
            Check("its giver and its turn-in", news != null && news.GiverName == "Sigrid the Herald" && news.GiverTown == "meadowstead" && news.TurnInName == "The Huntmaster" && news.TurnInHint == "");
            Check("its text", news != null && news.Text.StartsWith("The Huntmaster keeps"));
            Check("a null time limit is no limit", news != null && news.TimeLeftS == -1);
            Check("a talk objective, done", news != null && news.Objectives.Count == 1 && news.Objectives[0].Kind == "talk" && news.Objectives[0].Done && news.Objectives[0].Have == 1 && news.Objectives[0].Need == 1);
            Check("a reward: item, label, count", news != null && news.Rewards.Count == 1 && news.Rewards[0].Kind == "item" && news.Rewards[0].Label == "Coins" && news.Rewards[0].Count == 10 && news.Rewards[0].Chance == 100);

            JournalQuest hides = j.Find("meadowstead_tanner_hides");
            QuestObjective h = hides != null && hides.Objectives.Count == 1 ? hides.Objectives[0] : null;
            Check("a collect objective: three of five, not done", h != null && h.Kind == "collect" && h.Have == 3 && h.Need == 5 && !h.Done);
            Check("and its bar is three fifths", h != null && Math.Abs(h.Fraction - 0.6f) < 0.001f);

            Check("the finished list: id, title, times", j.Done.Count == 1 && j.Done[0].Id == "meadowstead_huntmaster_boars" && j.Done[0].Title == "Boars in the Barley" && j.Done[0].Times == 1);

            ok = QuestJson.TryParseJournal(OddJournal, out QuestJournal odd, out error);
            Check("a journal with a retired quest, a timed one and odd rewards is read", ok && odd != null && odd.Active.Count == 2, error);
            if (!ok) return;

            Check("nothing tracked (null) is the empty id", odd.Tracked == "" && odd.TrackedQuest == null);
            JournalQuest gone = odd.Find("gone");
            Check("a retired quest says so", gone != null && gone.IsRetired && gone.Title == "Old Quest");
            Check("and its objective is a raw counter, without a target", gone != null && gone.Objectives.Count == 1 && gone.Objectives[0].IsRawCounter && QuestText.Count(gone.Objectives[0]) == "2" && gone.Objectives[0].Fraction == 0f);

            JournalQuest timed = odd.Find("timed");
            Check("a time limit in seconds", timed != null && timed.TimeLeftS == 600 && QuestText.Duration(timed.TimeLeftS) == "10 min");
            Check("the author of a quest", timed != null && timed.Credit == "Nomadicwar" && QuestText.Credit(timed.Credit) == "Quest by Nomadicwar");
            Check("a turn-in hint", timed != null && timed.TurnInName == "Y" && timed.TurnInHint == "the north gate");
            Check("a reward under 100 percent keeps its chance", timed != null && timed.Rewards.Count == 3 && timed.Rewards[0].Chance == 25);
            Check("a random reward keeps its options", timed != null && timed.Rewards[1].Kind == "random" && timed.Rewards[1].Options.Count == 2 && timed.Rewards[1].Options[1].Kind == "skill_xp");
            Check("a reward kind nobody has heard of is kept, and drawn as something", timed != null && timed.Rewards[2].Kind == "mystery" && QuestText.Reward(timed.Rewards[2]) == "something");
        }

        // ---- the dialog ----------------------------------------------------------------------------------------------------------------

        private static void Dialog()
        {
            _say("questcheck: the dialog");

            bool ok = QuestJson.TryParseDialog(PinnedOffer, out QuestDialog d, out string error);
            Check("the pinned offer is read", ok && d != null, error);
            if (!ok) return;

            Check("the NPC: id, name, role, town", d.NpcId == "meadowstead.herald" && d.NpcName == "Sigrid the Herald" && d.NpcRole == "Herald" && d.NpcTown == "meadowstead");
            Check("the player's title, and no nothing-to-say line", d.PlayerTitle == "Seasoned Hunter" && d.NothingText == "");

            DialogEntry offer = d.Entries.Count == 1 ? d.Entries[0] : null;
            Check("one entry, an offer", offer != null && offer.State == "offer" && offer.QuestId == "meadowstead_herald_news" && offer.Title == "News for the Huntmaster");
            Check("its text and the line for a refusal", offer != null && offer.Text.StartsWith("Welcome to Meadowstead") && offer.Refuse == "No trouble. I will find another pair of boots for it.");
            Check("its objective is not done, so the quest is not yet reportable", offer != null && offer.Objectives.Count == 1 && !offer.Objectives[0].Done && !offer.AllObjectivesDone);
            Check("no choice of reward", offer != null && !offer.Choice && offer.Choices == 0 && offer.Chooser == null);
            Check("no author", offer != null && offer.Credit == "");

            ok = QuestJson.TryParseDialog(NothingToOffer, out QuestDialog nothing, out error);
            Check("a giver with nothing to offer", ok && nothing.Entries.Count == 0 && nothing.NothingText == "I have no work for you today." && nothing.PlayerTitle == "", error);

            ok = QuestJson.TryParseDialog(MixedDialog, out QuestDialog mixed, out error);
            Check("a dialog with a report, a lock, a cooldown and a side to take is read", ok && mixed.Entries.Count == 4, error);
            if (!ok) return;

            DialogEntry rep = mixed.Entries[0];
            Check("a report with a choice of two items", rep.State == "report" && rep.Choice && rep.Choices == 2 && rep.Chooser != null && rep.Chooser.Options.Count == 2);
            Check("the second option is the one TurnIn index 1 means", rep.Chooser != null && rep.Chooser.Options[1].Label == "Coins" && rep.Chooser.Options[1].Count == 5);
            Check("no objectives means they are all done", rep.AllObjectivesDone);
            Check("a choice is not listed among the rewards in plain", QuestText.RewardsLine(rep.Rewards, true) == "" && QuestText.RewardsLine(rep.Rewards, false) == "your choice of 10 Wood / 5 Coins");

            DialogEntry lk = mixed.Entries[1];
            Check("a locked entry: the reason, and no body", lk.State == "locked" && lk.Reason == "You need the flag vip." && !lk.HasBody && lk.Text == "");

            DialogEntry cd = mixed.Entries[2];
            Check("a cooldown entry: the time left", cd.State == "cooldown" && cd.TimeLeftS == 3600 && QuestText.Duration(cd.TimeLeftS) == "1 h" && !cd.HasBody);

            DialogEntry tribes = mixed.Entries[3];
            Check("the author on a dialog entry", tribes.Credit == "Nomadicwar");
            Check("a choice of sides: three options by position", tribes.Chooser != null && tribes.Chooser.Options.Count == 3 && tribes.Choices == 3);
            Check("flag, key and boost options carry only their label", tribes.Chooser != null
                && tribes.Chooser.Options[0].Kind == "flag" && tribes.Chooser.Options[1].Kind == "key" && tribes.Chooser.Options[2].Kind == "boost"
                && QuestText.Reward(tribes.Chooser.Options[0]) == "Stand with the clans"
                && QuestText.Reward(tribes.Chooser.Options[1]) == "Take the key"
                && QuestText.Reward(tribes.Chooser.Options[2]) == "Stand with the fire-priests");
            Check("a side to take is not a thing to carry (no count, no prefab)", tribes.Chooser != null && tribes.Chooser.Options[0].Prefab == "" && tribes.Chooser.Options[0].Amount == 0);
        }

        // ---- the words -----------------------------------------------------------------------------------------------------------------

        private static void Text()
        {
            _say("questcheck: the words");

            Check("durations", QuestText.Duration(0) == "0 s" && QuestText.Duration(45) == "45 s" && QuestText.Duration(60) == "1 min" && QuestText.Duration(125) == "2 min 5 s"
                && QuestText.Duration(600) == "10 min" && QuestText.Duration(3600) == "1 h" && QuestText.Duration(3900) == "1 h 5 min" && QuestText.Duration(-5) == "0 s",
                QuestText.Duration(0) + "|" + QuestText.Duration(45) + "|" + QuestText.Duration(60) + "|" + QuestText.Duration(125) + "|" + QuestText.Duration(600) + "|" + QuestText.Duration(3600) + "|" + QuestText.Duration(3900));

            var coins = new QuestReward { Kind = "item", Label = "Coins", Prefab = "Coins", Count = 50 };
            var xp = new QuestReward { Kind = "skill_xp", Label = "Swords", Skill = "Swords", Amount = 20 };
            Check("an item: count and name", QuestText.Reward(coins) == "50 Coins");
            Check("skill experience names the skill", QuestText.Reward(xp) == "Swords experience");
            Check("a chance shows as a percentage", QuestText.Reward(new QuestReward { Kind = "item", Label = "Wood", Count = 2, Chance = 25 }) == "2 Wood (25%)");
            Check("an item with no label falls back to its prefab", QuestText.Reward(new QuestReward { Kind = "item", Prefab = "DeerHide", Count = 3 }) == "3 DeerHide");
            Check("a random reward lists what it may be", QuestText.Reward(new QuestReward { Kind = "random", Options = { coins, xp } }) == "one of 50 Coins / Swords experience");
            Check("an unknown kind and a nameless item still read", QuestText.Reward(new QuestReward { Kind = "mystery" }) == "something" && QuestText.Reward(new QuestReward { Kind = "item" }) == "an item");
            Check("a reward line joins with commas", QuestText.RewardsLine(new List<QuestReward> { coins, xp }, true) == "50 Coins, Swords experience");

            var kill = new QuestObjective { Id = "boars", Kind = "kill", Label = "Boar", Have = 3, Need = 5 };
            Check("an objective line", QuestText.ObjectiveLine(kill) == "Boar  3/5");
            Check("an objective with no label uses its id", QuestText.ObjectiveLine(new QuestObjective { Id = "step", Kind = "talk", Have = 0, Need = 1 }) == "step  0/1");
            Check("a raw counter prints the number alone", QuestText.ObjectiveLine(new QuestObjective { Id = "o1", Kind = "", Label = "o1", Have = 2, Need = 2 }) == "o1  2");

            Check("rich text is taken out of a name", QuestText.Plain("<size=200>Sigrid</size>") == "size=200Sigrid/size" && QuestText.Plain(null) == "");
        }

        // ---- the pinned-quest display --------------------------------------------------------------------------------------------------

        private static void Pins()
        {
            _say("questcheck: pinned quests");

            QuestJson.TryParseJournal(PinnedJournal, out QuestJournal j, out _);
            QuestJson.TryParseJournal(OddJournal, out QuestJournal odd, out _);

            var both = new PinSet();
            both.Toggle("meadowstead_tanner_hides");
            both.Toggle("meadowstead_herald_news");
            List<TrackerBlock> blocks = QuestTracker.Build(j, both.Contains, out int moreNone);
            Check("two pinned quests make two blocks, none left over", blocks.Count == 2 && moreNone == 0);
            Check("in the journal's order, not the order they were pinned", blocks.Count == 2 && blocks[0].Id == "meadowstead_herald_news" && blocks[1].Id == "meadowstead_tanner_hides");
            Check("a block has its title and objectives", blocks.Count == 2 && blocks[1].Title == "Hides for the Drying Racks" && blocks[1].Objectives.Count == 1 && blocks[1].Objectives[0].Label == "DeerHide" && blocks[1].More == 0);
            Check("a ready quest says who to hand it in to", blocks.Count == 2 && blocks[0].Ready && blocks[0].Status == "Ready - hand in to The Huntmaster");

            var one = new PinSet();
            one.Toggle("meadowstead_tanner_hides");
            Check("only the pinned quest is shown", QuestTracker.Build(j, one.Contains, out _).Count == 1);
            Check("nothing pinned shows nothing", QuestTracker.Build(j, new PinSet().Contains, out _).Count == 0);
            Check("a pin for a quest that is not in the journal shows nothing", QuestTracker.Build(j, id => id == "ghost", out _).Count == 0);
            Check("no journal, no blocks, no throw", QuestTracker.Build(null, id => true, out _).Count == 0 && QuestTracker.Build(j, null, out _).Count == 0);

            List<TrackerBlock> everything = QuestTracker.Build(odd, id => true, out _);
            Check("a retired quest is never shown on the screen", everything.Count == 1 && everything[0].Id == "timed");
            Check("a timed quest shows its time left", everything.Count == 1 && everything[0].Status == "Time left: 10 min" && !everything[0].Ready);

            var crowded = new JournalQuest { Id = "c", Title = "Crowded" };
            for (int i = 0; i < 7; i++) crowded.Objectives.Add(new QuestObjective { Id = "o" + i, Kind = "kill", Label = "Thing " + i, Have = 0, Need = 3 });
            var jc = new QuestJournal();
            jc.Active.Add(crowded);
            List<TrackerBlock> cb = QuestTracker.Build(jc, id => true, out _);
            Check("a long list of objectives is cut, and the cut is counted", cb.Count == 1 && cb[0].Objectives.Count == QuestTracker.MaxObjectives && cb[0].More == 7 - QuestTracker.MaxObjectives);

            var many = new QuestJournal();
            for (int i = 0; i < 20; i++) many.Active.Add(new JournalQuest { Id = "q" + i, Title = "Quest " + i });
            List<TrackerBlock> fit = QuestTracker.Build(many, id => true, out int left);
            Check("no more quests than fit are drawn, and the rest are counted", fit.Count == QuestTracker.MaxQuests && left == 20 - QuestTracker.MaxQuests, "left=" + left);

            // the set and how it is written down
            var set = new PinSet();
            Check("pinning flips on", set.Toggle("a") && set.Contains("a") && set.Count == 1);
            Check("pinning again flips off", !set.Toggle("a") && !set.Contains("a") && set.Count == 0);
            Check("nothing and nonsense cannot be pinned", !set.Toggle(null) && !set.Toggle("") && !set.Toggle(new string('x', 500)) && set.Count == 0);

            set.Toggle("b");
            set.Toggle("a");
            set.Toggle("c");
            string text = set.Serialize();
            Check("it is written as a JSON array in a fixed order", text == "[\"a\",\"b\",\"c\"]", text);
            PinSet back = PinSet.Parse(text);
            Check("and read back whole", back.Count == 3 && back.Contains("a") && back.Contains("b") && back.Contains("c"));

            int dropped = back.Prune(new[] { "b", "zzz" });
            Check("a pin for a quest that is gone is dropped", dropped == 2 && back.Count == 1 && back.Contains("b"));

            bool ok = true;
            foreach (string junk in new[] { null, "", "  ", "nope", "{", "{}", "5", "null", "[1,2,{\"x\":1}]", "[null,[],true]" })
            {
                PinSet junkSet = PinSet.Parse(junk);
                if (junkSet == null || junkSet.Count != 0) ok = false;
            }
            Check("whatever else is in the saved data reads as nothing pinned", ok);
            Check("strings among junk are kept", PinSet.Parse("[1,\"keep\",null,\"\"]").Count == 1 && PinSet.Parse("[1,\"keep\"]").Contains("keep"));

            var full = new PinSet();
            for (int i = 0; i < PinSet.Max + 10; i++) full.Toggle("id" + i);
            Check("the set has a size limit, and a full set refuses a new pin", full.Count == PinSet.Max && !full.Toggle("one-more") && full.Count == PinSet.Max);

            var bigText = new System.Text.StringBuilder("[");
            for (int i = 0; i < 500; i++) bigText.Append(i == 0 ? "" : ",").Append("\"id").Append(i).Append("\"");
            bigText.Append("]");
            Check("a saved list of five hundred is read as sixty-four", PinSet.Parse(bigText.ToString()).Count == PinSet.Max);
        }

        // ---- documents that are wrong ----------------------------------------------------------------------------------------------------

        private static void Hostile()
        {
            _say("questcheck: documents that are wrong");

            string[] notJson = { null, "", "   ", "not json", "{", "[]", "5", "\"text\"", "null", "{}", "{\"v\":2}", "{\"v\":\"one\"}", "{\"v\":0,\"active\":[]}" };
            bool noneRead = true;
            bool noneThrew = true;
            foreach (string s in notJson)
            {
                try
                {
                    if (QuestJson.TryParseJournal(s, out QuestJournal j, out string e1) && j != null) noneRead = false;
                    if (QuestJson.TryParseDialog(s, out QuestDialog d, out string e2) && d != null) noneRead = false;
                }
                catch (Exception)
                {
                    noneThrew = false;
                }
            }
            Check("text that is not a version 1 document is refused, never thrown at", noneRead && noneThrew);

            bool ok = QuestJson.TryParseJournal("{\"v\":1}", out QuestJournal empty, out string error);
            Check("a version 1 journal with nothing in it is an empty journal", ok && empty.Active.Count == 0 && empty.Done.Count == 0 && empty.Tracked == "", error);

            ok = QuestJson.TryParseJournal("{\"v\":1,\"active\":[5,null,\"x\",[],{\"id\":\"a\"},{\"title\":\"no id\"},{\"id\":\"\"}],\"done\":7}", out QuestJournal odd, out error);
            Check("garbage among the quests is skipped, the quest with an id kept", ok && odd.Active.Count == 1 && odd.Active[0].Id == "a" && odd.Active[0].Title == "a" && odd.Active[0].State == "active", error);

            ok = QuestJson.TryParseJournal("{\"v\":1,\"active\":[{\"id\":\"a\",\"state\":\"nonsense\",\"objectives\":[{\"id\":\"x\",\"kind\":\"kill\",\"label\":\"B\",\"have\":\"3\",\"need\":99999999999,\"done\":\"true\"},"
                + "{\"have\":-4,\"need\":-2,\"kind\":\"loot\"},{\"kind\":\"collect\",\"have\":2.6,\"need\":2}]}]}", out QuestJournal nums, out error);
            QuestObjective o0 = ok && nums.Active[0].Objectives.Count == 3 ? nums.Active[0].Objectives[0] : null;
            Check("an unknown state is an active quest", ok && nums.Active[0].State == "active", error);
            Check("numbers that arrive as text, or enormous, are read", o0 != null && o0.Have == 3 && o0.Need == int.MaxValue && o0.Done);
            Check("negative counts are zero, and a missing done is worked out", ok && nums.Active[0].Objectives[1].Have == 0 && nums.Active[0].Objectives[1].Need == 0 && !nums.Active[0].Objectives[1].Done
                && nums.Active[0].Objectives[2].Have == 3 && nums.Active[0].Objectives[2].Done);

            ok = QuestJson.TryParseJournal("{\"v\":1,\"active\":[{\"id\":\"a\",\"timeLeftS\":-30},{\"id\":\"b\",\"timeLeftS\":\"soon\"},{\"id\":\"c\",\"timeLeftS\":0}]}", out QuestJournal times, out error);
            Check("a time limit is never negative; text is no limit; zero is out of time", ok && times.Active[0].TimeLeftS == 0 && times.Active[1].TimeLeftS == -1 && times.Active[2].TimeLeftS == 0, error);

            // sizes
            string big = new string('x', 100000);
            ok = QuestJson.TryParseJournal("{\"v\":1,\"active\":[{\"id\":\"a\",\"title\":\"" + big + "\",\"text\":\"" + big + "\"}]}", out QuestJournal capped, out error);
            Check("a huge title and text are cut", ok && capped.Active[0].Title.Length <= 240 && capped.Active[0].Text.Length <= 6000, error);

            var many = new StringBuilder("{\"v\":1,\"active\":[");
            for (int i = 0; i < 500; i++) many.Append(i == 0 ? "" : ",").Append("{\"id\":\"q").Append(i).Append("\"}");
            many.Append("]}");
            ok = QuestJson.TryParseJournal(many.ToString(), out QuestJournal lots, out error);
            Check("five hundred quests are cut to a hundred", ok && lots.Active.Count == 100, error);

            var objectives = new StringBuilder("{\"v\":1,\"active\":[{\"id\":\"a\",\"objectives\":[");
            for (int i = 0; i < 200; i++) objectives.Append(i == 0 ? "" : ",").Append("{\"id\":\"o").Append(i).Append("\",\"kind\":\"kill\",\"have\":1,\"need\":2}");
            objectives.Append("]}]}");
            ok = QuestJson.TryParseJournal(objectives.ToString(), out QuestJournal manyObjectives, out error);
            Check("and two hundred objectives to twenty-four", ok && manyObjectives.Active[0].Objectives.Count == 24, error);

            // nesting: options inside options, ten deep
            string nested = "{\"kind\":\"item\",\"label\":\"leaf\"}";
            for (int i = 0; i < 10; i++) nested = "{\"kind\":\"random\",\"options\":[" + nested + "]}";
            ok = QuestJson.TryParseDialog("{\"v\":1,\"entries\":[{\"quest\":\"a\",\"state\":\"offer\",\"rewards\":[" + nested + "]}]}", out QuestDialog deep, out error);
            int depth = 0;
            if (ok)
            {
                QuestReward r = deep.Entries[0].Rewards[0];
                while (r != null && r.Options.Count > 0) { depth++; r = r.Options[0]; }
            }
            Check("rewards nested ten deep are read to a safe depth and no further", ok && depth <= 3, "depth " + depth);

            ok = QuestJson.TryParseDialog("{\"v\":1,\"entries\":[{\"quest\":\"a\",\"state\":\"OFFER\",\"title\":\"A\\u0000\\u0007\\r\\nB\",\"text\":\"one\\ttwo\\nthree\\r\\n\",\"future_field\":{\"x\":[1,2,3]}}]}", out QuestDialog ctl, out error);
            Check("control characters are removed, a tab becomes a space, line breaks are kept, the state is lower-cased", ok && ctl.Entries[0].State == "offer" && ctl.Entries[0].Title == "A\nB" && ctl.Entries[0].Text == "one two\nthree", ok ? "[" + ctl.Entries[0].Title + "][" + ctl.Entries[0].Text + "]" : error);
            Check("a field this reader has never heard of is ignored", ok && ctl.Entries.Count == 1);

            ok = QuestJson.TryParseDialog("{\"v\":1,\"entries\":[{\"state\":\"offer\"},{\"quest\":\"\",\"state\":\"offer\"},3,{\"quest\":\"ok\"}]}", out QuestDialog skip, out error);
            Check("dialog entries with no quest id are skipped", ok && skip.Entries.Count == 1 && skip.Entries[0].QuestId == "ok" && skip.Entries[0].Title == "ok" && skip.Entries[0].State == "", error);

            ok = QuestJson.TryParseDialog("{\"v\":1,\"entries\":[{\"quest\":\"a\",\"state\":\"report\",\"rewards\":[{\"kind\":\"choose\"},{\"kind\":\"choose\",\"options\":[{\"kind\":\"flag\",\"label\":\"L\"}]},{\"nokind\":1},7]}]}", out QuestDialog twice, out error);
            Check("a choice with no options reads as a choice with none; a reward with no kind is skipped", ok && twice.Entries[0].Rewards.Count == 2 && twice.Entries[0].Chooser != null && twice.Entries[0].Chooser.Options.Count == 0, error);
        }
    }
}
