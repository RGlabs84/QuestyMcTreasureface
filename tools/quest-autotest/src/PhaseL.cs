// Phase L (9L): every word of the mod in ten languages, against the repository's own translation files (the runner passes
// their folder in QUEST_AUTOTEST_TRANSLATIONS). The language is switched the way the game's settings do (SetLanguage, which
// clears the cache: 9L trap 5), and put back at the end. Modelled on AwayFromHome's tools/afh-autotest/src/PhaseL.cs.
//
// For each language: the mod's own lookup (QText.L, what the windows draw from) and the game's (Localization.Localize of
// the token) both give the file's word for every key; a missing-token mark ([key]) never appears. The journal is then
// photographed in German, Russian, Chinese, Japanese and Korean, the scripts a font can let down.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using QuestMod;
using QuestMod.Configuration;
using QuestMod.Quests;
using UnityEngine;

namespace QuestAutoTest
{
    public partial class AutoTest
    {
        static readonly string[] Langs9L = { "English", "German", "French", "Spanish", "Portuguese_Brazilian", "Russian", "Polish", "Chinese", "Korean", "Japanese" };

        IEnumerator PhaseL()
        {
            string dir = Environment.GetEnvironmentVariable("QUEST_AUTOTEST_TRANSLATIONS");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) { Result("SKIP", "L the ten languages", "QUEST_AUTOTEST_TRANSLATIONS is not set: the repository's translation files are not known to the driver"); yield break; }

            Localization loc = Localization.instance;
            string original = loc.GetSelectedLanguage();
            bool wasTest = QuestConfig.TestQuests.Value;
            var missingMark = new Regex(@"\[[A-Za-z0-9_]+\]");
            try
            {
                Check(QuestLocalization.Loaded.Count >= 10 && QText.English.Count > 0, "L0 the built-in languages are loaded", $"{QuestLocalization.Loaded.Count} languages of {QText.English.Count} tokens");

                QuestConfig.TestQuests.Value = true;
                yield return WaitFor(() => QuestSources.Server.Ready && QuestWindows.Active, 20f);

                foreach (string lang in Langs9L)
                {
                    Dictionary<string, string> want = QFlatJson.Parse(File.ReadAllText(Path.Combine(dir, lang, "quests.json")));
                    loc.SetLanguage(lang);
                    yield return null;
                    yield return Sec(0.3f);

                    var bad = new List<string>();
                    int n = 0;
                    foreach (string key in QText.English.Keys)
                    {
                        n++;
                        string file = want.TryGetValue(key, out string t) && !string.IsNullOrEmpty(t) ? t : QText.English[key];
                        string mine = QText.L(key);
                        string game = loc.Localize("$" + key);
                        if (mine != file) bad.Add($"{key}: the mod says '{mine}', the file '{file}'");
                        else if (game != file) bad.Add($"{key}: the game says '{game}', the file '{file}'");
                        else if (missingMark.IsMatch(mine)) bad.Add($"{key}: '{mine}' reads as a missing token");
                    }
                    Check(QText.Language == lang && bad.Count == 0, $"L {lang}: every word is the file's, from the mod's lookup and from the game's",
                        bad.Count == 0 ? $"{n} of {n} keys" : $"{bad.Count} of {n} wrong: " + string.Join(" || ", bad.GetRange(0, Math.Min(3, bad.Count))));

                    if (lang == "German" || lang == "Russian" || lang == "Chinese" || lang == "Japanese" || lang == "Korean")
                    {
                        if (!QuestWindows.JournalWindow.IsOpen) QuestWindows.ToggleJournalFromOutside();
                        yield return Sec(0.6f);
                        yield return Shot("L-journal-" + lang);
                        if (QuestWindows.JournalWindow.IsOpen) QuestWindows.ToggleJournalFromOutside();
                        yield return Sec(0.2f);
                    }
                }
            }
            finally
            {
                loc.SetLanguage(original);
                QuestConfig.TestQuests.Value = wasTest;
            }
            yield return Sec(0.3f);
            Check(loc.GetSelectedLanguage() == original && QText.Language == original, "L the language is put back", $"{loc.GetSelectedLanguage()} (was {original})");
        }
    }
}
