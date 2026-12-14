using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx;
using HarmonyLib;

namespace QuestMod
{
    // 9L (libs-Tools/IMPLEMENTATIONS/9L-LOCALIZATION.md). COPIED from VikingOS's Localization/VosLocalization.cs at commit 27dc978,
    // itself a port of Njord 2.1.2's Core/NjordLocalization.cs (the studio's reference for a mod without Jotunn). Changed from
    // the mod's copy: the names, the token prefix, where the files are, and one guard for a headless server (Plugin.Awake reads
    // Localization.m_instance, never the instance getter, which BUILDS a Localization where there is none).
    // Every string a player sees is a "qst_" token in the player's game language. The prefix is NOT the mod's name on purpose:
    // a name can change (it did once, on 2026-12-13), and a rename of every key in ten files is not something to do at all.
    //
    // The mod has no Jotunn, so it does what Jotunn does by hand: a Localization.SetupLanguage postfix writes the mod's words
    // into Valheim's own dictionary, English first and the language on top, so a key a language lacks stays English.
    //
    // Where a word comes from (later wins, key by key):
    //   1. English, compiled in (Localization/English/English.<Area>.cs, one dictionary per area of the mod): always there, so a
    //      token can never show as "[vos_...]".
    //   2. Translations/<Language>/quests.json, embedded in the DLL (the English file is the source for translators).
    //   3. BepInEx/config/<ModInfo.ConfigFolder>/Translations/<Language>/*.json on the player's machine: fix a word or add a language with no
    //      rebuild. A broken file is a warning and is skipped; unknown keys are ignored.
    // Config names and descriptions, console commands, the log, GameObject names, layout ids and slot keys stay English: they
    // are file keys and identifiers, not text (9L trap 6).
    //
    // IMGUI and TextMeshPro code asks QText.L(key, words...) (the current language's merged dictionary), never
    // Localization.Localize per frame: no cache churn, and a player or item name with a "$" in it is never read as a token.
    public static class QText
    {
        // The English source: every area's dictionary, merged once. Translations/English/quests.json must say exactly the same
        // (tools/check_translations.py). A key defined twice is a bug in the source and is logged; the first one stands.
        public static readonly Dictionary<string, string> English = MergeEnglish();

        private static Dictionary<string, string> MergeEnglish()
        {
            var all = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Dictionary<string, string> area in QEnglish.Areas)
            {
                foreach (var kv in area)
                {
                    if (all.ContainsKey(kv.Key)) { Plugin.Log?.LogWarning($"Localization: the English key '{kv.Key}' is defined twice; the first one stands."); continue; }
                    all[kv.Key] = kv.Value;
                }
            }
            return all;
        }

        private static Dictionary<string, string> _current = English;

        /// <summary>The language the mod's words are in now (the last Localization.SetupLanguage).</summary>
        public static string Language { get; private set; } = "English";

        internal static void SetCurrent(string language, Dictionary<string, string> words)
        {
            Language = language ?? "English";
            _current = words ?? English;
        }

        /// <summary>A word of the mod in the player's language, $1.. replaced by <paramref name="words"/>. Never throws; an unknown
        /// key comes back as itself.</summary>
        public static string L(string key, params object[] words)
        {
            string text;
            if (key == null) return string.Empty;
            if (!_current.TryGetValue(key, out text) && !English.TryGetValue(key, out text))
                text = key;
            return Insert(text, words);
        }

        /// <summary>The English line, for the log and for text that travels to other machines.</summary>
        public static string En(string key, params object[] words) =>
            Insert(English.TryGetValue(key, out string text) ? text : key, words);

        /// <summary>One of two keys by count: "_one" for exactly 1, else "_many" (each language words both as it can).</summary>
        public static string Count(string stem, int n, params object[] words)
        {
            var all = new object[(words?.Length ?? 0) + 1];
            all[0] = n;
            if (words != null) Array.Copy(words, 0, all, 1, words.Length);
            return L(stem + (n == 1 ? "_one" : "_many"), all);
        }

