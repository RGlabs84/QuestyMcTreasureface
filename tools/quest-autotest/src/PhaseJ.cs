// Phase J: THE JOINT TEST (Order of Ops step 7) with Peons & Peasants 0.1.2, in the real client, in a single-player world (the host is the server).
// Runs ONLY when tools\run-joint.ps1 (run-autotest.ps1 -JointPeons <zip>) set QUEST_JOINT_PEONS; in every other run it is one "not selected" line
// (the table in AutoTest.cs), so the runner's every-phase-reported check (R96) holds. Both mods are REAL: Peons & Peasants is the FOLDED package's plugins
// (hash checked by the runner), installed beside QuestMod.dll in the test client's private copy. The driver builds against neither Peons' DLL nor
// its source: Peons is read by REFLECTION (its own people, its own marks, its own link state) and acted on through what a player has.
//
// THE PLAYER'S PART is played through doors a real player has: the game's own crosshair (TgAimOn: the camera ray, as phase G), a REAL use key (E,
// RealCursor, with its scan code), the dialog's own buttons (what Accept and Complete send), real items through the real pack (as phase R).
// TEST-ONLY SETUP is named where it is used: the settings (Test Quests off, Quest Book Files, Giver Range 8 m), two townspeople PLACED THROUGH PEONS'
// OWN ADMIN COMMAND (pp_place, typed as the host, its own admin: the way an admin places a person), the quest-sets.json that maps the starter set
// "meadowstead" to where Peons put them, 6 deer hides added to the pack, and quest_reload.
// Nothing here writes quest state; the server decides. Neither mod's code is changed.
//
// THE PEOPLE. Peons has no Herald or Huntmaster; it has a Tanner. The starter file's Tanner quest ("Hides for the Drying Racks", giver Tanner@meadowstead:
// 5 DeerHide, 40 Coins, repeat after 1 h) is the quest used, so no quest file is written. A Baker is placed too, as the CONTROL: nobody gives a quest as a Baker.
//
//   J1  both mods loaded at the expected versions, Peons' own link state says it found this mod's API and registered its people, Has("givers") and Has("marks")
//   J2  the Tanner Peons placed is held by the SERVER's registry as registered by "Peons & Peasants", and the quest rules see them as a Tanner of the set
//   J2b with NO quest-sets.json (the file is removed for this check and put back): the same Tanner still gives the starter set's quest, because a set nothing maps is open to every giver of the job
//   J3  the mark: what MarkFor answers for the Tanner (offer) and the Baker (none), and the ring Peons draws at the Tanner's feet (its own mark kind and ring object)
//   J3b the crosshair line on the Tanner carries the quest mod's use word and work line (Peons' hover text), the Baker's hover text none of it
//   J4  a REAL E at the Tanner: the game's Player.Interact reaches Peons' person, Peons calls QuestingQuestAPI.Talk with their id, and this mod's dialog opens
//       for them with the offer; Peons' own store/stock line did not take the key
//   J5  accept, hand in 5 real hides (6 held) at the Tanner after a second REAL E: exactly 5 leave, 40 Coins arrive as a numbered grant in the ledger
//   J5a after accepting, the mark is ready (2), in the API and on Peons' ring
//   J5b after the hand-in the mark is none, in the API and on Peons' ring, and the hover line is gone (the quest is on its cooldown)
//   J6  everything undone
//   J7  no error line from either mod, and no "[quests]" warning, in the whole phase
//   J0  the quest this phase uses starts untouched (an earlier phase may have left it done and on its cooldown: QsClear puts it back to never taken)
//   --- the SAVED people (2026-12-14, the owner's question: do people already placed and saved in a world work with quests after the world loads again?) ---
//   J8  the two people placed above are kept, the world is saved (the console's save) and left to the main menu, and the SAME world is entered again with the SAME character,
//       with no new pp_place typed since
//   J9  the SAVED Tanner is held by the server's directory as registered by "Peons & Peasants" (Peons' own link registered them when the world's table loaded), no quest_reload typed
//   J10 the mark: MarkFor shows the offer (1) for the saved Tanner and none for the saved Baker, and Peons draws its ring
//   J11 a REAL E at the saved Tanner opens this mod's dialog on the offer
//   J12 accept; J13 the hand-in takes exactly 5 of 6 real hides and pays 40 Coins as a numbered grant; J14 the mark is none again
//   J6/J7 below clean up and read the log for both halves.
// Pictures: J-mark (the ring and the crosshair line), J-dialog (the dialog Peons' person opened), J-saved-mark and J-saved-dialog (the same after the world was loaded again).
// A Peons-side picture the driver cannot read is said so: the ring is READ (its kind, its object, its renderer), and the picture shows it.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;
using QuestMod;
using QuestMod.Configuration;
using QuestMod.Quests;
using QuestMod.Quests.Client;
using QuestMod.Quests.Server;
using QuestMod.UI;
using UnityEngine;
using QE = QuestMod.Quests.Engine;

namespace QuestAutoTest
{
    public partial class AutoTest
    {
        const string JtPeonsGuid = "wubarrk.peonspeasants";
        const string JtOwner = "Peons & Peasants";
        const string JtSet = "meadowstead";          // the starter file's set (first-steps.json: Tanner@meadowstead)
        const string JtQuest = RbHidesQuest;         // meadowstead_tanner_hides
        const string JtHide = RbHide, JtCoins = RbCoins;

        /// <summary>Set by the runner (run-autotest.ps1 -JointPeons): the Peons zip the plugins came from. Empty in every other run.</summary>
        static string JointPeonsZip => Environment.GetEnvironmentVariable("QUEST_JOINT_PEONS") ?? "";

        // ================================================================================================================ Peons, by reflection
        const BindingFlags JtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static Assembly JtAsm()
        {
            return Chainloader.PluginInfos.TryGetValue(JtPeonsGuid, out BepInEx.PluginInfo info) && info.Instance != null ? info.Instance.GetType().Assembly : null;
        }

        static Type JtType(string name) => JtAsm()?.GetType(name, false);

        static object JtStatic(string typeName, string member)
        {
            Type t = JtType(typeName);
            if (t == null) return null;
            PropertyInfo p = t.GetProperty(member, JtAll);
            if (p != null) return p.GetValue(null, null);
            FieldInfo f = t.GetField(member, JtAll);
            return f != null ? (f.IsLiteral ? f.GetRawConstantValue() : f.GetValue(null)) : null;
        }

        static string JtLinkState()
        {
            Type q = JtType("PeonsPeasants.Npcs.QuestLink");
            if (q == null) return "QuestLink not found in Peons' assembly";
            MethodInfo d = q.GetMethod("Describe", JtAll);
            string text = d != null ? (string)d.Invoke(null, null) : "?";
            return $"bound {JtStatic("PeonsPeasants.Npcs.QuestLink", "Bound")}, givers {JtStatic("PeonsPeasants.Npcs.QuestLink", "Givers")}, marks {JtStatic("PeonsPeasants.Npcs.QuestLink", "Marks")}, registered {JtStatic("PeonsPeasants.Npcs.QuestLink", "Registered")}, faults {JtStatic("PeonsPeasants.Npcs.QuestLink", "Faults")} (Peons says \"{text}\")";
        }

        static bool JtLinked() =>
            Equals(JtStatic("PeonsPeasants.Npcs.QuestLink", "Bound"), true) && Equals(JtStatic("PeonsPeasants.Npcs.QuestLink", "Givers"), true)
            && Equals(JtStatic("PeonsPeasants.Npcs.QuestLink", "Marks"), true) && Equals(JtStatic("PeonsPeasants.Npcs.QuestLink", "Registered"), true);

        /// <summary>Peons' built townspeople on this client (PeonsNpc.Live), by their id.</summary>
        static Dictionary<string, Component> JtPeople()
        {
            var map = new Dictionary<string, Component>(StringComparer.Ordinal);
            Type t = JtType("PeonsPeasants.Npcs.PeonsNpc");
            if (t == null) return map;
            FieldInfo live = t.GetField("Live", JtAll);
            PropertyInfo id = t.GetProperty("Id", JtAll);
            var list = live?.GetValue(null) as IEnumerable;
            if (list == null || id == null) return map;
            foreach (object o in list)
            {
                var c = o as Component;
                if (c == null) continue;
                string s = id.GetValue(o, null) as string;
                if (!string.IsNullOrEmpty(s)) map[s] = c;
            }
            return map;
        }

        static int JtMarkKind(Component npc)
        {
            FieldInfo f = npc != null ? npc.GetType().GetField("MarkKind", JtAll) : null;
            return f != null ? Convert.ToInt32(f.GetValue(npc)) : -1;
        }

