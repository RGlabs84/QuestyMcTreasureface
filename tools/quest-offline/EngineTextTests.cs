// T: the engine speaks in tokens (9L, milestone 2 slice 3). The engine runs on the SERVER, which does not know any player's language, so the
// words it says (a refusal, why a quest is locked, "nothing for you", a notice, a retired quest) are engine TOKENS ("qst_eng_wait|d3725",
// Quests\Engine\Api\EngineText.cs) that the CLIENT draws in the player's language. These lines check, with no game:
//   T1-T3   every engine token the code uses has English, and an entry in each of the nine languages' embedded files (the DLL's own copy)
//   T4-T6   a token with arguments resolves with them in place, in English and in another language; time, lists and escapes
//   T7-T8   an author's plain text passes through untouched, and nothing malformed throws
//   T9-T12  a document the real engine builds (locked, cooldown, nothing to offer, a refusal, a retired quest) carries a token that the
//           client's resolver turns into English words; and what the API hands to partners has the words already in it
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using QuestMod.Offline.Engine;
using QuestMod.Quests.Engine;
using QuestMod.Quests.Server;

namespace QuestMod.Offline
{
    internal static class EngineTextTests
    {
        static readonly string[] Languages = { "German", "French", "Spanish", "Portuguese_Brazilian", "Russian", "Polish", "Chinese", "Korean", "Japanese" };

        // The DLL's own embedded file for a language (what a player gets), read with the mod's own flat reader.
        static Dictionary<string, string> Embedded(string language)
        {
            var asm = typeof(QText).Assembly;
            using (Stream s = asm.GetManifestResourceStream(QuestLocalization.ResourcePrefix + language + ".json"))
            {
                if (s == null) return null;
                using (var r = new StreamReader(s, System.Text.Encoding.UTF8)) return QFlatJson.Parse(r.ReadToEnd());
            }
        }

