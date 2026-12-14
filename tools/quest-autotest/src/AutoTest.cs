// QuestAutoTest: drives the real Valheim CLIENT unattended through the quest windows, in a single-player world, and rides along
// with the server smoke on a dedicated SERVER. Inert unless QUEST_AUTOTEST_OUT is set. The frame (results, phases, the error
// watch, world entry, screenshots, quitting) is COPIED from AwayFromHome's tools/afh-autotest/src/AutoTest.cs (DvergrAllies',
// Runic's, BCAutoTest's before it). Facts: libs-Tools/VALHEIM-CLIENT-TEST-DRIVER-FACTS.md.
//
// Client phases: A boot, W into a world, Q the quest loop against the server's test book (a single-player game is its own
// server), U the Menus schema's rules on both windows, P the QuestingQuestAPI door, L 9L (every word in ten languages), R the REAL
// book (quest files, bound givers, real items through the real pack, drawn words in German and Japanese), G the givers (milestone 4: a bound sign,
// its crosshair line, a real use key, the server's range rule), T the treasure maps (milestone 5: the map, the pin, a pickaxe dig, the chest, the
// guardians, the loot as grants), J the joint test with Peons & Peasants (run-joint.ps1 only), S the store page's nine screenshots (PhaseS.cs;
// run-autotest.ps1 -Shots only), then the error lines.
// Server role (PhaseServer.cs): the server's half, on a real dedicated server.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using QuestMod;
using QuestMod.Configuration;
using QuestMod.Quests;
using QuestMod.Quests.Server;
using QuestMod.UI;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;

namespace QuestAutoTest
{
    [BepInPlugin("wubarrk.questautotest", "Quest AutoTest", "0.1.0")]
    [BepInDependency(ModInfo.Guid)]
    public partial class AutoTest : BaseUnityPlugin
    {
        internal static string Out, Img;
        internal static ManualLogSource L;
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;

        static readonly List<string> results = new List<string>();
        static int pass, fail, warn, skip;
        static string phase = "-";
        static bool finished;
        static float timeoutSeconds = 1200f;
        static DateTime startedUtc;
        static Coroutine mainRoutine;

        const string WorldName = "QuestAutoTest";
        const string WorldSeed = "QuestTest1";
        const string CharacterFile = "questautotest";
        static string saveDir, saveRefusal;

        void Awake()
        {
            Out = Environment.GetEnvironmentVariable("QUEST_AUTOTEST_OUT");
            L = Logger;
            if (string.IsNullOrEmpty(Out)) { Logger.LogInfo("QuestAutoTest is inert: QUEST_AUTOTEST_OUT is not set."); return; }
            startedUtc = DateTime.UtcNow;
            Img = Path.Combine(Out, "img");
            Directory.CreateDirectory(Out);
            Directory.CreateDirectory(Img);
            if (float.TryParse(Environment.GetEnvironmentVariable("QUEST_AUTOTEST_TIMEOUT") ?? "", NumberStyles.Float, IC, out float t) && t > 60f) timeoutSeconds = t;

            // The two-player server role (PhaseM.cs, tools\run-mp.ps1): a real dedicated server a real client joins. NOT the smoke's role below.
            if ((Environment.GetEnvironmentVariable("QUEST_AUTOTEST_MODE") ?? "") == "mpserver")
            {
                ErrorWatch.Install();
                mainRoutine = StartCoroutine(MpServerMain());
                StartCoroutine(Watchdog());
                return;
            }

            // The server role: the driver rides along with the server smoke and checks the server's half (PhaseServer.cs).
            if ((Environment.GetEnvironmentVariable("QUEST_AUTOTEST_MODE") ?? "") == "server")
            {
                ErrorWatch.Install();
                mainRoutine = StartCoroutine(ServerMain());
                StartCoroutine(Watchdog());
                return;
            }

            // Every character and world this run makes goes to the run's own save folder, never the owner's real saves.
            saveDir = Environment.GetEnvironmentVariable("QUEST_AUTOTEST_SAVEDIR");
            if (!string.IsNullOrEmpty(saveDir)) { Directory.CreateDirectory(saveDir); Utils.SetSaveDataPath(saveDir); }
            else if (Application.platform == RuntimePlatform.WindowsPlayer) saveRefusal = "QUEST_AUTOTEST_SAVEDIR is not set: on Windows the run would write the owner's real Valheim saves";

            ErrorWatch.Install();
            var backstop = new System.Threading.Thread(() =>
            {
                System.Threading.Thread.Sleep(TimeSpan.FromSeconds(timeoutSeconds + 120f));
                try { File.AppendAllText(Path.Combine(Out, "driver.log"), "backstop: the game did not quit in time; killing it\n"); } catch { }
                System.Diagnostics.Process.GetCurrentProcess().Kill();
            }) { IsBackground = true, Name = "QuestAutoTest backstop" };
            backstop.Start();
            mainRoutine = StartCoroutine(Main());
            StartCoroutine(Watchdog());
        }

