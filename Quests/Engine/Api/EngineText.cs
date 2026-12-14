using System;
using ViewText = QuestMod.Quests.QuestText;   // the windows' words (the engine has its own class called QuestText)
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace QuestMod.Quests.Engine
{
    // THE ENGINE'S OWN WORDS, AS TOKENS (9L, milestone 2 slice 3). The engine runs on the SERVER, which does not know any player's
    // language; the words it says (a refusal, why a quest is locked, "nothing for you", a notice) reach the player inside the two
    // JSON documents or a denial. So the engine never writes the sentence: it writes a TOKEN with its arguments, and the CLIENT turns
    // the token into words in the player's own language when it draws (EngineText.Resolve -> QText, Localization/English/English.Engine.cs).
    //
    // THE FORMAT. One string, in the field that used to hold the sentence ("reason", "nothingText", a journal "text", a denial, a notice):
    //
    //     token := "qst_eng_" name { "|" arg }          e.g.  qst_eng_wait|d3725        qst_eng_req_finished|tBoars at the Gates
    //     arg   := <tag> <payload>                      the tag is ONE letter:
    //                t  text, shown as it is           (a quest's title, a flag's name: the author's own words, never translated)
    //                d  a length of time, in seconds   (drawn as "1 h 5 min" in the player's language, by the windows' QuestText.Duration)
    //                k  another token, inside this one (its own "|" and "\" written as below; this is how a list of reasons is carried)
    //     In an arg a "\" is written "\\" and a "|" is written "\|". Nothing else is escaped, and no control character is used
    //     (the client's reader strips them).
    //
    // WHAT IS A TOKEN AND WHAT IS NOT. Only the engine's OWN fixed phrases are tokens. Anything a quest author or an admin wrote
    // (titles, offer text, a giver's nothing_text from a quest file, a "message" action, a flag's name) is plain text and passes through
    // Resolve UNCHANGED: Resolve only touches a string that begins with "qst_eng_", whose name is made of lower-case letters, digits and
    // underscores, and is a key this build knows. Anything else (an unknown name from a newer server, a malformed token, ordinary
    // words) is returned exactly as it came, and Resolve never throws. The client's own pack reasons (qst_pack_*) are already words in
    // the player's language when they are made, and stay plain here.
    //
    // WHO USES WHAT. The server only BUILDS (Make, Arg.*): nothing here touches Localization or QText on the build path. The client
    // RESOLVES (Resolve, in the drawn language; English, in English for logs, admin output and the offline checks).
    internal readonly struct Arg
    {
        internal readonly string Wire;
        private Arg(string wire) { Wire = wire; }

        /// <summary>The author's own words, or a name: shown as it is.</summary>
        internal static Arg Text(string s) => new Arg("t" + Escape(s ?? ""));

        /// <summary>A whole number, shown as digits.</summary>
        internal static Arg Num(int n) => new Arg("t" + n.ToString(CultureInfo.InvariantCulture));

        /// <summary>A length of time in seconds, drawn in the player's language.</summary>
        internal static Arg Secs(int seconds) => new Arg("d" + Math.Max(0, seconds).ToString(CultureInfo.InvariantCulture));

        /// <summary>Another token (built by Make), carried inside this one.</summary>
        internal static Arg Token(string token) => new Arg("k" + Escape(token ?? ""));

        public static implicit operator Arg(string s) => Text(s);
        public static implicit operator Arg(int n) => Num(n);

        internal static string Escape(string s) => s.IndexOf('\\') < 0 && s.IndexOf('|') < 0 ? s : s.Replace("\\", "\\\\").Replace("|", "\\|");
    }

    internal static class EngineText
    {
        internal const string Prefix = "qst_eng_";

        /// <summary>The one phrase that takes a LIST: "Requires one of: $1". Its arguments are the reasons, however many; the client joins them
        /// ("a; b; c") with the key below and puts the result in $1. (Nesting a list in a token would double the escapes at every level.)</summary>
        internal const string AnyKey = "qst_eng_req_any";

        /// <summary>The pair template the list is joined with, two at a time ("$1; $2"); a language words its own separator.</summary>
        internal const string ListKey = "qst_eng_list";

        private const int MaxDepth = 6;

        // ---- build (the server's side: pure) ----------------------------------------------------------------------------------------------

        /// <summary>A token: the key and its arguments in the wire form above.</summary>
        internal static string Make(string key, params Arg[] args)
        {
            if (args == null || args.Length == 0) return key;
            var sb = new StringBuilder(key);
            foreach (Arg a in args) sb.Append('|').Append(a.Wire);
            return sb.ToString();
        }

        /// <summary>The phrase for "any of these": each reason is one argument (a token, or plain words).</summary>
        internal static string Any(IEnumerable<string> reasons)
        {
            var args = new List<Arg>();
            foreach (string t in reasons) args.Add(Arg.Token(t));
            return Make(AnyKey, args.ToArray());
        }

        /// <summary>Whether a string is shaped like an engine token (it still has to name a key this build knows to be resolved).</summary>
        internal static bool LooksLikeToken(string text) =>
            !string.IsNullOrEmpty(text) && text.StartsWith(Prefix, StringComparison.Ordinal);

        // ---- resolve (the client's side) ----------------------------------------------------------------------------------------------------

        /// <summary>The words of <paramref name="text"/> in the player's language when it is an engine token; anything else, as it came.</summary>
        internal static string Resolve(string text) => Resolve(text, false, 0);

        /// <summary>The same in English whatever the game's language is: for the log, an admin's console and the offline checks.</summary>
        internal static string English(string text) => Resolve(text, true, 0);

        private static string Resolve(string text, bool english, int depth)
        {
            if (!LooksLikeToken(text) || depth > MaxDepth) return text;
            try
            {
                if (!TryParse(text, out string key, out List<string> pieces)) return text;

                var words = new List<object>(pieces.Count);
                foreach (string piece in pieces)
                {
                    char tag = piece.Length > 0 ? piece[0] : 't';
                    string payload = piece.Length > 0 ? piece.Substring(1) : "";
                    switch (tag)
                    {
                        case 'd':
                            words.Add(int.TryParse(payload, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) ? Duration(seconds, english) : payload);
                            break;
                        case 'k':
                            words.Add(Resolve(payload, english, depth + 1));
                            break;
                        case 't':
                            words.Add(payload);
                            break;
                        default:
                            words.Add(piece);   // a tag this build does not know: the argument as it is
                            break;
                    }
                }

                if (key == AnyKey) words = new List<object> { Join(words, english) };
                return Say(key, english, words.ToArray());
            }
            catch (Exception)
            {
                return text;
            }
        }

        // ---- a whole document, for the partners (QuestingQuestAPI) ----------------------------------------------------------------------

        // Another mod reads the two documents through QuestingQuestAPI and draws their words as they are, and has never heard of tokens.
        // So what it is handed has every engine token (a locked entry's "reason", the giver's "nothingText", a retired quest's journal "text")
        // already turned into words in the player's language: the document's shape is the same, only those strings differ. A document with
        // no token in it is handed over untouched (the same string, not a copy). The last answer is kept, so a partner that asks every
        // frame costs one comparison.
        private static string _docIn, _docOut, _docLanguage;

        internal static string ResolveDocument(string json)
        {
            if (string.IsNullOrEmpty(json) || json.IndexOf("\"" + Prefix, StringComparison.Ordinal) < 0) return json;
            if (ReferenceEquals(json, _docIn) && _docLanguage == QText.Language) return _docOut;
            string result = json;
            try
            {
                var root = JToken.Parse(json) as JContainer;
                if (root == null) return json;
                bool changed = false;
                foreach (JProperty p in root.Descendants().OfType<JProperty>().ToList())
                {
                    if (p.Value.Type != JTokenType.String || !(p.Name == "reason" || p.Name == "nothingText" || p.Name == "text")) continue;
                    string was = (string)p.Value;
                    string now = Resolve(was);
                    if (string.Equals(was, now, StringComparison.Ordinal)) continue;
                    p.Value = now;
                    changed = true;
                }
                if (changed) result = root.ToString(Newtonsoft.Json.Formatting.None);
            }
            catch (Exception)
            {
                result = json;   // a document this cannot read is handed over as it is: the window's own reader decides what to do with it
            }
            _docIn = json;
            _docOut = result;
            _docLanguage = QText.Language;
            return result;
        }

        private static string Join(List<object> words, bool english)
        {
            if (words.Count == 0) return "";
            string joined = words[0].ToString();
            for (int i = 1; i < words.Count; i++) joined = Say(ListKey, english, joined, words[i]);
            return joined;
        }

        private static string Say(string key, bool english, params object[] words) => english ? QText.En(key, words) : ViewText.Say(key, words);

        private static string Duration(int seconds, bool english)
        {
            if (!english) return ViewText.Duration(seconds);
            bool was = ViewText.EnglishOnly;
            ViewText.EnglishOnly = true;
            try { return ViewText.Duration(seconds); }
            finally { ViewText.EnglishOnly = was; }
        }

        // The key (checked: a whole lower-case Valheim word that this build has English for) and the arguments, unescaped, tag still on.
        private static bool TryParse(string text, out string key, out List<string> pieces)
        {
            key = null;
            pieces = new List<string>();
            var cur = new StringBuilder();
            bool first = true;
            for (int i = 0; i <= text.Length; i++)
            {
                if (i == text.Length || text[i] == '|')
                {
                    if (first)
                    {
                        key = cur.ToString();
                        first = false;
                    }
                    else pieces.Add(cur.ToString());
                    cur.Clear();
                    continue;
                }
                char c = text[i];
                if (!first && c == '\\' && i + 1 < text.Length)
                {
                    cur.Append(text[++i]);
                    continue;
                }
                cur.Append(c);
            }

            if (key == null || key.Length <= Prefix.Length) return false;
            foreach (char c in key)
                if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_')) return false;
            return QText.English.ContainsKey(key);
        }
    }
}