        // Every qst_eng_ literal in the engine's source: a token the code can say.
        static HashSet<string> TokensInSource(out string where)
        {
            string dll = typeof(QText).Assembly.Location;
            string root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(dll), "..", "..", ".."));
            string engine = Path.Combine(root, "Quests", "Engine");
            where = engine;
            var found = new HashSet<string>(StringComparer.Ordinal);
            if (!Directory.Exists(engine)) return found;
            foreach (string file in Directory.GetFiles(engine, "*.cs", SearchOption.AllDirectories))
                foreach (Match m in Regex.Matches(File.ReadAllText(file), "\"(qst_eng_[a-z0-9_]+)\""))
                    if (!m.Groups[1].Value.EndsWith("_", StringComparison.Ordinal)) found.Add(m.Groups[1].Value);   // "qst_eng_tier_" is a built prefix, not a token
            return found;
        }

        static string Placeholders(string text) => string.Join("", Regex.Matches(text ?? "", @"\$\d").Cast<Match>().Select(m => m.Value).Distinct().OrderBy(x => x, StringComparer.Ordinal));

        const string Giver = "g.npc", Quiet = "q.npc", Own = "o.npc";

        internal static void Run(Action<bool, string, string, string> check)
        {
            // ---- T1-T3: the keys ---------------------------------------------------------------------------------------------------------
            var english = QText.English.Where(kv => kv.Key.StartsWith("qst_eng_", StringComparison.Ordinal)).ToDictionary(kv => kv.Key, kv => kv.Value);
            HashSet<string> used = TokensInSource(out string engineDir);
            var unknownToEnglish = used.Where(k => !QText.English.ContainsKey(k)).ToList();
            check(used.Count > 0 && unknownToEnglish.Count == 0, "T1",
                "every engine token the engine's source can say has English text compiled in",
                used.Count == 0 ? "no source found at " + engineDir : $"{used.Count - unknownToEnglish.Count} of {used.Count} tokens in Quests\\Engine have English; {english.Count} engine keys in all" + (unknownToEnglish.Count > 0 ? "; missing " + string.Join(", ", unknownToEnglish) : ""));

            var neverSaid = english.Keys.Where(k => !used.Contains(k)).ToList();
            check(neverSaid.Count == 0, "T2", "no engine key sits in English that the engine never says",
                neverSaid.Count == 0 ? $"{english.Count} keys, all said" : "unused: " + string.Join(", ", neverSaid));

            int cells = 0, missing = 0;
            var gaps = new List<string>();
            foreach (string lang in Languages)
            {
                Dictionary<string, string> words = Embedded(lang);
                foreach (var kv in english)
                {
                    cells++;
                    string text;
                    if (words == null || !words.TryGetValue(kv.Key, out text) || string.IsNullOrWhiteSpace(text) || Placeholders(text) != Placeholders(kv.Value))
                    {
                        missing++;
                        if (gaps.Count < 4) gaps.Add(lang + ":" + kv.Key);
                    }
                }
            }
            check(missing == 0 && cells == english.Count * Languages.Length, "T3", "every engine token has an entry in each of the nine languages' embedded files, with its $1 $2 kept",
                $"{cells - missing} of {cells} entries ({english.Count} keys x {Languages.Length} languages)" + (gaps.Count > 0 ? "; gaps " + string.Join(", ", gaps) : ""));

            // ---- T4-T6: arguments in place ---------------------------------------------------------------------------------------------------
            string wait = EngineText.Make("qst_eng_wait", Arg.Secs(3725));
            string finished = EngineText.Make("qst_eng_req_finished", "Boars in the Barley");
            string tier = EngineText.Make("qst_eng_req_tier", Arg.Token(EngineText.Make("qst_eng_tier_3")), "Swords");
            string many = EngineText.Make("qst_eng_too_many", 10);
            bool wasEnglish = QuestMod.Quests.QuestText.EnglishOnly;
            QuestMod.Quests.QuestText.EnglishOnly = true;   // the same switch the reader's self-test uses: English whatever the game's language
            string r1, r2, r3, r4, r5;
            try
            {
                r1 = EngineText.Resolve(wait);
                r2 = EngineText.Resolve(finished);
                r3 = EngineText.Resolve(tier);
                r4 = EngineText.Resolve(many);
                r5 = EngineText.Resolve(EngineText.Make("qst_eng_wait", Arg.Secs(45)));
            }
            finally { QuestMod.Quests.QuestText.EnglishOnly = wasEnglish; }
            check(wait == "qst_eng_wait|d3725" && r1 == "You must wait 1 h 2 min before taking that again." && r5 == "You must wait 45 s before taking that again.",
                "T4", "a time becomes a token with its seconds, and the client draws it as words (1 h 2 min, 45 s)", $"'{wait}' -> '{r1}'; '{r5}'");
            check(finished == "qst_eng_req_finished|tBoars in the Barley" && r2 == "Requires finishing \"Boars in the Barley\"" && r4 == "You already have 10 quests in progress.",
                "T5", "a quest's title and a number go in at $1 and the phrase's own quotation marks stay", $"'{r2}'; '{r4}'");
            check(r3 == "Requires Bondi Swords", "T6", "a token inside a token (a tier word) is drawn first, then put in its place", $"'{tier}' -> '{r3}'");

            // another language: German words under the same token (the mod's own embedded file, as a player on German gets it)
            string german, germanWait;
            Dictionary<string, string> de = Embedded("German");
            var deWords = new Dictionary<string, string>(QText.English);
            foreach (var kv in de) deWords[kv.Key] = kv.Value;
            QText.SetCurrent("German", deWords);
            try
            {
                german = EngineText.Resolve(finished);
                germanWait = EngineText.Resolve(wait);
            }
            finally { QText.SetCurrent("English", null); }
            string germanNow = EngineText.Resolve(finished);
            check(german == "Erfordert den Abschluss von „Boars in the Barley“" && germanWait.StartsWith("Du musst 1 h 2 min warten") && germanNow == r2 && QText.Language == "English",
                "T6b", "the same token is German in a German game (the title stays the author's), and English again when the language is put back",
                $"'{german}'; '{germanWait}'; after: '{germanNow}'");

            // ---- T7-T8: plain text and bad input -------------------------------------------------------------------------------------------------
            string[] plain =
            {
                "I have no work for you today.", "Nothing today", "", "Requires finishing \"X\"", "qst_eng", "qst_eng_", "qst_engine room", "Qst_eng_nothing",
                "qst_eng_no_such_phrase_in_this_build", "qst_eng_no_such|tx", "qst_eng_Nothing", "qst_eng_wait is a word an author may write", "|qst_eng_nothing", "see qst_eng_nothing"
            };
            var changed = plain.Where(p => EngineText.Resolve(p) != p).ToList();
            check(changed.Count == 0 && EngineText.Resolve(null) == null, "T7", "an author's own words (and a phrase this build has never heard of) pass through Resolve exactly as they came",
                changed.Count == 0 ? $"{plain.Length} of {plain.Length} plain strings, and null, unchanged" : "changed: " + string.Join(" | ", changed));

            string tricky = "Fire|Ice\\Wind \"quoted\" qst_eng_nothing";
            string trickyToken = EngineText.Make("qst_eng_req_finished", tricky);
            string lookalike = EngineText.Make("qst_eng_req", "qst_eng_nothing");
            string[] bad = { "qst_eng_wait|dabc", "qst_eng_wait|d", "qst_eng_wait|", "qst_eng_wait|zq", "qst_eng_req_finished", "qst_eng_wait|d99999999999999999999", "qst_eng_req|k" + new string('\\', 5), "qst_eng_req_any" };
            var thrown = new List<string>();
            foreach (string b in bad)
            {
                try { EngineText.English(b); }
                catch (Exception e) { thrown.Add(b + ": " + e.GetType().Name); }
            }
            check(EngineText.English(trickyToken) == "Requires finishing \"" + tricky + "\"" && EngineText.English(lookalike) == "Requires qst_eng_nothing" && thrown.Count == 0,
                "T8", "a title with | and \\ in it comes through whole, a word that looks like a token inside an argument stays a word, and a malformed token never throws",
                $"'{EngineText.English(trickyToken)}'; '{EngineText.English(lookalike)}'; {bad.Length - thrown.Count} of {bad.Length} malformed strings survived" + (thrown.Count > 0 ? "; threw " + string.Join(", ", thrown) : ""));

            // ---- T9-T12: a document the real engine builds ---------------------------------------------------------------------------------------
            var store = new QuestStore { World = "TestWorld", WorldUid = 1 };
            foreach (string id in new[] { Giver, Quiet, Own })
                store.BoundGivers[id] = new BoundGiver { NpcId = id, Name = id, Role = "", Town = "" };
            LoadResult loaded = Fixtures.Load(@"{
  ""givers"": {
    ""g"": { ""npc"": ""g.npc"" },
    ""q"": { ""npc"": ""q.npc"" },
    ""o"": { ""npc"": ""o.npc"", ""nothing_text"": ""Nothing today, friend."" }
  },
  ""quests"": [
    { ""id"": ""open"", ""title"": ""Open"", ""giver"": ""g"", ""kill"": ""Boar"" },
    { ""id"": ""cd"", ""title"": ""Cooling Down"", ""giver"": ""g"", ""kill"": ""Boar"", ""repeat"": { ""after"": ""1h"" } },
    { ""id"": ""gate"", ""title"": ""Gated"", ""giver"": ""g"", ""kill"": ""Boar"", ""visibility"": ""locked"", ""requires"": { ""flag"": ""vip"" } },
    { ""id"": ""hidden_q"", ""title"": ""Hidden"", ""giver"": ""q"", ""kill"": ""Boar"", ""requires"": { ""flag"": ""vip"" } },
    { ""id"": ""hidden_o"", ""title"": ""Hidden Too"", ""giver"": ""o"", ""kill"": ""Boar"", ""requires"": { ""flag"": ""vip"" } }
  ]
}");
            var clock = new FakeClock();
            var book = new EngineQuestBook(loaded.Catalog, store, clock, new ScriptedRandom(0.0));
            IQuestBook b2 = book;
            const string P = "Steam_9:900";

            b2.OpenDialog(P, Giver);
            book.CreditKill(P, "Boar", 0);
            bool tookCd = b2.Accept(P, "cd");
            book.CreditKill(P, "Boar", 0);
            bool handed = b2.TurnIn(P, "cd", 0);
            QuestMod.Quests.QuestDialog dlg = QuestMod.Quests.QuestJson.TryParseDialog(b2.DialogJson(P), out var parsed, out _) ? parsed : null;
            QuestMod.Quests.DialogEntry locked = dlg?.Entries.Find(e => e.QuestId == "gate");
            QuestMod.Quests.DialogEntry cool = dlg?.Entries.Find(e => e.QuestId == "cd");
            bool wasE = QuestMod.Quests.QuestText.EnglishOnly;
            QuestMod.Quests.QuestText.EnglishOnly = true;
            string lockedWords, coolWords;
            try
            {
                lockedWords = locked == null ? "" : EngineText.Resolve(locked.Reason);
                coolWords = cool == null ? "" : QuestMod.Quests.QuestText.Say("qst_cooldown", QuestMod.Quests.QuestText.Duration(cool.TimeLeftS));
            }
            finally { QuestMod.Quests.QuestText.EnglishOnly = wasE; }
            check(tookCd && handed && locked != null && locked.State == "locked" && locked.Reason == "qst_eng_req|tvip" && lockedWords == "Requires vip"
                  && cool != null && cool.State == "cooldown" && cool.TimeLeftS == 3600 && coolWords == "Available again in 1 h.",
                "T9", "the document for a locked entry carries the token, not a sentence, and the client's resolver turns it into English words; a cooldown carries seconds, drawn by the client",
                locked == null ? "no locked entry" : $"locked reason '{locked.Reason}' -> '{lockedWords}'; cooldown {cool?.TimeLeftS} s -> '{coolWords}'");

            // a giver with nothing to offer: the engine's own default is a token; the giver's own line (from a quest file) is plain text and is sent as it is
            b2.OpenDialog(P, Quiet);
            QuestMod.Quests.QuestDialog quiet = QuestMod.Quests.QuestJson.TryParseDialog(b2.DialogJson(P), out var qp, out _) ? qp : null;
            b2.OpenDialog(P, Own);
            QuestMod.Quests.QuestDialog own = QuestMod.Quests.QuestJson.TryParseDialog(b2.DialogJson(P), out var op, out _) ? op : null;
            check(quiet != null && quiet.Entries.Count == 0 && quiet.NothingText == "qst_eng_nothing" && EngineText.English(quiet.NothingText) == "I have nothing for you at the moment."   // starter rewrite 2026-12-13
                  && own != null && own.NothingText == "Nothing today, friend." && EngineText.Resolve(own.NothingText) == "Nothing today, friend.",
                "T10", "a giver with nothing to offer sends the engine's token, and one whose quest file says its own words sends them untouched",
                $"default '{quiet?.NothingText}' -> '{(quiet == null ? "" : EngineText.English(quiet.NothingText))}'; the file's '{own?.NothingText}'");

            // a refusal, and a retired quest in the journal
            b2.OpenDialog(P, Giver);
            bool wrongGiver = b2.Accept(P, "hidden_q");
            string denial = book.LastDenial(P);
            var cat = ClientCatalog.Parse(ClientCatalog.Build(loaded.Catalog));
            var retiredState = new JournalState { MaxActive = 10 };
            retiredState.Active.Add(new QuestMod.Quests.Engine.JournalQuest { Id = "gone", Title = "Old Quest", State = JournalStates.Retired });
            QuestMod.Quests.QuestJournal retired = QuestMod.Quests.QuestJson.TryParseJournal(JournalJson.Build(cat, retiredState, PlainLabeler.Instance, null, 0), out var rj, out _) ? rj : null;
            string retiredText = retired?.Active.Count == 1 ? retired.Active[0].Text : "";
            check(!wrongGiver && denial.StartsWith("qst_eng_") && EngineText.English(denial).Length > 0 && !EngineText.English(denial).StartsWith("qst_eng_")
                  && retiredText == "qst_eng_retired" && EngineText.English(retiredText) == "This quest is no longer available. You can abandon it.",
                "T11", "a refusal and a retired quest's journal text are tokens too, and each reads as an English sentence when resolved",
                $"refusal '{denial}' -> '{EngineText.English(denial)}'; retired '{retiredText}' -> '{EngineText.English(retiredText)}'");

            // what the API hands to another mod: the same document with the words in it
            string raw = b2.OpenDialog(P, Giver) ? b2.DialogJson(P) : null;
            string handedOver = EngineText.ResolveDocument(raw);
            JObject before = JObject.Parse(raw), after = JObject.Parse(handedOver);
            string reasonAfter = (string)after["entries"].First(e => (string)e["quest"] == "gate")["reason"];
            bool onlyReasonChanged = JToken.DeepEquals(Without(before), Without(after)) && (string)before["entries"].First(e => (string)e["quest"] == "gate")["reason"] == "qst_eng_req|tvip";
            string none = b2.JournalJson(P);
            check(reasonAfter == "Requires vip" && onlyReasonChanged && ReferenceEquals(EngineText.ResolveDocument(none), none) && !none.Contains("\"qst_eng_") && !handedOver.Contains("qst_eng_"),
                "T12", "the document the API gives a partner has the engine's words in it already (only those strings differ), and a document with no token is handed over as it is",
                $"reason '{reasonAfter}'; shape equal apart from the reason: {onlyReasonChanged}");

            string pt = EngineText.English(EngineText.Any(new[] { EngineText.Make("qst_eng_req", "a"), EngineText.Make("qst_eng_req", "b"), EngineText.Make("qst_eng_req", "c") }));
            check(pt == "Requires one of: Requires a; Requires b; Requires c", "T13", "an 'any of' reason carries its reasons as arguments and the client joins them", $"'{pt}'");
        }

        // The document without the one locked entry's reason, so the rest can be compared whole.
        static JObject Without(JObject doc)
        {
            var copy = (JObject)doc.DeepClone();
            foreach (JToken e in copy["entries"]) if ((string)e["quest"] == "gate") ((JObject)e).Remove("reason");
            return copy;
        }
    }
}