        // the ring: Peons' own mark record (PeonsNpc.Mark: Object, Renderer) read as it is
        static bool JtRing(Component npc, out string says)
        {
            says = "no person";
            if (npc == null) return false;
            object mark = npc.GetType().GetField("Mark", JtAll)?.GetValue(npc);
            if (mark == null) { says = "no ring object (kind " + JtMarkKind(npc) + ")"; return false; }
            var obj = mark.GetType().GetField("Object", JtAll)?.GetValue(mark) as GameObject;
            var rend = mark.GetType().GetField("Renderer", JtAll)?.GetValue(mark) as Renderer;
            bool active = obj != null && obj.activeInHierarchy, enabled = rend != null && rend.enabled;
            says = $"kind {JtMarkKind(npc)}, ring object {(obj == null ? "missing" : active ? "active" : "inactive")}, renderer {(rend == null ? "missing" : enabled ? "enabled" : "disabled")}"
                   + (obj != null ? $", {Vector3.Distance(obj.transform.position, npc.transform.position):0.0} m from their feet" : "");
            return active && enabled;
        }

        static bool JtShows(Component npc, int kind)
        {
            if (npc == null) return false;
            if (kind == 0) return JtMarkKind(npc) == 0 && npc.GetType().GetField("Mark", JtAll)?.GetValue(npc) == null;
            return JtMarkKind(npc) == kind && JtRing(npc, out _);
        }

        static string JtHoverText(Component npc)
        {
            MethodInfo m = npc != null ? npc.GetType().GetMethod("GetHoverText", JtAll) : null;
            return m != null ? TgPlain((string)m.Invoke(npc, null)) : "";
        }

        static bool? JtStoreOpen()
        {
            object v = JtStatic("PeonsPeasants.Vendors.VendorWindow", "IsOpen");
            return v is bool b ? b : (bool?)null;
        }

        static int JtRingsShown()
        {
            object v = JtStatic("PeonsPeasants.Npcs.NpcMarks", "ShownCount");
            return v is int i ? i : -1;
        }

        // ================================================================================================================ what the driver watches
        /// <summary>Every call Peons makes to the quest mod's Talk (a Harmony prefix and postfix on the public member).</summary>
        static class JtTalkWatch
        {
            internal static int Calls;
            internal static string Last = "";
            internal static bool LastResult;
            internal static void Before(string giverId) { try { Calls++; Last = giverId ?? ""; } catch { } }
            internal static void After(bool __result) { try { LastResult = __result; } catch { } }
        }

        static class JtPackWatch
        {
            internal static int TakeCalls, ApplyCalls;
            internal static bool LastTakeOk;
            internal static string LastTake = "";
            internal static void AfterTake(IList<QE.GrantLine> takes, bool __result)
            {
                try
                {
                    TakeCalls++;
                    LastTakeOk = __result;
                    LastTake = takes == null ? "" : string.Join(", ", takes.Where(t => t != null).Select(t => t.Name + " x" + t.Count));
                }
                catch { }
            }
            internal static void AfterApply(QE.Grant grant, bool __result) { try { if (__result) ApplyCalls++; } catch { } }
        }

        /// <summary>The warnings and errors either mod wrote during the phase (a log listener of its own, so a Peons warning is seen, not only its errors).</summary>
        sealed class JtLogWatch : ILogListener
        {
            internal readonly List<string> Lines = new List<string>();
            public void LogEvent(object sender, LogEventArgs e)
            {
                try
                {
                    string text = e.Data?.ToString() ?? "";
                    string src = e.Source?.SourceName ?? "?";
                    bool ours = src.IndexOf("Peons", StringComparison.OrdinalIgnoreCase) >= 0 || src.IndexOf("Questy", StringComparison.OrdinalIgnoreCase) >= 0 || src.IndexOf("Quest", StringComparison.Ordinal) >= 0 && src.IndexOf("AutoTest", StringComparison.Ordinal) < 0
                                || text.Contains("[quests]") || text.Contains("[npcs]") || text.Contains("[marks]") || text.Contains("quests:");
                    if (!ours || src == "Quest AutoTest") return;
                    if ((e.Level & (LogLevel.Warning | LogLevel.Error | LogLevel.Fatal)) == 0) return;
                    lock (Lines) Lines.Add($"[{e.Level}:{src}] {text}");
                }
                catch { }
            }
            public void Dispose() { }
            internal List<string> Snapshot() { lock (Lines) return new List<string>(Lines); }
        }

        // ================================================================================================================ the phase
        sealed class JtState
        {
            internal bool WasTest, SettingsSet;
            internal QuestBookMode WasBook;
            internal float WasRange;
            internal Vector3 Home, Fwd;
            internal Quaternion HomeRot;
            internal readonly List<string> Placed = new List<string>();
            internal string SetsPath, SetsWas;
            internal bool SetsWritten;
            internal Harmony Hv;
            internal JtLogWatch Log;
            internal int CoinsBase, HidesBase;
            internal string TannerId = "", BakerId = "";
            internal bool Ran;
            internal int PlacesBeforeSaved;   // pp_place commands typed before the world was saved
        }

        IEnumerator PhaseJ()
        {
            var st = new JtState();
            yield return TgGuard(JBody(st), "phase J");
            if (st.Ran) yield return TgGuard(JSaved(st), "phase J, the saved people");
            else Result("SKIP", "J8 to J14 the saved people after the world is loaded again", "the first half did not run to its end (J5b), so the people and the quest set-up it makes are not all there to save");
            yield return JUndo(st);
        }

        static string JtSha(string path)
        {
            try
            {
                using (var s = File.OpenRead(path))
                using (var h = SHA256.Create())
                    return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
            }
            catch { return "unreadable"; }
        }