        // ------------------------------------------------------------------------------------------ logging and results
        static string T => Time.realtimeSinceStartup.ToString("0.0", IC).PadLeft(7);
        internal static void Log(string s) { L.LogInfo(s); try { File.AppendAllText(Path.Combine(Out, "driver.log"), $"[{T}] {s}\n"); } catch { } }

        internal static void Result(string verdict, string name, string detail)
        {
            switch (verdict) { case "PASS": pass++; break; case "FAIL": fail++; break; case "WARN": warn++; break; case "SKIP": skip++; break; }
            detail = (detail ?? "").Replace("\r", " ").Replace("\n", " | ").Replace("\t", " ");
            string line = $"{verdict}\t{phase}\t{name}\t{detail}";
            results.Add(line);
            Log("RESULT " + line);
            try
            {
                File.WriteAllText(Path.Combine(Out, "results.tsv"), "verdict\tphase\tcheck\tdetail\n" + string.Join("\n", results) + "\n");
                File.WriteAllText(Path.Combine(Out, "results.txt"), Summary() + "\n\n" + string.Join("\n", results.Select(Pretty)) + "\n");
            }
            catch { }
        }
        static string Pretty(string tsv) { var c = tsv.Split('\t'); return c.Length < 4 ? tsv : $"{c[0],-4}  {c[1]}  {c[2]}: {c[3]}"; }
        static string Summary() => $"QuestAutoTest: {pass} pass, {fail} fail, {warn} warn, {skip} skip (phase {phase}, {(DateTime.UtcNow - startedUtc).TotalSeconds:0} s)";
        internal static void Check(bool ok, string name, string detail) => Result(ok ? "PASS" : "FAIL", name, detail);

        // ------------------------------------------------------------------------------------------ coroutine helpers
        static bool waitOk;
        static IEnumerator WaitFor(Func<bool> cond, float timeout)
        {
            float start = Time.realtimeSinceStartup;
            while (true)
            {
                bool ok = false;
                try { ok = cond(); } catch { }
                if (ok) { waitOk = true; yield break; }
                if (Time.realtimeSinceStartup - start > timeout) { waitOk = false; yield break; }
                yield return null;
            }
        }
        static IEnumerator Sec(float s) { yield return new WaitForSecondsRealtime(s); }

        static IEnumerator Flat(IEnumerator inner, string what)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(inner);
            while (stack.Count > 0)
            {
                if (finished) yield break;
                object current = null;
                bool more;
                try { more = stack.Peek().MoveNext(); if (more) current = stack.Peek().Current; }
                catch (Exception e) { Result("FAIL", what + " threw", e.ToString()); yield break; }
                if (!more) { stack.Pop(); continue; }
                if (current is IEnumerator nested) { stack.Push(nested); continue; }
                yield return current;
            }
        }

