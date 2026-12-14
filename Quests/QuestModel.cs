using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Newtonsoft.Json.Linq;

namespace QuestMod.Quests
{
    // THE QUEST VIEW MODEL: what VALtimaOnline's facade (VALtimaOnline.ValtimaQuests, API version 1) says about the player's quests, as plain
    // objects, and the text the windows print from them. No Unity and no BepInEx in this file, on purpose: the parser is tested against the
    // facade's pinned JSON outside the game (and again from the game, by the console command quest_check). Since 9L (0.11.4) QuestText's words go through
    // QText (Localization/QuestLocalization.cs), so a standalone compile of this file needs QText and its dictionaries beside it; the
    // parser (QuestJson) still needs nothing.
    //
    // WHAT THE JSON IS. The VALtima facade handed VikingOS two strings, GetJournalJson() and GetDialogJson(). Their shapes are the peer's
    // (Quests/Core/Api/{JournalJson,DialogJson,ApiJson}.cs in the VALtimaOnline repo, design section 11.3); the reader reads them and never
    // compiles against that mod. The contract is additive: a field this file does not know is ignored, a field it expects but does not find
    // takes a default, and a reward of a kind it has never heard of is drawn generically. Nothing in here may throw on a hostile or future
    // document - the worst a reader may do is return false and let the fallback windows go on serving the player.
    //
    // WHY EVERYTHING IS CAPPED. The strings come from quest files an admin wrote, and in a world one does not run that is a stranger. A
    // two-megabyte "text" would cost a measuring pass per frame in every window that prints it, so text, titles and lists are cut to sizes
    // no real quest approaches. The cap is a guard, not a limit anybody should meet.
    internal sealed class QuestObjective
    {
        public string Id = "";
        public string Kind = "";
        public string Label = "";
        public int Have;
        public int Need;
        public bool Done;

        // A retired quest (gone from the quest files) keeps only its raw counters: no kind, the objective's id as its label, and have = need = the
        // counter. There is no target to count towards, so drawing "2/2" would claim a progress the data does not hold.
        public bool IsRawCounter => Kind.Length == 0;

        // 0..1, for the thin bar under a line.
        public float Fraction
        {
            get
            {
                if (IsRawCounter) return 0f;
                if (Need <= 0) return Done ? 1f : 0f;
                float f = (float)Have / Need;
                return f < 0f ? 0f : f > 1f ? 1f : f;
            }
        }
    }

    internal sealed class QuestReward
    {
        public string Kind = "";
        public string Label = "";       // item, skill_xp; flag, key and boost carry only this
        public string Prefab = "";
        public int Count = 1;
        public string Skill = "";
        public int Amount;
        public int Chance = 100;        // percent; the facade writes it only when under 100
        public List<QuestReward> Options = new List<QuestReward>();   // random and choose

        public bool IsChoose => Kind == "choose";
    }

    internal sealed class JournalQuest
    {
        public string Id = "";
        public string Title = "";
        public string State = "active";   // active, ready, retired
        public string GiverNpc = "", GiverName = "", GiverTown = "";
        public string TurnInName = "", TurnInHint = "";
        public string Text = "";
        public string Credit = "";
        public int TimeLeftS = -1;        // -1: no time limit
        public List<QuestObjective> Objectives = new List<QuestObjective>();
        public List<QuestReward> Rewards = new List<QuestReward>();

        public bool IsReady => State == "ready";
        public bool IsRetired => State == "retired";
    }

    internal sealed class DoneQuest
    {
        public string Id = "";
        public string Title = "";
        public int Times;
    }

    internal sealed class QuestJournal
    {
        public int MaxActive;
        public string Tracked = "";       // "" when nothing is tracked
        public List<JournalQuest> Active = new List<JournalQuest>();
        public List<DoneQuest> Done = new List<DoneQuest>();

        public JournalQuest Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (JournalQuest q in Active)
                if (string.Equals(q.Id, id, StringComparison.Ordinal)) return q;
            return null;
        }

