// Phase P: QuestingQuestAPI's client half, with the driver standing in for a host mod (what VikingOS 0.13 will do).
// It calls the public members the way a stranger would, and looks at this mod's own state to see what they did.
// With a REAL host loaded (run-autotest.ps1 -ExtraPlugin VikingOS.dll) that already holds the claim, the stand-in cannot claim: P4 to P6 and P8 then test the
// same promises against the real host (its claim stands and refuses the others, this mod's own readout stands down, the host's draw is seen), and P7 (a host
// that goes silent loses the claim) is one SKIP, because a living host cannot be made silent.
using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using QuestMod;
using QuestMod.Configuration;
using QuestMod.Quests;
using QuestMod.Quests.Server;
using QuestMod.UI;
using UnityEngine;

namespace QuestAutoTest
{
    public partial class AutoTest
    {
        // ---- who draws the pinned quests --------------------------------------------------------------------------------------------------
        // A host that claims the pinned quests (QuestingQuestAPI.ClaimPinned) draws them with QuestingQuestAPI.DrawPinned at a place of its own, and this mod's own readout
        // stands down (QuestTrackerReadout.LastRect is then 0x0). A Harmony prefix on DrawPinned notes the place and size the host was given, in the repaint pass.
        internal static class HostPanelWatch
        {
            internal static Rect Rect;
            internal static int Frame = -1000;
            internal static int Calls;
            internal static string Problem;
            static Harmony hv;

            internal static void Install()
            {
                if (hv != null) return;
                try
                {
                    hv = new Harmony("wubarrk.questautotest.hostpanel");
                    MethodInfo draw = AccessTools.Method(typeof(QuestingQuestAPI), nameof(QuestingQuestAPI.DrawPinned));
                    if (draw == null) { Problem = "QuestingQuestAPI.DrawPinned was not found"; return; }
                    hv.Patch(draw, prefix: new HarmonyMethod(typeof(HostPanelWatch).GetMethod("Before", BindingFlags.Static | BindingFlags.NonPublic)));
                }
                catch (Exception e) { Problem = e.Message; }
            }

            static void Before(float x, float y, float width, float height, float scale, bool preview)
            {
                try
                {
                    Event e = Event.current;
                    if (e == null || e.type != EventType.Repaint) return;
                    Vector2 size = QuestTrackerReadout.Measure(scale, preview);   // what the host was told by MeasurePinned, kept for the frame
                    if (size.x <= 0f || size.y <= 0f) return;
                    Rect = new Rect(x, y, size.x, size.y);
                    Frame = Time.frameCount;
                    Calls++;
                }
                catch { }
            }
        }

        /// <summary>Where the pinned quests are on the screen, whoever draws them: this mod's own readout, else the box the claiming host last drew them in (within the last few frames); 0x0 when nobody draws them.</summary>
        internal static Rect PanelRect()
        {
            Rect own = QuestTrackerReadout.LastRect;
            if (own.width > 0f) return own;
            if (QuestingQuestAPI.PinnedOwner != null && Time.frameCount - HostPanelWatch.Frame <= 12 && HostPanelWatch.Rect.width > 0f) return HostPanelWatch.Rect;
            return default;
        }

        /// <summary>"this mod's own readout", "host NAME" (the claim's owner), or "nothing".</summary>
        internal static string PanelDrawnBy()
        {
            if (QuestTrackerReadout.LastRect.width > 0f) return "this mod's own readout";
            string owner = QuestingQuestAPI.PinnedOwner;
            if (owner != null && PanelRect().width > 0f) return "host " + owner;
            return owner != null ? "nothing (host " + owner + " holds the claim and was not seen drawing)" : "nothing";
        }

        static Vector2 hostMeasured;
        static bool hostDraws;
        static int hostDrawn;

        // The stand-in host's widget: measured and drawn from OnGUI in every event pass, as a host's widget machinery would.
        void OnGUI()
        {
            if (!hostDraws) return;
            hostMeasured = QuestingQuestAPI.MeasurePinned(1f, true);
            if (hostMeasured.x <= 0f) return;
            Color before = GUI.color;
            QuestingQuestAPI.DrawPinned(40f, 200f, hostMeasured.x, hostMeasured.y, 1f, true);
            if (GUI.color == before) hostDrawn++;
        }

