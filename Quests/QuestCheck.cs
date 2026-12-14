using System;
using QuestMod.Configuration;
using QuestMod.Quests.Server;

namespace QuestMod.Quests
{
    // quest_check - what to run when the quest windows do not appear, and the self-test they were built against. (In VikingOS
    // this was vikingos_questcheck.)
    //
    // It reports every quest source and why it is or is not serving, what the windows are doing (drawing, waiting, off, failed),
    // what this program is doing as a server, reads the live journal and dialog through the source in use and parses them with
    // the same reader the windows use, and then runs the offline checks (QuestSelfTest) - the pinned JSON of the documents'
    // version 1, and documents that are wrong in every way a document can be - printing only what failed. Nothing here
    // changes the game: it reads.
    internal static class QuestCheck
    {
        public static void Run(Action<string> say)
        {
            say("quest_check: the sources");
            foreach (IQuestSource s in QuestSources.Every) say("  " + s.Name.PadRight(13) + ": " + s.Describe());
            say("  server       : " + QuestServer.Describe());
            say("  settings     : Quest Windows " + OnOff(QuestConfig.QuestWindowsOn) + ", Pinned Quests On Screen " + OnOff(QuestConfig.Tracker)
                + ", journal key " + QuestConfig.JournalKey.Value + ", Test Quests " + OnOff(QuestConfig.TestQuests) + " (the server's)");
            say("  windows      : " + QuestWindows.Describe());

            IQuestSource source = QuestSources.Current;
            if (source != null)
            {
                say("quest_check: what " + source.Name + " says right now");
                Live(source, say);
            }

            say("quest_check: offline");
            int failed = QuestSelfTest.Run(line =>
            {
                if (line.IndexOf("FAIL", StringComparison.Ordinal) >= 0 || line.StartsWith("questcheck (offline)", StringComparison.Ordinal)) say(line);
            });

            say(failed == 0 ? "quest_check: all offline checks passed." : $"quest_check: {failed} offline check(s) FAILED - see above.");
        }

        private static void Live(IQuestSource source, Action<string> say)
        {
            if (!source.Ready)
            {
                say("  journal      : not arrived");
            }
            else
            {
                string json = source.JournalJson();
                if (json == null)
                {
                    say("  journal      : Ready, but the source gave no text");
                }
                else if (QuestJson.TryParseJournal(json, out QuestJournal j, out string error))
                {
                    say($"  journal      : read - {json.Length} characters, {j.Active.Count} active of {j.MaxActive}, {j.Done.Count} finished, {QuestPins.Count} pinned");
                    foreach (JournalQuest q in j.Active)
                    {
                        say($"                 {q.Id}  [{q.State}]  \"{q.Title}\"  {q.Objectives.Count} objective(s){(QuestPins.IsPinned(q.Id) ? "  PINNED" : "")}");
                    }
                }
                else
                {
                    say($"  journal      : NOT READABLE - {error}");
                    say("                 (the quest windows switch themselves off when this happens)");
                }
            }

            string dialog = source.DialogJson();
            if (dialog == null)
            {
                say("  dialog       : none open");
            }
            else if (QuestJson.TryParseDialog(dialog, out QuestDialog d, out string dialogError))
            {
                say($"  dialog       : read - {dialog.Length} characters, {d.NpcName} ({d.NpcId}), {d.Entries.Count} entr{(d.Entries.Count == 1 ? "y" : "ies")}");
                foreach (DialogEntry e in d.Entries)
                {
                    string choice = e.Chooser != null ? $", a choice of {e.Chooser.Options.Count}" : "";
                    say($"                 {e.QuestId}  [{e.State}]  \"{e.Title}\"{choice}{(e.Credit.Length > 0 ? ", by " + e.Credit : "")}");
                }
            }
            else
            {
                say($"  dialog       : NOT READABLE - {dialogError}");
            }
        }

        private static string OnOff(BepInEx.Configuration.ConfigEntry<bool> entry) => entry != null && entry.Value ? "on" : "off";
    }
}
