using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Server
{
    // THE IN-MEMORY TEST BOOK: three made-up quests and each player's state in them, so the windows can be opened and tested
    // with no other mod and no quest files. No Unity and no BepInEx in this file: the offline checks drive it directly.
    //
    // IT IS A FIXTURE, NOT A FEATURE. It exists only while the server-owned setting "Test Quests" is on (default off). It
    // pays nothing: a reward is listed in the documents so the windows can draw it, and TurnIn hands over no item. Progress
    // does not come from the world (nothing here watches kills, bags or places): the test command asks the server to move an
    // objective on by one (Advance). Nothing is saved: the state is gone when the world closes. Its text is English, because
    // it is test data and not the mod's words.
    //
    // The three quests are chosen to put every shape the windows draw on the screen:
    //   test_gather   an offer, progress with a count and a bar, a report, a finished quest, then a cooldown before it is offered again
    //   test_choice   a time limit, and a choice of reward at the hand-in
    //   test_patience locked until test_gather has been finished once
    internal sealed class TestQuestBook : IQuestBook
    {
        public const string GiverId = "test.giver";
        public const int MaxActive = 10;
        public const int ChoiceTimeLimitS = 900;
        public const int GatherCooldownS = 60;

        private sealed class Def
        {
            public string Id, Title, Text, Refuse, ObjectiveId, ObjectiveKind, ObjectiveLabel;
            public int Need;
            public int TimeLimitS = -1;
            public int CooldownS;
            public string Requires;          // a quest that must be finished first
            public string LockedReason;
            public JArray Rewards;
            public int Choices;              // the size of the reward choice, 0 when there is none
        }

        private sealed class Active
        {
            public int Have;
            public double TakenAt;
        }

        private sealed class PlayerState
        {
            public readonly Dictionary<string, Active> Active = new Dictionary<string, Active>(StringComparer.Ordinal);
            public readonly List<string> ActiveOrder = new List<string>();
            public readonly Dictionary<string, int> Done = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly Dictionary<string, double> DoneAt = new Dictionary<string, double>(StringComparer.Ordinal);
            public bool DialogOpen;
            public string Tracked = "";
        }

        private readonly List<Def> _defs = new List<Def>();
        private readonly Dictionary<string, PlayerState> _players = new Dictionary<string, PlayerState>(StringComparer.Ordinal);
        private readonly Func<double> _now;

        // `now` is seconds on any steady clock; the offline checks pass their own so a time limit can be run out in a test.
        public TestQuestBook(Func<double> now)
        {
            _now = now ?? throw new ArgumentNullException(nameof(now));

            _defs.Add(new Def
            {
                Id = "test_gather", Title = "A Test of Gathering",
                Text = "This is a test quest. Nothing in the world counts towards it: the console command quest_test advance moves it on by one.",
                Refuse = "Then the test waits for another day.",
                ObjectiveId = "wood", ObjectiveKind = "collect", ObjectiveLabel = "Test steps", Need = 3,
                CooldownS = GatherCooldownS,
                Rewards = new JArray(Item("Coins", "Coins", 10))
            });
            _defs.Add(new Def
            {
                Id = "test_choice", Title = "A Test of Choosing",
                Text = "This test quest has a time limit and a choice of reward. The reward is shown and never given.",
                Refuse = "No choice is also a choice.",
                ObjectiveId = "talk", ObjectiveKind = "talk", ObjectiveLabel = "The Test Giver", Need = 1,
                TimeLimitS = ChoiceTimeLimitS,
                Rewards = new JArray(new JObject { ["kind"] = "choose", ["options"] = new JArray(Item("Wood", "Wood", 10), Item("Coins", "Coins", 5)) }),
                Choices = 2
            });
            _defs.Add(new Def
            {
                Id = "test_patience", Title = "A Test of Patience",
                Text = "This test quest was locked until A Test of Gathering was finished.",
                Refuse = "Patience, then.",
                ObjectiveId = "wait", ObjectiveKind = "talk", ObjectiveLabel = "The Test Giver", Need = 1,
                Requires = "test_gather", LockedReason = "Finish A Test of Gathering first.",
                Rewards = new JArray(new JObject { ["kind"] = "skill_xp", ["skill"] = "Run", ["label"] = "Run", ["amount"] = 25 })
            });
        }

        private static JObject Item(string prefab, string label, int count) =>
            new JObject { ["kind"] = "item", ["prefab"] = prefab, ["label"] = label, ["count"] = count };

        public string Name => "the test book";
        public int QuestCount => _defs.Count;

        // ---- decisions -----------------------------------------------------------------------------------------------------------

        public bool OpenDialog(string player, string giverId)
        {
            if (!Known(player) || !string.Equals(giverId, GiverId, StringComparison.Ordinal)) return false;
            State(player).DialogOpen = true;
            return true;
        }

        public bool CloseDialog(string player)
        {
            if (!Known(player)) return false;
            PlayerState s = State(player);
            bool was = s.DialogOpen;
            s.DialogOpen = false;
            return was;
        }

        // A quest is taken only from the giver's open dialog, only when it is on offer to this player, and only under the cap.
        public bool Accept(string player, string questId)
        {
            if (!Known(player)) return false;
            PlayerState s = State(player);
            Expire(s);
            Def d = Find(questId);
            if (d == null || !s.DialogOpen || EntryState(s, d) != "offer" || s.Active.Count >= MaxActive) return false;

            s.Active[d.Id] = new Active { TakenAt = _now() };
            s.ActiveOrder.Add(d.Id);
            return true;
        }

        // Declining changes nothing the server keeps: the offer stands. True when there was an offer to decline.
        public bool Decline(string player, string questId)
        {
            if (!Known(player)) return false;
            PlayerState s = State(player);
            Def d = Find(questId);
            return d != null && s.DialogOpen && EntryState(s, d) == "offer";
        }

        public bool Abandon(string player, string questId)
        {
            if (!Known(player) || questId == null) return false;
            PlayerState s = State(player);
            if (!s.Active.Remove(questId)) return false;
            s.ActiveOrder.Remove(questId);
            if (s.Tracked == questId) s.Tracked = "";
            return true;
        }

        // The hand-in: at the giver, every objective done, and a reward choice that exists. The SERVER checks all three; the
        // window's own greyed-out button is a courtesy and not the check.
        public bool TurnIn(string player, string questId, int rewardChoice)
        {
            if (!Known(player)) return false;
            PlayerState s = State(player);
            Expire(s);
            Def d = Find(questId);
            if (d == null || !s.DialogOpen || !s.Active.TryGetValue(d.Id, out Active a) || a.Have < d.Need) return false;
            if (d.Choices > 0 ? rewardChoice < 0 || rewardChoice >= d.Choices : rewardChoice != 0) return false;

            s.Active.Remove(d.Id);
            s.ActiveOrder.Remove(d.Id);
            if (s.Tracked == d.Id) s.Tracked = "";
            s.Done.TryGetValue(d.Id, out int times);
            s.Done[d.Id] = times + 1;
            s.DoneAt[d.Id] = _now();
            // No reward is given: this book is a fixture. Giving one is a real book's job (q02, q05).
            return true;
        }

        public bool Track(string player, string questId, bool on)
        {
            if (!Known(player) || questId == null) return false;
            PlayerState s = State(player);
            if (!s.Active.ContainsKey(questId)) return false;
            string want = on ? questId : s.Tracked == questId ? "" : s.Tracked;
            if (want == s.Tracked) return false;
            s.Tracked = want;
            return true;
        }

        // TEST ONLY: moves the first unfinished objective among the player's active quests on by one. The stand-in for a world
        // that counts. True when something moved.
        public bool Advance(string player)
        {
            if (!Known(player)) return false;
            PlayerState s = State(player);
            Expire(s);
            foreach (string id in s.ActiveOrder)
            {
                Def d = Find(id);
                Active a = s.Active[id];
                if (d == null || a.Have >= d.Need) continue;
                a.Have++;
                return true;
            }
            return false;
        }

        public void Forget(string player)
        {
            if (Known(player) && _players.TryGetValue(player, out PlayerState s)) s.DialogOpen = false;
        }

        // The test book pays nothing and takes nothing: it never asks a client to hand over an item, and owes no reward.
        public TakeRequest PendingTake(string player) => null;
        public bool Taken(string player, string token, bool ok, string reason) => false;
        public List<Grant> UnackedGrants(string player) => new List<Grant>();
        public int Ack(string player, IEnumerable<string> ids) => 0;

        // ---- the documents (version 1, the shapes QuestModel.cs reads) ------------------------------------------------------------

        public string JournalJson(string player)
        {
            if (!Known(player)) return null;
            PlayerState s = State(player);
            Expire(s);

            var active = new JArray();
            foreach (string id in s.ActiveOrder)
            {
                Def d = Find(id);
                Active a = s.Active[id];
                bool ready = a.Have >= d.Need;
                var q = new JObject
                {
                    ["id"] = d.Id,
                    ["title"] = d.Title,
                    ["state"] = ready ? "ready" : "active",
                    ["giver"] = new JObject { ["npc"] = GiverId, ["name"] = "The Test Giver", ["town"] = null },
                    ["turnIn"] = new JObject { ["npc"] = GiverId, ["name"] = "The Test Giver", ["hint"] = "quest_test talk" },
                    ["text"] = d.Text,
                    ["objectives"] = Objectives(d, a.Have),
                    ["timeLeftS"] = d.TimeLimitS < 0 ? null : (JToken)TimeLeft(d, a),
                    ["rewards"] = d.Rewards.DeepClone()
                };
                active.Add(q);
            }

            var done = new JArray();
            foreach (Def d in _defs)
                if (s.Done.TryGetValue(d.Id, out int times))
                    done.Add(new JObject { ["id"] = d.Id, ["title"] = d.Title, ["times"] = times });

            return new JObject
            {
                ["v"] = 1,
                ["maxActive"] = MaxActive,
                ["tracked"] = s.Tracked.Length > 0 ? s.Tracked : null,
                ["active"] = active,
                ["done"] = done
            }.ToString(Newtonsoft.Json.Formatting.None);
        }

        public string DialogJson(string player)
        {
            if (!Known(player)) return null;
            PlayerState s = State(player);
            if (!s.DialogOpen) return null;
            Expire(s);

            var entries = new JArray();
            foreach (Def d in _defs)
            {
                string state = EntryState(s, d);
                var e = new JObject { ["quest"] = d.Id, ["state"] = state, ["title"] = d.Title };

                if (state == "locked")
                {
                    e["reason"] = d.LockedReason;
                }
                else if (state == "cooldown")
                {
                    e["timeLeftS"] = CooldownLeft(s, d);
                }
                else
                {
                    s.Active.TryGetValue(d.Id, out Active a);
                    e["text"] = d.Text;
                    e["refuse"] = d.Refuse;
                    e["objectives"] = Objectives(d, a != null ? a.Have : 0);
                    e["rewards"] = d.Rewards.DeepClone();
                    e["choice"] = d.Choices > 0;
                    if (d.Choices > 0) e["choices"] = d.Choices;
                }
                entries.Add(e);
            }

            return new JObject
            {
                ["v"] = 1,
                ["npc"] = new JObject { ["id"] = GiverId, ["name"] = "The Test Giver", ["role"] = "Test", ["town"] = "" },
                ["playerTitle"] = null,
                ["nothingText"] = null,
                ["entries"] = entries
            }.ToString(Newtonsoft.Json.Formatting.None);
        }

        // ---- pieces --------------------------------------------------------------------------------------------------------------

        // What the giver's dialog says about one quest for one player: offer, progress, report, locked or cooldown.
        private string EntryState(PlayerState s, Def d)
        {
            if (s.Active.TryGetValue(d.Id, out Active a)) return a.Have >= d.Need ? "report" : "progress";
            if (d.Requires != null && !s.Done.ContainsKey(d.Requires)) return "locked";
            if (d.CooldownS > 0 && s.Done.ContainsKey(d.Id) && CooldownLeft(s, d) > 0) return "cooldown";
            return "offer";
        }

        private int CooldownLeft(PlayerState s, Def d)
        {
            if (!s.DoneAt.TryGetValue(d.Id, out double at)) return 0;
            double left = d.CooldownS - (_now() - at);
            return left <= 0 ? 0 : (int)Math.Ceiling(left);
        }

        private int TimeLeft(Def d, Active a)
        {
            double left = d.TimeLimitS - (_now() - a.TakenAt);
            return left <= 0 ? 0 : (int)Math.Ceiling(left);
        }

        // A quest whose time has run out is failed: it leaves the journal. Checked before anything reads or decides.
        private void Expire(PlayerState s)
        {
            for (int i = s.ActiveOrder.Count - 1; i >= 0; i--)
            {
                string id = s.ActiveOrder[i];
                Def d = Find(id);
                if (d == null || d.TimeLimitS < 0) continue;
                if (TimeLeft(d, s.Active[id]) > 0) continue;

                s.Active.Remove(id);
                s.ActiveOrder.RemoveAt(i);
                if (s.Tracked == id) s.Tracked = "";
            }
        }

        private static JArray Objectives(Def d, int have)
        {
            return new JArray(new JObject
            {
                ["id"] = d.ObjectiveId,
                ["kind"] = d.ObjectiveKind,
                ["label"] = d.ObjectiveLabel,
                ["have"] = Math.Min(have, d.Need),
                ["need"] = d.Need,
                ["done"] = have >= d.Need
            });
        }

        private Def Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (Def d in _defs)
                if (string.Equals(d.Id, id, StringComparison.Ordinal)) return d;
            return null;
        }

        private static bool Known(string player) => !string.IsNullOrEmpty(player);

        private PlayerState State(string player)
        {
            if (!_players.TryGetValue(player, out PlayerState s)) _players[player] = s = new PlayerState();
            return s;
        }

        // For the checks: how many players this book holds state for.
        internal int PlayerCount => _players.Count;

        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "{0}: {1} quests, {2} player(s)", Name, QuestCount, _players.Count);
    }
}
