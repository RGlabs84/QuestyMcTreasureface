// Phase Q: the quest loop, end to end, in a single-player world. A single-player game is its own server, so every request
// below goes client half -> QuestServer -> the test book -> the documents -> the windows, with no wire between the halves
// (the wire itself is the server smoke's and the two-player rig's to show).
//
// The driver asks the way a click does: through the quest source. It never writes quest state itself.
using System.Collections;
using System.Linq;
using QuestMod.Configuration;
using QuestMod.Quests;
using QuestMod.Quests.Server;
using QuestMod.UI;
using UnityEngine;

namespace QuestAutoTest
{
    public partial class AutoTest
    {
        static bool RegistryOpen(string id) => QuestWindowRegistry.State().Any(kv => kv.Key == id && kv.Value);

        IEnumerator PhaseQ()
        {
            Player p = Player.m_localPlayer;
            ServerQuestSource server = QuestSources.Server;
            bool wasTest = QuestConfig.TestQuests.Value;
            QuestBookMode wasBook = QuestConfig.QuestBook.Value;
            try
            {
                // Nothing is served, nothing is drawn, the journal key says why. (Since the real book exists, "nothing" needs Quest Book Off
                // as well as Test Quests off: the default book is Files.)
                NoQuestBook();
                yield return Sec(1.5f);
                bool toggled = QuestWindows.ToggleJournalFromOutside();
                Check(!server.Available && !QuestWindows.Active && !toggled && !QuestWindows.WindowOpen, "Q1 with the server's Test Quests off there are no quests and no windows",
                    $"server source: {server.Describe()}; windows: {QuestWindows.Describe()}");

                // The server's setting on: the client is told, and the windows take the quest UI.
                QuestConfig.TestQuests.Value = true;
                yield return WaitFor(() => server.Available && QuestWindows.Active, 20f);
                Check(waitOk && QuestServer.Book is TestQuestBook, "Q2 with Test Quests on the server serves the test book and the windows are drawing",
                    $"server: {QuestServer.Describe()}; windows: {QuestWindows.Describe()}");
                if (!waitOk) yield break;

                // The journal.
                yield return WaitFor(() => server.Ready, 10f);
                QuestWindows.ToggleJournalFromOutside();
                yield return Sec(0.6f);
                Check(QuestWindows.JournalWindow.IsOpen && RegistryOpen(QuestWindows.JournalId) && !RegistryOpen(QuestWindows.DialogId), "Q3 the journal opens",
                    $"journal window {QuestWindows.JournalWindow.IsOpen}, registry: " + string.Join(", ", QuestWindowRegistry.State().Select(kv => kv.Key + "=" + kv.Value)));
                yield return Shot("Q-journal-empty");
                QuestWindows.ToggleJournalFromOutside();
                yield return Sec(0.4f);
                Check(!QuestWindows.WindowOpen && p.TakeInput(), "Q4 the journal closes and the player takes input again", $"window open {QuestWindows.WindowOpen}, Player.TakeInput {p.TakeInput()}");

                // The giver's dialog, opened the way the console command quest_test talk does.
                bool sent = server.OpenDialog(TestQuestBook.GiverId);
                yield return WaitFor(() => QuestWindows.DialogWindow.IsOpen, 5f);
                QuestDialog d = ReadDialog(server.DialogJson());
                Check(sent && waitOk && d != null && d.Entries.Count == 3 && RegistryOpen(QuestWindows.DialogId), "Q5 the giver's dialog opens with the server's three test quests",
                    d == null ? "no readable dialog" : string.Join(", ", d.Entries.Select(e => e.QuestId + "=" + e.State)));
                yield return Shot("Q-dialog-offers");

                // Take a quest: a request, then the server's answer.
                server.Accept("test_gather");
                yield return WaitFor(() => ReadJournal(server.JournalJson())?.Active.Count == 1, 5f);
                d = ReadDialog(server.DialogJson());
                Check(waitOk && d != null && d.Entries[0].State == "progress", "Q6 accepting a quest puts it in the journal, in progress", $"journal {ReadJournal(server.JournalJson())?.Active.Count} active; dialog entry {d?.Entries[0].State}");

                // The server refuses a hand-in the objectives do not allow. The window's button is greyed; the request is sent anyway.
                server.TurnIn("test_gather", 0);
                yield return Sec(0.8f);
                QuestJournal j = ReadJournal(server.JournalJson());
                Check(j != null && j.Active.Count == 1 && j.Done.Count == 0, "Q7 a hand-in sent before the objectives are done changes nothing (the server refused it)", $"{j?.Active.Count} active, {j?.Done.Count} finished");

                for (int i = 0; i < 3; i++) { server.TestAdvance(); yield return Sec(0.3f); }
                yield return WaitFor(() => ReadJournal(server.JournalJson())?.Active.FirstOrDefault()?.IsReady == true, 5f);
                Check(waitOk, "Q8 three test steps make the quest ready to hand in", $"objective {ReadJournal(server.JournalJson())?.Active.FirstOrDefault()?.Objectives.FirstOrDefault()?.Have}/3");
                yield return Shot("Q-dialog-report");

                server.TurnIn("test_gather", 0);
                yield return WaitFor(() => ReadJournal(server.JournalJson())?.Done.Count == 1, 5f);
                d = ReadDialog(server.DialogJson());
                Check(waitOk && d != null && d.Entries[0].State == "cooldown" && d.Entries[2].State == "offer", "Q9 the hand-in finishes the quest, starts its cooldown and unlocks the next",
                    d == null ? "no dialog" : string.Join(", ", d.Entries.Select(e => e.QuestId + "=" + e.State)));
                Check(!p.GetInventory().HaveItem("$item_coins"), "Q10 the test book pays nothing: no coins were given", $"coins in the bag: {p.GetInventory().CountItems("$item_coins")}");
                yield return Shot("Q-dialog-cooldown");

                // A pinned quest shows on the screen once the window is shut.
                server.Accept("test_choice");
                yield return WaitFor(() => ReadJournal(server.JournalJson())?.Active.Count == 1, 5f);
                server.CloseDialog();
                yield return WaitFor(() => !QuestWindows.DialogWindow.IsOpen, 5f);
                Check(waitOk && !QuestWindows.WindowOpen, "Q11 closing the dialog shuts its window", $"dialog window {QuestWindows.DialogWindow.IsOpen}");

                bool pinned = QuestPins.Toggle("test_choice");
                QuestWindows._blocksDirty = true;
                yield return Sec(0.8f);
                Rect r = PanelRect();   // this mod's own readout, or the box a claiming host (VikingOS) draws the pinned quests in
                p.m_customData.TryGetValue(QuestPins.DataKey, out string saved);
                Check(pinned && QuestWindows.PinnedBlocks.Count == 1 && r.width > 0f && OnScreen(r) && saved != null && saved.Contains("test_choice"),
                    "Q12 a pinned quest is drawn on the screen and kept with the character", $"readout {R(r)} drawn by {PanelDrawnBy()}; pins saved: {saved ?? "nothing"}");
                yield return Shot("Q-pinned-quest");

                QuestWindows.ToggleJournalFromOutside();
                yield return Sec(0.6f);
                yield return Shot("Q-journal-one-quest");
                QuestWindows.ToggleJournalFromOutside();
                yield return Sec(0.3f);

                // The server switches its quests off under a client that has a quest: the windows let go.
                QuestWindows.ToggleJournalFromOutside();
                yield return Sec(0.4f);
                NoQuestBook();
                yield return WaitFor(() => !QuestWindows.Active && !QuestWindows.WindowOpen, 15f);
                bool shut = waitOk;
                // MEASURED, not waited away: how many frames pass between the windows being shut and the player taking input again.
                // The registry lets the input claim go in its own Update, so one frame is expected; a claim that hung until some
                // later event would show here as a large number or as never.
                int shutFrame = Time.frameCount, frames = -1;
                for (int i = 0; i <= 300; i++)
                {
                    if (p.TakeInput()) { frames = Time.frameCount - shutFrame; break; }
                    yield return null;
                }
                waitOk = frames >= 0;
                Check(frames >= 0 && frames <= 3, "Q14 the input claim is let go within 3 frames of the last window shutting",
                    frames >= 0 ? $"{frames} frame(s)" : "Player.TakeInput was still False after 300 frames");
                Check(shut && waitOk && QuestServer.Book == null, "Q13 when the server stops serving quests an open window shuts and the player takes input again",
                    $"windows: {QuestWindows.Describe()}; Player.TakeInput {p.TakeInput()}");
            }
            finally
            {
                QuestConfig.TestQuests.Value = wasTest;
                QuestConfig.QuestBook.Value = wasBook;
            }
        }

        // The server serves nothing: the test book off, and the real book off too.
        static void NoQuestBook()
        {
            QuestConfig.TestQuests.Value = false;
            QuestConfig.QuestBook.Value = QuestBookMode.Off;
        }
    }
}
