// Came from VALtimaOnline, Quests/Core/Format/YamlReader.cs (401 lines).
// Changed: REWRITTEN to read JSON with Newtonsoft (the game's own) in place of YAML with YamlDotNet (the owner's answer to
// q03, "port-engine-json"). The surface is the old one, renamed: YamlContext/YamlText/YamlMap are JsonContext/JsonText/JsonMap,
// and a YAML node is a JToken (a block is a JObject, a list a JArray, a word a JValue, a key its JProperty). New here: Load,
// which turns a file's text into that tree, and Of, a word's text.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace QuestMod.Quests.Engine
{
    // THE STRICT READER THE QUEST FILES ARE READ WITH. Newtonsoft gives a tree of tokens with line and column; this walks it by hand
    // (no object mapping) so every problem can name its place, and so an unknown key is an ERROR with a "did you mean": a misspelt condition
    // must never be dropped silently, which is how KG's parser turns a typo into an unconditional quest (design section 5.3, trap 9).
    //
    // A file holds ONE JSON value. // and /* */ comments are allowed, and so is a comma after the last entry. A name written twice in
    // one block is an error. Newtonsoft also lets a few things through that stricter readers refuse (single quotes, unquoted names);
    // they mean what they look like, so they are not errors here.
    internal sealed class JsonContext
    {
        internal readonly string File;
        internal readonly DiagnosticList Diagnostics;

        /// <summary>The quest being read, so each message carries it.</summary>
        internal string QuestId;

        private string[] _lines = new string[0];

        internal JsonContext(string file, DiagnosticList diagnostics)
        {
            File = file;
            Diagnostics = diagnostics;
        }

        // The file's text as one tree. False when it is not JSON at all: the reason is reported, at its line and column. A file
        // with nothing in it (or only comments) is true with a null root.
        internal bool Load(string text, out JToken root)
        {
            text = text ?? "";
            _lines = text.Split('\n');
            root = null;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Double })
                {
                    var settings = new JsonLoadSettings
                    {
                        CommentHandling = CommentHandling.Ignore,
                        LineInfoHandling = LineInfoHandling.Load,
                        DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
                    };
                    bool any;
                    do any = reader.Read();
                    while (any && reader.TokenType == JsonToken.Comment);
                    if (!any) return true;
                    root = JToken.Load(reader, settings);
                    while (reader.Read())
                    {
                        if (reader.TokenType == JsonToken.Comment) continue;
                        Broken(reader.LineNumber, reader.LinePosition, "there is more after the end of the first value: a file holds one");
                        root = null;
                        return false;
                    }
                }
            }
            catch (JsonReaderException e)
            {
                Broken(e.LineNumber, e.LinePosition, Plain(e.Message));
                root = null;
                return false;
            }
            return true;
        }

        private void Broken(int line, int column, string why) =>
            Diagnostics.Error(new SourcePos(File, Math.Max(1, line), Math.Max(1, column)), null, "the file is not valid JSON: " + why);

        // Newtonsoft's sentence without its "Path ..., line N, position M." tail (the message already names the place), and the
        // commonest mistakes said plainly.
        private static string Plain(string message)
        {
            string m = message ?? "";
            int tail = m.IndexOf(" Path '", StringComparison.Ordinal);
            if (tail > 0) m = m.Substring(0, tail);
            const string twice = "Property with the name '";
            if (m.StartsWith(twice, StringComparison.Ordinal))
            {
                int end = m.LastIndexOf("' already exists", StringComparison.Ordinal);
                if (end > twice.Length) return "'" + m.Substring(twice.Length, end - twice.Length) + "' appears twice in this block";
            }
            if (m.StartsWith("Additional text encountered", StringComparison.Ordinal)) return "there is more after the end of the first value: a file holds one";
            if (m.StartsWith("After parsing a value", StringComparison.Ordinal)) return "a ',' or a closing bracket is missing before this";
            if (m.StartsWith("Unterminated string", StringComparison.Ordinal)) return "a text is missing its closing quote";
            if (m.StartsWith("Unexpected character encountered while parsing value", StringComparison.Ordinal)) return "a value was expected here (is a text missing its quotes?)";
            if (m.IndexOf("is not valid for closing", StringComparison.Ordinal) >= 0) return "the brackets do not match: { closes with } and [ with ]";
            if (m.StartsWith("Unexpected end", StringComparison.Ordinal) || m.StartsWith("Error reading", StringComparison.Ordinal)) return "the file ends too early (is a bracket not closed?)";
            return m;
        }

        // Where a token STARTS, as an editor shows it. Newtonsoft reports where it ends (a name: at its colon; a text: at its closing
        // quote; a number: at its last digit; a block or a list: at its bracket), so this walks back along the line.
        internal SourcePos Pos(JToken node)
        {
            var info = node as IJsonLineInfo;
            if (info == null || !info.HasLineInfo()) return new SourcePos(File, 0, 0);
            int line = info.LineNumber, column = info.LinePosition;
            if (line < 1 || line > _lines.Length || node is JContainer && !(node is JProperty)) return new SourcePos(File, line, column);
            string s = _lines[line - 1];
            int i = Math.Min(column, s.Length) - 1;
            if (node is JProperty)
                while (i > 0 && (s[i] == ':' || char.IsWhiteSpace(s[i]))) i--;
            if (i >= 0 && (s[i] == '"' || s[i] == '\''))
            {
                char quote = s[i];
                for (int j = i - 1; j >= 0; j--)
                {
                    if (s[j] != quote) continue;
                    int slashes = 0;
                    while (j - 1 - slashes >= 0 && s[j - 1 - slashes] == '\\') slashes++;
                    if (slashes % 2 == 0) return new SourcePos(File, line, j + 1);
                }
            }
            else
                while (i > 0 && " \t,:[{".IndexOf(s[i - 1]) < 0) i--;
            return new SourcePos(File, line, Math.Max(0, i) + 1);
        }

        internal void Error(JToken node, string message) => Diagnostics.Error(Pos(node), QuestId, message);
        internal void Warn(JToken node, string message) => Diagnostics.Warn(Pos(node), QuestId, message);
    }

    internal static class JsonText
    {
        // A value that means "nothing here": null.
        internal static bool IsNull(JToken node) => node != null && (node.Type == JTokenType.Null || node.Type == JTokenType.Undefined);

        // A word's text, whatever it was written as ("5", 5 and true read as the old YAML words did). Empty for null; null when
        // the token is not a single value.
        internal static string Of(JToken node)
        {
            var v = node as JValue;
            if (v == null) return null;
            if (v.Value == null) return "";
            if (v.Value is bool b) return b ? "true" : "false";
            if (v.Value is double d) return d.ToString("R", CultureInfo.InvariantCulture);
            return Convert.ToString(v.Value, CultureInfo.InvariantCulture);
        }

        internal static bool TryBool(string text, out bool value)
        {
            switch ((text ?? "").Trim().ToLowerInvariant())
            {
                case "true": case "yes": case "on": case "1": value = true; return true;
                case "false": case "no": case "off": case "0": value = false; return true;
                default: value = false; return false;
            }
        }

        internal static bool TryInt(string text, out int value) =>
            int.TryParse((text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

        internal static bool TryDouble(string text, out double value) =>
            double.TryParse((text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !double.IsNaN(value) && !double.IsInfinity(value);

        // Durations: 30s, 5m, 2h, 1d, 1h30m, 90 (a bare number is seconds), 1.5h. At most one day-and-up unit each; no negative values.
        internal static bool TryDuration(string text, out int seconds)
        {
            seconds = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string t = text.Trim().ToLowerInvariant().Replace(" ", "");
            double total = 0;
            int i = 0;
            bool any = false;
            while (i < t.Length)
            {
                int start = i;
                while (i < t.Length && (char.IsDigit(t[i]) || t[i] == '.')) i++;
                if (i == start) return false;
                if (!double.TryParse(t.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double number)) return false;
                double unit = 1;
                if (i < t.Length)
                {
                    char u = t[i];
                    if (u == 's') unit = 1;
                    else if (u == 'm') unit = 60;
                    else if (u == 'h') unit = 3600;
                    else if (u == 'd') unit = 86400;
                    else return false;
                    i++;
                }
                else if (any) return false;   // "1h30": a trailing bare number after a unit is ambiguous
                total += number * unit;
                any = true;
            }
            if (!any || total < 0 || total > int.MaxValue) return false;
            seconds = (int)Math.Round(total);
            return true;
        }

        // A quest, giver, flag or objective id: lower case letters, digits, underscore, dot and minus.
        internal static bool IsValidId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 80) return false;
            foreach (char c in id)
            {
                bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '.' || c == '-';
                if (!ok) return false;
            }
            return true;
        }

        // How far apart two words are, for "did you mean". Small inputs only.
        internal static int Distance(string a, string b)
        {
            a = a ?? ""; b = b ?? "";
            var prev = new int[b.Length + 1];
            var cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = char.ToLowerInvariant(a[i - 1]) == char.ToLowerInvariant(b[j - 1]) ? 0 : 1;
                    cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                }
                var tmp = prev; prev = cur; cur = tmp;
            }
            return prev[b.Length];
        }
    }

    // A block being read. Every key the reader asks for is marked used; Finish reports whatever is left as unknown.
    internal sealed class JsonMap
    {
        private readonly JsonContext _ctx;
        private readonly Dictionary<string, JProperty> _entries = new Dictionary<string, JProperty>(StringComparer.Ordinal);
        private readonly List<string> _order = new List<string>();
        private readonly HashSet<string> _asked = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _used = new HashSet<string>(StringComparer.Ordinal);
        private JsonMap _fallback;
        private HashSet<string> _fallbackKeys;

        internal readonly JObject Node;

        private JsonMap(JObject node, JsonContext ctx)
        {
            Node = node;
            _ctx = ctx;
            foreach (JProperty p in node.Properties())
            {
                _entries[p.Name] = p;   // a name written twice never gets this far: Load refuses the file
                _order.Add(p.Name);
            }
        }

        // Reads a token as a block, or reports what it is instead. Null when it is not one.
        internal static JsonMap Of(JToken node, JsonContext ctx, string what)
        {
            var map = node as JObject;
            if (map == null)
            {
                if (!(node != null && JsonText.IsNull(node))) ctx.Error(node, $"{what} must be a block of named fields, not {Describe(node)}");
                return null;
            }
            return new JsonMap(map, ctx);
        }

        internal static string Describe(JToken node)
        {
            if (node is JObject) return "a block";
            if (node is JArray) return "a list";
            if (node is JValue) return JsonText.IsNull(node) ? "nothing" : "the text '" + Clip(JsonText.Of(node)) + "'";
            return "something else";
        }

        private static string Clip(string text)
        {
            text = text ?? "";
            return text.Length <= 40 ? text : text.Substring(0, 37) + "...";
        }

        internal IReadOnlyList<string> Keys => _order;
        internal int Count => _order.Count;
        internal JsonContext Context => _ctx;

        // A block's own value for a key is used first; a key a file's `defaults:` (or a chain) names fills in when the block has none. Only the
        // keys in `keys` can be filled in that way, so a default can never supply a quest's id, title or objectives.
        internal void SetFallback(JsonMap fallback, HashSet<string> keys)
        {
            _fallback = fallback;
            _fallbackKeys = keys;
        }

        private bool TryGet(string key, out JProperty p)
        {
            _asked.Add(key);
            if (_entries.TryGetValue(key, out p))
            {
                _used.Add(key);
                return true;
            }
            if (_fallback != null && _fallbackKeys != null && _fallbackKeys.Contains(key)) return _fallback.TryGet(key, out p);
            return false;
        }

        internal bool Has(string key)
        {
            _asked.Add(key);
            if (_entries.ContainsKey(key)) return true;
            return _fallback != null && _fallbackKeys != null && _fallbackKeys.Contains(key) && _fallback.Has(key);
        }

        // Whether the block itself (not its defaults) has this key.
        internal bool HasOwn(string key)
        {
            _asked.Add(key);
            return _entries.ContainsKey(key);
        }

        // The value under a key (marked used), or null when the key is absent or null.
        internal JToken Take(string key)
        {
            if (!TryGet(key, out JProperty p)) return null;
            return JsonText.IsNull(p.Value) ? null : p.Value;
        }

        // Same, but a null value still counts as present (for `repeat` and the like).
        internal bool TakePresent(string key, out JToken value)
        {
            if (!TryGet(key, out JProperty p))
            {
                value = null;
                return false;
            }
            value = p.Value;
            return true;
        }

        internal JToken KeyNode(string key) => _entries.TryGetValue(key, out JProperty p) ? p : null;

        // A key that is known but not read here (a chain's fields that its steps read): it is not an unknown word.
        internal void MarkUsed(string key)
        {
            _asked.Add(key);
            if (_entries.ContainsKey(key)) _used.Add(key);
        }

        internal string TakeString(string key)
        {
            JToken n = Take(key);
            if (n == null) return null;
            if (!(n is JValue))
            {
                _ctx.Error(n, $"'{key}' must be text, not {Describe(n)}");
                return null;
            }
            return JsonText.Of(n);
        }

        internal int? TakeInt(string key, int min = int.MinValue, int max = int.MaxValue)
        {
            JToken n = Take(key);
            if (n == null) return null;
            string text = JsonText.Of(n);
            if (text == null || !JsonText.TryInt(text, out int v))
            {
                _ctx.Error(n, $"'{key}' must be a whole number, not {Describe(n)}");
                return null;
            }
            if (v < min || v > max)
            {
                _ctx.Error(n, $"'{key}' must be between {min} and {max}, not {v}");
                return null;
            }
            return v;
        }

        internal double? TakeDouble(string key, double min = double.MinValue, double max = double.MaxValue)
        {
            JToken n = Take(key);
            if (n == null) return null;
            string text = JsonText.Of(n);
            if (text == null || !JsonText.TryDouble(text, out double v))
            {
                _ctx.Error(n, $"'{key}' must be a number, not {Describe(n)}");
                return null;
            }
            if (v < min || v > max)
            {
                _ctx.Error(n, $"'{key}' must be between {min.ToString(CultureInfo.InvariantCulture)} and {max.ToString(CultureInfo.InvariantCulture)}, not {v.ToString(CultureInfo.InvariantCulture)}");
                return null;
            }
            return v;
        }

        internal bool? TakeBool(string key)
        {
            JToken n = Take(key);
            if (n == null) return null;
            string text = JsonText.Of(n);
            if (text == null || !JsonText.TryBool(text, out bool v))
            {
                _ctx.Error(n, $"'{key}' must be true or false, not {Describe(n)}");
                return null;
            }
            return v;
        }

        // A duration in seconds ("30s", "5m", "1h30m"). Null when absent or wrong.
        internal int? TakeDuration(string key)
        {
            JToken n = Take(key);
            if (n == null) return null;
            string text = JsonText.Of(n);
            if (text == null || !JsonText.TryDuration(text, out int seconds))
            {
                _ctx.Error(n, $"'{key}' must be a duration such as 30s, 5m, 2h or 1d, not {Describe(n)}");
                return null;
            }
            return seconds;
        }

        // One word or a list of words: "completed": "x" and "completed": ["x", "y"] read the same.
        internal List<string> TakeStringList(string key)
        {
            JToken n = Take(key);
            if (n == null) return null;
            return ReadStringList(n, key, _ctx);
        }

        internal static List<string> ReadStringList(JToken n, string what, JsonContext ctx)
        {
            var list = new List<string>();
            if (n is JValue)
            {
                if (!JsonText.IsNull(n)) list.Add(JsonText.Of(n));
                return list;
            }
            if (n is JArray seq)
            {
                foreach (JToken item in seq)
                {
                    if (!(item is JValue))
                    {
                        ctx.Error(item, $"'{what}' lists words, not {Describe(item)}");
                        continue;
                    }
                    list.Add(JsonText.Of(item));
                }
                return list;
            }
            ctx.Error(n, $"'{what}' must be a word or a list of words, not {Describe(n)}");
            return list;
        }

        // The keys nobody asked for: one error each, with the nearest known word when one is close.
        internal void Finish(string context)
        {
            foreach (string key in _order)
            {
                if (_used.Contains(key)) continue;
                JProperty keyNode = _entries[key];
                string best = null;
                int bestDistance = 3;
                foreach (string known in _asked)
                {
                    int d = JsonText.Distance(key, known);
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = known;
                    }
                }
                _ctx.Error(keyNode, $"'{key}' is not a field of {context}" + (best != null ? $" (did you mean '{best}'?)" : ""));
            }
        }

        // Which of the given keys are present (marked used): for blocks where exactly one kind key is wanted.
        internal List<string> PresentOf(IEnumerable<string> keys)
        {
            var list = new List<string>();
            foreach (string k in keys)
            {
                _asked.Add(k);
                if (_entries.ContainsKey(k)) list.Add(k);
            }
            return list;
        }
    }
}