        IEnumerator PhaseP()
        {
            ServerQuestSource server = QuestSources.Server;
            bool wasTest = QuestConfig.TestQuests.Value;
            QuestBookMode wasBook = QuestConfig.QuestBook.Value;
            int changed = 0;
            System.Action onChanged = () => changed++;
            try
            {
                QuestConfig.TestQuests.Value = false;
                QuestConfig.QuestBook.Value = QuestBookMode.Off;   // "no quests in the world": the real book (the default) off as well
                yield return Sec(1.5f);
                Check(!QuestingQuestAPI.Ready && !QuestingQuestAPI.JournalAvailable && QuestingQuestAPI.GetJournalJson() == null && !QuestingQuestAPI.ToggleJournal()
                      && QuestingQuestAPI.JournalLabel.Length > 0 && QuestingQuestAPI.PinnedLabel.Length > 0,
                    "P1 with no quests in the world every member answers false or null, and the words still answer",
                    $"Ready {QuestingQuestAPI.Ready}, JournalAvailable {QuestingQuestAPI.JournalAvailable}, label '{QuestingQuestAPI.JournalLabel}', pinned label '{QuestingQuestAPI.PinnedLabel}'");

                QuestingQuestAPI.Changed += onChanged;
                QuestConfig.TestQuests.Value = true;
                yield return WaitFor(() => QuestingQuestAPI.Ready, 20f);
                yield return Sec(0.5f);
                Check(waitOk && QuestingQuestAPI.JournalAvailable && QuestingQuestAPI.GetJournalJson() != null && changed >= 1 && changed <= 6,
                    "P2 when quests arrive the journal is readable and Changed fires, not every frame", $"Changed fired {changed} time(s) in about {Time.frameCount} frames of the run");

                bool opened = QuestingQuestAPI.ToggleJournal();
                yield return Sec(0.5f);
                bool open = QuestingQuestAPI.JournalOpen && QuestWindows.JournalWindow.IsOpen;
                QuestingQuestAPI.ToggleJournal();
                yield return Sec(0.4f);
                Check(opened && open && !QuestingQuestAPI.JournalOpen, "P3 ToggleJournal opens the journal and closes it, as the key does", $"opened {opened}, open {open}, afterwards {QuestingQuestAPI.JournalOpen}");

                // A quest pinned, so this mod's own readout has something to draw.
                server.OpenDialog(TestQuestBook.GiverId);
                yield return WaitFor(() => QuestWindows.DialogWindow.IsOpen, 5f);
                server.Accept("test_patience");
                server.Accept("test_gather");
                yield return WaitFor(() => ReadJournal(server.JournalJson())?.Active.Count >= 1, 5f);
                server.CloseDialog();
                yield return WaitFor(() => !QuestWindows.WindowOpen, 5f);
                string pinnedId = ReadJournal(server.JournalJson()).Active[0].Id;
                if (!QuestPins.IsPinned(pinnedId)) QuestPins.Toggle(pinnedId);
                QuestWindows._blocksDirty = true;
                yield return Sec(0.8f);
                Rect own = QuestTrackerReadout.LastRect;
                string realHost = QuestingQuestAPI.PinnedOwner;   // a real host mod (VikingOS) already holding the claim, or null
                if (realHost != null)
                {
                    Rect hostBox = PanelRect();
                    Check(own.width <= 0f && hostBox.width > 0f, $"P4 a real host ({realHost}) holds the claim before any stand-in asks: this mod's own readout is down and the host draws the pinned quests",
                        $"own readout {R(own)}; the box {realHost} drew them in {R(hostBox)} ({HostPanelWatch.Calls} DrawPinned call(s) seen{(HostPanelWatch.Problem != null ? "; watch problem: " + HostPanelWatch.Problem : "")})");
                    bool claimedR = QuestingQuestAPI.ClaimPinned("StandInHost");
                    bool secondR = QuestingQuestAPI.ClaimPinned("AnotherHost");
                    yield return Sec(0.5f);
                    Check(!claimedR && !secondR && QuestingQuestAPI.PinnedOwner == realHost, "P5 the real host's claim stands and any other owner is refused",
                        $"stand-in {claimedR}, another {secondR}, PinnedOwner '{QuestingQuestAPI.PinnedOwner}' (was '{realHost}')");
                    Vector2 measured = QuestingQuestAPI.MeasurePinned(1f, false);
                    Check(QuestTrackerReadout.LastRect.width == 0f && PanelRect().width > 0f && measured.x > 0f, "P6 while the real host holds the claim this mod's own readout stands down and the host's measure and draw work",
                        $"own readout {R(QuestTrackerReadout.LastRect)}; the host's box {R(PanelRect())}; MeasurePinned {measured.x:0}x{measured.y:0}");
                    yield return Shot("P-pinned-in-a-host");
                    Result("SKIP", "P7 a host that stops asking for two seconds loses the claim", $"NOT ASSESSED in this session: the real host {realHost} keeps asking, so the silence rule cannot be shown (the stand-in host shows it in a run without a real host)");
                    QuestingQuestAPI.ReleasePinned("AnotherHost");
                    QuestingQuestAPI.ReleasePinned("StandInHost");
                    yield return Sec(0.3f);
                    Check(QuestingQuestAPI.PinnedOwner == realHost, "P8 only the owner's own release gives the pinned quests back (another owner's release changes nothing)", $"after the stand-in's and another owner's release the claim is '{QuestingQuestAPI.PinnedOwner ?? "none"}' (the real host '{realHost}')");
                }
                else
                {
                Check(own.width > 0f, "P4 before any claim this mod draws the pinned quests itself", $"own readout {R(own)}");

                // The stand-in host claims, measures and draws.
                bool claimed = QuestingQuestAPI.ClaimPinned("StandInHost");
                bool second = QuestingQuestAPI.ClaimPinned("AnotherHost");
                bool again = QuestingQuestAPI.ClaimPinned("StandInHost");
                hostDraws = true;
                hostDrawn = 0;
                yield return Sec(1.0f);
                Check(claimed && !second && again && QuestingQuestAPI.PinnedOwner == "StandInHost", "P5 the first owner's claim stands, the same owner may ask again, and another owner is refused",
                    $"first {claimed}, another {second}, the same again {again}, PinnedOwner '{QuestingQuestAPI.PinnedOwner}'");
                Check(QuestTrackerReadout.LastRect.width == 0f && hostMeasured.x > 0f && hostDrawn > 0, "P6 while a host holds the claim this mod's own readout stands down and the host's measure and draw work",
                    $"own readout {R(QuestTrackerReadout.LastRect)}; host measured {hostMeasured.x:0}x{hostMeasured.y:0}, {hostDrawn} draw pass(es) left GUI.color as found");
                yield return Shot("P-pinned-in-a-host");

                // A host that stops asking loses the claim after two seconds, and the mod draws again.
                hostDraws = false;
                yield return Sec(3.0f);
                Check(QuestingQuestAPI.PinnedOwner == null && QuestTrackerReadout.LastRect.width > 0f, "P7 a host that stops asking for two seconds loses the claim, and this mod draws the pinned quests again",
                    $"PinnedOwner '{QuestingQuestAPI.PinnedOwner ?? "none"}', own readout {R(QuestTrackerReadout.LastRect)}");

                // Released by its owner; the wrong owner's release does nothing.
                QuestingQuestAPI.ClaimPinned("StandInHost");
                hostDraws = true;
                yield return Sec(0.3f);
                QuestingQuestAPI.ReleasePinned("AnotherHost");
                bool stillHeld = QuestingQuestAPI.PinnedOwner == "StandInHost";
                QuestingQuestAPI.ReleasePinned("StandInHost");
                hostDraws = false;
                yield return Sec(0.3f);
                Check(stillHeld && QuestingQuestAPI.PinnedOwner == null, "P8 only the owner's own release gives the pinned quests back", $"after another owner's release still held {stillHeld}; after its own: '{QuestingQuestAPI.PinnedOwner ?? "none"}'");
                }

                // Switched off in mid-session.
                int before = changed;
                QuestConfig.QuestWindowsOn.Value = false;
                yield return Sec(1.0f);
                bool off = !QuestingQuestAPI.JournalAvailable && !QuestingQuestAPI.ToggleJournal();
                QuestConfig.QuestWindowsOn.Value = true;
                yield return WaitFor(() => QuestingQuestAPI.JournalAvailable, 15f);
                Check(off && changed > before && waitOk, "P9 with the mod switched off by its own setting the journal is unavailable and Changed fires; switched on again it comes back",
                    $"unavailable while off {off}; Changed fired {changed - before} time(s) across off and on");
            }
            finally
            {
                QuestingQuestAPI.Changed -= onChanged;
                hostDraws = false;
                QuestingQuestAPI.ReleasePinned("StandInHost");
                QuestConfig.QuestWindowsOn.Value = true;
                QuestConfig.TestQuests.Value = wasTest;
                QuestConfig.QuestBook.Value = wasBook;
            }
        }
    }
}