        static RegisteredPerson JtRegistered(string id)
        {
            foreach (RegisteredPerson p in GiverHub.Instance.Givers.People())
                if (string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        // pp_place, typed as the host (its own admin): the way an admin places a person with Peons' own command. The new person's id lands in jtNewId,
        // and the console's own words since the command (Peons prints its answer there, and vanilla prints its refusal there) land in jtSaid.
        //
        // pp_place is a CHEAT command in Peons (PlaceCommands.Register isCheat: true; the Peon hammer tools need devcommands anyway), and Terminal.ConsoleCommand.IsValid
        // refuses a cheat command while Terminal.m_cheat is off, whatever skipAllowedCheck says ("'pp_place' is not valid in the current context."). Peons' own client
        // autotest has Server Devcommands loaded, which switches cheats on in single player by itself, and falls back to the 'devcommands' command (Phases.cs, phase T).
        // This joint copy carries only the two mods, so the rig switches cheats on for the placement, as an admin would with 'devcommands', and puts the flag back.
        static string jtNewId = "", jtSaid = "";
        static int jtPlaceCalls;   // how many pp_place commands this run has typed (J8 checks that none was typed after the world was loaded again)
        static bool jtCheatTouched, jtCheatWas;
        static void JtCheats(bool on)
        {
            if (on) { if (!jtCheatTouched) { jtCheatWas = Terminal.m_cheat; jtCheatTouched = true; } Terminal.m_cheat = true; }
            else if (jtCheatTouched) { Terminal.m_cheat = jtCheatWas; jtCheatTouched = false; }
        }

        static List<string> JtChat()
        {
            global::Console c = global::Console.instance;
            return c == null ? new List<string>() : new List<string>(c.m_chatBuffer);
        }

        IEnumerator JtPlace(string role, string name, Vector3 at, float yaw)
        {
            jtNewId = "";
            jtSaid = "";
            jtPlaceCalls++;
            var known = new HashSet<string>(JtPeople().Keys);
            string cmd = string.Format(CultureInfo.InvariantCulture, "pp_place role={0} x={1} z={2} a={3} name={4} roam=stand", role, at.x.ToString("R", CultureInfo.InvariantCulture), at.z.ToString("R", CultureInfo.InvariantCulture), yaw.ToString("R", CultureInfo.InvariantCulture), name);
            bool cheatsBefore = Terminal.m_cheat;
            JtCheats(true);
            List<string> before = JtChat();
            Log("phase J: > " + cmd + (cheatsBefore ? "" : "   (cheats switched on for the command, as 'devcommands' does)"));
            try { global::Console.instance.TryRunCommand(cmd, false, true); } catch (Exception e) { Log("pp_place threw: " + e.Message); }
            string made = null;
            yield return WaitFor(() => { foreach (string k in JtPeople().Keys) if (k.StartsWith("placed.", StringComparison.Ordinal) && !known.Contains(k)) { made = k; return true; } return false; }, 30f);
            if (made != null) jtNewId = made;
            yield return Sec(0.3f);   // Peons' answer comes back through its routed RPC a frame or two after the person appears
            List<string> after = JtChat();
            int fresh = after.Count > before.Count ? after.Count - before.Count : Math.Min(3, after.Count);   // the chat buffer is capped at 300 lines: a full one only slides
            jtSaid = string.Join(" / ", after.Skip(after.Count - fresh).Select(TgPlain).Where(x => x.Length > 0));
            if (jtSaid.Length == 0) jtSaid = "(the console printed nothing)";
            Log("phase J: pp_place " + role + " said: " + jtSaid);
            JtCheats(false);
        }

        // The use key at a person: the look put on them with the game's own ray, then a REAL E (or, when the window cannot be fronted, the call the key makes).
        static bool jtLookOk, jtReached, jtOpened, jtReal;
        static string jtNote = "";
        IEnumerator JtUse(Component npc, string id, bool real)
        {
            ServerQuestSource server = QuestSources.Server;
            if (QuestWindows.DialogWindow.IsOpen) { server.CloseDialog(); yield return WaitFor(() => !QuestWindows.DialogWindow.IsOpen, 5f); }
            ZNetView view = npc.GetComponent<ZNetView>();
            ZDOID zid = view != null && view.IsValid() ? view.GetZDO().m_uid : ZDOID.None;
            yield return TgAimOn(npc.gameObject, zid);
            jtLookOk = tgAimOk;
            jtNote = tgAimNote;
            GvInteractWatch.Calls = 0;
            GvInteractWatch.Last = null;
            JtTalkWatch.Calls = 0;
            JtTalkWatch.Last = "";
            JtTalkWatch.LastResult = false;
            jtReal = real;
            if (real)
            {
                RealCursor.Front();
                RealCursor.KeyDown(0x45);   // VK_E: the game's "Use" (ZInput default), sent with its scan code
                yield return null; yield return null; yield return null;
                RealCursor.KeyUp(0x45);
            }
            else
            {
                Player p = Player.m_localPlayer;
                GameObject h = p.GetHoverObject();
                MethodInfo interact = AccessTools.Method(typeof(Player), "Interact");
                if (h != null && interact != null) interact.Invoke(p, new object[] { h, false, false });
            }
            yield return WaitFor(() => QuestWindows.DialogWindow.IsOpen && RbDialog(server.DialogJson())?.NpcId == id, 8f);
            jtOpened = waitOk;
            yield return Sec(0.4f);
            GameObject lastGo = GvInteractWatch.Last;
            ZNetView lv = lastGo != null ? lastGo.GetComponentInParent<ZNetView>() : null;
            jtReached = GvInteractWatch.Calls >= 1 && lv != null && lv.IsValid() && view != null && lv.GetZDO().m_uid == zid;
        }

        IEnumerator JBody(JtState st)
        {
            Player p = Player.m_localPlayer;
            ServerQuestSource server = QuestSources.Server;
            st.Home = p.transform.position;
            st.HomeRot = p.transform.rotation;
            st.WasTest = QuestConfig.TestQuests.Value;
            st.WasBook = QuestConfig.QuestBook.Value;
            st.WasRange = QuestConfig.GiverRange.Value;
            st.CoinsBase = RbHave(JtCoins);
            st.HidesBase = RbHave(JtHide);
            Vector3 f0 = p.transform.forward; f0.y = 0f;
            st.Fwd = f0.sqrMagnitude < 1e-4f ? Vector3.forward : f0.normalized;
            Inventory inv = p.GetInventory();

            st.Log = new JtLogWatch();
            BepInEx.Logging.Logger.Listeners.Add(st.Log);

            // ---- TEST-ONLY SETUP: the settings, as phase G sets them
            st.SettingsSet = true;
            QuestConfig.TestQuests.Value = false;
            QuestConfig.QuestBook.Value = QuestBookMode.Files;
            QuestConfig.GiverRange.Value = 8f;
            yield return WaitFor(() => QuestServer.Session != null && QuestServer.Book is EngineQuestBook && server.Ready && QuestWindows.Active && RbKey() != null, 45f);
            if (!waitOk) { Result("FAIL", "J1 the real book is serving for the joint phase", QuestServer.Describe()); yield break; }
            string key = RbKey();
            var book = (EngineQuestBook)QuestServer.Book;

            // ================================================================================================================ J0
            // 2026-12-14: phase R (the real book) runs before this one and handed in the Tanner's hides quest, which sat on its one-hour cooldown here: the Tanner had nothing to offer and
            // J3 to J5 failed. R now cleans up after itself (R9); this phase does not trust that, and starts from a clean quest state too (QsClear: an active one is abandoned through the
            // server's Abandon request, a done record and its cooldown are dropped from the in-process server's own record; TEST-ONLY SETUP).
            qsClean = true; qsNote = "";
            RbQuestState(out string j0Before);
            yield return QsClear(new[] { JtQuest });
            RbQuestState(out string j0After);
            Check(qsClean, "J0 the quest this phase uses starts untouched (nothing left active, done or on a cooldown by an earlier phase)", $"before: {j0Before}; {qsNote}; after: {j0After}");
            if (!qsClean) yield break;

            // ================================================================================================================ J1
            string expectQuest = Environment.GetEnvironmentVariable("QUEST_EXPECT_VERSION") ?? "";
            string expectPeons = Environment.GetEnvironmentVariable("QUEST_JOINT_PEONS_VERSION") ?? "";
            string expectDllSha = (Environment.GetEnvironmentVariable("QUEST_JOINT_PEONS_DLL_SHA") ?? "").ToLowerInvariant();
            bool haveQuest = Chainloader.PluginInfos.TryGetValue(ModInfo.Guid, out BepInEx.PluginInfo qi);
            bool havePeons = Chainloader.PluginInfos.TryGetValue(JtPeonsGuid, out BepInEx.PluginInfo pi);
            string questVer = haveQuest ? qi.Metadata.Version.ToString() : "-", peonsVer = havePeons ? pi.Metadata.Version.ToString() : "-";
            string peonsDll = havePeons ? JtSha(pi.Location) : "-";
            if (!havePeons || JtType("PeonsPeasants.Npcs.QuestLink") == null)
            {
                Check(false, "J1 both mods are loaded at the expected versions, and Peons & Peasants found this mod's API", $"Peons & Peasants ({JtPeonsGuid}) is not loaded in this game copy (quest mod {questVer}): the joint run needs the -JointPeons switch of run-autotest.ps1");
                yield break;
            }
            yield return WaitFor(JtLinked, 25f);
            bool linked = waitOk;
            string linkState = JtLinkState();
            List<string> early = st.Log.Snapshot();
            Check(haveQuest && questVer == expectQuest && peonsVer == expectPeons && (expectDllSha.Length == 0 || peonsDll == expectDllSha)
                  && QuestingQuestAPI.ApiVersion == 1 && QuestingQuestAPI.Has("givers") && QuestingQuestAPI.Has("marks") && linked && !early.Any(l => l.Contains("[quests]")),
                "J1 both mods are loaded at the expected versions, Peons & Peasants found this mod's API (its own link state: bound, givers on, marks on, its people registered), and the API says givers and marks",
                $"quest mod {questVer} (wanted '{expectQuest}'); Peons & Peasants {peonsVer} (wanted '{expectPeons}'), its DLL sha256 {(peonsDll.Length > 12 ? peonsDll.Substring(0, 12) : peonsDll)}... (the folded package's: {(expectDllSha.Length > 12 ? expectDllSha.Substring(0, 12) : "not given")}...); "
                + $"QuestingQuestAPI.ApiVersion {QuestingQuestAPI.ApiVersion}, Has(givers) {QuestingQuestAPI.Has("givers")}, Has(marks) {QuestingQuestAPI.Has("marks")}; Peons' link: {linkState}; \"[quests]\" lines so far: {early.Count(l => l.Contains("[quests]"))}");
            if (!linked) yield break;

            // ---- TEST-ONLY SETUP: two people, through Peons' own admin command. The Tanner stands 2.8 m ahead facing the player, the Baker (the control) beside them.
            Vector3 right = Vector3.Cross(Vector3.up, st.Fwd);
            Vector3 tannerAt = OnGround(st.Home + st.Fwd * 2.8f);
            Vector3 bakerAt = OnGround(st.Home + st.Fwd * 2.8f + right * 3.2f);
            float yaw = Quaternion.LookRotation(-st.Fwd).eulerAngles.y;
            yield return JtPlace("Tanner", "Tilla", tannerAt, yaw);
            st.TannerId = jtNewId;
            if (st.TannerId.Length > 0) st.Placed.Add(st.TannerId);
            yield return JtPlace("Baker", "Bram", bakerAt, yaw);
            st.BakerId = jtNewId;
            if (st.BakerId.Length > 0) st.Placed.Add(st.BakerId);
            if (st.TannerId.Length == 0) { Result("FAIL", "J2 Peons' Tanner stands in the world", "pp_place role=Tanner placed nobody within 30 s (Peons' own admin command); the console said: " + jtSaid + "; cheats were " + (Terminal.m_cheat ? "on" : "off") + " after the command; the Baker's answer, if one was placed: " + (st.BakerId.Length > 0 ? st.BakerId : "nobody")); yield break; }

            // ---- TEST-ONLY SETUP: quest-sets.json maps the starter set to where Peons put them: their town when they have one, and in every case a circle round the spot
            yield return WaitFor(() => JtRegistered(st.TannerId) != null, 20f);
            RegisteredPerson reg = JtRegistered(st.TannerId);
            string town = reg != null ? reg.Town : "";
            string folder = ServeRules.QuestFolderOf(BepInEx.Paths.ConfigPath);
            st.SetsPath = ServeRules.SetsPathOf(folder);
            st.SetsWas = File.Exists(st.SetsPath) ? File.ReadAllText(st.SetsPath) : null;
            var sb = new StringBuilder();
            sb.Append("{ \"format\": 1, \"sets\": [ ");
            if (town.Length > 0) sb.Append("{ \"set\": \"" + JtSet + "\", \"town\": \"" + town.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\" }, ");
            sb.Append(string.Format(CultureInfo.InvariantCulture, "{{ \"set\": \"{0}\", \"area\": {{ \"x\": {1}, \"z\": {2}, \"radius\": 150 }} }} ] }}", JtSet, st.Home.x.ToString("R", CultureInfo.InvariantCulture), st.Home.z.ToString("R", CultureInfo.InvariantCulture)));
            File.WriteAllText(st.SetsPath, sb.ToString(), new UTF8Encoding(false));
            st.SetsWritten = true;
            string reloaded = TgRun("quest_reload");
            yield return WaitFor(() => book.Npcs.Find(st.TannerId)?.Town == JtSet, 20f);
            if (!waitOk) { TgRun("quest_reload"); yield return WaitFor(() => book.Npcs.Find(st.TannerId)?.Town == JtSet, 15f); }
            bool mapped = waitOk;

            // ================================================================================================================ J2
            RegisteredPerson regNow = JtRegistered(st.TannerId);
            QE.NpcInfo info = book.Npcs.Find(st.TannerId);
            RegisteredPerson bakerReg = st.BakerId.Length > 0 ? JtRegistered(st.BakerId) : null;
            Dictionary<string, Component> people = JtPeople();
            Component tanner = people.TryGetValue(st.TannerId, out Component tc) ? tc : null;
            Component baker = st.BakerId.Length > 0 && people.TryGetValue(st.BakerId, out Component bc) ? bc : null;
            float where = tanner != null && regNow != null ? Mathf.Sqrt((tanner.transform.position.x - regNow.X) * (tanner.transform.position.x - regNow.X) + (tanner.transform.position.z - regNow.Z) * (tanner.transform.position.z - regNow.Z)) : -1f;
            Check(regNow != null && regNow.Owner == JtOwner && regNow.Role == "Tanner" && regNow.HasPosition && info != null && info.Role == "Tanner" && info.Town == JtSet && mapped && tanner != null && where >= 0f && where < 2.5f
                  && bakerReg != null && bakerReg.Owner == JtOwner,
                "J2 the Tanner Peons placed is held by the server's directory as registered by \"Peons & Peasants\" (through RegisterGivers), and the quest rules see them as a Tanner of the set the quests name",
                $"id {st.TannerId}: registry {(regNow != null ? $"owner '{regNow.Owner}', role {regNow.Role}, town '{regNow.Town}', name '{regNow.Name}', post {regNow.X:0.0},{regNow.Z:0.0}" : "does NOT hold them")}; the quest rules' person: {(info != null ? $"{info.Role}@{(info.Town.Length > 0 ? info.Town : "(no set)")} '{info.Name}'" : "none")}; "
                + $"the person Peons built stands {where:0.0} m from that post; the Baker {st.BakerId}: registry owner '{bakerReg?.Owner}'; quest-sets.json (TEST-ONLY SETUP) written to {st.SetsPath}: {sb}; quest_reload said: {reloaded}");
            if (tanner == null || info == null || info.Town != JtSet) { Result("SKIP", "J3 to J5 the mark, the real key and the hand-in", "the Tanner is not a built person of the set (J2): nothing to mark or talk to"); yield break; }

            // ================================================================================================================ J2b
            // UNMAPPED MEANS EVERYWHERE (the owner, 2026-12-14: quests work out of the box). TEST-ONLY SETUP: the quest-sets.json written above is taken away, the server reads its folder again, and the Tanner Peons placed
            // must still give the starter set's quest with NO file at all (a set nothing maps is open to every giver of the job); then the file goes back exactly as it was written, for J3 onward.
            File.Delete(st.SetsPath);
            string reloadedNoFile = TgRun("quest_reload");
            yield return WaitFor(() => { QE.NpcInfo n = book.Npcs.Find(st.TannerId); return n != null && n.Town == "" && QuestingQuestAPI.MarkFor(st.TannerId) == QuestingQuestAPI.MarkOffer; }, 25f);
            bool openOffer = waitOk;
            QE.NpcInfo openInfo = book.Npcs.Find(st.TannerId);
            int openTanner = QuestingQuestAPI.MarkFor(st.TannerId), openBaker = st.BakerId.Length > 0 ? QuestingQuestAPI.MarkFor(st.BakerId) : -1;
            bool setIsOpen = openInfo != null && openInfo.OpenSets != null && openInfo.OpenSets.Contains(JtSet);
            File.WriteAllText(st.SetsPath, sb.ToString(), new UTF8Encoding(false));
            TgRun("quest_reload");
            yield return WaitFor(() => book.Npcs.Find(st.TannerId)?.Town == JtSet, 25f);
            bool mappedAgain = waitOk;
            Check(openOffer && openInfo != null && openInfo.Town == "" && setIsOpen && openTanner == QuestingQuestAPI.MarkOffer && openBaker == QuestingQuestAPI.MarkNone && mappedAgain,
                "J2b with NO quest-sets.json the Tanner Peons placed still gives the starter set's quest (the set \"" + JtSet + "\" is open: nothing maps it, so every giver of the job offers it wherever it stands), the Baker none, and with the file put back the Tanner is in the set again",
                $"file removed, quest_reload said: {reloadedNoFile}; the Tanner's set '{openInfo?.Town}' (no mapping), '{JtSet}' open for them {setIsOpen}; MarkFor Tanner {openTanner} (offer = 1), Baker {openBaker} (none = 0), seen in time {openOffer}; file written back and read again {mappedAgain}");

            // ================================================================================================================ J3, J3b
            yield return WaitFor(() => QuestingQuestAPI.MarkFor(st.TannerId) == QuestingQuestAPI.MarkOffer && JtShows(tanner, 1), 25f);
            bool offerSeen = waitOk;
            int apiMark = QuestingQuestAPI.MarkFor(st.TannerId), bakerMark = st.BakerId.Length > 0 ? QuestingQuestAPI.MarkFor(st.BakerId) : -1;
            bool ringOn = JtRing(tanner, out string ringSays);
            Check(offerSeen && apiMark == QuestingQuestAPI.MarkOffer && ringOn && JtMarkKind(tanner) == 1 && bakerMark == QuestingQuestAPI.MarkNone && (baker == null || JtShows(baker, 0)),
                "J3 the mark: the API says offer (1) for Peons' Tanner and none for the Baker, and Peons draws its own ring at the Tanner's feet and none at the Baker's",
                $"MarkFor({st.TannerId}) = {apiMark} (1 offer), MarkFor({st.BakerId}) = {bakerMark} (0 none); the server's table says kind {GiverClient.KindOf(st.TannerId)} (1 offer); Peons' ring on the Tanner: {ringSays}; on the Baker: {(baker != null ? $"kind {JtMarkKind(baker)}" : "no built person")}; "
                + $"Peons draws the ring itself: this is READ from its own mark object (kind, active object, enabled renderer), and the picture J-mark shows it");
            yield return TgAimOn(tanner.gameObject, tanner.GetComponent<ZNetView>() != null && tanner.GetComponent<ZNetView>().IsValid() ? tanner.GetComponent<ZNetView>().GetZDO().m_uid : ZDOID.None);
            string aimNote = tgAimNote;
            string verb = QuestingQuestAPI.UseVerb(st.TannerId) ?? "", line = QuestingQuestAPI.HoverLine(st.TannerId) ?? "";
            yield return WaitFor(() => verb.Length > 0 && line.Length > 0 && TgPlain(Hud.instance.m_hoverName.text).Contains(verb) && TgPlain(Hud.instance.m_hoverName.text).Contains(line), 5f);
            string hover = TgPlain(Hud.instance.m_hoverName.text);
            string bakerHover = JtHoverText(baker);
            Check(tgAimOk && verb.Length > 0 && line.Length > 0 && hover.Contains(verb) && hover.Contains(line) && (baker == null || (!bakerHover.Contains(line) && bakerHover.Length > 0)),
                "J3b looking at the Tanner, the game's own crosshair line carries the quest mod's use word and work line (Peons' hover text), and the Baker's hover text carries none of it",
                $"{aimNote}; the crosshair line: '{hover.Replace("\n", " | ")}'; wanted the word '{verb}' and the line '{line}'; the Baker's hover text (read from Peons' own Hoverable): '{bakerHover.Replace("\n", " | ")}'");
            yield return Shot("J-mark");

            // ================================================================================================================ J4: a REAL E
            st.Hv = new Harmony("wubarrk.questautotest.phase-j");
            string watchProblem = "";
            try
            {
                st.Hv.Patch(AccessTools.Method(typeof(Player), "Interact"), prefix: new HarmonyMethod(typeof(GvInteractWatch).GetMethod("Before", BindingFlags.Static | BindingFlags.NonPublic)) { priority = Priority.First });
                st.Hv.Patch(AccessTools.Method(typeof(QuestingQuestAPI), "Talk"), prefix: new HarmonyMethod(typeof(JtTalkWatch).GetMethod("Before", BindingFlags.Static | BindingFlags.NonPublic)), postfix: new HarmonyMethod(typeof(JtTalkWatch).GetMethod("After", BindingFlags.Static | BindingFlags.NonPublic)));
                st.Hv.Patch(AccessTools.Method(typeof(PlayerPack), nameof(PlayerPack.TryTake)), postfix: new HarmonyMethod(typeof(JtPackWatch).GetMethod("AfterTake", BindingFlags.Static | BindingFlags.NonPublic)));
                st.Hv.Patch(AccessTools.Method(typeof(PlayerPack), nameof(PlayerPack.Apply)), postfix: new HarmonyMethod(typeof(JtPackWatch).GetMethod("AfterApply", BindingFlags.Static | BindingFlags.NonPublic)));
            }
            catch (Exception e) { watchProblem = e.Message; }
            bool front = RealCursor.Front();
            yield return Sec(0.3f);
            bool real = front && watchProblem.Length == 0;
            if (!real)
                Result("SKIP", "J4 a real use key at Peons' Tanner", !front ? "the game window could not be brought to the front, so a real key would go elsewhere (the dialog is opened through Player.Interact, the call the key makes, for the steps after)" : "the driver's watches could not be installed: " + watchProblem);
            yield return JtUse(tanner, st.TannerId, real);
            QuestDialog d = RbDialog(server.DialogJson());
            bool offerShown = d != null && d.Entries.Any(e => e.QuestId == JtQuest && e.State == "offer");
            bool? store = JtStoreOpen();
            if (real)
                Check(jtLookOk && jtReached && JtTalkWatch.Calls >= 1 && JtTalkWatch.Last == st.TannerId && JtTalkWatch.LastResult && jtOpened && d != null && d.NpcId == st.TannerId && d.NpcName == regNow?.Name && offerShown && store != true,
                    "J4 a real use key (E) at Peons' Tanner: the game's Player.Interact reaches their person, Peons calls the quest mod's Talk with their id, and this mod's dialog opens for them with the offer; Peons' store did not take the key",
                    $"{jtNote}; Player.Interact called {GvInteractWatch.Calls}x, the last on '{(GvInteractWatch.Last != null ? GvInteractWatch.Last.name : "nothing")}' (reached their person: {jtReached}); QuestingQuestAPI.Talk was called by Peons {JtTalkWatch.Calls}x, the last with '{JtTalkWatch.Last}', it answered {JtTalkWatch.LastResult}; "
                    + $"dialog open {QuestWindows.DialogWindow.IsOpen} for '{d?.NpcId}' named '{d?.NpcName}' ({d?.NpcRole}@{d?.NpcTown}), entries: {RbEntries(d)}; Peons' store window open: {(store.HasValue ? store.Value.ToString() : "not readable")}");
            yield return Shot("J-dialog");
            if (!jtOpened || d == null) { Result("FAIL", "J5 accept and hand in at Peons' Tanner", "the dialog did not open for the Tanner, so there is nothing to accept at"); yield break; }

            // ================================================================================================================ J5
            QE.CharacterRecord rec = RbRec();
            int seq0 = rec?.GrantSeq ?? 0;
            int coins0 = RbHave(JtCoins);
            server.Accept(JtQuest);   // what the dialog's Accept button sends
            yield return WaitFor(() => RbRec()?.Active.ContainsKey(JtQuest) == true, 8f);
            bool accepted = waitOk;
            // The server calls a collect-only quest ready the moment it is taken (it settles the step at the hand-in), but the client lowers that mark to in progress (3) while the pack holds fewer than the 5 hides
            // the quest asks for (Quests/Client/MarkRefine.cs). The six hides are put in the pack BELOW, so at this moment the pack holds what the player carried in (st.HidesBase): in progress unless that is 5 or more.
            int packAtAccept = RbHave(JtHide);
            int wantAccept = packAtAccept >= 5 ? QuestingQuestAPI.MarkReady : QuestingQuestAPI.MarkInProgress;
            yield return WaitFor(() => QuestingQuestAPI.MarkFor(st.TannerId) == wantAccept && JtShows(tanner, wantAccept), 20f);
            bool readySeen = waitOk;
            bool ring2 = JtRing(tanner, out string ring2Says);
            Check(accepted && readySeen && ring2 && JtMarkKind(tanner) == wantAccept && GiverClient.ServerKindOf(st.TannerId) == GiverKind.Ready && GiverClient.KindOf(st.TannerId) == (wantAccept == QuestingQuestAPI.MarkReady ? GiverKind.Ready : GiverKind.Progress),
                $"J5a after accepting the quest, with {packAtAccept} of the 5 hides in the pack, the Tanner's mark is {(wantAccept == QuestingQuestAPI.MarkReady ? "ready (2)" : "in progress (3)")}: in the API and on the ring Peons draws (the server still says ready, because a collect step is settled at the hand-in; the client shows in progress while the pack is short)",
                $"accepted {accepted}; the pack holds {packAtAccept} hides; MarkFor = {QuestingQuestAPI.MarkFor(st.TannerId)} (want {wantAccept}), the server's kind {GiverClient.ServerKindOf(st.TannerId)} (2 ready), the client's kind {GiverClient.KindOf(st.TannerId)}; Peons' ring: {ring2Says}");

            // the real items, through the real pack: TEST-ONLY SETUP is the six hides put in the pack (as phase R); the hand-in takes what it needs
            server.CloseDialog();
            yield return WaitFor(() => !QuestWindows.DialogWindow.IsOpen, 5f);
            inv.AddItem("DeerHide", 6, 1, 0, 0L, "", false);
            yield return Sec(0.3f);
            int hides6 = RbHave(JtHide), coins1 = RbHave(JtCoins);
            // the hides are in the pack now: the mark follows the pack to ready (2), in the API and on Peons' ring, before the second key
            yield return WaitFor(() => QuestingQuestAPI.MarkFor(st.TannerId) == QuestingQuestAPI.MarkReady && JtShows(tanner, 2), 20f);
            bool readyAgain = waitOk;
            bool ringAgain = JtRing(tanner, out string ringAgainSays);
            Check(readyAgain && ringAgain && JtMarkKind(tanner) == 2 && GiverClient.KindOf(st.TannerId) == GiverKind.Ready && QuestingQuestAPI.UseVerb(st.TannerId) == "Hand in",
                $"J5a2 with the hides in the pack ({hides6}, 5 asked) the Tanner's mark is ready (2) again, in the API and on Peons' ring, and the use word is the hand-in's",
                $"the pack holds {hides6} hides; MarkFor = {QuestingQuestAPI.MarkFor(st.TannerId)} (want 2), the client's kind {GiverClient.KindOf(st.TannerId)}, the use word '{QuestingQuestAPI.UseVerb(st.TannerId)}'; Peons' ring: {ringAgainSays}");
            yield return JtUse(tanner, st.TannerId, real);   // the second real key: the dialog now has the hand-in
            QuestDialog d2 = RbDialog(server.DialogJson());
            bool reportShown = d2 != null && d2.Entries.Any(e => e.QuestId == JtQuest && e.State == "report");
            Check(jtLookOk && jtOpened && reportShown && (!real || (jtReached && JtTalkWatch.Calls >= 1 && JtTalkWatch.LastResult)),
                "J5c a second use key at the Tanner, with the quest taken, opens the dialog on the hand-in (report)",
                $"{jtNote}; Talk called by Peons {JtTalkWatch.Calls}x (answered {JtTalkWatch.LastResult}); dialog for '{d2?.NpcId}', entries: {RbEntries(d2)}; real key {real}");
            yield return Shot("J-dialog-handin");
            int takes0 = JtPackWatch.TakeCalls, applies0 = JtPackWatch.ApplyCalls;
            server.TurnIn(JtQuest, 0);   // what the dialog's Complete button sends
            yield return WaitFor(() => RbHave(JtCoins) == coins1 + 40 && RbRec() != null && RbRec().Grants.Count == 0 && RbRec().Done.ContainsKey(JtQuest), 15f);
            bool paid = waitOk;
            rec = RbRec();
            List<string> grantIds = TgGrantIds(seq0);
            bool inLedger = TgInLedger(grantIds, out int ledgerTotal);
            int hidesLeft = RbHave(JtHide);
            Check(paid && hides6 == st.HidesBase + 6 && hides6 - hidesLeft == 5 && RbHave(JtCoins) - coins1 == 40 && rec != null && rec.Grants.Count == 0 && rec.TurnIn == null && !rec.Active.ContainsKey(JtQuest)
                  && grantIds.Count >= 1 && inLedger && QuestPacks.Current is PlayerPack && JtPackWatch.TakeCalls == takes0 + 1 && JtPackWatch.LastTakeOk && JtPackWatch.LastTake.Contains("DeerHide x5") && JtPackWatch.ApplyCalls >= applies0 + grantIds.Count,
                "J5 at Peons' Tanner the hand-in takes exactly 5 of 6 real deer hides from the real pack, and 40 Coins arrive as a numbered grant that is in the character's ledger",
                $"hides {hides6} -> {hidesLeft} ({hides6 - hidesLeft} left the pack, want 5), Coins {coins1} -> {RbHave(JtCoins)} (want +40; {coins0} before the quest); the pack was asked to take: {JtPackWatch.LastTake} (ok {JtPackWatch.LastTakeOk}, {JtPackWatch.TakeCalls - takes0}x), Apply {JtPackWatch.ApplyCalls - applies0}x; "
                + $"no grant owed {rec?.Grants.Count == 0}, quest done {rec != null && rec.Done.ContainsKey(JtQuest)}; grant id(s) {string.Join(",", grantIds)} in the ledger {inLedger} ({ledgerTotal} id(s) now)");

            server.CloseDialog();
            yield return WaitFor(() => !QuestWindows.DialogWindow.IsOpen, 5f);
            yield return WaitFor(() => QuestingQuestAPI.MarkFor(st.TannerId) == QuestingQuestAPI.MarkNone && JtShows(tanner, 0), 20f);
            bool noneSeen = waitOk;
            string ring0 = JtRing(tanner, out string ring0Says) ? "a ring is still drawn: " + ring0Says : "no ring (" + ring0Says + ")";
            string verbAfter = QuestingQuestAPI.UseVerb(st.TannerId);
            Check(noneSeen && QuestingQuestAPI.MarkFor(st.TannerId) == QuestingQuestAPI.MarkNone && JtMarkKind(tanner) == 0 && verbAfter == null && !QuestingQuestAPI.HasWork(st.TannerId),
                "J5b after the hand-in the Tanner's mark is none (the quest is on its cooldown of 1 h): in the API and on Peons' ring, and the quest mod's use word and work line are gone from their hover",
                $"MarkFor = {QuestingQuestAPI.MarkFor(st.TannerId)}, the server's kind {GiverClient.KindOf(st.TannerId)} (0 none), UseVerb '{verbAfter}', HasWork {QuestingQuestAPI.HasWork(st.TannerId)}; Peons: {ring0}; their hover text now: '{JtHoverText(tanner).Replace("\n", " | ")}'");
            st.Ran = true;
        }

        /// <summary>What the character's record says about the quest this phase uses: active, done (with its count) or untouched.</summary>
        static void RbQuestState(out string said)
        {
            QE.CharacterRecord r = RbRec();
            said = r == null ? "no record for the character yet" : r.Active.ContainsKey(JtQuest) ? "active" : r.Done.TryGetValue(JtQuest, out var dr) ? "done " + dr.Count + "x (on its cooldown or finished)" : "untouched";
        }

        // ================================================================================================================ the saved people (J8 to J14)
        // The first half placed the Tanner and the Baker with pp_place; Peons writes them into the world's own folder (peonspeasants-placed.json) at once. Here the world is saved, left to
        // the main menu and entered again (the same world, the same character: AutoTest.EnterWorldAs, what phase W does), and NOTHING is placed again: whatever works now is what the world
        // carried over. Inside the one driver session: the driver is a plugin that outlives the scene (Quit() already logs out under it), the Harmony watches of J4 stay installed.
        IEnumerator JSaved(JtState st)
        {
            Player p = Player.m_localPlayer;
            Inventory inv = p.GetInventory();
            global::World w0 = ZNet.World;
            string worldName = w0?.m_name ?? "", charName = p.GetPlayerName();
            long worldUid = w0?.m_uid ?? 0L;

            // ---- TEST-ONLY SETUP before leaving: the pack back to what it was before the phase, the quest back to never taken (so that what is saved is clean)
            int extraCoins = inv.CountItems(JtCoins) - st.CoinsBase, extraHides = inv.CountItems(JtHide) - st.HidesBase;
            if (extraCoins > 0) inv.RemoveItem(JtCoins, extraCoins);
            if (extraHides > 0) inv.RemoveItem(JtHide, extraHides);
            qsClean = true; qsNote = "";
            yield return QsClear(new[] { JtQuest });
            string questBeforeSave = qsNote;
            Vector3 homeBefore = p.transform.position;
            st.PlacesBeforeSaved = jtPlaceCalls;

            string dbPath = "", placedPath = "", placedText = null;
            DateTime dbBefore = DateTime.MinValue;
            try
            {
                dbPath = w0.GetDBPath();
                placedPath = Path.Combine(w0.GetSaveDirectory(w0.m_fileSource), "peonspeasants-placed.json");
                if (File.Exists(dbPath)) dbBefore = File.GetLastWriteTimeUtc(dbPath);
                if (File.Exists(placedPath)) placedText = File.ReadAllText(placedPath);
            }
            catch (Exception e) { Log("phase J: could not read the world's files: " + e.Message); }
            bool onDisk = placedText != null && placedText.Contains("Tilla") && placedText.Contains("Bram");

            // ---- the world is saved the way the console's `save` does it (ZNet.SaveWorldAndPlayerProfiles); the game refuses a second save within 60 s, and the logout below saves again
            string saySave = TgRun("save");
            yield return Sec(1.0f);
            yield return WaitFor(() => ZNet.instance == null || !ZNet.instance.IsSaving(), 60f);
            bool consoleSaved = false;
            try { consoleSaved = File.Exists(dbPath) && File.GetLastWriteTimeUtc(dbPath) > dbBefore; } catch { }

            // ---- leave to the main menu (the game's own logout, which saves, as Quit() does) and wait for the menu
            inWorld = false;
            float tLeave = Time.realtimeSinceStartup;
            try { Game.instance.Logout(true, true); } catch (Exception e) { Log("phase J: logout threw: " + e.Message); }
            yield return WaitFor(() => ZNet.instance == null && Player.m_localPlayer == null, 90f);
            bool left = waitOk;
            yield return WaitFor(() => FejdStartup.instance != null, 120f);
            bool menu = waitOk;
            yield return Sec(4f);   // as Main() waits at the first menu
            bool dbWritten = false;
            try { dbWritten = File.Exists(dbPath) && File.GetLastWriteTimeUtc(dbPath) > dbBefore; } catch { }
            Log($"phase J: left the world {Time.realtimeSinceStartup - tLeave:0} s: left {left}, menu {menu}, world file written since {dbWritten}; console save said: {saySave}");
            if (!left || !menu)
            {
                Result("FAIL", "J8 the world is saved, left to the main menu and entered again", $"the world could not be left in this session: ZNet gone {left}, the main menu back {menu} (within 90 s and 120 s); so the saved people could not be tested in this run");
                yield break;
            }

            // ---- enter the same world with the same character again
            yield return EnterWorldAs("J8 spawn: the same world entered again, no pp_place since");
            p = Player.m_localPlayer;
            if (!inWorld || p == null) { Result("FAIL", "J8 the world is saved, left to the main menu and entered again", $"left the world ({dbWritten}) but no player in the world again; see the line before"); yield break; }
            inv = p.GetInventory();
            bool sameWorld = ZNet.World != null && ZNet.World.m_uid == worldUid && ZNet.World.m_name == worldName;
            bool sameChar = p.GetPlayerName() == charName;
            // The world file's write time is reported, never required: Peons & Peasants keeps its people in peonspeasants-placed.json beside the world, written at
            // placement (onDisk), and the lead ruled the world-file half a wrong expectation of this rig (runs 20261214-071513 and -082540).
            Check(left && menu && onDisk && sameWorld && sameChar && jtPlaceCalls == st.PlacesBeforeSaved,
                "J8 Peons' placed people are on disk, the world is left to the main menu and entered again: the same world and the same character, and no pp_place typed since",
                $"placed people on disk before leaving: {onDisk} ({placedPath}); the console's save said: {saySave}; its save wrote the world file {consoleSaved}, the world file was written by the end of the logout {dbWritten}; "
                + $"world '{ZNet.World?.m_name}' uid {ZNet.World?.m_uid} (was '{worldName}' {worldUid}): {sameWorld}; character '{p.GetPlayerName()}' (was '{charName}'): {sameChar}; pp_place typed {jtPlaceCalls} time(s) in the run, {st.PlacesBeforeSaved} before the save; "
                + $"the quest before the save: {questBeforeSave}; the player was at {homeBefore.x:0},{homeBefore.z:0} when the world was left");

            // ---- wait for the quest book to serve again; the settings are in-process values and stay (set again if the load changed them)
            ServerQuestSource server = QuestSources.Server;
            if (QuestConfig.TestQuests.Value || QuestConfig.QuestBook.Value != QuestBookMode.Files || !Mathf.Approximately(QuestConfig.GiverRange.Value, 8f))
            {
                Log("phase J: the settings were not as the first half left them after the load; set again");
                QuestConfig.TestQuests.Value = false; QuestConfig.QuestBook.Value = QuestBookMode.Files; QuestConfig.GiverRange.Value = 8f;
            }
            yield return WaitFor(() => QuestServer.Session != null && QuestServer.Book is EngineQuestBook && QuestSources.Server != null && QuestSources.Server.Ready && QuestWindows.Active && RbKey() != null, 90f);
            if (!waitOk) { Result("FAIL", "J9 the saved Tanner is a registered giver", "the real book was not serving 90 s after the world was entered again: " + QuestServer.Describe()); yield break; }
            server = QuestSources.Server;
            var book = (EngineQuestBook)QuestServer.Book;

            if (TgFlat(p.transform.position, st.Home) > 6f)
            {
                yield return TgMoveTo(OnGround(st.Home) + Vector3.up * 0.5f, st.Home + st.Fwd, false);
                Log($"phase J: the player was {TgFlat(homeBefore, st.Home):0} m from the first half's place after the load: taken back there (arrived {tgMoveOk})");
            }

            // ---- the SAVED people: Peons builds them from its own table; nobody is placed here
            yield return WaitFor(JtLinked, 40f);
            bool linked = waitOk;
            yield return WaitFor(() => JtPeople().ContainsKey(st.TannerId) && (st.BakerId.Length == 0 || JtPeople().ContainsKey(st.BakerId)), 60f);
            bool built = waitOk;
            yield return WaitFor(() => JtRegistered(st.TannerId) != null && book.Npcs.Find(st.TannerId)?.Town == JtSet, 40f);
            Dictionary<string, Component> people = JtPeople();
            Component tanner = people.TryGetValue(st.TannerId, out Component tc) ? tc : null;
            Component baker = st.BakerId.Length > 0 && people.TryGetValue(st.BakerId, out Component bc) ? bc : null;
            RegisteredPerson regNow = JtRegistered(st.TannerId), bakerReg = st.BakerId.Length > 0 ? JtRegistered(st.BakerId) : null;
            QE.NpcInfo info = book.Npcs.Find(st.TannerId);
            Check(linked && built && tanner != null && regNow != null && regNow.Owner == JtOwner && regNow.Role == "Tanner" && regNow.HasPosition && info != null && info.Role == "Tanner" && info.Town == JtSet
                  && bakerReg != null && bakerReg.Owner == JtOwner,
                "J9 the SAVED Tanner (placed before the world was saved, nobody placed since, no quest_reload typed) is held by the server's directory as registered by \"Peons & Peasants\", and the quest rules see them as a Tanner of the set",
                $"Peons' link: {JtLinkState()} (all four on: {linked}); the Tanner {st.TannerId} built by Peons {tanner != null}, the Baker {st.BakerId} built {baker != null}; registry: {(regNow != null ? $"owner '{regNow.Owner}', role {regNow.Role}, town '{regNow.Town}', name '{regNow.Name}'" : "does NOT hold them")}; "
                + $"the quest rules' person: {(info != null ? $"{info.Role}@{(info.Town.Length > 0 ? info.Town : "(no set)")} '{info.Name}'" : "none")}; the Baker's registry owner '{bakerReg?.Owner}'");
            if (tanner == null || info == null || info.Town != JtSet) { Result("SKIP", "J10 to J14 the saved Tanner's mark, key and hand-in", "the saved Tanner is not a built person of the set (J9): nothing to mark or talk to"); yield break; }

            // ---- the quest starts untouched again after the load (the world file may or may not have carried a done record: said)
            RbQuestState(out string afterLoad);
            qsClean = true; qsNote = "";
            yield return QsClear(new[] { JtQuest });
            Check(qsClean, "J10a the quest starts untouched after the load too (TEST-ONLY SETUP: its record, as the world loaded it, is cleaned as at J0)", $"the loaded record said: {afterLoad}; {qsNote}");

            // ================================================================================================================ J10: the mark
            yield return WaitFor(() => QuestingQuestAPI.MarkFor(st.TannerId) == QuestingQuestAPI.MarkOffer && JtShows(tanner, 1), 25f);
            bool offerSeen = waitOk;
            int apiMark = QuestingQuestAPI.MarkFor(st.TannerId), bakerMark = st.BakerId.Length > 0 ? QuestingQuestAPI.MarkFor(st.BakerId) : -1;
            bool ringOn = JtRing(tanner, out string ringSays);
            Check(offerSeen && apiMark == QuestingQuestAPI.MarkOffer && ringOn && JtMarkKind(tanner) == 1 && bakerMark == QuestingQuestAPI.MarkNone && (baker == null || JtShows(baker, 0)),
                "J10 the mark on the SAVED people: the API says offer (1) for the Tanner and none for the Baker, and Peons draws its ring at the Tanner's feet and none at the Baker's",
                $"MarkFor({st.TannerId}) = {apiMark} (1 offer), MarkFor({st.BakerId}) = {bakerMark} (0 none); the server's table says kind {GiverClient.KindOf(st.TannerId)}; Peons' ring on the Tanner: {ringSays}; on the Baker: {(baker != null ? $"kind {JtMarkKind(baker)}" : "no built person")}");
            yield return Shot("J-saved-mark");

            // ================================================================================================================ J11: a REAL E
            bool front = RealCursor.Front();
            yield return Sec(0.3f);
            bool real = front && st.Hv != null;
            if (!real) Result("SKIP", "J11 a real use key at the saved Tanner", !front ? "the game window could not be brought to the front, so a real key would go elsewhere (the dialog is opened through Player.Interact, the call the key makes)" : "the first half's watches are not installed");
            yield return JtUse(tanner, st.TannerId, real);
            QuestDialog d = RbDialog(server.DialogJson());
            bool offerShown = d != null && d.Entries.Any(e => e.QuestId == JtQuest && e.State == "offer");
            bool? store = JtStoreOpen();
            Check(jtLookOk && (!real || (jtReached && JtTalkWatch.Calls >= 1 && JtTalkWatch.Last == st.TannerId && JtTalkWatch.LastResult)) && jtOpened && d != null && d.NpcId == st.TannerId && d.NpcName == regNow.Name && offerShown && store != true,
                "J11 a real use key (E) at the SAVED Tanner opens this mod's dialog on the offer, and Peons' store did not take the key",
                $"{jtNote}; real key {real}; Player.Interact called {GvInteractWatch.Calls}x (reached their person: {jtReached}); QuestingQuestAPI.Talk called by Peons {JtTalkWatch.Calls}x with '{JtTalkWatch.Last}', it answered {JtTalkWatch.LastResult}; "
                + $"dialog open {QuestWindows.DialogWindow.IsOpen} for '{d?.NpcId}' named '{d?.NpcName}', entries: {RbEntries(d)}; Peons' store window open: {(store.HasValue ? store.Value.ToString() : "not readable")}");
            yield return Shot("J-saved-dialog");
            if (!jtOpened || d == null) { Result("FAIL", "J12 accept and hand in at the saved Tanner", "the dialog did not open for the saved Tanner, so there is nothing to accept at"); yield break; }

            // ================================================================================================================ J12, J13
            QE.CharacterRecord rec = RbRec();
            int seq0 = rec?.GrantSeq ?? 0;
            server.Accept(JtQuest);   // what the dialog's Accept button sends
            yield return WaitFor(() => RbRec()?.Active.ContainsKey(JtQuest) == true, 8f);
            bool accepted = waitOk;
            // as J5a: the server calls the quest ready at once, the client shows in progress (3) while the pack holds fewer than the 5 hides (the six are put in below); ready (2) if the player carried 5 in
            int packAtAccept2 = RbHave(JtHide);
            int wantAccept2 = packAtAccept2 >= 5 ? QuestingQuestAPI.MarkReady : QuestingQuestAPI.MarkInProgress;
            yield return WaitFor(() => QuestingQuestAPI.MarkFor(st.TannerId) == wantAccept2 && JtShows(tanner, wantAccept2), 20f);
            bool markAtAccept2 = waitOk;
            Check(accepted && markAtAccept2 && JtMarkKind(tanner) == wantAccept2 && GiverClient.ServerKindOf(st.TannerId) == GiverKind.Ready,
                $"J12 accepting at the SAVED Tanner puts the quest in the journal, in progress, and with {packAtAccept2} of the 5 hides in the pack the Tanner's mark is {(wantAccept2 == QuestingQuestAPI.MarkReady ? "ready (2)" : "in progress (3)")} (the server still says ready; the client shows in progress while the pack is short)",
                $"quest active in the server's record {RbRec()?.Active.ContainsKey(JtQuest)}; the pack holds {packAtAccept2} hides; MarkFor = {QuestingQuestAPI.MarkFor(st.TannerId)} (want {wantAccept2}), the server's kind {GiverClient.ServerKindOf(st.TannerId)} (2 ready), the client's kind {GiverClient.KindOf(st.TannerId)}, Peons' ring kind {JtMarkKind(tanner)}; the dialog entries now: {RbEntries(RbDialog(server.DialogJson()))}");
            server.CloseDialog();
            yield return WaitFor(() => !QuestWindows.DialogWindow.IsOpen, 5f);
            inv.AddItem("DeerHide", 6, 1, 0, 0L, "", false);   // TEST-ONLY SETUP, as the first half and phase R: six hides in the real pack
            yield return Sec(0.3f);
            int hides6 = RbHave(JtHide), coins1 = RbHave(JtCoins);
            // the hides are in the pack now: the mark follows the pack to ready (2) before the second key
            yield return WaitFor(() => QuestingQuestAPI.MarkFor(st.TannerId) == QuestingQuestAPI.MarkReady && JtShows(tanner, 2), 20f);
            bool readyAgain2 = waitOk;
            Check(readyAgain2 && JtMarkKind(tanner) == 2 && GiverClient.KindOf(st.TannerId) == GiverKind.Ready,
                $"J12a with the hides in the pack ({hides6}, 5 asked) the SAVED Tanner's mark is ready (2) again, in the API and on Peons' ring",
                $"the pack holds {hides6} hides; MarkFor = {QuestingQuestAPI.MarkFor(st.TannerId)} (want 2), the client's kind {GiverClient.KindOf(st.TannerId)}, Peons' ring kind {JtMarkKind(tanner)}");
            yield return JtUse(tanner, st.TannerId, real);
            QuestDialog d2 = RbDialog(server.DialogJson());
            bool reportShown = d2 != null && d2.Entries.Any(e => e.QuestId == JtQuest && e.State == "report");
            int takes0 = JtPackWatch.TakeCalls, applies0 = JtPackWatch.ApplyCalls;
            server.TurnIn(JtQuest, 0);   // what the dialog's Complete button sends
            yield return WaitFor(() => RbHave(JtCoins) == coins1 + 40 && RbRec() != null && RbRec().Grants.Count == 0 && RbRec().Done.ContainsKey(JtQuest), 15f);
            bool paid = waitOk;
            rec = RbRec();
            List<string> grantIds = TgGrantIds(seq0);
            bool inLedger = TgInLedger(grantIds, out int ledgerTotal);
            int hidesLeft = RbHave(JtHide);
            Check(reportShown && paid && hides6 == st.HidesBase + 6 && hides6 - hidesLeft == 5 && RbHave(JtCoins) - coins1 == 40 && rec != null && rec.Grants.Count == 0 && rec.TurnIn == null && !rec.Active.ContainsKey(JtQuest)
                  && grantIds.Count >= 1 && inLedger && QuestPacks.Current is PlayerPack && JtPackWatch.TakeCalls == takes0 + 1 && JtPackWatch.LastTakeOk && JtPackWatch.LastTake.Contains("DeerHide x5") && JtPackWatch.ApplyCalls >= applies0 + grantIds.Count,
                "J13 at the SAVED Tanner the hand-in takes exactly 5 of 6 real deer hides from the real pack, and 40 Coins arrive as a numbered grant that is in the character's ledger",
                $"the second key opened the hand-in {reportShown} (dialog {RbEntries(d2)}); hides {hides6} -> {hidesLeft} ({hides6 - hidesLeft} left the pack, want 5), Coins {coins1} -> {RbHave(JtCoins)} (want +40); the pack was asked to take: {JtPackWatch.LastTake} (ok {JtPackWatch.LastTakeOk}, {JtPackWatch.TakeCalls - takes0}x), Apply {JtPackWatch.ApplyCalls - applies0}x; "
                + $"no grant owed {rec?.Grants.Count == 0}, quest done {rec != null && rec.Done.ContainsKey(JtQuest)}; grant id(s) {string.Join(",", grantIds)} in the ledger {inLedger} ({ledgerTotal} id(s) now)");
            server.CloseDialog();
            yield return WaitFor(() => !QuestWindows.DialogWindow.IsOpen, 5f);
            yield return WaitFor(() => QuestingQuestAPI.MarkFor(st.TannerId) == QuestingQuestAPI.MarkNone && JtShows(tanner, 0), 20f);
            Check(waitOk && QuestingQuestAPI.MarkFor(st.TannerId) == QuestingQuestAPI.MarkNone && JtMarkKind(tanner) == 0 && !QuestingQuestAPI.HasWork(st.TannerId),
                "J14 after the hand-in the SAVED Tanner's mark is none (the quest is on its cooldown of 1 h), in the API and on Peons' ring",
                $"MarkFor = {QuestingQuestAPI.MarkFor(st.TannerId)}, the server's kind {GiverClient.KindOf(st.TannerId)}, HasWork {QuestingQuestAPI.HasWork(st.TannerId)}; ring: {(JtRing(tanner, out string r0) ? "still drawn: " + r0 : "none (" + r0 + ")")}");
        }

        IEnumerator JUndo(JtState st)
        {
            Player p = Player.m_localPlayer;
            ServerQuestSource server = QuestSources.Server;
            try { if (QuestWindows.DialogWindow.IsOpen) server.CloseDialog(); } catch { }
            try { st.Hv?.UnpatchSelf(); } catch { }
            JtCheats(false);   // the cheat flag, if a placement was cut short
            foreach (string id in st.Placed) { try { TgRunPlain("pp_remove " + id); } catch { } }
            if (st.Placed.Count > 0) yield return WaitFor(() => { var live = JtPeople(); return st.Placed.All(i => !live.ContainsKey(i)); }, 30f);
            bool peopleGone = st.Placed.Count == 0 || waitOk;
            if (st.SetsWritten && st.SetsPath != null)
            {
                try
                {
                    if (st.SetsWas != null) File.WriteAllText(st.SetsPath, st.SetsWas, new UTF8Encoding(false));
                    else if (File.Exists(st.SetsPath)) File.Delete(st.SetsPath);
                }
                catch (Exception e) { Log("phase J: could not restore quest-sets.json: " + e.Message); }
                try { TgRun("quest_reload"); } catch { }
            }
            try
            {
                if (p != null)
                {
                    Inventory inv = p.GetInventory();
                    int extraCoins = inv.CountItems(JtCoins) - st.CoinsBase, extraHides = inv.CountItems(JtHide) - st.HidesBase;
                    if (extraCoins > 0) inv.RemoveItem(JtCoins, extraCoins);
                    if (extraHides > 0) inv.RemoveItem(JtHide, extraHides);
                }
            }
            catch { }
            // the quest this phase took and finished goes back (while the book that served it is still on) to "never taken", so the phase after it (S, the screenshots) finds the Tanner offering it
            qsClean = true; qsNote = "";
            if (st.SettingsSet && QuestSources.Server != null) yield return QsClear(new[] { JtQuest });
            bool questBack = qsClean; string questSays = qsNote;
            if (st.SettingsSet)
            {
                QuestConfig.TestQuests.Value = st.WasTest;
                QuestConfig.QuestBook.Value = st.WasBook;
                QuestConfig.GiverRange.Value = st.WasRange;
            }
            yield return Sec(1.0f);
            bool registryClean = true;
            string held = "";
            try
            {
                foreach (string id in st.Placed) if (JtRegistered(id) != null) { registryClean = false; held += id + " "; }
            }
            catch { }
            bool setsBack = !st.SetsWritten || (st.SetsWas != null ? File.Exists(st.SetsPath) && File.ReadAllText(st.SetsPath) == st.SetsWas : !File.Exists(st.SetsPath));
            int rings = JtRingsShown();
            bool itemsBack = p != null && RbHave(JtCoins) == st.CoinsBase && RbHave(JtHide) == st.HidesBase;
            bool settingsBack = !st.SettingsSet || (QuestConfig.TestQuests.Value == st.WasTest && QuestConfig.QuestBook.Value == st.WasBook && Mathf.Approximately(QuestConfig.GiverRange.Value, st.WasRange));
            Check(peopleGone && registryClean && questBack && setsBack && itemsBack && settingsBack && !QuestWindows.WindowOpen && (rings == 0 || rings == -1),
                "J6 everything the phase set up is undone: Peons' two people (pp_remove) and their registration, quest-sets.json, the coins and hides, the settings, the windows, and no ring left",
                $"people removed {peopleGone}; still in the server's directory: '{held.Trim()}'; quest-sets.json {(st.SetsWas != null ? "put back as it was" : "removed again")}: {setsBack}; Coins {(p != null ? RbHave(JtCoins) : -1)} (base {st.CoinsBase}), hides {(p != null ? RbHave(JtHide) : -1)} (base {st.HidesBase}); "
                + $"Test Quests {QuestConfig.TestQuests.Value} (was {st.WasTest}), Quest Book {QuestConfig.QuestBook.Value} (was {st.WasBook}), Giver Range {QuestConfig.GiverRange.Value:0.#} (was {st.WasRange:0.#}); a window open {QuestWindows.WindowOpen}; rings showing {(rings >= 0 ? rings.ToString() : "not readable")}; phase ran to its end {st.Ran}. "
                + $"the starter quest '{JtQuest}' is back to never taken: {questBack} ({questSays})");

            // J7: the log of both mods over the whole phase
            if (st.Log != null)
            {
                try { BepInEx.Logging.Logger.Listeners.Remove(st.Log); } catch { }
                List<string> lines = st.Log.Snapshot();
                List<string> bad = lines.Where(l => l.StartsWith("[Error", StringComparison.Ordinal) || l.StartsWith("[Fatal", StringComparison.Ordinal) || l.Contains("[quests]") || l.Contains("Exception")).ToList();
                Check(bad.Count == 0, "J7 neither mod wrote an error line, a \"[quests]\" warning or an exception during the joint phase",
                    $"{lines.Count} warning/error line(s) from either mod (the ones that count: {bad.Count}){(lines.Count > 0 ? ": " + string.Join(" || ", lines.Take(4).Select(Short)) : "")}");
            }
        }

        // pp_remove prints to the console; nothing is read back
        static void TgRunPlain(string line) { global::Console c = global::Console.instance; if (c != null) c.TryRunCommand(line, false, true); }
    }
}
