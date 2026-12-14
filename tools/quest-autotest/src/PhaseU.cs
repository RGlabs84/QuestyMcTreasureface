// Phase U (Menus schema v2.1, checklist step 8): the mod's two windows keep the schema's rules. Copied from AwayFromHome's
// tools/afh-autotest/src/PhaseU.cs (itself Njord's PhasesU.cs) and pointed at the journal and the giver's dialog.
//
// The journal opens centred at -1, on the screen; while it is open the player takes no input, the cursor is free and a
// pause-menu attempt is refused (rule 8b); a moved window writes its spot once and reopens there; a spot far off the screen
// comes back on; the journal stays with the inventory (it is registered with it) and the dialog does not; opening the dialog
// closes the journal (one window at a time); a queued change runs after the window function; after closing, the player takes
// input again. Screenshots of both.
//
// NOT ASSESSED here, by name, as in every port: Esc closing only the window (it needs a real key press) and a drag by an
// empty part (a real mouse). They are SKIP rows, never passes.
using System.Collections;
using QuestMod.Configuration;
using QuestMod.Quests;
using QuestMod.Quests.Server;
using QuestMod.UI;
using UnityEngine;

namespace QuestAutoTest
{
    public partial class AutoTest
    {
        IEnumerator PhaseU()
        {
            Player p = Player.m_localPlayer;
            ServerQuestSource server = QuestSources.Server;
            QuestWindow journal = QuestWindows.JournalWindow, dialog = QuestWindows.DialogWindow;
            float wasX = QuestConfig.JournalX.Value, wasY = QuestConfig.JournalY.Value;
            bool wasTest = QuestConfig.TestQuests.Value;
            bool inputBefore = true;
            try
            {
                yield return Sec(0.5f);
                inputBefore = p.TakeInput();   // taken after a wait: the phase before may have shut a window in this very frame
                QuestConfig.TestQuests.Value = true;
                yield return WaitFor(() => server.Ready && QuestWindows.Active, 20f);
                if (!waitOk) { Result("FAIL", "U0 the quest windows are drawing", QuestWindows.Describe()); yield break; }

                // Centred at -1.
                QuestConfig.JournalX.Value = -1f;
                QuestConfig.JournalY.Value = -1f;
                QuestWindows.ToggleJournalFromOutside();
                yield return Sec(0.6f);
                Rect r = journal.Rect;
                Check(journal.IsOpen && Mathf.Abs(r.center.x - Screen.width / 2f) <= 2f && Mathf.Abs(r.center.y - Screen.height / 2f) <= 2f, "U1 the journal opens centred when no spot is saved",
                    $"{R(r)} on a {Screen.width}x{Screen.height} screen");
                Check(OnScreen(r), "U2 the journal is on the screen and no taller than it", R(r));
                yield return Shot("U-journal");

                // Modal: no player input, a free cursor, the pause menu refused.
                bool takes = p.TakeInput();
                bool chat = Chat.instance != null && Chat.instance.HasFocus();
                Menu.instance.Show();
                yield return null;
                bool pause = Menu.IsActive();
                if (pause) Menu.instance.Hide();
                Check(!takes && chat && Cursor.visible && !pause && journal.IsOpen, "U3 while open the player takes no input, the cursor is free and the pause menu is refused (rules 8, 8b)",
                    $"Player.TakeInput {takes} (before opening: {inputBefore}), Chat.HasFocus {chat}, cursor {Cursor.lockState} visible {Cursor.visible}, pause menu shown {pause}");

                // The wheel is kept from the camera while a window is open (the registry's patch answers 0 to the game).
                Check(QuestWindowRegistry.AnyModalOpen && ZInput.GetMouseScrollWheel() == 0f, "U4 the mouse wheel is not passed to the camera while a window is open",
                    $"a modal window is open {QuestWindowRegistry.AnyModalOpen}; the game reads a wheel of {ZInput.GetMouseScrollWheel()}");

                // A moved window saves its spot once, when the button is up.
                journal._rect.x = 123f;
                journal._rect.y = 45f;
                journal._positionDirty = true;
                yield return Sec(0.4f);
                Check(QuestConfig.JournalX.Value == 123f && QuestConfig.JournalY.Value == 45f, "U5 a moved window remembers its spot", $"config X {QuestConfig.JournalX.Value}, Y {QuestConfig.JournalY.Value} (want 123, 45)");
                QuestWindows.ToggleJournalFromOutside();
                yield return Sec(0.3f);

                // Reopens there; a spot far off the screen comes back on.
                QuestWindows.ToggleJournalFromOutside();
                yield return Sec(0.4f);
                Rect back = journal.Rect;
                Check(journal.IsOpen && back.x == 123f && back.y == 45f, "U6 it opens where it was left", R(back));
                QuestWindows.ToggleJournalFromOutside();
                yield return Sec(0.3f);
                QuestConfig.JournalX.Value = 99999f;
                QuestConfig.JournalY.Value = 99999f;
                QuestWindows.ToggleJournalFromOutside();
                yield return Sec(0.4f);
                Rect clamped = journal.Rect;
                Check(journal.IsOpen && OnScreen(clamped), "U7 a spot saved off the screen is pulled back on", $"saved 99999, 99999 -> {R(clamped)}");

                // The journal is registered WITH the inventory and stays; the pause menu's own opening closes any window.
                InventoryGui.instance.Show(null);
                yield return Sec(0.5f);
                bool staysWithInventory = journal.IsOpen;
                InventoryGui.instance.Hide();
                yield return Sec(0.5f);
                Check(staysWithInventory, "U8 the journal stays open with the inventory (it is registered with it)", staysWithInventory ? "still open" : "closed by the inventory");
                if (!journal.IsOpen) { QuestWindows.ToggleJournalFromOutside(); yield return Sec(0.3f); }

                // One window at a time: the giver's dialog closes the journal.
                server.OpenDialog(TestQuestBook.GiverId);
                yield return WaitFor(() => dialog.IsOpen, 5f);
                Check(waitOk && !journal.IsOpen, "U9 opening the giver's dialog closes the journal (one window at a time)", $"dialog {dialog.IsOpen}, journal {journal.IsOpen}");
                Rect dr = dialog.Rect;
                Check(OnScreen(dr), "U10 the dialog is on the screen and no taller than it", R(dr));
                yield return Shot("U-dialog");

                // A change that adds or removes controls is queued and run after the window function (rule 11).
                bool ran = false;
                dialog.Queue(() => ran = true);
                yield return Sec(0.3f);
                Check(ran && dialog.IsOpen, "U11 a queued change runs and the window stays open", $"ran {ran}, open {dialog.IsOpen}");

                // A vanilla menu the dialog is NOT registered with closes it (rule 9), and the server is told the dialog is done.
                InventoryGui.instance.Show(null);
                yield return Sec(0.6f);
                bool closedByInventory = !dialog.IsOpen;
                InventoryGui.instance.Hide();
                yield return WaitFor(() => server.DialogJson() == null, 5f);
                Check(closedByInventory && waitOk, "U12 the inventory opening closes the dialog, and the server's dialog closes with it", $"closed {closedByInventory}; the server's dialog is {(server.DialogJson() == null ? "closed" : "still open")}");

                yield return Sec(0.5f);
                Check(p.TakeInput() == inputBefore && !(Chat.instance != null && Chat.instance.HasFocus()) && !QuestWindows.WindowOpen, "U13 after closing, the player takes input again",
                    $"Player.TakeInput {p.TakeInput()} (before: {inputBefore}), Chat.HasFocus {Chat.instance != null && Chat.instance.HasFocus()}");

                // U14 and U15 with a REAL key and the REAL cursor (RealCursor.cs, Fatty's). Both need the game window in front.
                bool front = RealCursor.Front();
                yield return Sec(0.3f);
                if (!front)
                {
                    Result("SKIP", "U14 Esc closes the window and not the pause menu as well", "the game window could not be brought to the front, so a real key would go elsewhere");
                    Result("SKIP", "U15 a drag by any empty part moves the window", "the game window could not be brought to the front, so the real cursor would press elsewhere");
                }
                else
                {
                    // U15: press on the title (no control there), move in steps, release.
                    QuestConfig.JournalX.Value = -1f;
                    QuestConfig.JournalY.Value = -1f;
                    QuestWindows.ToggleJournalFromOutside();
                    yield return Sec(0.6f);
                    Rect was = journal.Rect;
                    var grab = new Vector2(was.x + was.width * 0.5f, was.y + 34f);
                    RealCursor.MoveToGui(grab);
                    yield return Sec(0.2f);
                    bool landed = (RealCursor.UnityGui() - grab).magnitude <= 3f;
                    RealCursor.Down();
                    yield return null; yield return null; yield return null;
                    for (int i = 1; i <= 10; i++) { RealCursor.MoveToGui(grab + new Vector2(8f * i, 5f * i)); yield return null; yield return null; }
                    RealCursor.Up();
                    yield return Sec(0.5f);
                    Rect now = journal.Rect;
                    float dx = now.x - was.x, dy = now.y - was.y;
                    if (!landed) Result("SKIP", "U15 a drag by any empty part moves the window", $"the real cursor did not land where it was sent (asked {grab.x:0},{grab.y:0}, Unity reads {RealCursor.UnityGui().x:0},{RealCursor.UnityGui().y:0})");
                    else Check(journal.IsOpen && Mathf.Abs(dx - 80f) <= 10f && Mathf.Abs(dy - 50f) <= 10f && Mathf.Abs(QuestConfig.JournalX.Value - Mathf.Round(now.x)) < 0.5f,
                        "U15 a real press on the title, moved 80 by 50 and released, moves the window by that much and saves the spot",
                        $"moved {dx:0} by {dy:0} (asked 80 by 50); saved X {QuestConfig.JournalX.Value}, window X {now.x:0}");

                    // U16 and U17 (rule 7 as amended 2026-12-13; Away from Home's U13 and U14): a control's tip is drawn while the
                    // pointer rests on it, and a window that has shut does not leave its tip to the next one. The pointer is placed
                    // ONCE, on the journal's first tab, and the rig does not move it again: the giver's dialog has no control there.
                    if (!journal.IsOpen) { QuestWindows.ToggleJournalFromOutside(); yield return Sec(0.5f); }
                    Rect jr = journal.Rect;
                    string tabTip = null;
                    foreach (Vector2 off in new[] { new Vector2(100f, 88f), new Vector2(90f, 96f), new Vector2(120f, 84f), new Vector2(80f, 104f) })
                    {
                        int f0 = Time.frameCount;
                        RealCursor.MoveToGui(new Vector2(jr.x + off.x, jr.y + off.y));
                        yield return Sec(0.6f);
                        if (QuestWindow.LastTipFrame > f0 && !string.IsNullOrEmpty(QuestWindow.LastTipDrawn)) { tabTip = QuestWindow.LastTipDrawn; break; }
                    }
                    Check(tabTip != null, "U16 a control's tip is drawn while the pointer rests on it", tabTip != null ? $"'{tabTip}'" : "no tip was drawn at four places on the journal's first tab");

                    QuestWindows.ToggleJournalFromOutside();
                    yield return Sec(0.3f);
                    int open0 = Time.frameCount;
                    server.OpenDialog(TestQuestBook.GiverId);
                    yield return WaitFor(() => dialog.IsOpen, 5f);
                    yield return Sec(1.0f);
                    bool stale = QuestWindow.LastTipFrame > open0 && QuestWindow.LastTipDrawn == tabTip;
                    if (tabTip == null) Result("SKIP", "U17 a closed window's tip is not drawn by the next window while the pointer stays put", "U16 found no tip to carry over");
                    else Check(dialog.IsOpen && !stale, "U17 a closed window's tip is not drawn by the next window while the pointer stays put",
                        $"dialog open {dialog.IsOpen}; last tip drawn since it opened: {(QuestWindow.LastTipFrame > open0 ? "'" + QuestWindow.LastTipDrawn + "'" : "none")}");
                    server.CloseDialog();
                    yield return WaitFor(() => !QuestWindows.WindowOpen, 5f);
                    yield return Sec(0.3f);

                    // U14a, THE CONTROL: with no window of the mod open, a real Esc must open the game's own pause menu. It shows the
                    // rig's key reaches the game's key reading at all; without it a failing U14 could be the rig's fault or the mod's.
                    if (journal.IsOpen) { QuestWindows.ToggleJournalFromOutside(); yield return Sec(0.4f); }
                    RealCursor.Front();
                    RealCursor.KeyDown(0x1B);
                    yield return null; yield return null; yield return null;
                    RealCursor.KeyUp(0x1B);
                    yield return Sec(0.6f);
                    bool keyLands = Menu.IsActive();
                    if (keyLands) { Menu.instance.Hide(); yield return Sec(0.6f); }
                    Check(keyLands, "U14a control: with no window open, a real Esc opens the pause menu (the rig's key reaches the game)", $"pause menu up {keyLands}");
                    if (!keyLands)
                    {
                        Result("SKIP", "U14 a real Esc closes the window and not the pause menu as well", "the control failed: the rig's real Esc does not reach the game's key reading, so this line cannot be judged");
                        yield break;
                    }

                    // U14: a real Esc closes the journal, and the pause menu does not open on that press.
                    if (!journal.IsOpen) { QuestWindows.ToggleJournalFromOutside(); yield return Sec(0.4f); }
                    RealCursor.Front();
                    RealCursor.KeyDown(0x1B);
                    yield return null; yield return null; yield return null;
                    RealCursor.KeyUp(0x1B);
                    yield return Sec(0.6f);
                    bool menu = Menu.IsActive();
                    bool closed = !journal.IsOpen;
                    if (menu) Menu.instance.Hide();
                    Check(closed && !menu, "U14 a real Esc closes the window and not the pause menu as well", $"journal closed {closed}, pause menu up {menu}");
                    yield return Sec(0.5f);
                }
            }
            finally
            {
                if (QuestWindows.WindowOpen) { server.CloseDialog(); if (journal.IsOpen) QuestWindows.ToggleJournalFromOutside(); }
                if (InventoryGui.IsVisible()) InventoryGui.instance.Hide();
                QuestConfig.JournalX.Value = wasX;
                QuestConfig.JournalY.Value = wasY;
                QuestConfig.TestQuests.Value = wasTest;
            }
        }

        static bool OnScreen(Rect r) =>
            r.x >= 0f && r.y >= 0f && r.xMax <= Screen.width + 0.5f && r.yMax <= Screen.height + 0.5f && r.height <= Screen.height;

        static string R(Rect r) => $"({r.x:0},{r.y:0} {r.width:0}x{r.height:0})";
    }
}