        IEnumerator RunPhase(string name, string title, Func<IEnumerator> body)
        {
            phase = name;
            Log($"==== phase {name}: {title}");
            int mark = ErrorWatch.Mark();
            float t0 = Time.realtimeSinceStartup;
            IEnumerator e = null;
            try { e = body(); } catch (Exception ex) { Result("FAIL", "phase setup", ex.ToString()); }
            if (e != null) yield return StartCoroutine(Flat(e, "phase " + name));
            ReportErrors(mark, "log during phase " + name);
            Log($"==== phase {name} done in {Time.realtimeSinceStartup - t0:0.0} s");
        }

        static void ReportErrors(int mark, string label)
        {
            List<string> lines = ErrorWatch.Since(mark);
            List<string> mine = lines.Where(ErrorWatch.MentionsMod).ToList();
            if (mine.Count > 0) Result("FAIL", label, $"{mine.Count} error/exception line(s) naming the mod: " + string.Join(" || ", mine.Take(4).Select(Short)));
            else if (lines.Count > 0) Result("INFO", label, $"no errors naming the mod; {lines.Count} other error line(s): " + string.Join(" || ", lines.Take(3).Select(Short)));
            else Result("PASS", label, "no error or exception lines");
        }
        static string Short(string s) => s.Length > 400 ? s.Substring(0, 400) + "..." : s;

        // ------------------------------------------------------------------------------------------ main
        static bool inWorld;