        private static string Insert(string text, object[] words)
        {
            if (words == null) return text;
            // Highest first, so "$1" never eats the start of "$10".
            for (int i = words.Length - 1; i >= 0; i--)
                text = text.Replace("$" + (i + 1), Word(words[i]));
            return text;
        }

        private static string Word(object w)
        {
            if (w == null) return string.Empty;
            if (w is IFormattable f) return f.ToString(null, CultureInfo.InvariantCulture);
            return w.ToString();
        }

        // ─────────────────────────────────────────────────────────────
        // TEXT FROM ANOTHER MACHINE (9L trap 2)
        // ─────────────────────────────────────────────────────────────

        // A server answers some requests with an English sentence (an older client on a newer server reads it
        // as it is). The receiver turns a sentence it recognises back into its own language; anything else shows as sent.
        private static List<(string key, Regex match)> _wire;

        public static string FromWire(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text;

            try
            {
                if (_wire == null)
                {
                    var list = new List<(string, Regex)>();
                    foreach (var kv in English)
                    {
                        if (!kv.Key.StartsWith("qst_wire_", StringComparison.Ordinal)) continue;
                        string pattern = "^" + Regex.Escape(kv.Value) + "$";
                        for (int i = 1; i <= 9; i++)
                            pattern = pattern.Replace(Regex.Escape("$" + i), "(?<w" + i + ">.+?)");
                        list.Add((kv.Key, new Regex(pattern, RegexOptions.CultureInvariant)));
                    }
                    _wire = list;
                }

                foreach (var (key, match) in _wire)
                {
                    Match m = match.Match(text);
                    if (!m.Success) continue;
                    var words = new List<object>();
                    for (int i = 1; i <= 9 && m.Groups["w" + i].Success; i++)
                        words.Add(m.Groups["w" + i].Value);
                    return L(key, words.ToArray());
                }
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning($"Localization: A message from the server was shown as sent: {e.Message}");
            }

            return text;
        }
    }

    public static class QuestLocalization
    {
        public const string ResourcePrefix = "QuestMod.Translations.";   // the csproj's LogicalName; the assembly's neutral name, not the mod's
        public const string TemplateFile = "TEMPLATE-English.json";
        public static string OverrideDir => Path.Combine(Paths.ConfigPath, ModInfo.ConfigFolder, "Translations");

        /// <summary>Every language the mod knows and its words: English, the built-in nine, and the player's overrides.</summary>
        public static readonly Dictionary<string, Dictionary<string, string>> Languages =
            new Dictionary<string, Dictionary<string, string>>();

        /// <summary>Languages and token counts loaded, for the log and the test driver.</summary>
        public static readonly Dictionary<string, int> Loaded = new Dictionary<string, int>();

        private static readonly AccessTools.FieldRef<Localization, Dictionary<string, string>> Translations =
            AccessTools.FieldRefAccess<Localization, Dictionary<string, string>>("m_translations");

        private static bool _setUp;

        /// <summary>From Plugin.Awake: reads the built-in and the override files once. Harmless on a headless server.</summary>
        public static void Setup()
        {
            if (_setUp)
                return;
            _setUp = true;

            Languages.Clear();
            Languages["English"] = new Dictionary<string, string>(QText.English);

            try { LoadEmbedded(); }
            catch (Exception e) { Plugin.Log?.LogWarning($"Localization: Built-in translations not loaded (English stays): {e.Message}"); }

            try { LoadOverrides(); }
            catch (Exception e) { Plugin.Log?.LogWarning($"Localization: Translation overrides not loaded: {e.Message}"); }

            Loaded.Clear();
            var parts = new List<string>();
            foreach (var kv in Languages)
            {
                Loaded[kv.Key] = kv.Value.Count;
                parts.Add($"{kv.Key} {kv.Value.Count}");
            }
            Plugin.Log?.LogInfo($"Localization: {Loaded.Count} languages ({string.Join(", ", parts)}) of {QText.English.Count} tokens.");

            WriteTemplate();
        }

        /// <summary>The words for <paramref name="language"/>: English under the language (a key a language lacks stays English).</summary>
        public static Dictionary<string, string> WordsFor(string language)
        {
            var words = new Dictionary<string, string>(QText.English);
            if (!string.IsNullOrEmpty(language) && language != "English" && Languages.TryGetValue(language, out var lang))
                foreach (var kv in lang)
                    words[kv.Key] = kv.Value;
            else if (Languages.TryGetValue("English", out var en))
                foreach (var kv in en)
                    words[kv.Key] = kv.Value;   // an English override file


            return words;
        }

        /// <summary>From the Localization.SetupLanguage postfix, at load and on every language change: puts the mod's words
        /// for <paramref name="language"/> into Valheim's dictionary and empties its cache.</summary>
        public static void Apply(Localization loc, string language)
        {
            if (!_setUp)
                Setup();

            if (string.IsNullOrEmpty(language))
                language = QText.Language;

            Dictionary<string, string> words = WordsFor(language);
            QText.SetCurrent(language, words);

            if (loc == null)
                return;

            try
            {
                Dictionary<string, string> map = Translations(loc);
                foreach (var kv in words)
                    map[kv.Key] = kv.Value;

                // Localize keeps an LRU cache of what it has already translated: without a flush a word changed by an override
                // or a language change keeps its old text.
                object cache = AccessTools.Field(typeof(Localization), "m_cache")?.GetValue(loc);
                cache?.GetType().GetMethod("EvictAll")?.Invoke(cache, null);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning($"Localization: Could not add the mod's words: {e.Message}");
            }
        }

        private static void LoadEmbedded()
        {
            Assembly asm = typeof(QuestLocalization).Assembly;
            foreach (string name in asm.GetManifestResourceNames())
            {
                if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.Ordinal))
                    continue;
                string lang = name.Substring(ResourcePrefix.Length, name.Length - ResourcePrefix.Length - ".json".Length);
                try
                {
                    using (Stream s = asm.GetManifestResourceStream(name))
                    using (var r = new StreamReader(s, Encoding.UTF8))
                        Merge(lang, r.ReadToEnd(), "built-in " + lang);
                }
                catch (Exception e)
                {
                    Plugin.Log?.LogWarning($"Localization: Built-in {lang} translation skipped: {e.Message}");
                }
            }
        }

        private static void LoadOverrides()
        {
            string root = OverrideDir;
            if (!Directory.Exists(root))
                return;

            foreach (string dir in Directory.GetDirectories(root))
            {
                string lang = Path.GetFileName(dir);
                foreach (string file in Directory.GetFiles(dir, "*.json"))
                {
                    try
                    {
                        Merge(lang, File.ReadAllText(file, Encoding.UTF8), file);
                        Plugin.Log?.LogInfo($"Translation override loaded: {lang}/{Path.GetFileName(file)}");
                    }
                    catch (Exception e)
                    {
                        Plugin.Log?.LogWarning($"Translation override {file} skipped: {e.Message}");
                    }
                }
            }
        }

        private static void Merge(string lang, string json, string source)
        {
            if (string.IsNullOrEmpty(lang) || !char.IsUpper(lang[0]))
            {
                Plugin.Log?.LogWarning($"{source}: '{lang}' is not a Valheim language name (e.g. German, Portuguese_Brazilian); skipped.");
                return;
            }

            Dictionary<string, string> parsed = QFlatJson.Parse(json);
            if (!Languages.TryGetValue(lang, out var words))
                Languages[lang] = words = new Dictionary<string, string>();

            int unknown = 0;
            foreach (var kv in parsed)
            {
                string key = kv.Key.TrimStart('$');
                if (string.IsNullOrEmpty(kv.Value)) continue;            // empty = "not translated yet": English shows
                if (!QText.English.ContainsKey(key)) { unknown++; continue; }
                words[key] = kv.Value;
            }
            if (unknown > 0)
                Plugin.Log?.LogWarning($"{source}: {unknown} unknown key(s) ignored.");
        }

        // The current English source next to the overrides, for anyone writing a translation. It sits at the folder's top
        // level, where nothing is loaded from, and is rewritten only when the English changed.
        private static void WriteTemplate()
        {
            try
            {
                string text = QFlatJson.Write(QText.English);
                string path = Path.Combine(OverrideDir, TemplateFile);
                if (File.Exists(path) && File.ReadAllText(path, Encoding.UTF8) == text)
                    return;
                Directory.CreateDirectory(OverrideDir);
                File.WriteAllText(path, text, new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning($"Localization: Translation template not written (non-fatal): {e.Message}");
            }
        }
    }

    /// <summary>
    /// A JSON object of string values, nothing more: what a translation file is. A translation file needs no JSON library: this
    /// is the whole of what it needs. Anything else (a nested object, a number, a trailing comma) is an error, and the file
    /// is skipped with a warning.
    /// </summary>
    public static class QFlatJson
    {
        public static Dictionary<string, string> Parse(string json)
        {
            var result = new Dictionary<string, string>();
            int i = 0;
            if (json == null) throw new FormatException("empty file");
            if (json.Length > 0 && json[0] == '﻿') i++;   // a BOM is tolerated here; check_translations refuses it in the repo

            Skip(json, ref i);
            Expect(json, ref i, '{');
            Skip(json, ref i);
            if (Peek(json, i) == '}') { i++; return End(json, i, result); }

            while (true)
            {
                Skip(json, ref i);
                string key = ReadString(json, ref i);
                Skip(json, ref i);
                Expect(json, ref i, ':');
                Skip(json, ref i);
                string value = ReadString(json, ref i);
                result[key] = value;
                Skip(json, ref i);
                char c = Peek(json, i);
                if (c == ',') { i++; continue; }
                if (c == '}') { i++; return End(json, i, result); }
                throw new FormatException($"',' or '}}' expected at character {i}");
            }
        }

        private static Dictionary<string, string> End(string json, int i, Dictionary<string, string> result)
        {
            Skip(json, ref i);
            if (i < json.Length) throw new FormatException($"text after the closing '}}' at character {i}");
            return result;
        }

        private static char Peek(string s, int i) => i < s.Length ? s[i] : '\0';

        private static void Skip(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        private static void Expect(string s, ref int i, char c)
        {
            if (Peek(s, i) != c) throw new FormatException($"'{c}' expected at character {i}");
            i++;
        }

        private static string ReadString(string s, ref int i)
        {
            Expect(s, ref i, '"');
            var sb = new StringBuilder();
            while (true)
            {
                if (i >= s.Length) throw new FormatException("a string never ends");
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) throw new FormatException("a string never ends");
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("a \\u escape is cut short");
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: throw new FormatException($"unknown escape \\{e} at character {i - 1}");
                }
            }
        }

        public static string Write(Dictionary<string, string> words)
        {
            var sb = new StringBuilder("{\n");
            int n = 0;
            foreach (var kv in words)
            {
                sb.Append("  ").Append(Quote(kv.Key)).Append(": ").Append(Quote(kv.Value));
                sb.Append(++n < words.Count ? ",\n" : "\n");
            }
            return sb.Append("}\n").ToString();
        }

        private static string Quote(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.Append('"').ToString();
        }
    }

    // Valheim builds its dictionary in SetupLanguage (at start and on every language change): the mod's words go in after it.
    [HarmonyPatch(typeof(Localization), nameof(Localization.SetupLanguage))]
    internal static class QuestLocalizationPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Localization __instance, string language)
        {
            try { QuestLocalization.Apply(__instance, language); }
            catch (Exception e) { Plugin.Log?.LogWarning("Localization: could not add the mod's words after a language change (English stays). " + e.Message); }
        }
    }
}