        public JournalQuest TrackedQuest => Find(Tracked);
    }

    internal sealed class DialogEntry
    {
        public string QuestId = "";
        public string State = "";         // offer, progress, report, locked, cooldown
        public string Title = "";
        public string Reason = "";        // locked
        public int TimeLeftS;             // cooldown
        public string Text = "", Refuse = "", Credit = "";
        public bool Choice;
        public int Choices;
        public List<QuestObjective> Objectives = new List<QuestObjective>();
        public List<QuestReward> Rewards = new List<QuestReward>();

        // The one reward of kind "choose": its options are in the order of the index TurnIn takes, so the position a window draws an option at
        // IS the number it sends.
        public QuestReward Chooser
        {
            get
            {
                foreach (QuestReward r in Rewards)
                    if (r.IsChoose) return r;
                return null;
            }
        }

        public bool AllObjectivesDone
        {
            get
            {
                foreach (QuestObjective o in Objectives)
                    if (!o.Done) return false;
                return true;
            }
        }

        public bool HasBody => State != "locked" && State != "cooldown";
    }

    internal sealed class QuestDialog
    {
        public string NpcId = "", NpcName = "", NpcRole = "", NpcTown = "";
        public string PlayerTitle = "";
        public string NothingText = "";
        public List<DialogEntry> Entries = new List<DialogEntry>();
    }

    internal static class QuestJson
    {
        public const int SupportedVersion = 1;

        private const int MaxText = 6000;
        private const int MaxShort = 240;
        private const int MaxActive = 100;
        private const int MaxDone = 400;
        private const int MaxEntries = 40;
        private const int MaxObjectives = 24;
        private const int MaxRewards = 24;
        private const int MaxOptions = 24;
        private const int MaxRewardDepth = 3;

        // ---- the journal ---------------------------------------------------------------------------------------------------------------

        public static bool TryParseJournal(string json, out QuestJournal journal, out string error)
        {
            journal = null;
            if (!TryRoot(json, out JObject root, out error)) return false;

            try
            {
                var j = new QuestJournal
                {
                    MaxActive = Math.Max(0, Int(root, "maxActive", 0)),
                    Tracked = Str(root, "tracked", MaxShort)
                };

                foreach (JObject q in Objects(root, "active", MaxActive))
                {
                    string id = Str(q, "id", MaxShort);
                    if (id.Length == 0) continue;

                    JObject giver = Child(q, "giver");
                    JObject turnIn = Child(q, "turnIn");
                    string title = Str(q, "title", MaxShort);

                    // null (or absent) means no time limit; a number is the seconds left, which the facade counts down itself.
                    bool timed = q.TryGetValue("timeLeftS", StringComparison.Ordinal, out JToken left) && IsNumber(left);

                    // A giver "name" that is just the giver's id is no name (a server that had none to give wrote the id there): it reads as empty, and the journal
                    // says a neutral word instead of a raw id.
                    string giverNpc = Str(giver, "npc", MaxShort), giverName = Str(giver, "name", MaxShort);
                    if (giverName.Length > 0 && string.Equals(giverName.Trim(), giverNpc.Trim(), StringComparison.OrdinalIgnoreCase)) giverName = "";

                    var jq = new JournalQuest
                    {
                        Id = id,
                        Title = title.Length > 0 ? title : id,
                        State = State(Str(q, "state", 24), "active", "ready", "retired"),
                        GiverNpc = giverNpc,
                        GiverName = giverName,
                        GiverTown = Str(giver, "town", MaxShort),
                        TurnInName = Str(turnIn, "name", MaxShort),
                        TurnInHint = Str(turnIn, "hint", MaxShort),
                        Text = Str(q, "text", MaxText),
                        Credit = Str(q, "credit", MaxShort),
                        TimeLeftS = timed ? Math.Max(0, Int(q, "timeLeftS", 0)) : -1,
                        Objectives = Objectives(q),
                        Rewards = Rewards(Array(q, "rewards"), 0)
                    };
                    j.Active.Add(jq);
                }

                foreach (JObject d in Objects(root, "done", MaxDone))
                {
                    string id = Str(d, "id", MaxShort);
                    if (id.Length == 0) continue;
                    string title = Str(d, "title", MaxShort);
                    j.Done.Add(new DoneQuest { Id = id, Title = title.Length > 0 ? title : id, Times = Math.Max(1, Int(d, "times", 1)) });
                }

                journal = j;
                return true;
            }
            catch (Exception ex)
            {
                error = "the journal could not be read: " + ex.Message;
                return false;
            }
        }

        // ---- a giver's dialog ----------------------------------------------------------------------------------------------------------

        public static bool TryParseDialog(string json, out QuestDialog dialog, out string error)
        {
            dialog = null;
            if (!TryRoot(json, out JObject root, out error)) return false;

            try
            {
                JObject npc = Child(root, "npc");
                var d = new QuestDialog
                {
                    NpcId = Str(npc, "id", MaxShort),
                    NpcName = Str(npc, "name", MaxShort),
                    NpcRole = Str(npc, "role", MaxShort),
                    NpcTown = Str(npc, "town", MaxShort),
                    PlayerTitle = Str(root, "playerTitle", MaxShort),
                    NothingText = Str(root, "nothingText", MaxText)
                };

                foreach (JObject e in Objects(root, "entries", MaxEntries))
                {
                    string quest = Str(e, "quest", MaxShort);
                    if (quest.Length == 0) continue;
                    string title = Str(e, "title", MaxShort);

                    var entry = new DialogEntry
                    {
                        QuestId = quest,
                        State = Str(e, "state", 24).ToLowerInvariant(),
                        Title = title.Length > 0 ? title : quest,
                        Reason = Str(e, "reason", MaxText),
                        TimeLeftS = Math.Max(0, Int(e, "timeLeftS", 0)),
                        Text = Str(e, "text", MaxText),
                        Refuse = Str(e, "refuse", MaxText),
                        Credit = Str(e, "credit", MaxShort),
                        Choice = Bool(e, "choice", false),
                        Choices = Math.Max(0, Int(e, "choices", 0)),
                        Objectives = Objectives(e),
                        Rewards = Rewards(Array(e, "rewards"), 0)
                    };
                    d.Entries.Add(entry);
                }

                dialog = d;
                return true;
            }
            catch (Exception ex)
            {
                error = "the dialog could not be read: " + ex.Message;
                return false;
            }
        }

        // ---- pieces --------------------------------------------------------------------------------------------------------------------

        private static bool TryRoot(string json, out JObject root, out string error)
        {
            root = null;
            error = null;
            if (string.IsNullOrEmpty(json))
            {
                error = "nothing to read";
                return false;
            }

            try
            {
                root = JToken.Parse(json) as JObject;
            }
            catch (Exception ex)
            {
                error = "not JSON: " + ex.Message;
                return false;
            }

            if (root == null)
            {
                error = "not a JSON object";
                return false;
            }

            // A document of another version may have another shape; reading it as this one would be guessing. The facade's ApiVersion is
            // checked before the bridge claims anything, so this is the second lock on the same door.
            int v = Int(root, "v", 0);
            if (v != SupportedVersion)
            {
                root = null;
                error = "version " + v.ToString(CultureInfo.InvariantCulture) + " is not understood (this reader reads " + SupportedVersion.ToString(CultureInfo.InvariantCulture) + ")";
                return false;
            }

            return true;
        }

        private static List<QuestObjective> Objectives(JObject parent)
        {
            var list = new List<QuestObjective>();
            foreach (JObject o in Objects(parent, "objectives", MaxObjectives))
            {
                int have = Math.Max(0, Int(o, "have", 0));
                int need = Math.Max(0, Int(o, "need", 0));
                list.Add(new QuestObjective
                {
                    Id = Str(o, "id", MaxShort),
                    Kind = Str(o, "kind", 24).ToLowerInvariant(),
                    Label = Str(o, "label", MaxShort),
                    Have = have,
                    Need = need,
                    Done = o.ContainsKey("done") ? Bool(o, "done", false) : need > 0 && have >= need
                });
            }
            return list;
        }

        private static List<QuestReward> Rewards(JArray array, int depth)
        {
            var list = new List<QuestReward>();
            if (array == null) return list;

            foreach (JToken token in array)
            {
                if (list.Count >= (depth == 0 ? MaxRewards : MaxOptions)) break;
                if (!(token is JObject o)) continue;

                string kind = Str(o, "kind", 24).ToLowerInvariant();
                if (kind.Length == 0) continue;

                var r = new QuestReward
                {
                    Kind = kind,
                    Label = Str(o, "label", MaxShort),
                    Prefab = Str(o, "prefab", MaxShort),
                    Count = Math.Max(1, Int(o, "count", 1)),
                    Skill = Str(o, "skill", MaxShort),
                    Amount = Math.Max(0, Int(o, "amount", 0)),
                    Chance = Math.Min(100, Math.Max(0, Int(o, "chance", 100)))
                };
                if (depth < MaxRewardDepth) r.Options = Rewards(Array(o, "options"), depth + 1);
                list.Add(r);
            }
            return list;
        }

        private static string State(string value, string fallback, params string[] known)
        {
            string v = value.ToLowerInvariant();
            foreach (string k in known)
                if (v == k) return v;
            return fallback;
        }

        // ---- tolerant reading ----------------------------------------------------------------------------------------------------------

        private static JObject Child(JObject parent, string key)
        {
            return parent != null && parent.TryGetValue(key, StringComparison.Ordinal, out JToken t) ? t as JObject : null;
        }

        private static JArray Array(JObject parent, string key)
        {
            return parent != null && parent.TryGetValue(key, StringComparison.Ordinal, out JToken t) ? t as JArray : null;
        }

        private static IEnumerable<JObject> Objects(JObject parent, string key, int max)
        {
            JArray array = Array(parent, key);
            if (array == null) yield break;

            int n = 0;
            foreach (JToken t in array)
            {
                if (!(t is JObject o)) continue;
                if (n++ >= max) yield break;
                yield return o;
            }
        }

        private static bool IsNumber(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float);

        private static string Str(JObject parent, string key, int max)
        {
            if (parent == null || !parent.TryGetValue(key, StringComparison.Ordinal, out JToken t)) return "";

            switch (t.Type)
            {
                case JTokenType.String:
                    return Clean((string)t, max);
                case JTokenType.Integer:
                case JTokenType.Float:
                    return Clean(Convert.ToString(((JValue)t).Value, CultureInfo.InvariantCulture), max);
                default:
                    return "";
            }
        }

        private static int Int(JObject parent, string key, int fallback)
        {
            if (parent == null || !parent.TryGetValue(key, StringComparison.Ordinal, out JToken t)) return fallback;

            switch (t.Type)
            {
                case JTokenType.Integer:
                    return ClampToInt(((JValue)t).Value);
                case JTokenType.Float:
                    double d = (double)t;
                    return double.IsNaN(d) ? fallback : d >= int.MaxValue ? int.MaxValue : d <= int.MinValue ? int.MinValue : (int)Math.Round(d);
                case JTokenType.String:
                    return int.TryParse((string)t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : fallback;
                default:
                    return fallback;
            }
        }

        private static int ClampToInt(object boxed)
        {
            if (boxed is int i) return i;
            if (boxed is long l) return l > int.MaxValue ? int.MaxValue : l < int.MinValue ? int.MinValue : (int)l;
            // A number too big for a long arrives as a BigInteger; named by string so this file needs no reference to System.Numerics.
            if (boxed != null && boxed.GetType().Name == "BigInteger") return int.MaxValue;
            try
            {
                return Convert.ToInt32(boxed, CultureInfo.InvariantCulture);
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static bool Bool(JObject parent, string key, bool fallback)
        {
            if (parent == null || !parent.TryGetValue(key, StringComparison.Ordinal, out JToken t)) return fallback;

            switch (t.Type)
            {
                case JTokenType.Boolean:
                    return (bool)t;
                case JTokenType.Integer:
                    return Int(parent, key, 0) != 0;
                case JTokenType.String:
                    string s = ((string)t).Trim();
                    if (string.Equals(s, "true", StringComparison.OrdinalIgnoreCase)) return true;
                    if (string.Equals(s, "false", StringComparison.OrdinalIgnoreCase)) return false;
                    return fallback;
                default:
                    return fallback;
            }
        }

        // Keeps line breaks (a quest's text may have them), turns a tab into a space, and drops every other control character, which would
        // draw as a box or nothing.
        private static string Clean(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.Length > max) s = s.Substring(0, max);

            StringBuilder sb = null;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool tab = c == '\t';
                bool bad = c < ' ' && c != '\n' && !tab || c == '\u007f';

                if (bad || tab)
                {
                    if (sb == null) sb = new StringBuilder(s, 0, i, s.Length);
                    if (tab) sb.Append(' ');
                    continue;
                }
                sb?.Append(c);
            }
            return (sb != null ? sb.ToString() : s).Trim();
        }
    }

    // The words the windows print. Pure apart from QText, so the same lines can be checked outside the game: a quest's own text (titles,
    // labels, item and skill names, a giver's lines) is the other mod's or an admin's and is shown as sent; only the mod's own words around it
    // are in the player's language (9L), and those are the keys below.
    internal static class QuestText
    {
        // The offline self-test (QuestSelfTest) compares these lines with their English text whatever the game's language is: it sets this
        // for the length of its run, on the one thread the game runs everything on.
        internal static bool EnglishOnly;

        // The key's words in the player's language (or in English, for the self-test). QuestTracker and QuestWindows use it too, so one switch covers all.
        internal static string Say(string key, params object[] words) => EnglishOnly ? QText.En(key, words) : QText.L(key, words);

        // "1 h 5 min", "9 min 41 s", "30 s". Seconds only matter while a limit is short.
        public static string Duration(int seconds)
        {
            if (seconds < 0) seconds = 0;

            if (seconds >= 3600)
            {
                int h = seconds / 3600, m = seconds % 3600 / 60;
                return m == 0 ? Say("qst_dur_h", h) : Say("qst_dur_h_min", h, m);
            }

            if (seconds >= 600) return Say("qst_dur_min", seconds / 60);
            if (seconds >= 60)
            {
                int s = seconds % 60;
                return s == 0 ? Say("qst_dur_min", seconds / 60) : Say("qst_dur_min_s", seconds / 60, s);
            }
            return Say("qst_dur_s", seconds);
        }

        // One reward as a phrase. A kind this build has never heard of reads as "something": the facade promises it arrives with nothing but
        // its kind, and the window must neither fail nor invent.
        public static string Reward(QuestReward r)
        {
            if (r == null) return "";

            string text;
            switch (r.Kind)
            {
                case "item":
                    string name = r.Label.Length > 0 ? r.Label : r.Prefab;
                    text = name.Length == 0 ? Say("qst_reward_an_item") : Say("qst_reward_item", r.Count, name);
                    break;
                case "skill_xp":
                    string skill = r.Label.Length > 0 ? r.Label : r.Skill;
                    text = skill.Length == 0 ? Say("qst_reward_xp") : Say("qst_reward_skill_xp", skill);
                    break;
                case "flag":
                case "key":
                case "boost":
                    // An option of a choose_one that hands over nothing to carry: a side to take. Its label is the whole of it.
                    text = r.Label.Length > 0 ? r.Label : r.Kind;
                    break;
                case "random":
                    text = r.Options.Count == 0 ? Say("qst_reward_surprise") : Say("qst_reward_random", Join(r.Options, " / "));
                    break;
                case "choose":
                    text = r.Options.Count == 0 ? Say("qst_reward_choice") : Say("qst_reward_choose", Join(r.Options, " / "));
                    break;
                default:
                    text = Say("qst_reward_something");
                    break;
            }

            return r.Chance < 100 ? Say("qst_reward_chance", text, r.Chance) : text;
        }

        private static string Join(List<QuestReward> list, string separator)
        {
            var parts = new List<string>(list.Count);
            foreach (QuestReward r in list) parts.Add(Reward(r));
            return string.Join(separator, parts);
        }

        // "Reward: ..." for everything except a choice (a window draws those as options to pick from). Empty when there is nothing to say.
        public static string RewardsLine(List<QuestReward> rewards, bool skipChoose)
        {
            var parts = new List<string>();
            foreach (QuestReward r in rewards)
            {
                if (skipChoose && r.IsChoose) continue;
                string text = Reward(r);
                if (text.Length > 0) parts.Add(text);
            }
            return parts.Count == 0 ? "" : string.Join(", ", parts);
        }

        // "Boars  3/5", or "step_two: 2" for a retired quest's raw counter.
        public static string Count(QuestObjective o)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            return o.IsRawCounter ? o.Have.ToString(ci) : o.Have.ToString(ci) + "/" + o.Need.ToString(ci);
        }

        public static string ObjectiveLine(QuestObjective o)
        {
            string label = o.Label.Length > 0 ? o.Label : o.Id;
            return label.Length == 0 ? Count(o) : label + "  " + Count(o);
        }

        // IMGUI styles from the gilt theme render rich text, and a name or title is somebody else's text. Taking the angle brackets out is the
        // whole defence; the body styles turn rich text off instead, and never need this.
        public static string Plain(string s)
        {
            return string.IsNullOrEmpty(s) ? "" : s.Replace("<", "").Replace(">", "");
        }

        // "Quest by Nomadicwar"
        public static string Credit(string credit)
        {
            return string.IsNullOrEmpty(credit) ? "" : Say("qst_credit", credit);
        }
    }
}