        IEnumerator Main()
        {
            Log($"QuestAutoTest: results in {Out}; overall timeout {timeoutSeconds:0} s");
            yield return WaitFor(() => FejdStartup.instance != null, 300f);
            if (!waitOk) { Result("FAIL", "main menu", "FejdStartup never appeared within 300 s"); yield return Quit(); yield break; }
            StartCoroutine(Mute());
            yield return new WaitForSecondsRealtime(4f);

            string savePath = Utils.GetSaveDataPath(FileHelpers.FileSource.Local);
            if (saveRefusal == null && !string.IsNullOrEmpty(saveDir) && !Path.GetFullPath(savePath).StartsWith(Path.GetFullPath(saveDir), StringComparison.OrdinalIgnoreCase))
                saveRefusal = $"the save path is {savePath}, not the run's {saveDir}";
            if (saveRefusal != null) { phase = "safety"; Result("FAIL", "saves redirected to the run folder", saveRefusal + ": nothing run"); yield return Quit("safety refusal"); yield break; }
            Log($"saves go to {savePath}");

            // ONE TABLE of the phases, in order. "All" is this table and nothing else, it is printed at the start and written to
            // phases.txt, and the runner fails the run by name when a phase in it wrote no result line.
            var table = new List<Tuple<string, string, Func<IEnumerator>, bool>>
            {
                Tuple.Create<string, string, Func<IEnumerator>, bool>("A", "boot", PhaseA, false),
                Tuple.Create<string, string, Func<IEnumerator>, bool>("W", "into a single-player world", EnterWorld, false),
                Tuple.Create<string, string, Func<IEnumerator>, bool>("Q", "the quest loop against the server's test book: both windows open, the server decides, the pinned quests show", PhaseQ, true),
                Tuple.Create<string, string, Func<IEnumerator>, bool>("U", "menus schema v2.1: both windows open centred, stay on screen, are modal, remember their spot, close right, one at a time", PhaseU, true),
                Tuple.Create<string, string, Func<IEnumerator>, bool>("P", "QuestingQuestAPI: the journal and the pinned quests through the public door, with a stand-in host", PhaseP, true),
                Tuple.Create<string, string, Func<IEnumerator>, bool>("L", "9L: every word in ten languages", PhaseL, true),
                Tuple.Create<string, string, Func<IEnumerator>, bool>("R", "the real book: quest files, bound givers, real items through the real pack, the words drawn in German and Japanese", PhaseR, true),
                Tuple.Create<string, string, Func<IEnumerator>, bool>("G", "the givers (milestone 4): a bound sign's crosshair line, a real use key opens its dialog, the server's range rule at 9 m and 7 m", PhaseG, true),
                Tuple.Create<string, string, Func<IEnumerator>, bool>("B", "the notice board (milestone 8a): placed by an admin's command, a giver with its mark, hover and a real use key, a quest taken and handed in at it, the admin-only build menu, a real build, a forged one removed, quest_board_remove", PhaseB, true),
                Tuple.Create<string, string, Func<IEnumerator>, bool>("T", "the treasure maps (milestone 5): a map in the pack, pinned on the map, a real pickaxe dig raises the chest, guardians, loot as grants, once", PhaseT, true),
                // J is the joint test with Peons & Peasants (Order of Ops step 7). J RUNS BEFORE S (2026-12-14: S ran first and left the Tanner's hides quest active, so J3/J4 saw "ready" where they wanted "offer"; S now cleans the quests it uses and J cleans its own): it runs ONLY when tools\run-joint.ps1 (run-autotest.ps1 -JointPeons) set QUEST_JOINT_PEONS; otherwise one "not selected" line.
                Tuple.Create<string, string, Func<IEnumerator>, bool>("J", "the joint test with Peons & Peasants: its townsperson as a giver, the mark, a real use key, the hand-in (run-joint.ps1 only)", PhaseJ, true),
                // S takes the store page's screenshots (screenshots\shots.json) on the release build; it runs ONLY when run-autotest.ps1 -Shots set QUEST_AUTOTEST_SHOTS=1, and is one "not selected" line otherwise.
                Tuple.Create<string, string, Func<IEnumerator>, bool>("S", "the store page's nine screenshots, taken on the release build with the real windows and world (run-autotest.ps1 -Shots only)", PhaseS, true),
                // M is the two-player phase: it joins a dedicated server itself (so it needs no single-player world) and runs ONLY when tools\run-mp.ps1 set
                // QUEST_MP_TARGET; in the single-player autotest it is one "not selected" line, so the runner's every-phase-reported check (R96) holds.
                Tuple.Create<string, string, Func<IEnumerator>, bool>("M", "the two-player test: a real client against a real dedicated server (run-mp.ps1 only)", PhaseM, false),
            };
            HostPanelWatch.Install();   // notes where a claiming host (VikingOS) draws the pinned quests, for the checks that look at the panel
            bool twoPlayer = !string.IsNullOrEmpty(MpTarget);
            Log("phase table: " + string.Join(" ", table.Select(t => t.Item1)));
            try { File.WriteAllLines(Path.Combine(Out, "phases.txt"), table.Select(t => t.Item1)); } catch { }

            foreach (var t in table)
            {
                if (t.Item1 == "M" && !twoPlayer)
                {
                    phase = "M";
                    Result("SKIP", "phase M", "not selected (the two-player phase: tools\\run-mp.ps1 only; QUEST_MP_TARGET is not set)");
                    continue;
                }
                if (t.Item1 == "J" && string.IsNullOrEmpty(JointPeonsZip))
                {
                    phase = "J";
                    Result("SKIP", "phase J", "not selected (the joint test with Peons & Peasants: tools\\run-joint.ps1 only; QUEST_JOINT_PEONS is not set)");
                    continue;
                }
                if (twoPlayer && t.Item1 != "A" && t.Item1 != "M")
                {
                    phase = t.Item1;
                    Result("SKIP", "phase " + t.Item1, "not selected (the two-player run joins a server in phase M and runs nothing in a single-player world)");
                    continue;
                }
                if (t.Item1 == "S" && !SsOn)
                {
                    phase = "S";
                    Result("SKIP", "phase S", "not selected (the screenshots phase: run-autotest.ps1 -Shots only; QUEST_AUTOTEST_SHOTS is not set)");
                    continue;
                }
                if (t.Item4 && !(inWorld && Player.m_localPlayer != null))
                {
                    phase = t.Item1;
                    Result("SKIP", "phase " + t.Item1, "not in a world (phase W failed)");
                    continue;
                }
                if (t.Item4 && !Selected(t.Item1)) continue;
                yield return RunPhase(t.Item1, t.Item2, t.Item3);
                // a few frames between phases, so nothing of one phase (an input claim released a frame later) is read by the next
                yield return Sec(0.5f);
            }
            phase = "end";
            ReportErrors(0, "log over the whole run");
            yield return Quit();
        }

        // QUEST_AUTOTEST_ONLY holds phase letters ("QU"); empty runs them all. A and W always run.
        static bool Selected(string letter)
        {
            string only = Environment.GetEnvironmentVariable("QUEST_AUTOTEST_ONLY") ?? "";
            if (only.Length == 0 || only.IndexOf(letter, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            phase = letter;
            Result("SKIP", "phase " + letter, "not selected (QUEST_AUTOTEST_ONLY=" + only + ")");
            return false;
        }

        static void WriteDone(string why)
        {
            try { File.WriteAllText(Path.Combine(Out, "done.txt"), Summary() + (why != null ? " - " + why : "") + "\n"); } catch { }
            Log("DONE " + Summary() + (why != null ? " - " + why : ""));
        }

        IEnumerator Quit(string why = null)
        {
            if (finished) yield break;
            finished = true;
            WriteDone(why);
            if (Game.instance != null && Player.m_localPlayer != null)
            {
                Log("logging out");
                try { Game.instance.Logout(true, true); } catch (Exception e) { Log("logout threw: " + e.Message); }
                float t0 = Time.realtimeSinceStartup;
                while (ZNet.instance != null && Time.realtimeSinceStartup - t0 < 60f) yield return new WaitForSecondsRealtime(0.5f);
                yield return new WaitForSecondsRealtime(2f);
            }
            Log("Application.Quit");
            Application.Quit();
            yield return new WaitForSecondsRealtime(30f);
            System.Diagnostics.Process.GetCurrentProcess().Kill();
        }

        IEnumerator Watchdog()
        {
            while (!finished)
            {
                if ((DateTime.UtcNow - startedUtc).TotalSeconds > timeoutSeconds)
                {
                    Result("FAIL", "overall timeout", $"still running after {timeoutSeconds:0} s (in phase {phase}); quitting");
                    if (mainRoutine != null) StopCoroutine(mainRoutine);
                    yield return Quit("overall timeout");
                    yield break;
                }
                yield return new WaitForSecondsRealtime(1f);
            }
        }

        IEnumerator Mute() { while (true) { AudioListener.volume = 0f; yield return new WaitForSecondsRealtime(0.5f); } }

        // ------------------------------------------------------------------------------------------ world entry
        static PlayerProfile EnsureCharacter()
        {
            var profile = new PlayerProfile(CharacterFile, FileHelpers.FileSource.Local);
            if (!profile.Load()) { profile = new PlayerProfile(CharacterFile, FileHelpers.FileSource.Local); profile.SetName("Questtester"); }
            profile.m_firstSpawn = false;
            profile.Save();
            return profile;
        }

        IEnumerator EnterWorld() => EnterWorldAs("spawn");

        /// <summary>Enters the run's world with the run's character (phase W), or again after the world was left to the main menu (phase J's saved-people part: label "J8 spawn").</summary>
        IEnumerator EnterWorldAs(string label)
        {
            inWorld = false;
            var profile = EnsureCharacter();
            Game.SetProfile(profile.GetFilename(), profile.m_fileSource);
            SaveSystem.ClearWorldListCache(true);
            global::World world;
            if (SaveSystem.TryGetSaveByName(WorldName, SaveDataType.World, out var save) && !save.IsDeleted)
                world = global::World.LoadWorld(save);
            else
            {
                world = new global::World(WorldName, WorldSeed) { m_fileSource = FileHelpers.FileSource.Local };
                SaveSystem.SetSaveNumber(0u);
                world.SaveWorldFWLData(DateTime.Now);
                Log($"world {WorldName} created (seed {WorldSeed})");
            }
            FejdStartup.instance.m_world = world;
            ZNet.m_onlineBackend = OnlineBackendType.Steamworks;
            ZNet.SetServer(true, false, false, world.m_name, "", world);
            ZNet.ResetServerHost();
            FejdStartup.instance.LoadMainScene();
            float t0 = Time.realtimeSinceStartup;
            yield return WaitFor(() => Player.m_localPlayer != null && ZoneSystem.instance != null && ZoneSystem.instance.IsActiveAreaLoaded() && !Player.m_localPlayer.IsTeleporting(), 900f);
            if (!waitOk) { Result("FAIL", label, "no player in a loaded world within 900 s"); yield break; }
            Result("PASS", label, $"player in the world after {Time.realtimeSinceStartup - t0:0} s");
            yield return Sec(8f);
            Player p = Player.m_localPlayer;
            p.SetGodMode(true);
            p.SetGhostMode(true);
            inWorld = true;
        }

        static float Ground(Vector3 p) => ZoneSystem.instance.GetGroundHeight(p);
        static Vector3 OnGround(Vector3 p) => new Vector3(p.x, Ground(p), p.z);

        static void Face(Vector3 dir)
        {
            Player p = Player.m_localPlayer;
            if (p == null || dir.sqrMagnitude < 1e-6f) return;
            var flat = new Vector3(dir.x, 0f, dir.z).normalized;
            p.m_lookYaw = Quaternion.LookRotation(flat);
            p.m_lookPitch = 0f;
            p.SetLookDir(flat);
            p.transform.rotation = Quaternion.LookRotation(flat);
        }

        // ------------------------------------------------------------------------------------------ screenshots
        static MethodInfo captureMethod;
        static IEnumerator Shot(string name, bool keepHud = true)
        {
            bool hid = false;
            if (!keepHud && Hud.instance != null && !Hud.instance.m_userHidden) { Hud.instance.m_userHidden = true; hid = true; }
            yield return new WaitForSecondsRealtime(0.4f);
            string path = Path.Combine(Img, name + ".png");
            try
            {
                if (captureMethod == null)
                {
                    Type sc = Type.GetType("UnityEngine.ScreenCapture, UnityEngine.ScreenCaptureModule");
                    captureMethod = sc?.GetMethod("CaptureScreenshot", new[] { typeof(string) });
                }
                if (captureMethod == null) Log("screenshot: ScreenCapture not found");
                else captureMethod.Invoke(null, new object[] { path });
            }
            catch (Exception e) { Log("screenshot failed: " + e.Message); }
            yield return new WaitForSecondsRealtime(0.8f);
            if (hid && Hud.instance != null) Hud.instance.m_userHidden = false;
            Log("screenshot " + path + (File.Exists(path) ? "" : " (not written yet)"));
        }
    }

    /// <summary>Every error, fatal and exception line any BepInEx log source writes while the driver runs.</summary>
    internal sealed class ErrorWatch : ILogListener
    {
        static readonly List<string> lines = new List<string>();
        static bool installed;
        internal static void Install() { if (installed) return; installed = true; BepInEx.Logging.Logger.Listeners.Add(new ErrorWatch()); }
        internal static int Mark() { lock (lines) return lines.Count; }
        internal static List<string> Since(int mark) { lock (lines) return lines.Skip(mark).ToList(); }
        internal static bool MentionsMod(string line) => (line.IndexOf(ModInfo.Name, StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("QuestMod", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("quests:", StringComparison.Ordinal) >= 0) && line.IndexOf("Quest AutoTest", StringComparison.Ordinal) < 0;

        public void LogEvent(object sender, LogEventArgs e)
        {
            try
            {
                string text = e.Data?.ToString() ?? "";
                bool bad = (e.Level & (LogLevel.Error | LogLevel.Fatal)) != 0 || text.IndexOf("Exception", StringComparison.Ordinal) >= 0;
                if (!bad) return;
                string src = e.Source?.SourceName ?? "?";
                if (src == "Quest AutoTest" && (e.Level & (LogLevel.Error | LogLevel.Fatal)) == 0) return;
                string line = $"[{e.Level}:{src}] {text}";
                lock (lines) lines.Add(line);
                if (AutoTest.Out != null) File.AppendAllText(Path.Combine(AutoTest.Out, "errors.log"), line + "\n");
            }
            catch { }
        }
        public void Dispose() { }
    }
}
