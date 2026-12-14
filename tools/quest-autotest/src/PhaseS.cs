// Phase S: THE SHOTS. Takes the store page's nine planned screenshots (screenshots\shots.json) on the release build, with the real windows and the real
// world, and writes them, with a record for each, into the RUN's folder (<run>\shots\). It is selected only by QUEST_AUTOTEST_SHOTS=1 (run-autotest.ps1 -Shots);
// in every other run it is one "not selected" line, so the runner's every-phase-reported check (R96) holds. Copied in shape from AwayFromHome's PhaseS.cs
// (the clear-site search, midday and clear weather, the pointer hidden); the frame checks follow PeonsPeasants' Pixels.cs (what is really on the screen).
//
// It does NOT write into the repository's screenshots\ folder: the owner picks on a review page first (libs-Tools\DYNAMIC-REVIEW-STANDARD-v1.md, tools\shots-to-review.py),
// and the integrator copies the picked files and their records. It does not write the frame attestation either: that is a person's word, given after looking at the frame
// (README-SCHEMA-v4.md section 6, the readme-forge skill). Each record carries what the machine saw as `frame_checks` instead.
//
// WHAT IT STAGES (TEST-ONLY SETUP is named where it is done; everything is put back by SUndo)
//   the settings (Test Quests off, Quest Book Files: the real book, as R, G and T set them); midday and clear weather (EnvMan debug time 0.5, forced "Clear": libs-Tools
//   AUTOTESTER-STANDARD-v2.md point 11, EnvMan.cs:358-360, :509); one clear open-meadow site found by a search (AwayFromHome's); three sign pieces bound as the herald, the
//   tanner and the huntmaster (the console's quest_bindzdo, as R2 does); the quests played through the doors a player has (the dialog's Accept and Complete are the requests
//   server.Accept and server.TurnIn, as R3 does); deer hides added to the pack (R4); three boars killed by a hit with the player as the attacker (Character.Damage,
//   Character.cs:2253: the server counts them, KillGame.cs); the two quests pinned (what a tick in the journal does: QuestWindows.TogglePin); a treasure map given by the
//   admin command, read, the player teleported to it, a pickaxe in hand, real swings (T4's loop); the camera set nearer (GameCamera.m_distance) and turned.
//
// THE NINE SHOTS (the number is the planned file's):
//   01 hero: the two pinned quests on the see-through panel, the hunter in the meadow     02 the tanner's window with five of five hides and Complete
//   03 the tanner's offer in German                                                       04 the chest just dug up, half buried in the ground, the digger beside it
//   05 the notice board under the crosshair with the use key and "Has work for you"       06 the huntmaster's offer of the boars, in English
//   07 the journal, Active tab, the boars picked and pinned                               08 the journal in Japanese, the boars picked
//   09 the large map open on the treasure map's pin, the ground round it explored
//
// EVERY FRAME IS CHECKED (a result line per shot, PASS only when all of them hold): not black or flat; the capture is 1920x1080 or more; no console, chat or pause menu; the
// player's name and any path are in no drawn text; the subject's own words are drawn (the paint capture, as Phase R: a Harmony prefix on GUI.DoLabel and GUI.DoButton) and
// the state the words stand for is what the server holds (the dialog and journal JSON); the shot's must_not_show is absent (no other window, no pinned panel over a window,
// no creature in view, no guardian); the file is inside README v4 section 5 (480-960 wide, 270-600 high, aspect 1.0-2.4, the hero 16:9 and 800+ wide, at most 350 KiB) and
// carries no metadata (the PNG text chunks and the JPEG APPn/COM segments are looked for in the bytes). What a machine cannot say is said in the record: whether it LOOKS right,
// the frame attestation, and for the Japanese journal whether a glyph is a box (NOT ASSESSED by machine; the owner's eyes).
//
// TRIES (one screen run is left, so a failed frame cannot be retaken in another run): every shot gets up to 3 tries in the same session. Before a retry the shot's own restaging puts back
// what it needs (see SsTake and the Re01..Re09 / Dig04 local functions): the windows reopened, the language set again, the aim on the sign, the pins, the map and pin, a fresh chest dug up with a
// new map. Only the KEPT frame (the one that passes all its checks, else the one that fails the fewest) is written to the planned file name; shots-taken.json carries `tries`, `kept_try` and, per
// try, the checks that failed (`try_log`). Retries stop when phase S's own 1500 s budget or the runner's overall timeout would be passed (said in the record and in the result line).
//
// ORDER AND LEFTOVERS (2026-12-14): in a session that runs several phases J runs BEFORE S (AutoTest.cs's one phase table). S starts by putting the three quests it uses back to "never taken"
// (QsClear: an active one is abandoned through the server's Abandon request, a done record is dropped from the in-process server's record, TEST-ONLY SETUP) and S99 does the same at the end, so
// no phase leaks quest state to the next. `-ShotsOnly 01,02,04` (QUEST_AUTOTEST_SHOTSONLY) stages and takes only those shots (SsWanted). With a real host of the pinned quests loaded (VikingOS)
// SH01 reads the panel the host drew (PanelRect, HostPanelWatch in PhaseP.cs) and the record says who drew it (`pinned_drawn_by`).
//
// The page-size file is a crop of the 1920x1080 capture round the subject (a window's own rectangle, or the panel and the player), scaled down by an area average, never up;
// the full 1920x1080 frame is kept beside it in shots\orig\ as the evidence the record's `resolution` is about.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using QuestMod;
using QuestMod.Configuration;
using QuestMod.Quests;
using QuestMod.Quests.Client;
using QuestMod.Quests.Server;
using QuestMod.Quests.Treasure;
using QuestMod.UI;
using UnityEngine;
using QE = QuestMod.Quests.Engine;

namespace QuestAutoTest
{
    public partial class AutoTest
    {
        // ================================================================================================================ the planned shots
        sealed class SsSpec
        {
            internal int No;
            internal string Stem, Ext, Kind, Covers, Claim, Shows;
            internal string File => Stem + Ext;
            internal bool Jpeg => Ext == ".jpg";
            internal string Id => "SH" + No.ToString("00", IC);
        }

        static SsSpec Sp(int no, string stem, string ext, string kind, string covers, string claim, string shows) =>
            new SsSpec { No = no, Stem = stem, Ext = ext, Kind = kind, Covers = covers, Claim = claim, Shows = shows };

        // The file names, kinds and claims are screenshots\shots.json's (run-autotest.ps1 passes its path; S0b compares them).
        static readonly SsSpec[] SsSpecs =
        {
            Sp(1, "01-pinned-quests-in-the-world", ".jpg", "hero", "hero", "pinned to your screen",
                "a hunter in a meadow by day, two quests pinned in a see-through panel at the right edge: one a hunt with its count part done, one a delivery"),
            Sp(2, "02-hand-in-ready", ".png", "new-in", "hand-in", "Hand in what was asked, and be paid",
                "the giver's window on a delivery quest with five of five hides counted, the reward of 40 coins shown and the Complete button ready"),
            Sp(3, "03-dialog-in-german", ".png", "new-in", "languages", "Ten languages",
                "the giver's window with its buttons, headings and the engine's own words in German, an offer with Accept and Decline in German"),
            Sp(4, "04-chest-dug-up", ".jpg", "new-in", "treasure-maps", "Dig up a buried chest",
                "a treasure chest dug up out of the meadow ground in daylight, half buried in it as the game's own buried chest is, the digger beside it with a pickaxe in hand, nothing else in frame"),
            Sp(5, "05-marked-object-hover", ".jpg", "new-in", "marked-givers", "A notice board you open with the use key",
                "the notice board under the crosshair on clear ground, with its name, the use key, the word Quests and a line saying it has work for you, close enough to use"),
            Sp(6, "06-giver-window-offer", ".png", "window", "giver-dialog", "The giver's window shows what the quest says",
                "the giver's window offering the hunt quest: its story, its step with a count, its rewards, and the Accept and Decline buttons"),
            Sp(7, "07-the-journal", ".png", "window", "journal", "Everything you have taken, and what is left of it",
                "the journal open on a quest in progress: its giver, where to hand it in, its steps with a bar part filled, and its reward"),
            Sp(8, "08-journal-in-japanese", ".png", "feature", "journal-japanese", "The journal in Japanese",
                "the journal window with its tabs, buttons and labels in Japanese script, a quest picked"),
            Sp(9, "09-treasure-map-pin", ".png", "feature", "treasure-map-pin", "its spot is pinned on your map",
                "the large map open on a pin the read treasure map put down, the pin named after the map, the player's explored ground round it"),
        };

        static bool SsOn => (Environment.GetEnvironmentVariable("QUEST_AUTOTEST_SHOTS") ?? "") == "1";

        // ---- -ShotsOnly 01,02,04 (QUEST_AUTOTEST_SHOTSONLY): only those shots are staged and taken. Empty: all nine.
        static HashSet<int> ssOnly;
        static string ssOnlyBad = "";
        static HashSet<int> SsOnlySet()
        {
            if (ssOnly != null) return ssOnly;
            ssOnly = new HashSet<int>();
            string raw = Environment.GetEnvironmentVariable("QUEST_AUTOTEST_SHOTSONLY") ?? "";
            foreach (string tok in raw.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (int.TryParse(tok, NumberStyles.Integer, IC, out int n) && n >= 1 && n <= SsSpecs.Length) ssOnly.Add(n);
                else ssOnlyBad += (ssOnlyBad.Length > 0 ? ", " : "") + "'" + tok + "'";
            }
            return ssOnly;
        }
        static bool SsWanted(int no) => SsOnlySet().Count == 0 || SsOnlySet().Contains(no);
        static int SsWantedCount => SsOnlySet().Count == 0 ? SsSpecs.Length : SsOnlySet().Count;

        // ---- who wrote a warning or an error about the host of the pinned quests (VikingOS) while phase S ran
        sealed class SsHostLog : BepInEx.Logging.ILogListener
        {
            internal readonly List<string> Lines = new List<string>();
            public void LogEvent(object sender, BepInEx.Logging.LogEventArgs e)
            {
                try
                {
                    if ((e.Level & (BepInEx.Logging.LogLevel.Warning | BepInEx.Logging.LogLevel.Error | BepInEx.Logging.LogLevel.Fatal)) == 0) return;
                    string src = e.Source?.SourceName ?? "?", text = e.Data?.ToString() ?? "";
                    if (Regex.IsMatch(src, "viking\\s*os", RegexOptions.IgnoreCase) || Regex.IsMatch(text, "viking\\s*os", RegexOptions.IgnoreCase))
                        lock (Lines) Lines.Add($"[{e.Level}:{src}] {text}");
                }
                catch { }
            }
            public void Dispose() { }
        }
        static SsHostLog ssHostLog;

        static bool VikingOsLoaded()
        {
            try { return BepInEx.Bootstrap.Chainloader.PluginInfos.Any(kv => kv.Key.IndexOf("vikingos", StringComparison.OrdinalIgnoreCase) >= 0 || (kv.Value.Metadata?.Name ?? "").IndexOf("vikingos", StringComparison.OrdinalIgnoreCase) >= 0); }
            catch { return false; }
        }

        // ---- VikingOS's HUD clock, hidden in every store picture (owner, 2026-12-14, "Hide it in shots": shot 04 had shown "Local 7:20 AM / Server 07:20 EST", a time zone).
        // READ in VikingOS (BarrkUI\Configuration\ConfigManager.cs:493, never edited): the clock is a LOCAL BepInEx setting, section "6 - HUD Widgets", key "Clock", on the plugin
        // whose GUID is wubarrk.VikingOS (Plugin.cs:24); UI\HudWidgets.cs:92 reads it every frame and draws three rows (Local, Server with " EST", Game) when it is true. So it is
        // turned off here through the plugin's own ConfigFile at run time, and put back by S99. Nothing in VikingOS is changed and no file is written by the rig.
        const string VikingOsGuid = "wubarrk.VikingOS", ClockSection = "6 - HUD Widgets", ClockKey = "Clock";

        static BepInEx.Configuration.ConfigEntry<bool> SsClockEntry()
        {
            try
            {
                if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(VikingOsGuid, out BepInEx.PluginInfo info) || info.Instance == null) return null;
                return info.Instance.Config.TryGetEntry(ClockSection, ClockKey, out BepInEx.Configuration.ConfigEntry<bool> entry) ? entry : null;
            }
            catch { return null; }
        }

        /// <summary>Turns the clock off (once; remembers what it was). Returns what was done, for the record.</summary>
        static string SsClockOff(SsState st)
        {
            if (!VikingOsLoaded()) return "VikingOS is not loaded: there is no clock to hide";
            BepInEx.Configuration.ConfigEntry<bool> e = SsClockEntry();
            if (e == null) return "VikingOS is loaded but its setting '" + ClockSection + " / " + ClockKey + "' was not found on " + VikingOsGuid + ": the clock may show";
            if (!st.ClockSet) { st.ClockWas = e.Value; st.ClockSet = true; }
            e.Value = false;
            return $"VikingOS's '{ClockSection} / {ClockKey}' setting set to false at run time (it was {st.ClockWas})";
        }

        static void SsClockBack(SsState st)
        {
            if (!st.ClockSet) return;
            BepInEx.Configuration.ConfigEntry<bool> e = SsClockEntry();
            if (e != null) e.Value = st.ClockWas;
            st.ClockSet = false;
        }

        // A drawn label that is a time of day or a time zone: "7:20 AM", "07:20 EST", "Day 3 . 14:05", "5 pm". The words Local, Server and Game are the clock's row names.
        static readonly Regex SsTimeText = new Regex(@"\b\d{1,2}:\d{2}\b|\d\s?(AM|PM)\b|\bEST\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static List<string> SsClockLabels(SsFrame f) => f.Drawn.Where(x => x != null && SsTimeText.IsMatch(x)).Take(5).ToList();

        // ---- the three quests phase S uses, put back to "never taken" (S0 at the start, S99 at the end)
        static readonly string[] SsQuests = { RbTalkQuest, RbHidesQuest, RbBoarsQuest };
        static bool qsClean;
        static string qsNote = "";

        /// <summary>Puts the named quests back to "never taken". An active one is abandoned through the door a player has (the server's Abandon request) and waited for; a done record (and a chain offer)
        /// is dropped from the in-process server's own record. TEST-ONLY SETUP: no command does the second; a single-player game is its own server.</summary>
        IEnumerator QsClear(string[] ids)
        {
            ServerQuestSource server = QuestSources.Server;
            var notes = new List<string>();
            qsClean = true;
            foreach (string id in ids)
            {
                QE.CharacterRecord rec = RbRec();
                if (rec == null) { notes.Add(id + ": the character has no record yet"); continue; }
                if (rec.Active.ContainsKey(id))
                {
                    server.Abandon(id);
                    yield return WaitFor(() => RbRec()?.Active.ContainsKey(id) == false, 8f);
                    notes.Add(id + (waitOk ? " was active: abandoned" : " was active: NOT gone 8 s after the abandon request"));
                }
                rec = RbRec();
                if (rec != null && rec.Done.Remove(id)) notes.Add(id + " was done: its done record dropped");
                rec?.ChainOffers.RemoveAll(o => o.QuestId == id);
            }
            yield return Sec(0.3f);
            QE.CharacterRecord after = RbRec();
            foreach (string id in ids) if (after != null && (after.Active.ContainsKey(id) || after.Done.ContainsKey(id))) { qsClean = false; notes.Add(id + " is still active or done"); }
            qsNote = notes.Count == 0 ? "none of them was active or done" : string.Join("; ", notes);
        }

        // ================================================================================================================ what a frame is, what a check is
        sealed class SsCheck { internal string Name, Seen; internal bool Ok, Soft; }

        static SsCheck Ck(string name, bool ok, string seen) => new SsCheck { Name = name, Ok = ok, Seen = seen };
        /// <summary>A line the record keeps but that cannot fail the shot (something the machine can only half see).</summary>
        static SsCheck Fyi(string name, bool ok, string seen) => new SsCheck { Name = name, Ok = ok, Seen = seen, Soft = true };

        sealed class SsFrame
        {
            internal int W, H;
            internal Color32[] Px;
            internal List<string> Drawn;
            internal bool PaintAlive;
            internal Rect Box;
            internal float Mean, Std, Dark;
        }

        static bool SsHas(SsFrame f, string text) => !string.IsNullOrEmpty(text) && (f.Drawn.Contains(text) || f.Drawn.Any(s => s.Contains(text)));

        // 2026-12-14: the journal shows the giver by DISPLAY NAME, not by id ("Given by meadowstead.huntmaster" was the old text; the checks must not expect it). A name is a display name when it is
        // not empty, is not a giver's key, and has no "word.word" id shape in it; and no drawn label holds a starter giver's key.
        static bool SsIsRawId(string name)
        {
            string n = QuestText.Plain(name ?? "").Trim();
            if (n.Length == 0) return true;
            if (n.Equals(RbHerald, StringComparison.OrdinalIgnoreCase) || n.Equals(RbTanner, StringComparison.OrdinalIgnoreCase) || n.Equals(RbHuntmaster, StringComparison.OrdinalIgnoreCase)) return true;
            return Regex.IsMatch(n, @"(?<![\w])[A-Za-z][A-Za-z0-9_]*\.[A-Za-z][A-Za-z0-9_]*(?![\w])");
        }

        static string SsRawIdDrawn(SsFrame f) => f.Drawn.FirstOrDefault(s => s != null && (s.IndexOf(RbHerald, StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf(RbTanner, StringComparison.OrdinalIgnoreCase) >= 0
                                                                                          || s.IndexOf(RbHuntmaster, StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("meadowstead.", StringComparison.OrdinalIgnoreCase) >= 0)) ?? "";

        static string SsHud() => TgPlain(Hud.instance != null && Hud.instance.m_hoverName != null ? Hud.instance.m_hoverName.text : "");

        // ---- records written beside the pictures
        static readonly List<JObject> ssRecords = new List<JObject>();
        static string ssDir = "", ssDllSha = "", ssGame = "", ssRun = "";
        static bool ssTook;

        static string SsSha(byte[] b)
        {
            using (SHA256 h = SHA256.Create()) return string.Concat(h.ComputeHash(b).Select(x => x.ToString("x2", IC)));
        }

        static string SsDllPath()
        {
            try
            {
                string loc = typeof(ModInfo).Assembly.Location;
                if (!string.IsNullOrEmpty(loc) && File.Exists(loc)) return loc;
            }
            catch { }
            string fallback = Path.Combine(Paths.PluginPath, "QuestMod", "QuestMod.dll");
            return File.Exists(fallback) ? fallback : null;
        }

        static void SsWriteRecords()
        {
            try
            {
                var doc = new JObject
                {
                    ["schema"] = 1,
                    ["what"] = "Phase S of tools/quest-autotest: the pictures taken for the store page, one record each in the shape of screenshots/shots.json. NOT written into the repository: the owner picks on a review page, the integrator copies the picked files and records.",
                    ["run"] = ssRun,
                    ["mod"] = ModInfo.Name,
                    ["mod_version"] = ModInfo.Version,
                    ["game_version"] = ssGame,
                    ["dll_sha256"] = ssDllSha,
                    ["date"] = DateTime.Now.ToString("yyyy-MM-dd", IC),
                    ["frame_attestation"] = "NOT WRITTEN: the `frame` field (overlay, names, paths) is a person's word, given after looking at the frame; `frame_checks` is what the machine saw",
                    ["shots"] = new JArray(ssRecords)
                };
                File.WriteAllText(Path.Combine(ssDir, "shots-taken.json"), doc.ToString(Formatting.Indented) + "\n", new UTF8Encoding(false));
            }
            catch (Exception e) { Log("shots: could not write shots-taken.json: " + e.Message); }
        }

        // ================================================================================================================ the screen
        static System.Reflection.MethodInfo ssGrabMethod;
        static bool ssGrabLooked;

        /// <summary>The screen as it is at the end of this frame (call after WaitForEndOfFrame), as Phase R's PNG capture and PeonsPeasants' Pixels.Grab do it.</summary>
        static Texture2D SsGrab()
        {
            try
            {
                if (!ssGrabLooked)
                {
                    ssGrabLooked = true;
                    Type sc = Type.GetType("UnityEngine.ScreenCapture, UnityEngine.ScreenCaptureModule");
                    ssGrabMethod = sc?.GetMethod("CaptureScreenshotAsTexture", Type.EmptyTypes);
                }
                return ssGrabMethod?.Invoke(null, null) as Texture2D;
            }
            catch (Exception e) { Log("shots: the screen grab failed: " + e.Message); return null; }
        }

        // The pointer off through a capture (a window open asks the game's ZCursor to show it), as AwayFromHome's SNoPointer.
        IEnumerator SsNoPointer(float seconds)
        {
            float t0 = Time.realtimeSinceStartup;
            var eof = new WaitForEndOfFrame();
            while (Time.realtimeSinceStartup - t0 < seconds) { Cursor.visible = false; yield return eof; Cursor.visible = false; yield return null; }
        }

        static float SsLum(Color32 c) => (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;

        static void SsStats(SsFrame f)
        {
            int x0 = (int)f.Box.x, y0 = (int)f.Box.y, w = (int)f.Box.width, h = (int)f.Box.height;
            double sum = 0, sum2 = 0; int n = 0, dark = 0;
            for (int y = y0; y < y0 + h; y += 3)
                for (int x = x0; x < x0 + w; x += 3)
                {
                    float l = SsLum(f.Px[(f.H - 1 - y) * f.W + x]);
                    sum += l; sum2 += l * l; n++;
                    if (l < 0.03f) dark++;
                }
            if (n == 0) return;
            f.Mean = (float)(sum / n);
            f.Std = Mathf.Sqrt(Mathf.Max(0f, (float)(sum2 / n - (sum / n) * (sum / n))));
            f.Dark = dark / (float)n;
        }

        /// <summary>The box (top-left origin, capture pixels) to cut: the subject with a margin, widened or heightened to an aspect the README allows (free: 1.1 to 2.2; or a fixed one), never smaller than
        /// 480 x 300 (800 x 450 for a fixed aspect), moved inside the screen. Whatever it is, the file made from it is scaled DOWN to at most 960 x 600, never up.</summary>
        static Rect SsFit(Rect focus, float margin, float aspect, float W, float H)
        {
            float cx = focus.center.x, cy = focus.center.y;
            float w = focus.width + 2f * margin, h = focus.height + 2f * margin;
            w = Mathf.Max(w, aspect > 0f ? 800f : 480f);
            h = Mathf.Max(h, aspect > 0f ? 450f : 300f);
            float a = aspect > 0f ? aspect : Mathf.Clamp(w / h, 1.1f, 2.2f);
            if (w / h < a) w = h * a; else h = w / a;
            if (w > W) { w = W; h = w / a; }
            if (h > H) { h = H; w = h * a; }
            float x = Mathf.Clamp(cx - w / 2f, 0f, W - w), y = Mathf.Clamp(cy - h / 2f, 0f, H - h);
            return new Rect(Mathf.Floor(x), Mathf.Floor(y), Mathf.Round(Mathf.Min(w, W - Mathf.Floor(x))), Mathf.Round(Mathf.Min(h, H - Mathf.Floor(y))));
        }

        /// <summary>An area-average resample of a box of the capture (the capture is bottom-up) to ow x oh; at scale 1 it is a copy.</summary>
        static Color32[] SsResample(Color32[] src, int W, int H, int bx, int by, int bw, int bh, int ow, int oh)
        {
            var dst = new Color32[ow * oh];
            float sx = bw / (float)ow, sy = bh / (float)oh;
            for (int oy = 0; oy < oh; oy++)
            {
                int y0 = by + (int)(oy * sy), y1 = Mathf.Min(by + bh, Mathf.Max(y0 + 1, by + (int)Mathf.Ceil((oy + 1) * sy)));
                for (int ox = 0; ox < ow; ox++)
                {
                    int x0 = bx + (int)(ox * sx), x1 = Mathf.Min(bx + bw, Mathf.Max(x0 + 1, bx + (int)Mathf.Ceil((ox + 1) * sx)));
                    int r = 0, g = 0, b = 0, n = 0;
                    for (int y = y0; y < y1; y++)
                    {
                        int row = (H - 1 - y) * W;
                        for (int x = x0; x < x1; x++) { Color32 c = src[row + x]; r += c.r; g += c.g; b += c.b; n++; }
                    }
                    if (n == 0) n = 1;
                    dst[(oh - 1 - oy) * ow + ox] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), 255);
                }
            }
            return dst;
        }

        /// <summary>The bytes of the picture, inside the 350 KiB README budget when it can be: a JPEG steps its quality down; a PNG that is over steps its colours down (each channel to fewer levels).</summary>
        static byte[] SsEncode(Color32[] px, int ow, int oh, bool jpeg, out string how)
        {
            const int Budget = 358400;
            var t = new Texture2D(ow, oh, TextureFormat.RGB24, false);
            try
            {
                t.SetPixels32(px);
                t.Apply(false);
                if (jpeg)
                {
                    byte[] b = null;
                    for (int q = 90; q >= 60; q -= 6)
                    {
                        b = ImageConversion.EncodeToJPG(t, q);
                        how = "JPEG quality " + q;
                        if (b.Length <= Budget) return b;
                    }
                    how = "JPEG quality 60 (still over the budget)";
                    return b;
                }
                byte[] png = ImageConversion.EncodeToPNG(t);
                how = "PNG, all colours";
                if (png.Length <= Budget) return png;
                foreach (int levels in new[] { 64, 48, 32, 24, 16 })
                {
                    var q = new Color32[px.Length];
                    float step = 255f / (levels - 1);
                    for (int i = 0; i < px.Length; i++)
                    {
                        Color32 c = px[i];
                        q[i] = new Color32((byte)(Mathf.Round(c.r / step) * step), (byte)(Mathf.Round(c.g / step) * step), (byte)(Mathf.Round(c.b / step) * step), 255);
                    }
                    t.SetPixels32(q);
                    t.Apply(false);
                    png = ImageConversion.EncodeToPNG(t);
                    how = $"PNG, each colour channel cut to {levels} levels to fit the 350 KiB budget";
                    if (png.Length <= Budget) return png;
                }
                how += " (still over the budget)";
                return png;
            }
            finally { UnityEngine.Object.Destroy(t); }
        }

        /// <summary>What metadata the bytes carry: PNG text and EXIF chunks, JPEG APP1..APP15 and COM segments (README-SCHEMA-v4.md section 2: the forge refuses these).</summary>
        static List<string> SsMeta(byte[] b)
        {
            var found = new List<string>();
            if (b.Length > 8 && b[0] == 0x89 && b[1] == 0x50)
            {
                int i = 8;
                while (i + 8 <= b.Length)
                {
                    int len = (b[i] << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3];
                    string type = Encoding.ASCII.GetString(b, i + 4, 4);
                    if (type == "tEXt" || type == "zTXt" || type == "iTXt" || type == "eXIf") found.Add(type);
                    if (len < 0 || type == "IEND") break;
                    i += 12 + len;
                }
            }
            else if (b.Length > 4 && b[0] == 0xFF && b[1] == 0xD8)
            {
                int i = 2;
                while (i + 4 <= b.Length && b[i] == 0xFF && b[i + 1] != 0xDA)
                {
                    int len = (b[i + 2] << 8) | b[i + 3];
                    if ((b[i + 1] >= 0xE1 && b[i + 1] <= 0xEF) || b[i + 1] == 0xFE) found.Add("FF" + b[i + 1].ToString("X2", IC));
                    i += 2 + len;
                }
            }
            else found.Add("not a PNG or JPEG");
            return found;
        }

        // ================================================================================================================ the checks every frame meets
        static List<SsCheck> SsGeneric(SsFrame f, bool daylight)
        {
            var l = new List<SsCheck>();
            Player p = Player.m_localPlayer;
            string name = p != null ? p.GetPlayerName() : "";
            l.Add(Ck("captured at 1920x1080 or more", f.W >= 1920 && f.H >= 1080, $"{f.W}x{f.H}"));
            l.Add(Ck("not black, not flat", f.Mean >= 0.05f && f.Std >= 0.03f && f.Dark <= 0.8f, $"mean luminance {f.Mean:0.000}, spread {f.Std:0.000}, {f.Dark * 100f:0}% near-black, in the part that is kept"));
            bool console = global::Console.IsVisible(), chat = Chat.instance != null && Chat.instance.IsChatDialogWindowVisible(), menu = Menu.IsVisible();
            l.Add(Ck("no console, chat or pause menu in frame", !console && !chat && !menu, $"console {console}, chat {chat}, pause menu {menu}"));
            string hover = SsHud();
            bool named = name.Length >= 3 && (f.Drawn.Any(s => s.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) || hover.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
            l.Add(Ck("the player's own name is in no drawn text", !named, $"{f.Drawn.Count} drawn label(s) and the crosshair line searched for the character's name"));
            bool path = f.Drawn.Any(s => Regex.IsMatch(s, @"[A-Za-z]:\\|\\\\|/Users/|/home/"));
            l.Add(Ck("no path or address in any drawn text", !path, $"{f.Drawn.Count} drawn label(s) searched"));
            // VikingOS's HUD clock is hidden in every store picture (owner, 2026-12-14): the setting reads false (or VikingOS is not loaded) and no drawn label is a time of day or a time zone
            List<string> times = SsClockLabels(f);
            BepInEx.Configuration.ConfigEntry<bool> clockEntry = SsClockEntry();
            bool clockOff = !VikingOsLoaded() || (clockEntry != null && !clockEntry.Value);
            l.Add(Ck("no clock or time text is drawn (VikingOS's HUD clock is off: no 'AM', 'PM' or 'EST', no time of day, no Local or Server row)", clockOff && times.Count == 0,
                $"VikingOS loaded {VikingOsLoaded()}, its Clock setting {(clockEntry != null ? clockEntry.Value.ToString() : "not found")}; {f.Drawn.Count} drawn label(s) searched for a time of day or 'EST': {(times.Count == 0 ? "none" : string.Join(" | ", times.Select(x => "'" + x + "'")))}"));
            if (daylight)
            {
                EnvMan e = EnvMan.instance;
                float day = e != null ? e.GetDayFraction() : -1f;
                string env = e != null && e.GetCurrentEnvironment() != null ? e.GetCurrentEnvironment().m_name : "?";
                l.Add(Ck("daylight: midday, clear weather", e != null && e.m_debugTimeOfDay && day > 0.3f && day < 0.7f && env == "Clear", $"day fraction {day:0.00} (debug time on {e != null && e.m_debugTimeOfDay}), weather '{env}'"));
            }
            return l;
        }

        static string SsCreaturesInView(float maxDist)
        {
            Camera cam = Utils.GetMainCamera();
            if (cam == null) return "no camera";
            var names = new List<string>();
            foreach (Character c in Character.GetAllCharacters())
            {
                if (c == null || c.IsPlayer()) continue;
                Vector3 v = cam.WorldToViewportPoint(c.transform.position + Vector3.up);
                if (v.z > 0f && v.z < maxDist && v.x > -0.05f && v.x < 1.05f && v.y > -0.05f && v.y < 1.05f) names.Add(c.name.Replace("(Clone)", "") + $" {v.z:0} m");
            }
            return names.Count == 0 ? "" : string.Join(", ", names.Take(5));
        }

        static Rect SsPlayerOnScreen()
        {
            Camera cam = Utils.GetMainCamera();
            Player p = Player.m_localPlayer;
            if (cam == null || p == null) return new Rect(Screen.width / 2f - 100f, Screen.height / 2f - 150f, 200f, 300f);
            Vector3 feet = cam.WorldToScreenPoint(p.transform.position), head = cam.WorldToScreenPoint(p.transform.position + Vector3.up * 1.9f);
            float h = Mathf.Max(120f, Mathf.Abs(head.y - feet.y));
            return new Rect(head.x - h * 0.45f, Screen.height - Mathf.Max(head.y, feet.y), h * 0.9f, h);
        }

        static bool SsPlayerInView(out string seen)
        {
            Camera cam = Utils.GetMainCamera();
            Player p = Player.m_localPlayer;
            seen = "no camera";
            if (cam == null || p == null) return false;
            Vector3 v = cam.WorldToViewportPoint(p.transform.position + Vector3.up);
            bool shown = p.GetComponentsInChildren<Renderer>().Any(r => r.enabled);
            seen = $"the player is {v.z:0.0} m from the camera at {v.x:0.00},{v.y:0.00} of the screen, drawn {shown}";
            return v.z > 0.5f && v.z < 14f && v.x > 0.05f && v.x < 0.95f && v.y > 0.05f && v.y < 0.95f && shown;
        }

        // ================================================================================================================ taking one shot, with up to three tries
        // THE TRIES (the owner's word: one screen run is left, so a frame that fails its checks cannot be retaken in another run). Every shot gets up to SsMaxTries tries in the SAME session.
        // Before a retry the shot's own `restage` runs: it puts back what that shot needs (the window reopened in the right state, the language set again, the aim on the sign, a fresh
        // chest dug up with a new map...). Only the KEPT frame is written to the planned file name: the one that passes all its checks if any does, else the one that fails the fewest
        // (the earliest of equals). The record carries `tries`, `kept_try` and, per try, the checks that failed (`try_log`). Retries stop when the phase's own time budget (SsBudgetSeconds
        // from the start of S) or the runner's overall timeout would be passed; the stop is said in the record and in the result line.
        const int SsMaxTries = 3;
        const float SsBudgetSeconds = 1500f;
        static float ssStartedAt;
        static int ssShotsDone, ssKeptTry, ssTriesTaken;
        static string ssDriveError;
        static SsAttempt ssCap;
        static string ssDrawnByNow;   // set by a shot's own checks (SH01) when they look at who draws the pinned panel; copied to the attempt

        /// <summary>One frame taken and checked, not yet written anywhere.</summary>
        sealed class SsAttempt
        {
            internal int Try, W, H, Ow, Oh;
            internal bool Ok;
            internal List<SsCheck> Checks = new List<SsCheck>();
            internal byte[] Bytes, Original;
            internal Rect Box;
            internal float Scale;
            internal string How = "";
            internal string DrawnBy;
            internal int Failed => Checks.Count(c => !c.Ok && !c.Soft);
        }

        /// <summary>Drives an enumerator (and the ones it yields) one step at a time and catches what it throws, so a restaging that fails costs that try and not the phase. The error is left in ssDriveError.</summary>
        static IEnumerator SsDrive(IEnumerator inner, string what)
        {
            ssDriveError = null;
            var stack = new Stack<IEnumerator>();
            stack.Push(inner);
            while (stack.Count > 0)
            {
                if (finished) yield break;
                object current = null;
                bool more;
                try { more = stack.Peek().MoveNext(); if (more) current = stack.Peek().Current; }
                catch (Exception e) { ssDriveError = what + " threw: " + e.Message; Log("shots: " + what + " threw: " + e); yield break; }
                if (!more) { stack.Pop(); continue; }
                if (current is IEnumerator nested) { stack.Push(nested); continue; }
                yield return current;
            }
        }

        /// <summary>Removes every creature near the player from the test world (what wandered in); the names go in the line.</summary>
        static string SsClearCreatures(float radius)
        {
            Player me = Player.m_localPlayer;
            if (me == null) return "no player";
            var gone = new List<string>();
            foreach (Character c in Character.GetAllCharacters().ToList())
            {
                if (c == null || c.IsPlayer()) continue;
                if (Vector3.Distance(c.transform.position, me.transform.position) > radius) continue;
                try
                {
                    string n = c.name.Replace("(Clone)", "");
                    ZNetView nv = c.GetComponent<ZNetView>();
                    if (nv != null && nv.IsValid() && ZNetScene.instance != null) ZNetScene.instance.Destroy(c.gameObject); else UnityEngine.Object.Destroy(c.gameObject);
                    gone.Add(n);
                }
                catch { }
            }
            return gone.Count == 0 ? "no creature near" : "removed " + string.Join(", ", gone.Take(6).ToArray());
        }

        /// <summary>What every restaging starts with: the quest windows shut, the language the shot is in, the map shut unless the shot is of it, the creatures that wandered in gone.</summary>
        IEnumerator SsRestageBase(SsState st, string language, bool closeMap)
        {
            Localization loc = Localization.instance;
            yield return SsCloseWindows();
            if (closeMap && Minimap.instance != null && Minimap.IsOpen()) { Minimap.instance.SetMapMode(Minimap.MapMode.Small); yield return Sec(0.6f); }
            if (loc.GetSelectedLanguage() != language || language != "English")
            {
                loc.SetLanguage(language);   // the language set again, the way the settings do it
                yield return null;
                yield return Sec(0.5f);
            }
            Log("shots restaging: " + SsClearCreatures(100f));
        }

        /// <summary>Captures the screen at the end of a frame and checks it (the state it reads is the state that is in the picture); nothing is written. The result is left in ssCap.</summary>
        IEnumerator SsCapture(SsSpec spec, int tryNo, Func<SsFrame, List<SsCheck>> specific, Func<Rect> focusOf, float margin, float aspect, bool daylight, float settle, Func<bool> ready)
        {
            ssCap = null;
            StartCoroutine(SsNoPointer(settle + 3f));
            lock (rbDrawn) { rbDrawn.Clear(); rbDrawCalls = 0; }
            yield return Sec(settle);
            if (ready != null) yield return WaitFor(ready, 4f);
            yield return new WaitForEndOfFrame();
            Texture2D tex = SsGrab();
            var att = new SsAttempt { Try = tryNo };
            if (tex == null)
            {
                att.Checks.Add(Ck("the screen could be read", false, "no ScreenCapture.CaptureScreenshotAsTexture in this game, or it returned nothing"));
                ssCap = att;
                yield break;
            }

            var fr = new SsFrame { W = tex.width, H = tex.height, Px = tex.GetPixels32() };
            lock (rbDrawn) fr.Drawn = rbDrawn.ToList();
            fr.PaintAlive = rbCaptureProblem == null && rbDrawCalls > 0;
            var checks = att.Checks;
            Rect full = new Rect(0f, 0f, fr.W, fr.H), focus = full;
            try { if (focusOf != null) focus = focusOf(); }
            catch (Exception e) { checks.Add(Ck("the subject's place on the screen is known", false, e.Message)); }
            focus = Rect.MinMaxRect(Mathf.Max(0f, focus.xMin), Mathf.Max(0f, focus.yMin), Mathf.Min(fr.W, focus.xMax), Mathf.Min(fr.H, focus.yMax));
            Rect box = SsFit(focus, margin, aspect, fr.W, fr.H);
            fr.Box = box;
            SsStats(fr);
            checks.AddRange(SsGeneric(fr, daylight));
            ssDrawnByNow = null;
            try { checks.AddRange(specific(fr)); }
            catch (Exception e) { checks.Add(Ck("the shot's own checks ran", false, e.ToString())); }
            checks.Add(Ck("the whole subject is inside the picture", focus.xMin >= box.xMin - 1f && focus.yMin >= box.yMin - 1f && focus.xMax <= box.xMax + 1f && focus.yMax <= box.yMax + 1f,
                $"subject {focus.x:0},{focus.y:0} {focus.width:0}x{focus.height:0}; picture box {box.x:0},{box.y:0} {box.width:0}x{box.height:0}"));

            // cut, scale, encode
            float s = Mathf.Min(1f, Mathf.Min(960f / box.width, 600f / box.height));
            int ow = Mathf.RoundToInt(box.width * s), oh = Mathf.RoundToInt(box.height * s);
            Color32[] outPx = SsResample(fr.Px, fr.W, fr.H, (int)box.x, (int)box.y, (int)box.width, (int)box.height, ow, oh);
            byte[] bytes = SsEncode(outPx, ow, oh, spec.Jpeg, out string how);
            byte[] original = ImageConversion.EncodeToPNG(tex);
            UnityEngine.Object.Destroy(tex);

            List<string> meta = SsMeta(bytes);
            float aspectOut = oh > 0 ? ow / (float)oh : 0f;
            bool hero = spec.Kind == "hero";
            checks.Add(Ck("the file is inside README v4 section 5: 480-960 wide, 270-600 high, aspect 1.0-2.4" + (hero ? ", the hero 16:9 and 800+ wide" : ""),
                ow >= 480 && ow <= 960 && oh >= 270 && oh <= 600 && aspectOut >= 1.0f && aspectOut <= 2.4f && (!hero || (ow >= 800 && aspectOut >= 1.70f && aspectOut <= 1.80f)),
                $"{ow}x{oh} (aspect {aspectOut:0.00}), cut from {box.width:0}x{box.height:0} at scale {s:0.00}"));
            checks.Add(Ck("the file is at most 350 KiB", bytes.Length <= 358400, $"{bytes.Length / 1024f:0} KiB ({how})"));
            checks.Add(Ck("the file carries no metadata", meta.Count == 0, meta.Count == 0 ? "no PNG text or EXIF chunk, no JPEG APPn or comment segment" : "found " + string.Join(", ", meta)));

            att.DrawnBy = ssDrawnByNow;
            att.W = fr.W; att.H = fr.H; att.Ow = ow; att.Oh = oh; att.Box = box; att.Scale = s; att.How = how;
            att.Bytes = bytes; att.Original = original;
            att.Ok = checks.All(c => c.Ok || c.Soft);
            ssCap = att;
        }

        static string SsCut(string s, int n) => string.IsNullOrEmpty(s) ? "" : (s.Length > n ? s.Substring(0, n) + "..." : s);

        /// <summary>Takes one shot, with up to SsMaxTries tries (see above); writes the kept frame and its record; one result line. `specific` runs on the frame just grabbed; `focusOf` says what the
        /// picture is of (screen pixels, top-left origin); `restage` puts back what the shot needs before a retry (null: no retry is possible); `retryCost` is its time in seconds, for the budget.</summary>
        IEnumerator SsTake(SsSpec spec, Func<SsFrame, List<SsCheck>> specific, Func<Rect> focusOf, float margin, float aspect, string staging, bool daylight, float settle = 0.7f, Func<bool> ready = null,
            Func<int, IEnumerator> restage = null, float retryCost = 25f, string restageDoes = "")
        {
            ssTook = false;
            ssKeptTry = 0;
            ssTriesTaken = 0;
            var tryLog = new JArray();
            SsAttempt best = null;
            string stopNote = "";
            for (int k = 1; k <= SsMaxTries; k++)
            {
                string restageError = "";
                if (k > 1)
                {
                    if (restage == null) { stopNote = "this shot has no restaging"; break; }
                    float inS = Time.realtimeSinceStartup - ssStartedAt;
                    float inRun = (float)(DateTime.UtcNow - startedUtc).TotalSeconds;
                    float reserve = Mathf.Max(0, SsWantedCount - ssShotsDone - 1) * 45f + 60f;   // the shots still to take and the undo
                    if (inS + retryCost + reserve > SsBudgetSeconds)
                    {
                        stopNote = $"try {k} would pass the phase's {SsBudgetSeconds:0} s budget ({inS:0} s used + about {retryCost:0} s for the retry + {reserve:0} s kept for the shots still to take and the undo)";
                        break;
                    }
                    if (inRun + retryCost + reserve + 90f > timeoutSeconds)
                    {
                        stopNote = $"try {k} would come too near the run's overall timeout ({inRun:0} s used of {timeoutSeconds:0} s)";
                        break;
                    }
                    Log($"shots: {spec.Id} try {k - 1} failed {best?.Failed ?? 0} check(s); restaging for try {k} ({inS:0} s into phase S)");
                    IEnumerator re = null;
                    try { re = restage(k); }
                    catch (Exception e) { restageError = "restaging could not start: " + e.Message; }
                    if (re != null)
                    {
                        yield return SsDrive(re, spec.Id + " restaging for try " + k);
                        restageError = ssDriveError ?? "";
                    }
                }
                ssDriveError = null;
                yield return SsDrive(SsCapture(spec, k, specific, focusOf, margin, aspect, daylight, settle, ready), spec.Id + " capture, try " + k);
                SsAttempt a = ssCap;
                ssCap = null;
                if (a == null)
                {
                    a = new SsAttempt { Try = k };
                    a.Checks.Add(Ck("the capture ran", false, ssDriveError ?? "no frame came back"));
                }
                var failed = a.Checks.Where(c => !c.Ok && !c.Soft).ToList();
                tryLog.Add(new JObject
                {
                    ["try"] = k,
                    ["frame_ok"] = a.Ok,
                    ["checks"] = a.Checks.Count,
                    ["failed_count"] = failed.Count,
                    ["failed_checks"] = new JArray(failed.Select(c => new JObject { ["check"] = c.Name, ["seen"] = c.Seen })),
                    ["restage_error"] = restageError,
                    ["seconds_into_phase_s"] = Math.Round(Time.realtimeSinceStartup - ssStartedAt, 0),
                    ["kept"] = false
                });
                bool better = best == null
                    || (best.Bytes == null && a.Bytes != null)
                    || (a.Bytes != null && ((a.Ok && !best.Ok) || (!a.Ok && !best.Ok && a.Failed < best.Failed)));
                if (better)
                {
                    if (best != null) { best.Bytes = null; best.Original = null; }
                    best = a;
                }
                else { a.Bytes = null; a.Original = null; }
                if (a.Ok) break;
            }
            int tries = tryLog.Count;
            ssTriesTaken = tries;
            SsAttempt kept = best;
            ssKeptTry = kept.Try;
            ((JObject)tryLog[kept.Try - 1])["kept"] = true;

            // write ONLY the kept frame, to the planned file name
            string file = Path.Combine(ssDir, spec.File), origFile = Path.Combine(ssDir, "orig", spec.Stem + ".png");
            if (kept.Bytes != null)
            {
                try { File.WriteAllBytes(file, kept.Bytes); File.WriteAllBytes(origFile, kept.Original); }
                catch (Exception e) { kept.Checks.Add(Ck("the files were written", false, e.Message)); kept.Ok = false; }
            }
            bool ok = kept.Ok && kept.Bytes != null;
            var checks = kept.Checks;
            var rec = new JObject
            {
                ["file"] = "screenshots/" + spec.File,
                ["sha256"] = kept.Bytes != null ? SsSha(kept.Bytes) : "",
                ["kind"] = spec.Kind,
                ["covers"] = spec.Covers,
                ["claim"] = spec.Claim,
                ["shows"] = spec.Shows,
                ["mod_version"] = ModInfo.Version,
                ["game_version"] = ssGame,
                ["date"] = DateTime.Now.ToString("yyyy-MM-dd", IC),
                ["resolution"] = kept.Bytes != null ? $"{kept.W}x{kept.H}" : "",
                ["method"] = "autotest",
                ["rig"] = "tools/quest-autotest/run-autotest.ps1",
                ["dll_sha256"] = ssDllSha,
                ["taken"] = kept.Bytes != null,
                ["page_size"] = kept.Bytes != null ? $"{kept.Ow}x{kept.Oh}" : "",
                ["bytes"] = kept.Bytes != null ? kept.Bytes.Length : 0,
                ["encoding"] = kept.How,
                ["crop"] = new JArray((int)kept.Box.x, (int)kept.Box.y, (int)kept.Box.width, (int)kept.Box.height),
                ["scale"] = Math.Round(kept.Scale, 3),
                ["original"] = "shots/orig/" + spec.Stem + ".png",
                ["original_sha256"] = kept.Original != null ? SsSha(kept.Original) : "",
                ["staging"] = staging,
                ["frame_ok"] = ok,
                ["tries"] = tries,
                ["tries_allowed"] = SsMaxTries,
                ["kept_try"] = kept.Try,
                ["try_log"] = tryLog,
                ["retry_stopped"] = stopNote,
                ["restaging"] = restageDoes,
                ["frame_checks"] = new JArray(checks.Select(c => new JObject { ["check"] = c.Name, ["ok"] = c.Ok, ["soft"] = c.Soft, ["seen"] = c.Seen })),
                ["pinned_drawn_by"] = kept.DrawnBy ?? "not applicable to this shot",
                ["not_assessed_by_machine"] = "whether the picture looks right, and the frame attestation (overlay, names, paths): a person looks at the frame and writes `frame`; no machine writes it"
            };
            ssRecords.Add(rec);
            SsWriteRecords();
            ssTook = ok;
            ssShotsDone++;

            string bad = string.Join(" ; ", checks.Where(c => !c.Ok && !c.Soft).Select(c => "FAILED " + c.Name + ": " + c.Seen));
            string good = string.Join(" ; ", checks.Where(c => c.Ok || c.Soft).Select(c => c.Name + ": " + c.Seen));
            string head = $"try {kept.Try} of {tries} (at most {SsMaxTries} allowed)";
            if (tries > 1)
            {
                var earlier = new List<string>();
                foreach (JToken t in tryLog)
                {
                    if ((int)t["try"] == kept.Try) continue;
                    var fl = ((JArray)t["failed_checks"]).Select(x => (string)x["check"] + ": " + SsCut((string)x["seen"], 140)).ToList();
                    string re = (string)t["restage_error"];
                    earlier.Add($"try {t["try"]} {((bool)t["frame_ok"] ? "passed" : $"failed {fl.Count} of {t["checks"]} checks")}{(fl.Count > 0 ? " (" + string.Join(" | ", fl.ToArray()) + ")" : "")}{(re.Length > 0 ? "; " + re : "")}");
                }
                head += "; the earlier tries: " + string.Join(" ; ", earlier.ToArray()) + (ok ? "; the kept frame passes all its checks" : $"; the kept frame is the one that fails the fewest checks ({kept.Failed})");
            }
            if (stopNote.Length > 0) head += "; no further try: " + stopNote;
            Result(ok ? "PASS" : "FAIL", $"{spec.Id} {spec.File} ({spec.Claim})",
                $"{head} ; {checks.Count(c => c.Ok || c.Soft)} of {checks.Count} frame checks hold; {(bad.Length > 0 ? bad + " ; " : "")}{good}; staging: {staging}{(tries > 1 && restageDoes.Length > 0 ? "; on a retry: " + restageDoes : "")}; written as {kept.Ow}x{kept.Oh} {kept.How}, {(kept.Bytes != null ? kept.Bytes.Length : 0) / 1024f:0} KiB, sha256 {(rec["sha256"].ToString().Length >= 12 ? rec["sha256"].ToString().Substring(0, 12) : "none")}; the frame attestation and whether it looks right are NOT ASSESSED by machine");
        }

        // ================================================================================================================ the site, midday, the clear ground (copied from AwayFromHome's PhaseS.cs, keyed to this mod)
        static readonly int SsSolidMask = LayerMask.GetMask("Default", "static_solid", "piece");
        static Vector3 ssSite, ssDir2;
        static bool ssClear;
        static string ssWhy = "";
        static bool ssDbgDay; static float ssDbgTime; static string ssForceEnv;
        static readonly List<Renderer> ssHidden = new List<Renderer>();

        static int SsSolidNear(Vector3 at, float r, ICollection<GameObject> keep = null) =>
            Physics.OverlapSphere(at + Vector3.up, r, SsSolidMask).Count(col => col.GetComponentInParent<Player>() == null && col.GetComponentInParent<Character>() == null
                                                                            && (keep == null || !keep.Any(k => k != null && col.transform.IsChildOf(k.transform))));

        static void SsStand(Vector3 at, Vector3 lookAt, float pitch)
        {
            Player me = Player.m_localPlayer;
            Vector3 p = OnGround(at);
            me.transform.position = p;
            Rigidbody rb = me.GetComponent<Rigidbody>();
            if (rb != null) { rb.position = p; rb.velocity = Vector3.zero; }
            Face(lookAt - p);
            me.m_lookPitch = pitch;
        }

        static void SsLightOn(SsState st)
        {
            EnvMan e = EnvMan.instance;
            if (e == null) return;
            ssDbgDay = e.m_debugTimeOfDay; ssDbgTime = e.m_debugTime; ssForceEnv = e.m_forceEnv;
            e.m_debugTimeOfDay = true; e.m_debugTime = 0.5f;
            e.SetForceEnvironment("Clear");
            st.LightOn = true;
        }

        static void SsLightRestore(SsState st)
        {
            EnvMan e = EnvMan.instance;
            if (e == null || !st.LightOn) return;
            e.m_debugTimeOfDay = ssDbgDay; e.m_debugTime = ssDbgTime;
            e.SetForceEnvironment(ssForceEnv ?? "");
            st.LightOn = false;
        }

        static void SsHideMe(SsState st, bool hide)
        {
            Player me = Player.m_localPlayer;
            if (hide)
            {
                if (me == null) return;
                foreach (Renderer r in me.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; ssHidden.Add(r); }
                st.HidMe = true;
            }
            else
            {
                foreach (Renderer r in ssHidden) if (r != null) r.enabled = true;
                ssHidden.Clear();
                st.HidMe = false;
            }
        }

        // The ground round a point cleared of what a camera would see in the way (trees, rocks, bushes with a body): the same as AwayFromHome's, named in the line. Never a location, never a player, never a creature,
        // never a piece the phase put there.
        static string SsClearAround(Vector3 at, float radius, ICollection<GameObject> keep)
        {
            int cleared = 0, locations = 0;
            var kinds = new Dictionary<string, int>();
            foreach (Collider col in Physics.OverlapSphere(at + Vector3.up, radius, SsSolidMask).ToList())
            {
                if (col == null || col.GetComponentInParent<Player>() != null || col.GetComponentInParent<Character>() != null) continue;
                if (keep != null && keep.Any(k => k != null && col.transform.IsChildOf(k.transform))) continue;
                ZNetView nv = col.GetComponentInParent<ZNetView>();
                if (nv == null || !nv.IsValid()) continue;
                if (nv.GetComponentInChildren<LocationProxy>(true) != null || nv.GetComponentInChildren<Location>(true) != null
                    || col.GetComponentInParent<LocationProxy>() != null || col.GetComponentInParent<Location>() != null) { locations++; continue; }
                if (nv.GetComponent<TreasureChest>() != null) continue;
                string kind = Utils.GetPrefabName(nv.gameObject);
                kinds[kind] = kinds.TryGetValue(kind, out int kn) ? kn + 1 : 1;
                ZNetScene.instance.Destroy(nv.gameObject);
                cleared++;
            }
            string what = kinds.Count == 0 ? "nothing" : string.Join(", ", kinds.OrderByDescending(k => k.Value).Take(6).Select(k => $"{k.Key} x{k.Value}").ToArray());
            return $"{cleared} cleared within {radius:0} m ({what}); {locations} vanilla location part(s) left alone";
        }

        // A clear site in OPEN meadow: candidates 40-400 m from the start temple, ranked by the forest factor (high is open field), dry and flat; the player is walked to the best in turn and the first with
        // nothing solid within 14 m of the site or 8 m of the camera is taken. See AwayFromHome's PhaseS.cs for the lessons (a 3D distance between a candidate and a used site is wrong; compare on the flat).
        IEnumerator SsFindOpen(Vector3 temple)
        {
            ssClear = false; ssWhy = "no candidate"; ssSite = temple; ssDir2 = Vector3.forward;
            WorldGenerator wg = WorldGenerator.instance;
            float water = ZoneSystem.instance.m_waterLevel;
            var cands = new List<KeyValuePair<float, Vector3>>();
            for (int pass = 0; pass < 2 && cands.Count == 0; pass++)
                for (float dist = 40f; dist <= 400f; dist += 20f)
                    for (int k = 0; k < 24; k++)
                    {
                        Vector3 d = Quaternion.Euler(0f, k * 15f, 0f) * Vector3.forward;
                        Vector3 p = temple + d * dist;
                        if (pass == 0 && ZoneSystem.instance.m_locationInstances.Values.Any(li2 => new Vector2(li2.m_position.x - p.x, li2.m_position.z - p.z).magnitude < 25f)) continue;
                        if (wg.GetBiome(p) != Heightmap.Biome.Meadows) continue;
                        float h = wg.GetHeight(p.x, p.z);
                        if (h < water + 2f) continue;
                        float lo = h, hi = h;
                        for (int j = 0; j < 8; j++) { Vector3 q = p + Quaternion.Euler(0f, j * 45f, 0f) * Vector3.forward * 12f; float y = wg.GetHeight(q.x, q.z); lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
                        if (hi - lo > 2.5f || lo < water + 1.5f) continue;
                        cands.Add(new KeyValuePair<float, Vector3>(WorldGenerator.GetForestFactor(p), p));
                    }
            int best = int.MaxValue, tried = 0;
            foreach (var kv in cands.OrderByDescending(c => c.Key).Take(10))
            {
                tried++;
                Vector3 d = kv.Value - temple; d.y = 0f; d.Normalize();
                SsStand(kv.Value - d * 7f, kv.Value, 15f);
                yield return Sec(4f);   // the zones round the player build and spawn their objects
                Vector3 p = OnGround(kv.Value);
                int n = SsSolidNear(p, 14f) + SsSolidNear(p - d * 7f, 8f);
                string why = $"{Vector3.Distance(temple, p):0} m out, forest factor {kv.Key:0.00}, {n} solid collider(s) near the site or the camera ({tried} tried)";
                Log("shots site candidate: " + why);
                if (n < best) { best = n; ssSite = p; ssDir2 = d; ssWhy = why; }
                if (n == 0) break;
            }
            if (cands.Count == 0) { ssWhy = "no dry, flat meadow spot 40-400 m from the start temple"; yield break; }

            SsStand(ssSite - ssDir2 * 7f, ssSite, 15f);
            yield return Sec(4f);
            int fewest = int.MaxValue; Vector3 bestDir = ssDir2;
            for (int h = 0; h < 8; h++)
            {
                Vector3 d = Quaternion.Euler(0f, h * 45f, 0f) * Vector3.forward;
                int n = SsSolidNear(ssSite + d * 30f, 16f);
                if (n < fewest) { fewest = n; bestDir = d; }
            }
            ssDir2 = bestDir;
            string cleared = SsClearAround(ssSite, 14f, null) + "; " + SsClearAround(ssSite - ssDir2 * 7f, 8f, null);
            yield return Sec(0.5f);
            int left = SsSolidNear(ssSite, 14f) + SsSolidNear(ssSite - ssDir2 * 7f, 8f);
            ssClear = left == 0;
            ssWhy += $"; heading with {fewest} solid object(s) in the background; cleared from the test world: {cleared}; {left} left";
        }

        // ================================================================================================================ the phase
        sealed class SsState
        {
            internal bool SettingsSet, WasLog, LightOn, HidMe, CamSet, ZoomSet, Moved, CaptureOn;
            internal bool WasTestQuests;
            internal QuestBookMode WasBook;
            internal string OriginalLanguage;
            internal Vector3 Home;
            internal Quaternion HomeRot;
            internal Dictionary<string, int> PackBase;
            internal List<GameObject> Pieces = new List<GameObject>();
            internal List<string> BoundIds = new List<string>();
            internal List<GameObject> Boars = new List<GameObject>();
            internal List<string> PinnedByMe = new List<string>();
            internal ItemDrop.ItemData Pick;
            internal float WasDistance, WasZoom;
            internal string Key;
            internal bool TreasureUsed;
            internal bool ClockSet, ClockWas;
            internal bool GuardScaleSet;
            internal float WasGuardScale;
        }

        IEnumerator PhaseS()
        {
            var st = new SsState();
            ssRecords.Clear();
            ssStartedAt = Time.realtimeSinceStartup;   // the retries' time budget counts from here
            ssShotsDone = 0;
            ssHostLog = new SsHostLog();
            try { BepInEx.Logging.Logger.Listeners.Add(ssHostLog); } catch { }
            yield return TgGuard(SBody(st), "phase S");
            yield return SUndo(st);
            SsWriteRecords();
        }

        static JournalQuest SsQuest(string id) => RbJournal(QuestSources.Server.JournalJson())?.Find(id);
        static QuestObjective SsObj(string id) => SsQuest(id)?.Objectives.FirstOrDefault();

        IEnumerator SsCloseWindows()
        {
            ServerQuestSource server = QuestSources.Server;
            if (QuestWindows.DialogWindow.IsOpen) { server.CloseDialog(); yield return WaitFor(() => !QuestWindows.DialogWindow.IsOpen, 5f); }
            if (QuestWindows.JournalWindow.IsOpen) { QuestWindows.ToggleJournalFromOutside(); yield return WaitFor(() => !QuestWindows.JournalWindow.IsOpen, 5f); }
            QuestWindows._showFinished = false;
            yield return Sec(0.3f);
        }

        IEnumerator SBody(SsState st)
        {
            Player p = Player.m_localPlayer;
            Inventory inv = p.GetInventory();
            ServerQuestSource server = QuestSources.Server;
            Localization loc = Localization.instance;
            st.Home = p.transform.position;
            st.HomeRot = p.transform.rotation;
            st.OriginalLanguage = loc.GetSelectedLanguage();
            st.WasTestQuests = QuestConfig.TestQuests.Value;
            st.WasBook = QuestConfig.QuestBook.Value;
            st.WasLog = QuestConfig.TreasureLog != null && QuestConfig.TreasureLog.Value;
            st.PackBase = TgPack(inv);
            ssDir = Path.Combine(Out, "shots");
            Directory.CreateDirectory(Path.Combine(ssDir, "orig"));
            ssRun = new DirectoryInfo(Out).Name;
            ssGame = global::Version.CurrentVersion.ToString();

            // ================================================================================================================ S0: what is tested, and the setup
            string dllPath = SsDllPath();
            ssDllSha = dllPath != null ? SsSha(File.ReadAllBytes(dllPath)).ToLowerInvariant() : "";
            string wantSha = (Environment.GetEnvironmentVariable("QUEST_AUTOTEST_DLLSHA256") ?? "").ToLowerInvariant();
            Check(ssDllSha.Length == 64 && (wantSha.Length == 0 || wantSha == ssDllSha),
                "S0a the DLL the game ran is the one the runner hashed (its sha256 goes into every record)",
                $"loaded {(dllPath != null ? Path.GetFileName(dllPath) : "no file found")} sha256 {(ssDllSha.Length > 12 ? ssDllSha.Substring(0, 12) : "none")}; the runner's hash of the build under test {(wantSha.Length > 12 ? wantSha.Substring(0, 12) : "was not given")}; mod {ModInfo.Name} {ModInfo.Version}, game {ssGame}");

            string sj = Environment.GetEnvironmentVariable("QUEST_AUTOTEST_SHOTSJSON");
            if (string.IsNullOrEmpty(sj) || !File.Exists(sj)) Result("SKIP", "S0b the nine planned shots are the ones screenshots/shots.json plans", "QUEST_AUTOTEST_SHOTSJSON is not set: the plan is not known to the driver (run-autotest.ps1 -Shots sets it)");
            else
            {
                JArray planned = (JArray)JObject.Parse(File.ReadAllText(sj, Encoding.UTF8))["shots"];
                var miss = new List<string>();
                foreach (SsSpec sp in SsSpecs)
                {
                    JToken t = planned.FirstOrDefault(x => (string)x["file"] == "screenshots/" + sp.File);
                    if (t == null) miss.Add(sp.File + " is not in the plan");
                    else if ((string)t["kind"] != sp.Kind || (string)t["covers"] != sp.Covers) miss.Add(sp.File + $" is kind '{t["kind"]}' covering '{t["covers"]}' in the plan");
                }
                foreach (JToken t in planned) if (!SsSpecs.Any(sp => "screenshots/" + sp.File == (string)t["file"])) miss.Add(t["file"] + " is planned and not in the driver");
                Check(miss.Count == 0 && planned.Count == SsSpecs.Length, "S0b the nine planned shots are the ones screenshots/shots.json plans (file, kind, covers)", miss.Count == 0 ? $"{planned.Count} of {SsSpecs.Length} match" : string.Join("; ", miss));
            }

            // TEST-ONLY SETUP: the settings as Phase R sets them.
            st.SettingsSet = true;
            QuestConfig.TestQuests.Value = false;
            QuestConfig.QuestBook.Value = QuestBookMode.Files;
            if (QuestConfig.TreasureLog != null) QuestConfig.TreasureLog.Value = false;
            yield return WaitFor(() => QuestServer.Session != null && QuestServer.Book is EngineQuestBook && server.Ready && QuestWindows.Active && RbKey() != null && TreasureServer.Active
                                       && ObjectDB.instance != null && ObjectDB.instance.GetItemPrefab(TreasureRules.MapPrefab(0)) != null && TreasureItems.ChestPrefab(0) != null, 60f);
            if (!waitOk) { Result("FAIL", "S0 the real book and the treasure maps are serving for the shots", QuestServer.Describe()); yield break; }
            st.Key = RbKey();
            Check(ssOnlyBad.Length == 0, "S0c the shots to take: " + (SsOnlySet().Count == 0 ? "all nine (no -ShotsOnly)" : "only " + string.Join(", ", SsOnlySet().OrderBy(n => n).Select(n => n.ToString("00", IC)).ToArray()) + " (-ShotsOnly)"),
                ssOnlyBad.Length == 0 ? $"{SsWantedCount} of {SsSpecs.Length} shots staged and taken; the others are neither staged nor written" : "not a shot number 1 to 9: " + ssOnlyBad);
            // TEST-ONLY SETUP: the three quests this phase uses start untouched, whatever an earlier phase of this session did (J completes the tanner's hides, R and G play the same book).
            yield return QsClear(SsQuests);
            Check(qsClean, "S0 the three quests this phase uses start untouched (nothing left active or done by an earlier phase)", qsNote);
            if (!qsClean) yield break;
            Log("shots: VikingOS loaded " + VikingOsLoaded() + "; pinned owner now '" + (QuestingQuestAPI.PinnedOwner ?? "none") + "'");
            st.CaptureOn = RbInstall();
            if (!st.CaptureOn) Log("shots: the paint capture could not be installed: " + rbCaptureProblem);
            if (loc.GetSelectedLanguage() != "English") { loc.SetLanguage("English"); yield return null; yield return Sec(0.4f); }
            Dictionary<string, string> en = RbFileWords("English");
            if (en == null) { Result("FAIL", "S0 the language files are known to the driver", "QUEST_AUTOTEST_TRANSLATIONS is not set or has no English file"); yield break; }
            SsLightOn(st);
            string clockSaid = SsClockOff(st);   // TEST-ONLY SETUP: VikingOS's HUD clock off for every shot, put back in S99
            Check(!VikingOsLoaded() || (SsClockEntry() != null && !SsClockEntry().Value), "S0 VikingOS's HUD clock is hidden for the shots (the owner's answer, 2026-12-14: hide it in shots)", clockSaid);
            yield return Sec(4f);   // the environment blends over a few seconds

            // ---- the site: open meadow by day, facing away from the start temple
            Vector3 here = p.transform.position;
            Vector3 temple = ZoneSystem.instance.FindClosestLocation("StartTemple", here, out ZoneSystem.LocationInstance li) ? li.m_position : here;
            yield return SsFindOpen(temple);
            Check(ssClear, "S0 the scene stands on clear open meadow: nothing solid within 14 m of the site or 8 m behind the camera", ssWhy);
            Vector3 site = ssSite, fwd = ssDir2;
            fwd.y = 0f; fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);

            // ---- the three pieces (TEST-ONLY SETUP: signs bound as the starter givers, as R2 does). The herald's sign stands inside the use reach ahead of the player (G's sum); the other two
            // stand behind the camera, within the giver range (8 m) of the player and out of every frame.
            float reach = p.m_maxInteractDistance;
            float eyeUp = Mathf.Max(1f, p.m_eye.position.y - Ground(site));
            float flatAhead = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0.25f, (reach - 0.7f) * (reach - 0.7f) - (eyeUp - 0.2f) * (eyeUp - 0.2f))), 1.8f, 3.5f);
            Vector3 standAt = site - fwd * flatAhead;
            GameObject prefab = null; string prefabName = null;
            foreach (string candidate in new[] { "sign", "piece_workbench", "piece_chest_wood" })
            {
                prefab = ZNetScene.instance.GetPrefab(candidate);
                if (prefab != null && prefab.GetComponent<ZNetView>() != null) { prefabName = candidate; break; }
                prefab = null;
            }
            if (prefab == null) { Result("FAIL", "S0 a sign to stand for the givers", "none of sign, piece_workbench, piece_chest_wood is in the scene"); yield break; }
            // the herald stands as the NOTICE BOARD (milestone 8a; the owner on round 3's shot 05: "didnt we design a sign post/message board looking thing for this?"); the tanner and the
            // huntmaster, out of every frame, stay signs. The board's face looks to -z (the hand-over), so its +z is turned along fwd, away from the player.
            GameObject boardPrefab = NoticeBoardPrefab.Prefab;
            Check(boardPrefab != null && NoticeBoardPrefab.Built == "art", "S0 the notice board's prefab is there, built from its art, to stand as the herald", $"prefab {(boardPrefab != null ? boardPrefab.name : "missing")}, built from {NoticeBoardPrefab.Built} {NoticeBoardPrefab.Warning}");
            if (boardPrefab == null) yield break;
            string[] ids = { RbHerald, RbTanner, RbHuntmaster };
            string[] roles = { "Herald", "Tanner", "Huntmaster" };
            string[] names = { "Sigrid the Herald", "Tilda the Tanner", "Brann the Huntmaster" };
            Vector3[] at = { OnGround(site), OnGround(standAt - fwd * 6f + right * 2.2f), OnGround(standAt - fwd * 6f - right * 2.2f) };
            SsStand(standAt, site, 8f);
            var zdos = new List<ZDO>();
            var said = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                GameObject go = i == 0 ? UnityEngine.Object.Instantiate(boardPrefab, at[i], Quaternion.LookRotation(fwd)) : UnityEngine.Object.Instantiate(prefab, at[i], Quaternion.LookRotation(fwd));
                st.Pieces.Add(go);
                yield return null;
                ZDO zdo = go.GetComponent<ZNetView>()?.GetZDO();
                zdos.Add(zdo);
                if (zdo == null) continue;
                said.Add(RbRun($"quest_bindzdo {zdo.m_uid.UserID.ToString(IC)} {zdo.m_uid.ID.ToString(IC)} {ids[i]} {roles[i]} meadowstead {names[i]}"));
                st.BoundIds.Add(ids[i]);
            }
            var store = QuestServer.Session.Disk.Store;
            yield return WaitFor(() => ids.All(id => store.BoundGivers.ContainsKey(id)), 8f);
            bool bound = waitOk && zdos.All(z => z != null);
            yield return WaitFor(() => zdos[0] != null && GiverClient.IdOfZdo(zdos[0].m_uid.UserID, zdos[0].m_uid.ID) == RbHerald && GiverClient.HasWork(RbHerald)
                                       && zdos[1] != null && GiverClient.IdOfZdo(zdos[1].m_uid.UserID, zdos[1].m_uid.ID) == RbTanner && GiverClient.HasWork(RbTanner), 25f);
            bool tableKnows = waitOk;
            Check(bound && tableKnows, "S0 the notice board and two signs are bound as the herald, the tanner and the huntmaster and this client's table knows the herald and the tanner have work",
                $"the board and {prefabName} x2; the console said {string.Join(" | ", said)}; stored {store.BoundGivers.Keys.Count(k => ids.Contains(k))} of 3; table: herald work {GiverClient.HasWork(RbHerald)}, tanner work {GiverClient.HasWork(RbTanner)}");
            if (!bound || !tableKnows) yield break;
            GameObject heraldSign = st.Pieces[0];
            ZDOID heraldId = zdos[0].m_uid;

            // ================================================================================================================ 05: the notice board under the crosshair
            if (SsWanted(5))
            {
            // retaken "easier to see" (owner, 2026-12-14): bare ground under and before the sign (no grass), the player and the camera nearer, the sign about SignWantPx high on the screen
            Vector3 standNear = site - fwd * Mathf.Clamp(flatAhead * 0.6f, 1.3f, flatAhead);
            yield return SsBareGround(site, standNear, fwd);
            string bareNote = ssBareNote;
            SsHideMe(st, true);   // the character's body is not in front of the sign: the camera sits behind the eye, the sign is ahead of the player (as AwayFromHome's S shots do)
            SsStand(standNear, site, 8f);
            yield return Sec(1.0f);
            yield return SsFitSign(st, heraldSign);
            yield return TgAimOn(heraldSign, heraldId);
            yield return SsFitSign(st, heraldSign);
            yield return TgAimOn(heraldSign, heraldId);
            string aimNote = tgAimNote;
            string verb = QuestingQuestAPI.UseVerb(RbHerald) ?? "", line = QuestingQuestAPI.HoverLine(RbHerald) ?? "";
            yield return WaitFor(() => verb.Length > 0 && line.Length > 0 && SsHud().Contains(verb) && SsHud().Contains(line), 6f);
            SsSpec sp5 = SsSpecs[4];
            // the retry: the windows shut, the creatures that wandered in gone, the character stood where it was and hidden, the camera ray put on the sign again, the crosshair line waited for
            IEnumerator Re05(int tryNo)
            {
                yield return SsRestageBase(st, "English", true);
                SsHideMe(st, true);
                yield return SsBareGround(site, standNear, fwd);
                bareNote = ssBareNote;
                SsStand(standNear, site, 8f);
                yield return Sec(1.0f);
                yield return SsFitSign(st, heraldSign);
                yield return TgAimOn(heraldSign, heraldId);
                yield return SsFitSign(st, heraldSign);
                yield return TgAimOn(heraldSign, heraldId);
                aimNote = tgAimNote;
                verb = QuestingQuestAPI.UseVerb(RbHerald) ?? "";
                line = QuestingQuestAPI.HoverLine(RbHerald) ?? "";
                yield return WaitFor(() => verb.Length > 0 && line.Length > 0 && SsHud().Contains(verb) && SsHud().Contains(line), 6f);
            }
            yield return SsTake(sp5, f =>
            {
                string hover = SsHud();
                bool onIt = TgHoverIs(heraldId);
                bool shows = verb.Length > 0 && line.Length > 0 && hover.Contains(verb) && hover.Contains(line);
                byte kind = GiverClient.KindOf(RbHerald);
                Vector3 eye = p.m_eye.position;
                float dist = Vector3.Distance(eye, TgCenter(heraldSign));
                Rect sr = SsSignScreen(heraldSign);
                var crop = new Rect(Screen.width / 2f - 460f, Screen.height / 2f - 190f, 920f, 440f);
                float share = crop.width * crop.height > 0f ? sr.width * sr.height / (crop.width * crop.height) : 0f;
                bool inside = sr.width > 0f && sr.xMin >= crop.xMin && sr.xMax <= crop.xMax && sr.yMin >= crop.yMin - 20f && sr.yMax <= crop.yMax + 20f;
                bool signOk = sr.width > 0f && sr.height >= 0.3f * crop.height && sr.height <= 0.9f * crop.height && share >= 0.06f && share <= 0.6f && inside;
                string signSaid = sr.width > 0f ? $"the sign is {sr.width:0} x {sr.height:0} px at {sr.xMin:0},{sr.yMin:0} on the screen: {sr.height / crop.height * 100f:0} per cent of the frame's height, {share * 100f:0} per cent of its area, inside it {inside} (wanted about {SignWantPx:0} px high)" : "the sign is not on the screen";
                string bareSaid = SsGroundBare(heraldSign, out int bareCount, out int bareTotal);
                // Cleared ground matters for a low sign that grass can cover. The notice board (2.6 m) stands above any grass, so for it the line of sight and the
                // foliage counts below decide (runs 20261214-091312 and -093332: the board stood clear, 0 of 14 points were cleared ground, and the check failed).
                bool tallSubject = heraldSign != null && heraldSign.GetComponent<NoticeBoard>() != null;
                bool groundOk = tallSubject || (bareTotal > 0 && bareCount >= bareTotal * 0.8f);
                if (tallSubject) bareSaid = "the notice board stands above the grass (cleared ground not required); " + bareSaid;
                Camera cm = Utils.GetMainCamera();
                string blockers = cm != null ? SsLineBlockers(cm.transform.position, TgCenter(heraldSign), 1.0f, out int seenLeaves0) : "no camera";
                int seenLeaves = cm != null ? SsFoliageNear(cm.transform.position, Vector3.Distance(cm.transform.position, TgCenter(heraldSign)) + 5f).Count : 0;
                int leaves = SsFoliageNear(TgCenter(heraldSign), 4f).Count;
                var l = new List<SsCheck>
                {
                    Ck("the crosshair is on the notice board (the game's own hover)", onIt, aimNote),
                    Ck("the object is the notice board, drawn from its art, with its own name first in the crosshair line", heraldSign.GetComponent<NoticeBoard>() != null && NoticeBoardPrefab.Built == "art" && hover.StartsWith(QText.L(NoticeBoardRules.NameKey), StringComparison.Ordinal), $"NoticeBoard {heraldSign.GetComponent<NoticeBoard>() != null}, built from {NoticeBoardPrefab.Built}; the line starts '{hover.Split('\n')[0]}'"),
                    Ck("the crosshair line carries the board's name, the use word and the work line", shows, $"the line reads '{hover.Replace("\n", " | ")}'; wanted '{verb}' and '{line}' (English file: '{en["qst_giver_verb_quests"]}' and '{en["qst_giver_hover_offer"]}')"),
                    Ck("the use word and the work line are the English file's", verb == en["qst_giver_verb_quests"] && line == en["qst_giver_hover_offer"], $"'{verb}' / '{line}'"),
                    Ck("a quest is on offer (the server's kind for this giver is Offer)", kind == GiverKind.Offer, $"kind {kind} (1 offer)"),
                    Ck("close enough to use: inside the use reach from the eye", dist <= p.m_maxInteractDistance + 0.8f, $"{dist:0.0} m from the eye to the sign's middle, reach {p.m_maxInteractDistance:0.0} m (to the nearest point)"),
                    Ck("no window and no pinned panel over the hover text", !QuestWindows.WindowOpen && PanelRect().width <= 0f, $"a quest window open {QuestWindows.WindowOpen}; pinned panel {PanelRect().width:0} px wide"),
                    Ck("no creature in view", SsCreaturesInView(80f).Length == 0, SsCreaturesInView(80f).Length == 0 ? "none in the 80 m ahead" : SsCreaturesInView(80f)),
                    Ck("the sign covers a sensible share of the frame: it stands 0.3 to 0.9 as high as the 920 x 440 frame, wholly inside it, and covers 6 to 60 per cent of it", signOk, signSaid),
                    Ck("grass does not hide the sign: the ground under it and on the way to the camera is cleared ground (no grass drawn), and no bush, tree or leaves stand in the line from the camera or within 4 m of the sign (the helpers of shot 04)",
                        groundOk && blockers.Length == 0 && leaves == 0, $"{bareCount} of {bareTotal} sampled points are cleared ground ({bareSaid}); {(blockers.Length == 0 ? $"the line is clear ({seenLeaves} foliage object(s) looked at)" : "BLOCKED: " + blockers)}; {leaves} foliage object(s) within 4 m of the sign; staged: {bareNote}"),
                };
                return l;
            }, () => new Rect(Screen.width / 2f - 460f, Screen.height / 2f - 190f, 920f, 440f), 0f, 0f,
                "the notice board (the mod's own prefab; phase B places one with quest_board_place) bound as the herald by the console (quest_bindzdo) inside the use reach, on ground cleared of grass; the camera ray aimed at it (TgAimOn); the character's body hidden so it is not in front of the board; midday, clear weather; the frame is cut to the middle 920 x 440 round the crosshair so the hover text keeps its size", true,
                restage: Re05, retryCost: 20f, restageDoes: "windows shut, creatures near removed, the character stood again in front of the board and hidden, the camera ray aimed at the board again (TgAimOn) and the crosshair line waited for");
            yield return SsBoardPlaced(st, heraldSign, site, fwd);
            SsHideMe(st, false);
            if (GameCamera.instance != null && st.CamSet) GameCamera.instance.m_distance = st.WasDistance;   // shot 04 sets its own
            }

            // ================================================================================================================ 03: the tanner's offer in German
            if (SsWanted(3))
            {
            SsStand(standAt, site, 8f);
            loc.SetLanguage("German");
            yield return null;
            yield return Sec(0.5f);
            Dictionary<string, string> de = RbFileWords("German");
            bool germanOn = QText.Language == "German" && de != null;
            yield return RbTalkTo(RbTanner);
            bool tannerOpen = rbTalkOk;
            yield return WaitFor(() => RbDialog(server.DialogJson())?.Entries.Any(e => e.QuestId == RbHidesQuest && e.State == "offer") == true, 8f);
            SsSpec sp3 = SsSpecs[2];
            // the retry: the windows shut, the language set to German again, the character stood again, the tanner's window opened again on the offer
            IEnumerator Re03(int tryNo)
            {
                yield return SsRestageBase(st, "German", true);
                SsStand(standAt, site, 8f);
                de = RbFileWords("German");
                yield return RbTalkTo(RbTanner);
                yield return WaitFor(() => RbDialog(server.DialogJson())?.Entries.Any(e => e.QuestId == RbHidesQuest && e.State == "offer") == true, 8f);
            }
            if (!germanOn || !tannerOpen) Log($"shots: {sp3.Id}: the game is in {QText.Language} (wanted German), the German file {(de != null ? "is" : "is not")} known, the tanner's window opened {tannerOpen}; the shot is taken anyway so that it can be retried");
            {
                yield return SsTake(sp3, f =>
                {
                    QuestDialog d = RbDialog(server.DialogJson());
                    DialogEntry e = d?.Entries.FirstOrDefault(x => x.QuestId == RbHidesQuest);
                    string rewards = e != null ? QuestText.RewardsLine(e.Rewards, true) : "";
                    string rewardDrawn = QuestText.Say("qst_reward_line", rewards);
                    string enAccept = en["qst_accept"], enDecline = en["qst_decline"];
                    var l = new List<SsCheck>
                    {
                        Ck("the game's language is German and the tanner's window is open on an offer", QText.Language == "German" && QuestWindows.DialogWindow.IsOpen && e != null && e.State == "offer", $"language {QText.Language}; window open {QuestWindows.DialogWindow.IsOpen}; the server's dialog is for '{d?.NpcId}', entry state {e?.State}"),
                        Ck("the German Accept and Decline buttons are drawn", SsHas(f, de["qst_accept"]) && SsHas(f, de["qst_decline"]), $"wanted '{de["qst_accept"]}' and '{de["qst_decline"]}'; drawn: {SsDrawnList(f)}"),
                        Ck("the German Close button is drawn", SsHas(f, de["qst_ui_close"]), $"wanted '{de["qst_ui_close"]}'"),
                        Ck("the reward line is drawn in German (the file's 'Reward' word with the engine's own item name)", SsHas(f, rewardDrawn) && rewardDrawn != RbFill(en["qst_reward_line"], rewards), $"wanted '{rewardDrawn}'"),
                        Ck("the quest's own title and story are drawn as written (the starter set is English)", e != null && SsHas(f, e.Title) && SsHas(f, e.Text), $"title '{e?.Title}'"),
                        Ck("no English Accept or Decline and no bare token is drawn", !f.Drawn.Contains(enAccept) && !f.Drawn.Contains(enDecline) && !f.Drawn.Any(s => s.IndexOf("qst_", StringComparison.Ordinal) >= 0), $"{f.Drawn.Count} labels painted"),
                        Fyi("the footer line is drawn in German", SsHas(f, de["qst_ui_footer"]), $"wanted '{de["qst_ui_footer"]}'; it may be drawn by the frame's own routine, which the paint capture does not always see"),
                        Ck("the paint capture saw the window being drawn", f.PaintAlive, $"{f.Drawn.Count} different labels and buttons painted"),
                        Ck("no other window and no pinned panel over it", !QuestWindows.JournalWindow.IsOpen && PanelRect().width <= 0f, $"journal open {QuestWindows.JournalWindow.IsOpen}; pinned panel {PanelRect().width:0} px wide"),
                    };
                    return l;
                }, () => QuestWindows.DialogWindow.Rect, 28f, 0f,
                    "the game's language set to German the way the settings do it (Localization.SetLanguage); the tanner's window opened by quest_talk (the host's console stand-in for the use key) while the tanner has the hides on offer; midday, clear weather", true,
                    restage: Re03, retryCost: 25f, restageDoes: "windows shut, creatures near removed, the language set to German again, the character stood again, the German file read again, the tanner's window opened again on the offer");
            }
            loc.SetLanguage(st.OriginalLanguage);
            yield return null;
            yield return Sec(0.4f);
            yield return SsCloseWindows();
            }

            // What the shots asked for need (-ShotsOnly): the boars' quest (06, 01, 07, 08), the hides' (02, 01), the kills (01, 07, 08).
            bool needBoars = SsWanted(6) || SsWanted(1) || SsWanted(7) || SsWanted(8), needHides = SsWanted(2) || SsWanted(1), needKills = SsWanted(1) || SsWanted(7) || SsWanted(8);
            bool boarsOn = false, hidesOn = false;
            if (needBoars)
            {
            // ================================================================================================================ the herald's news, end to end (R3's way), so the huntmaster offers the boars
            int coins0 = RbHave(RbCoins);
            yield return RbTalkTo(RbHerald);
            server.Accept(RbTalkQuest);
            yield return WaitFor(() => RbRec()?.Active.ContainsKey(RbTalkQuest) == true, 8f);
            bool newsOn = waitOk;
            yield return RbTalkTo(RbHuntmaster);
            yield return WaitFor(() => RbDialog(server.DialogJson())?.Entries.Any(e => e.QuestId == RbTalkQuest && e.State == "report") == true, 8f);
            bool newsReport = waitOk;
            server.TurnIn(RbTalkQuest, 0);   // what the window's Complete button sends; the take request and the rewards follow on the channel
            yield return WaitFor(() => RbHave(RbCoins) == coins0 + 10 && RbRec() != null && RbRec().Grants.Count == 0 && RbRec().Done.ContainsKey(RbTalkQuest), 20f);
            bool newsPaid = waitOk;
            Check(newsOn && newsReport && newsPaid, "S0 the herald's news quest is played to its end through the doors a player has, so the huntmaster offers the boars (setup for shot 06)",
                $"accepted {newsOn}, the huntmaster's window showed 'report' {newsReport}, paid 10 Coins {newsPaid} (Coins {coins0} -> {RbHave(RbCoins)})");
            if (!newsPaid) yield break;

            // ================================================================================================================ 06: the huntmaster's offer of the boars (English)
            SsSpec sp6 = SsSpecs[5];
            if (SsWanted(6))
            {
            yield return RbTalkTo(RbHuntmaster);
            yield return WaitFor(() => RbDialog(server.DialogJson())?.Entries.Any(e => e.QuestId == RbBoarsQuest && e.State == "offer") == true, 10f);
            // the retry: the windows shut, English, the character stood again, the huntmaster's window opened again on the boars' offer
            IEnumerator Re06(int tryNo)
            {
                yield return SsRestageBase(st, "English", true);
                SsStand(standAt, site, 8f);
                yield return RbTalkTo(RbHuntmaster);
                yield return WaitFor(() => RbDialog(server.DialogJson())?.Entries.Any(e => e.QuestId == RbBoarsQuest && e.State == "offer") == true, 10f);
            }
            yield return SsTake(sp6, f =>
            {
                QuestDialog d = RbDialog(server.DialogJson());
                DialogEntry e = d?.Entries.FirstOrDefault(x => x.QuestId == RbBoarsQuest);
                string rewards = e != null ? QuestText.RewardsLine(e.Rewards, true) : "";
                QuestObjective o = e?.Objectives.FirstOrDefault();
                var l = new List<SsCheck>
                {
                    Ck("the huntmaster's window is open on the boars, offered, in English", QText.Language == "English" && QuestWindows.DialogWindow.IsOpen && d?.NpcId == RbHuntmaster && e != null && e.State == "offer", $"language {QText.Language}; window open {QuestWindows.DialogWindow.IsOpen}; entries {RbEntries(d)}"),
                    Ck("the title, the story and the step with its count are drawn", e != null && o != null && SsHas(f, e.Title) && SsHas(f, e.Text) && SsHas(f, QuestText.Count(o)) && SsHas(f, o.Label.Length > 0 ? o.Label : o.Id), $"title '{e?.Title}'; step '{o?.Label}' {(o != null ? QuestText.Count(o) : "")}"),
                    Ck("the coin and skill rewards are drawn (one reward line)", e != null && e.Rewards.Count >= 2 && SsHas(f, QuestText.Say("qst_reward_line", rewards)), $"wanted '{QuestText.Say("qst_reward_line", rewards)}'"),
                    Ck("Accept and Decline are drawn", SsHas(f, en["qst_accept"]) && SsHas(f, en["qst_decline"]), $"wanted '{en["qst_accept"]}' and '{en["qst_decline"]}'"),
                    Ck("the paint capture saw the window being drawn", f.PaintAlive, $"{f.Drawn.Count} different labels and buttons painted"),
                    Ck("no other window and no pinned panel over it", !QuestWindows.JournalWindow.IsOpen && PanelRect().width <= 0f, $"journal open {QuestWindows.JournalWindow.IsOpen}; pinned panel {PanelRect().width:0} px wide"),
                    Ck("not the delivery quest of shot 02", e != null && e.QuestId != RbHidesQuest, e?.QuestId),
                };
                return l;
            }, () => QuestWindows.DialogWindow.Rect, 28f, 0f,
                "the herald's news quest played to its end first (accept, talk, hand in: the huntmaster's own offer needs it); the huntmaster's window opened by quest_talk; English, midday", true,
                restage: Re06, retryCost: 20f, restageDoes: "windows shut, creatures near removed, English, the character stood again, the huntmaster's window opened again on the boars' offer");
            }
            server.Accept(RbBoarsQuest);
            yield return WaitFor(() => RbRec()?.Active.ContainsKey(RbBoarsQuest) == true, 8f);
            boarsOn = waitOk;
            yield return SsCloseWindows();
            }

            // ================================================================================================================ 02: the tanner's window with five of five hides
            if (needHides)
            {
            yield return RbTalkTo(RbTanner);
            server.Accept(RbHidesQuest);
            yield return WaitFor(() => RbRec()?.Active.ContainsKey(RbHidesQuest) == true, 8f);
            hidesOn = waitOk;
            inv.AddItem("DeerHide", 5, 1, 0, 0L, "", false);   // TEST-ONLY SETUP: five deer hides in the pack (R4's way)
            yield return Sec(0.4f);
            yield return RbTalkTo(RbTanner);
            yield return WaitFor(() => RbDialog(server.DialogJson())?.Entries.Any(e => e.QuestId == RbHidesQuest && e.State == "report" && e.AllObjectivesDone) == true, 20f);
            }
            SsSpec sp2 = SsSpecs[1];
            // the retry: the windows shut, English, five hides in the pack again, the tanner's window opened again on the ready hand-in
            IEnumerator Re02(int tryNo)
            {
                yield return SsRestageBase(st, "English", true);
                SsStand(standAt, site, 8f);
                int have = RbHave(RbHide);
                if (have < 5) { inv.AddItem("DeerHide", 5 - have, 1, 0, 0L, "", false); yield return Sec(0.4f); }
                yield return RbTalkTo(RbTanner);
                yield return WaitFor(() => RbDialog(server.DialogJson())?.Entries.Any(e => e.QuestId == RbHidesQuest && e.State == "report" && e.AllObjectivesDone) == true, 20f);
            }
            if (SsWanted(2)) yield return SsTake(sp2, f =>
            {
                QuestDialog d = RbDialog(server.DialogJson());
                DialogEntry e = d?.Entries.FirstOrDefault(x => x.QuestId == RbHidesQuest);
                QuestObjective o = e?.Objectives.FirstOrDefault();
                string rewards = e != null ? QuestText.RewardsLine(e.Rewards, true) : "";
                var l = new List<SsCheck>
                {
                    Ck("the tanner's window is open on the hides, ready, every step done", QText.Language == "English" && QuestWindows.DialogWindow.IsOpen && d?.NpcId == RbTanner && e != null && e.State == "report" && e.AllObjectivesDone, $"language {QText.Language}; window open {QuestWindows.DialogWindow.IsOpen}; entries {RbEntries(d)}; all done {e?.AllObjectivesDone}"),
                    Ck("the step reads five of five hides", o != null && o.Have == 5 && o.Need == 5 && o.Done && SsHas(f, QuestText.Count(o)), o != null ? $"'{o.Label}' {QuestText.Count(o)} (done {o.Done}); the pack holds {RbHave(RbHide)} hides" : "no step"),
                    Ck("the reward line shows 40 coins", e != null && rewards.Contains("40") && SsHas(f, QuestText.Say("qst_reward_line", rewards)), $"wanted '{QuestText.Say("qst_reward_line", rewards)}'"),
                    Ck("the Complete button is drawn and the window counts it ready", SsHas(f, en["qst_complete"]) && e != null && e.AllObjectivesDone, $"wanted '{en["qst_complete"]}'; the button is enabled when every step is done (QuestWindows.LayEntry: e.AllObjectivesDone)"),
                    Ck("the 'ready to hand in' tag and the title are drawn", e != null && SsHas(f, e.Title) && SsHas(f, QuestText.Say("qst_ready_to_hand_in")), $"'{QuestText.Say("qst_ready_to_hand_in")}'"),
                    Ck("the paint capture saw the window being drawn", f.PaintAlive, $"{f.Drawn.Count} different labels and buttons painted"),
                    Ck("no other window and no pinned panel over it", !QuestWindows.JournalWindow.IsOpen && PanelRect().width <= 0f, $"journal open {QuestWindows.JournalWindow.IsOpen}; pinned panel {PanelRect().width:0} px wide"),
                };
                return l;
            }, () => QuestWindows.DialogWindow.Rect, 28f, 0f,
                "the tanner's quest accepted, five deer hides added to the pack (Inventory.AddItem, as R4), the window opened by quest_talk, the shot taken BEFORE Complete is pressed; English, midday", true,
                restage: Re02, retryCost: 20f, restageDoes: "windows shut, creatures near removed, English, the character stood again, the pack topped up to five hides, the tanner's window opened again on the ready hand-in");
            yield return SsCloseWindows();
            // The hero wants the delivery part done: 2 of 5. TEST-ONLY SETUP: three of the five hides taken back out of the pack.
            if (SsWanted(1)) { inv.RemoveItem(RbHide, 3); yield return Sec(0.4f); }

            // ================================================================================================================ the boars: three real kills, credited by the server
            if (needKills)
            {
            Vector3 killAt = site + fwd * 10f;
            int boarsHave0 = SsObj(RbBoarsQuest)?.Have ?? -1;
            var killNote = new List<string>();
            GameObject boarPrefab = ZNetScene.instance.GetPrefab("Boar");
            for (int k = 0; k < 3 && boarPrefab != null; k++)
            {
                int want = boarsHave0 + k + 1;
                GameObject boar = UnityEngine.Object.Instantiate(boarPrefab, OnGround(killAt + right * (k - 1) * 3f) + Vector3.up * 0.2f, Quaternion.LookRotation(-fwd));
                st.Boars.Add(boar);
                yield return Sec(0.6f);
                Character ch = boar != null ? boar.GetComponent<Character>() : null;
                if (ch == null) { killNote.Add($"boar {k + 1}: no Character"); continue; }
                var hit = new HitData();
                hit.m_damage.m_damage = 99999f;
                hit.m_point = boar.transform.position + Vector3.up;
                hit.m_dir = fwd;
                hit.SetAttacker(p);   // the player is the attacker: the game's own flag on the creature (Character.cs:2288-2296) is what the server reads
                ch.Damage(hit);
                yield return WaitFor(() => boar == null || !boar || ch.IsDead(), 8f);
                yield return WaitFor(() => (SsObj(RbBoarsQuest)?.Have ?? 0) >= want, 25f);
                killNote.Add($"boar {k + 1}: died {!(boar != null && boar) || ch.IsDead()}, count now {SsObj(RbBoarsQuest)?.Have}");
            }
            int boarsHave = SsObj(RbBoarsQuest)?.Have ?? -1;
            Check(boarsOn && (!needHides || hidesOn) && boarsHave == boarsHave0 + 3 && boarsHave == 3 && (!SsWanted(1) || RbHave(RbHide) == 2),
                "S0 three boars struck down with the player as the attacker are credited by the server: the hunt stands at 3 of 5, the delivery at 2 of 5 hides (setup for shot 01)",
                $"{string.Join("; ", killNote)}; the journal's hunt {boarsHave}/{SsObj(RbBoarsQuest)?.Need} (was {boarsHave0}); the pack holds {RbHave(RbHide)} deer hides; the delivery step reads {SsObj(RbHidesQuest)?.Have}/{SsObj(RbHidesQuest)?.Need}");
            }

            // ================================================================================================================ 01: the hero. The pieces go first (nothing stands in the meadow but the hunter).
            if (SsWanted(1))
            {
            foreach (string id in st.BoundIds.ToList()) { RbRun("quest_unbind " + id); }
            st.BoundIds.Clear();
            foreach (GameObject go in st.Pieces) { try { if (go != null) ZNetScene.instance.Destroy(go); } catch { } }
            st.Pieces.Clear();
            foreach (GameObject b in st.Boars) { try { if (b != null) ZNetScene.instance.Destroy(b); } catch { } }
            st.Boars.Clear();
            // TEST-ONLY SETUP: both quests pinned, as a tick in the journal does (QuestWindows.TogglePin).
            foreach (string q in new[] { RbBoarsQuest, RbHidesQuest })
                if (!QuestPins.IsPinned(q)) { QuestWindows.TogglePin(q); st.PinnedByMe.Add(q); }
            yield return WaitFor(() => QuestWindows.PinnedBlocks.Count == 2 && (SsObj(RbBoarsQuest)?.Have ?? 0) == 3 && (SsObj(RbHidesQuest)?.Have ?? 0) == 2, 20f);
            SsStand(standAt - fwd * 1f, standAt + fwd * 8f, 10f);   // facing away from the temple, the camera behind
            yield return Sec(1.5f);
            SsSpec sp1 = SsSpecs[0];
            // the retry: the windows and the map shut, English, the creatures that wandered in gone and the ground round the hunter cleared again, both quests pinned again, the hunter stood again and the panel waited for
            IEnumerator Re01(int tryNo)
            {
                yield return SsRestageBase(st, "English", true);
                SsClearAround(p.transform.position, 14f, null);
                foreach (string q in new[] { RbBoarsQuest, RbHidesQuest })
                    if (!QuestPins.IsPinned(q)) { QuestWindows.TogglePin(q); if (!st.PinnedByMe.Contains(q)) st.PinnedByMe.Add(q); }
                yield return WaitFor(() => QuestWindows.PinnedBlocks.Count == 2 && (SsObj(RbBoarsQuest)?.Have ?? 0) == 3 && (SsObj(RbHidesQuest)?.Have ?? 0) == 2, 20f);
                SsStand(standAt - fwd * 1f, standAt + fwd * 8f, 10f);
                yield return Sec(1.5f);
            }
            yield return SsTake(sp1, f =>
            {
                List<TrackerBlock> blocks = QuestWindows.PinnedBlocks;
                TrackerBlock hunt = blocks.FirstOrDefault(b => b.Id == RbBoarsQuest), deliver = blocks.FirstOrDefault(b => b.Id == RbHidesQuest);
                QuestObjective ho = hunt?.Objectives.FirstOrDefault(), dobj = deliver?.Objectives.FirstOrDefault();
                Rect r = PanelRect();                          // this mod's own readout, else the box the claiming host drew the pinned quests in
                string owner = QuestingQuestAPI.PinnedOwner;   // a host (VikingOS) that hosts the pinned quests, or null
                Rect own = QuestTrackerReadout.LastRect;
                string drawnBy = PanelDrawnBy();
                ssDrawnByNow = drawnBy;
                bool inView = SsPlayerInView(out string where);
                string creatures = SsCreaturesInView(80f);
                var l = new List<SsCheck>
                {
                    Ck("two quests are pinned: the hunt with its count part filled, the delivery", blocks.Count == 2 && ho != null && ho.Kind == "kill" && ho.Have == 3 && ho.Need == 5 && dobj != null && dobj.Kind == "collect" && dobj.Need == 5 && dobj.Have == 2,
                        $"{blocks.Count} block(s): hunt {(ho != null ? $"{ho.Kind} {QuestText.Count(ho)}" : "-")}, delivery {(dobj != null ? $"{dobj.Kind} {QuestText.Count(dobj)}" : "-")}"),
                    owner == null
                        ? Ck("the pinned panel is on the screen at the right edge, drawn by this mod's own readout (no host holds the claim)", r.width > 0f && r.xMax > Screen.width * 0.9f && r.xMax <= Screen.width, $"panel {r.x:0},{r.y:0} {r.width:0}x{r.height:0} of {Screen.width}x{Screen.height}; drawn by {drawnBy}")
                        : Ck($"the pinned panel is on the screen, drawn by the host {owner} (it holds the claim; this mod's own readout stands down)", own.width <= 0f && r.width > 0f && r.xMin >= 0f && r.yMin >= 0f && r.xMax <= Screen.width + 1f && r.yMax <= Screen.height + 1f,
                            $"this mod's own readout {own.width:0}x{own.height:0}; the box {owner} drew the pinned quests in: {r.x:0},{r.y:0} {r.width:0}x{r.height:0} of {Screen.width}x{Screen.height} ({HostPanelWatch.Calls} DrawPinned call(s) seen); drawn by {drawnBy}{(HostPanelWatch.Problem != null ? "; watch problem: " + HostPanelWatch.Problem : "")}"),
                    Ck("both titles and the 3/5 and 2/5 counts are drawn on the panel", hunt != null && deliver != null && ho != null && dobj != null && SsHas(f, hunt.Title) && SsHas(f, deliver.Title) && SsHas(f, QuestText.Count(ho)) && SsHas(f, QuestText.Count(dobj)),
                        $"'{hunt?.Title}' / '{deliver?.Title}'; {f.Drawn.Count} labels painted"),
                    Ck("the paint capture saw the panel being drawn", f.PaintAlive, $"{f.Drawn.Count} different labels painted"),
                    Ck("the HUD is on and no quest window, map or menu is open", !Hud.IsUserHidden() && !QuestWindows.WindowOpen && !Minimap.IsOpen() && !Menu.IsVisible(), $"HUD hidden {Hud.IsUserHidden()}; a quest window {QuestWindows.WindowOpen}; the large map {Minimap.IsOpen()}"),
                    Ck("the player is in the frame, drawn, a few metres from the camera", inView, where),
                    Ck("no creature in view, nothing but meadow round the hunter", creatures.Length == 0 && SsSolidNear(p.transform.position, 8f) == 0, creatures.Length == 0 ? $"none; {SsSolidNear(p.transform.position, 8f)} solid collider(s) within 8 m" : creatures),
                };
                // The collect step's real count in what the host reads and draws (2026-12-14: the client counts its own pack into the documents, CollectCounts), and the host's own log.
                string apiJson = QuestingQuestAPI.GetJournalJson() ?? "";
                JournalQuest apiHides = RbJournal(apiJson)?.Find(RbHidesQuest);
                QuestObjective apiObj = apiHides?.Objectives.FirstOrDefault(o2 => o2.Kind == "collect");
                int inPack = RbHave(RbHide);
                bool apiCounts = apiObj != null && apiObj.Need == 5 && apiObj.Have == inPack && inPack == 2 && !apiObj.Done && apiJson.IndexOf("\"item\"", StringComparison.Ordinal) >= 0;
                string drawnCount = dobj != null ? QuestText.Count(dobj) : "";
                if (owner != null)
                {
                    int hostWarn; string hostWarnSays;
                    lock (ssHostLog.Lines) { hostWarn = ssHostLog.Lines.Count; hostWarnSays = hostWarn == 0 ? "" : ": " + string.Join(" || ", ssHostLog.Lines.Take(3).Select(x => SsCut(x, 200)).ToArray()); }
                    l.Add(Ck($"the pinned quests the host {owner} draws show the collect step's real count: the delivery reads 2/5 with {inPack} hides in the pack, drawn on its panel, and GetJournalJson (what the host reads) says the same",
                        apiCounts && dobj != null && dobj.Have == inPack && drawnCount == "2/5" && SsHas(f, drawnCount),
                        $"the pack holds {inPack} hides; the panel's block says {drawnCount}; GetJournalJson: {(apiObj != null ? $"collect step {apiObj.Have}/{apiObj.Need} done {apiObj.Done}, item field {(apiJson.IndexOf("\"item\"", StringComparison.Ordinal) >= 0 ? "present" : "absent")}" : "no collect step of the hides quest")}; '{drawnCount}' among the {f.Drawn.Count} painted label(s) {SsHas(f, drawnCount)}"));
                    l.Add(Fyi($"a journal the host {owner} draws itself from GetJournalJson, if it draws one: its collect line is the document's", apiCounts, $"NOT ASSESSED by machine: the driver cannot tell a host's own journal from this mod's; the document it would read says the hides step is {(apiObj != null ? apiObj.Have + "/" + apiObj.Need : "absent")}"));
                    l.Add(Ck($"the host {owner} wrote no warning or error line while it read the documents and drew the panel (phase S so far)", hostWarn == 0, $"{hostWarn} warning/error line(s) from {owner} since phase S began{hostWarnSays}"));
                }
                else
                {
                    l.Add(Fyi("no host holds the pinned quests in this session: this mod drew them, and the host checks (the collect count in the host's panel, the host's log) do not apply", true,
                        $"VikingOS loaded {VikingOsLoaded()}; GetJournalJson's collect step {(apiObj != null ? apiObj.Have + "/" + apiObj.Need : "-")}{(VikingOsLoaded() ? "; VikingOS is loaded but did not claim the pinned quests" : "")}"));
                }
                return l;
            }, () => Rect.MinMaxRect(Mathf.Min(PanelRect().xMin, SsPlayerOnScreen().xMin), Mathf.Min(PanelRect().yMin, SsPlayerOnScreen().yMin),
                    Mathf.Max(PanelRect().xMax, SsPlayerOnScreen().xMax), Mathf.Max(PanelRect().yMax, SsPlayerOnScreen().yMax)), 70f, 16f / 9f,
                "two quests played through the doors a player has: the hunt accepted at the huntmaster with three boars struck down (credited by the server), the delivery accepted at the tanner with two hides held; both pinned as a tick in the journal does; the givers' signs taken away; the hunter alone in the open meadow at midday in clear weather; the frame is cut 16:9 round the panel and the hunter", true, 1.0f,
                restage: Re01, retryCost: 20f, restageDoes: "windows and map shut, creatures near removed, the ground round the hunter cleared again, both quests pinned again, the hunter stood again facing away from the temple, the panel waited for");
            }

            // ================================================================================================================ 07: the journal, Active tab, the boars picked and pinned
            if (SsWanted(7))
            {
            if (!QuestPins.IsPinned(RbBoarsQuest)) { QuestWindows.TogglePin(RbBoarsQuest); if (!st.PinnedByMe.Contains(RbBoarsQuest)) st.PinnedByMe.Add(RbBoarsQuest); }   // (shot 01 pins it too; alone, 07 does it)
            yield return SsOpenJournal(RbBoarsQuest);
            bool jOpen = ssJournalOk;
            SsSpec sp7 = SsSpecs[6];
            // the retry: the windows shut, English, the boars pinned again, the journal reopened on the Active tab with the boars picked
            IEnumerator Re07(int tryNo)
            {
                yield return SsRestageBase(st, "English", true);
                if (!QuestPins.IsPinned(RbBoarsQuest)) { QuestWindows.TogglePin(RbBoarsQuest); if (!st.PinnedByMe.Contains(RbBoarsQuest)) st.PinnedByMe.Add(RbBoarsQuest); }
                yield return SsOpenJournal(RbBoarsQuest);
                jOpen = ssJournalOk;
            }
            yield return SsTake(sp7, f =>
            {
                QuestJournal j = RbJournal(server.JournalJson());
                JournalQuest q = j?.Find(RbBoarsQuest);
                QuestObjective o = q?.Objectives.FirstOrDefault();
                string rewards = q != null ? QuestText.RewardsLine(q.Rewards, false) : "";
                Rect panel = PanelRect(), win = QuestWindows.JournalWindow.Rect;
                var l = new List<SsCheck>
                {
                    Ck("the journal is open, in English, on the Active tab, with the boars picked", QText.Language == "English" && QuestWindows.JournalWindow.IsOpen && !QuestWindows._showFinished && QuestWindows._selected == RbBoarsQuest && !QuestWindows.DialogWindow.IsOpen,
                        $"language {QText.Language}; open {QuestWindows.JournalWindow.IsOpen}; finished tab {QuestWindows._showFinished}; picked '{QuestWindows._selected}'"),
                    Ck("the quest is in progress with a step part filled", q != null && o != null && o.Have == 3 && o.Need == 5 && !o.Done && o.Fraction > 0.5f && o.Fraction < 0.7f, o != null ? $"'{o.Label}' {QuestText.Count(o)}, bar {o.Fraction:0.00} full" : "no quest"),
                    Ck("the quest's title, story, step and count, reward and giver are drawn", q != null && o != null && SsHas(f, q.Title) && SsHas(f, q.Text) && SsHas(f, QuestText.Count(o)) && SsHas(f, QuestText.Say("qst_reward_line", rewards)) && SsHas(f, QuestText.Plain(q.GiverName)),
                        $"'{q?.Title}'; giver '{q?.GiverName}' ({q?.GiverTown}); hand in to '{q?.TurnInName}'; reward '{rewards}'"),
                    Ck("the giver is shown by their display name, with no raw id in it (no 'word.word' id, not the giver's key) and no giver's key drawn anywhere", q != null && !SsIsRawId(q.GiverName) && SsRawIdDrawn(f).Length == 0,
                        $"giver '{q?.GiverName}' (raw id {SsIsRawId(q?.GiverName)}); hand in to '{q?.TurnInName}'; a drawn label holding a key: '{SsRawIdDrawn(f)}'"),
                    Ck("the Active and Finished tabs are drawn", j != null && SsHas(f, QuestText.Say("qst_tab_active", j.Active.Count + (j.MaxActive > 0 ? "/" + j.MaxActive : ""))) && SsHas(f, QuestText.Say("qst_tab_finished", j.Done.Count)), $"{j?.Active.Count} active, {j?.Done.Count} finished"),
                    Ck("the quest is pinned (a tick on it)", QuestPins.IsPinned(RbBoarsQuest), $"pinned {QuestPins.IsPinned(RbBoarsQuest)}"),
                    Ck("the pinned panel does not touch the window", panel.width <= 0f || !panel.Overlaps(win), $"panel {panel.x:0},{panel.y:0} {panel.width:0}x{panel.height:0}; window {win.x:0},{win.y:0} {win.width:0}x{win.height:0}"),
                    Ck("the paint capture saw the window being drawn", f.PaintAlive, $"{f.Drawn.Count} different labels and buttons painted"),
                };
                return l;
            }, () => QuestWindows.JournalWindow.Rect, 28f, 0f,
                "the hunt accepted and three boars struck down (the step bar three-fifths full); the quest pinned as a tick does; the journal opened through ToggleJournalFromOutside and the boars picked as a click on its row does; English, midday", true,
                restage: Re07, retryCost: 15f, restageDoes: "windows shut, creatures near removed, English, the boars pinned again, the journal reopened on the Active tab with the boars picked");
            if (!jOpen) Result("FAIL", "S0 the journal opened for shot 07", "the journal window did not open on the Active tab with the boars picked");
            }

            // ================================================================================================================ 08: the same in Japanese
            if (SsWanted(8))
            {
            yield return SsCloseWindows();
            loc.SetLanguage("Japanese");
            yield return null;
            yield return Sec(0.6f);
            Dictionary<string, string> ja = RbFileWords("Japanese");
            bool jaOn = QText.Language == "Japanese" && ja != null;
            SsSpec sp8 = SsSpecs[7];
            // the retry: the windows shut, the language set to Japanese again, the file read again, the boars pinned again, the journal reopened with the boars picked
            IEnumerator Re08(int tryNo)
            {
                yield return SsRestageBase(st, "Japanese", true);
                ja = RbFileWords("Japanese");
                if (!QuestPins.IsPinned(RbBoarsQuest)) { QuestWindows.TogglePin(RbBoarsQuest); if (!st.PinnedByMe.Contains(RbBoarsQuest)) st.PinnedByMe.Add(RbBoarsQuest); }
                yield return SsOpenJournal(RbBoarsQuest);
            }
            if (!jaOn) Log($"shots: {sp8.Id}: the game is in {QText.Language} (wanted Japanese), the Japanese file {(ja != null ? "is" : "is not")} known; the shot is taken anyway so that it can be retried");
            {
                yield return SsOpenJournal(RbBoarsQuest);
                yield return SsTake(sp8, f =>
                {
                    QuestJournal j = RbJournal(server.JournalJson());
                    JournalQuest q = j?.Find(RbBoarsQuest);
                    string active = RbFill(ja["qst_tab_active"], (j?.Active.Count ?? 0) + (j != null && j.MaxActive > 0 ? "/" + j.MaxActive : ""));
                    string finished = RbFill(ja["qst_tab_finished"], j?.Done.Count ?? 0);
                    string enActive = RbFill(en["qst_tab_active"], (j?.Active.Count ?? 0) + (j != null && j.MaxActive > 0 ? "/" + j.MaxActive : ""));
                    int script = f.Drawn.Count(s => s.Any(c => (c >= '぀' && c <= 'ヿ') || (c >= '一' && c <= '鿿')));
                    Rect panel = PanelRect(), win = QuestWindows.JournalWindow.Rect;
                    var l = new List<SsCheck>
                    {
                        Ck("the game is in Japanese, the journal is open on the Active tab with the boars picked", QText.Language == "Japanese" && QuestWindows.JournalWindow.IsOpen && !QuestWindows._showFinished && QuestWindows._selected == RbBoarsQuest, $"language {QText.Language}; open {QuestWindows.JournalWindow.IsOpen}; picked '{QuestWindows._selected}'"),
                        Ck("the tab names are the Japanese file's words, drawn", SsHas(f, active) && SsHas(f, finished) && active != enActive, $"wanted '{active}' and '{finished}'"),
                        Ck("the Close button is the Japanese word, drawn", SsHas(f, ja["qst_ui_close"]), $"wanted '{ja["qst_ui_close"]}'"),
                        Ck("Japanese script is drawn in several labels", script >= 4, $"{script} of {f.Drawn.Count} labels hold kana or kanji"),
                        Ck("no bare token (qst_...) and none of the English tab or Close words is drawn", !f.Drawn.Any(s => s.IndexOf("qst_", StringComparison.Ordinal) >= 0) && !SsHas(f, enActive) && !f.Drawn.Contains(en["qst_ui_close"]), $"{f.Drawn.Count} labels painted"),
                        Ck("the quest is picked and its step part filled", q != null && q.Objectives.Count > 0 && q.Objectives[0].Have == 3 && SsHas(f, QuestText.Plain(q.Title)), $"'{q?.Title}'"),
                        Ck("the giver is shown by their display name, with no raw id in it (no 'word.word' id, not the giver's key) and no giver's key drawn anywhere", q != null && !SsIsRawId(q.GiverName) && SsRawIdDrawn(f).Length == 0,
                            $"giver '{q?.GiverName}' (raw id {SsIsRawId(q?.GiverName)}); a drawn label holding a key: '{SsRawIdDrawn(f)}'"),
                        Ck("the paint capture saw the window being drawn", f.PaintAlive, $"{f.Drawn.Count} different labels and buttons painted"),
                        Ck("the pinned panel does not touch the window", panel.width <= 0f || !panel.Overlaps(win), $"panel {panel.x:0},{panel.y:0} {panel.width:0}x{panel.height:0}; window {win.x:0},{win.y:0} {win.width:0}x{win.height:0}"),
                        Fyi("no glyph is drawn as a box (tofu)", true, "NOT ASSESSED by machine: the words are drawn, whether every glyph is a letter and not a box is for the owner's eyes"),
                    };
                    return l;
                }, () => QuestWindows.JournalWindow.Rect, 28f, 0f,
                    "the game's language set to Japanese the way the settings do it; the journal opened and the boars picked as in shot 07; the quest's own title and story are the author's words (English) as written", true,
                    restage: Re08, retryCost: 20f, restageDoes: "windows shut, creatures near removed, the language set to Japanese again, the Japanese file read again, the boars pinned again, the journal reopened on the Active tab with the boars picked");
            }
            yield return SsCloseWindows();
            loc.SetLanguage(st.OriginalLanguage);
            yield return null;
            yield return Sec(0.5f);
            }

            // ================================================================================================================ 09 and 04: the treasure map's pin, the dig. Nothing is pinned to the screen for these.
            foreach (string q in st.PinnedByMe.ToList()) if (QuestPins.IsPinned(q)) QuestWindows.TogglePin(q);
            st.PinnedByMe.Clear();
            yield return Sec(0.5f);
            if (SsWanted(9) || SsWanted(4)) yield return STreasure(st, en);
        }

        // The first few labels painted, for a line that names them.
        static string SsDrawnList(SsFrame f) => f.Drawn.Count == 0 ? "nothing" : string.Join(" || ", f.Drawn.Where(s => s.Length > 0).Take(8).Select(s => "'" + (s.Length > 40 ? s.Substring(0, 40) + "..." : s) + "'"));

        static bool ssJournalOk;
        IEnumerator SsOpenJournal(string pick)
        {
            ssJournalOk = false;
            if (QuestWindows.DialogWindow.IsOpen) { QuestSources.Server.CloseDialog(); yield return WaitFor(() => !QuestWindows.DialogWindow.IsOpen, 5f); }
            if (!QuestWindows.JournalWindow.IsOpen)
            {
                QuestWindows.ToggleJournalFromOutside();
                yield return WaitFor(() => QuestWindows.JournalWindow.IsOpen, 8f);
            }
            QuestWindows._showFinished = false;   // the Active tab is the one a player starts on
            QuestWindows._selected = pick;        // the row a click on it picks
            yield return Sec(0.5f);
            ssJournalOk = QuestWindows.JournalWindow.IsOpen && QuestWindows._selected == pick && !QuestWindows._showFinished;
        }

        // ================================================================================================================ treasure: shot 09 (the map pin) and shot 04 (the chest just dug up)
        static TreasureChest ssChest;
        static bool ssChestStop;

        static int ssWatchEpoch;   // a new dig starts a new watcher; the old one stops at its next frame

        IEnumerator SsWatchChest(string id)
        {
            int epoch = ++ssWatchEpoch;
            float t0 = Time.realtimeSinceStartup;
            while (!ssChestStop && epoch == ssWatchEpoch && Time.realtimeSinceStartup - t0 < 300f)
            {
                try
                {
                    if (ssChest == null && TreasureServer._world != null && ZNetScene.instance != null && TreasureServer._world._chestZdo.TryGetValue(id, out ZDOID uid))
                    {
                        GameObject go = ZNetScene.instance.FindInstance(uid);
                        if (go != null) ssChest = go.GetComponent<TreasureChest>();
                    }
                }
                catch { }
                yield return null;
            }
        }

        IEnumerator STreasure(SsState st, Dictionary<string, string> en)
        {
            Player p = Player.m_localPlayer;
            Inventory inv = p.GetInventory();
            TreasureBook book = TreasureServer.Book;
            Minimap mm = Minimap.instance;
            string key = st.Key;
            ssChest = null;
            ssChestStop = false;
            if (SsWanted(4) && QuestConfig.TreasureGuardianScale != null)
            {
                st.WasGuardScale = QuestConfig.TreasureGuardianScale.Value;
                st.GuardScaleSet = true;
                QuestConfig.TreasureGuardianScale.Value = 0f;   // TEST-ONLY SETUP, see the note above shot 04
            }

            // the map: the admin's command (a numbered grant into the real pack), as T1
            st.TreasureUsed = true;
            int seq0 = RbRec()?.GrantSeq ?? 0;
            int maps0 = TgMaps(inv, 0);
            string said = TgRun("quest_treasure_give 0");
            yield return WaitFor(() => TgMaps(inv, 0) == maps0 + 1, 30f);
            bool arrived = waitOk;
            yield return WaitFor(() => { QE.CharacterRecord r = RbRec(); return r != null && r.Grants.Count == 0 && r.GrantSeq > seq0; }, 20f);
            MapRecord map = book.Maps.Where(m => m.Holder == key && m.Level == 0 && !m.Dug).OrderByDescending(m => m.Serial).FirstOrDefault();
            ItemDrop.ItemData mapItem = inv.GetAllItems().FirstOrDefault(i => TreasureItems.LevelOf(i) == 0);
            Check(arrived && map != null && mapItem != null, "S0 a Meadows treasure map is in the pack (the admin's command, a numbered grant), the server holds its record (setup for shots 09 and 04)",
                $"the console said: {said}; level 0 maps {maps0} -> {TgMaps(inv, 0)}; server record {(map != null ? $"{map.Id} spot {map.X:0},{map.Z:0}" : "none")}");
            if (map == null || mapItem == null) yield break;
            Vector3 spot = new Vector3(map.X, 0f, map.Z);
            spot.y = Ground(spot);

            // ---- 09: stand a good way off (the player's own place is not on the pin), let the ground round it be explored, read the map: the large map opens on the pin
            float water = ZoneSystem.instance.m_waterLevel;
            Vector3 far = spot;
            bool farOk = false;
            for (int i = 0; i < 12 && !farOk; i++)
            {
                float a = (i * 30f + 15f) * Mathf.Deg2Rad;
                float sx = spot.x + Mathf.Sin(a) * 55f, sz = spot.z + Mathf.Cos(a) * 55f;
                float h = WorldGenerator.instance.GetHeight(sx, sz);
                if (h > water + 1.5f) { far = new Vector3(sx, h, sz); farOk = true; }
            }
            st.Moved = true;
            yield return TgMoveTo(new Vector3(far.x, far.y + 1f, far.z), spot, true);
            bool atFar = tgMoveOk;
            yield return Sec(4f);   // the map explores round the player on its own timer
            // TEST-ONLY SETUP: the ground round the spot explored too (Minimap.Explore, the call the player's own walking makes), as if the player had walked there
            try { mm.Explore(spot, 70f); } catch (Exception e) { Log("shots: Explore failed: " + e.Message); }
            yield return Sec(0.5f);

            bool viaHotbar = mapItem.m_gridPos.y == 0;
            if (viaHotbar) p.UseHotbarItem(mapItem.m_gridPos.x + 1);   // the number key's own call (Player.UseHotbarItem)
            else p.UseItem(null, mapItem, false);
            yield return WaitFor(() => TreasureClient._pin != null && mm.m_pins.Contains(TreasureClient._pin), 10f);
            yield return WaitFor(() => Minimap.IsOpen(), 6f);
            bool mapOpen = waitOk;
            st.WasZoom = mm.LargeZoom;
            mm.LargeZoom = 0.04f;   // the player's scroll wheel, a few notches in: the pin and the ground round it fill the screen
            st.ZoomSet = true;
            yield return Sec(1.0f);
            string mapName = en["qst_tr_map_0"];
            SsSpec sp9 = SsSpecs[8];
            // the retry: the windows shut, English, the player 55 m from the spot again, the ground round the spot explored again, the pin put down again and the large map opened and centred on it
            // (the client's own ShowPin, what the server's answer to a read does), zoomed in again
            IEnumerator Re09(int tryNo)
            {
                yield return SsRestageBase(st, "English", false);
                if (TgFlat(p.transform.position, far) > 6f)
                {
                    yield return TgMoveTo(new Vector3(far.x, far.y + 1f, far.z), spot, true);
                    atFar = tgMoveOk;
                    yield return Sec(2f);
                }
                try { mm.Explore(spot, 70f); } catch (Exception e) { Log("shots: Explore failed: " + e.Message); }
                yield return Sec(0.5f);
                if (TreasureClient._have) TreasureClient.ShowPin(true);
                else if (viaHotbar) p.UseHotbarItem(mapItem.m_gridPos.x + 1);
                else p.UseItem(null, mapItem, false);
                yield return WaitFor(() => TreasureClient._pin != null && mm.m_pins.Contains(TreasureClient._pin), 10f);
                yield return WaitFor(() => Minimap.IsOpen(), 6f);
                mapOpen = waitOk;
                mm.LargeZoom = 0.04f;
                yield return Sec(1.0f);
            }
            if (SsWanted(9)) yield return SsTake(sp9, f =>
            {
                Minimap.PinData pin = TreasureClient._pin;
                bool pinned = pin != null && mm.m_pins.Contains(pin);
                var others = mm.m_pins.Where(x => x != pin && !string.IsNullOrEmpty(x.m_name)).Select(x => "'" + x.m_name + "'").ToList();
                Vector3 centre = p.transform.position + mm.m_mapOffset;
                float off = pinned ? Mathf.Sqrt((centre.x - pin.m_pos.x) * (centre.x - pin.m_pos.x) + (centre.z - pin.m_pos.z) * (centre.z - pin.m_pos.z)) : -1f;
                int explored = 0;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 q = spot + new Vector3(Mathf.Sin(i * 45f * Mathf.Deg2Rad), 0f, Mathf.Cos(i * 45f * Mathf.Deg2Rad)) * 25f;
                    if (mm.IsExplored(q)) explored++;
                }
                var l = new List<SsCheck>
                {
                    Ck("the large map is open, in English", Minimap.IsOpen() && QText.Language == "English", $"map open {Minimap.IsOpen()}; language {QText.Language}"),
                    Ck("one pin put down by reading the map, named after the map, at the server's spot", pinned && pin.m_name == mapName && Mathf.Abs(pin.m_pos.x - map.X) < 1f && Mathf.Abs(pin.m_pos.z - map.Z) < 1f,
                        pinned ? $"pin '{pin.m_name}' at {pin.m_pos.x:0},{pin.m_pos.z:0} (the server's {map.X:0},{map.Z:0}); wanted '{mapName}'" : "no pin"),
                    Ck("the map is centred on the pin", off >= 0f && off < 3f, $"the map's centre is {off:0.0} m from the pin"),
                    Ck("the ground round the pin is explored", explored >= 6, $"{explored} of 8 points 25 m round the pin are explored"),
                    Ck("no other named pin (nothing a person typed)", others.Count == 0, others.Count == 0 ? "none" : string.Join(", ", others)),
                    Ck("no pinned-quests panel over the map", PanelRect().width <= 0f, $"panel {PanelRect().width:0} px wide"),
                    Ck("only the local player is on the map (no player list, no other names)", ZNet.instance == null || ZNet.instance.GetPlayerList().Count <= 1, $"{ZNet.instance?.GetPlayerList().Count} player(s) in the world; single-player"),
                };
                return l;
            }, () => new Rect(Screen.width / 2f - 600f, Screen.height / 2f - 340f, 1200f, 680f), 0f, 16f / 9f,
                "a Meadows treasure map given by the admin command and read the way a player reads it (the hotbar key's call); the player stood 55 m from the spot; the ground round the spot explored (Minimap.Explore); the large map left to open on the pin (Open Map When Read) and zoomed a few notches in (Minimap.LargeZoom); English", false,
                restage: Re09, retryCost: 40f, restageDoes: "windows shut, creatures near removed, the player taken back to 55 m from the spot if it is not there, the ground round the spot explored again, the pin put down again and the large map opened and centred on it (TreasureClient.ShowPin), zoomed in again");
            if (!mapOpen || !atFar) Result("FAIL", "S0 the map shot's setup", $"teleported to 55 m from the spot {atFar}; the large map opened on reading {mapOpen}");
            mm.LargeZoom = st.WasZoom;
            st.ZoomSet = false;
            if (Minimap.IsOpen()) { mm.SetMapMode(Minimap.MapMode.Small); yield return Sec(0.6f); }

            // ---- 04: at the spot with a pickaxe, real swings until the server puts the chest into the ground, the camera beside the digger.
            // Dig04 is the whole of it, so that a retry can do it again: the first time on the map shot 09 read; a retry on a FRESH start: the old chest and guardians cleared, a new map given and read (a new
            // spot), the player taken there, the ground cleared, the swings struck again, the camera turned again, all inside the new chest's first seconds.
            // 2026-12-14 (the owner's "vanilla buried chest"): the chest is there AT ONCE, set into the ground, with the loot-spawn effect played, and its guardians come TreasureRules.GuardianDelaySeconds (2 s)
            // later. A frame cannot be aimed and captured inside two seconds, so TEST-ONLY SETUP: the Guardian Scale setting is 0 for this shot (put back in S99), the same setting the server rig uses;
            // the frame then holds the chest and the digger, as the plan says, and the record says why no guardian came.
            Vector3 stand = spot;
            bool arrivedAtSpot = false, serverAgrees = false, picked = false, digOk = false;
            string seen = "", cleared = "", pickPrefab = null, digNote = "", prep = "";
            int swings = 0, realCounted = 0, fallbacks = 0;
            float ageAtLook = -1f;
            string camNote = "";
            ChestRecord chest = null;
            int need = Math.Max(1, QuestConfig.TreasureDigBlows.Value);
            GameCamera cam = GameCamera.instance;
            var digLog = new List<KeyValuePair<bool, string>>();
            SsSpec sp4 = SsSpecs[3];

            string DigSaid() =>
                $"{prep}teleported {arrivedAtSpot} to 3 m from the spot {map.X:0},{map.Z:0}; the server's table says {seen}; pickaxe {pickPrefab ?? "none found"} in hand {picked}; the ground cleared of what stands in the way: {cleared}; "
                + $"{swings} strikes ({realCounted} real swings counted by the server, {fallbacks} by the pickaxe's own operation); chest {(chest != null ? chest.Id : "not raised")}";

            IEnumerator DigBody(bool fresh)
            {
                digOk = false; digNote = ""; prep = ""; chest = null; swings = 0; realCounted = 0; fallbacks = 0; ageAtLook = -1f;
                arrivedAtSpot = false; serverAgrees = false; picked = false; seen = ""; cleared = "";
                if (fresh)
                {
                    ssChest = null;
                    string cl = TgRun("quest_treasure_clear");   // the old chest and the guardians that came with it
                    yield return WaitFor(() => TreasureServer._world == null || TreasureServer._world.ChestObjects <= 0, 8f);
                    yield return Sec(0.5f);
                    prep = $"the old chest cleared ({cl}); {SsClearCreatures(100f)}; ";
                    MapRecord cur = book.FindMap(map.Id);
                    bool reuse = cur != null && !cur.Dug;   // the first dig raised no chest: the same map, dug again
                    if (!reuse)
                    {
                        int m0 = TgMaps(inv, 0);
                        int seqN = RbRec()?.GrantSeq ?? 0;
                        string gave = TgRun("quest_treasure_give 0");
                        yield return WaitFor(() => TgMaps(inv, 0) == m0 + 1, 30f);
                        bool got = waitOk;
                        yield return WaitFor(() => { QE.CharacterRecord r = RbRec(); return r != null && r.Grants.Count == 0 && r.GrantSeq > seqN; }, 20f);
                        MapRecord nm = book.Maps.Where(m => m.Holder == key && m.Level == 0 && !m.Dug).OrderByDescending(m => m.Serial).FirstOrDefault();
                        if (!got || nm == null) { prep += $"no fresh map could be given (the console said: {gave}); "; digNote = prep; yield break; }
                        map = nm;
                        spot = new Vector3(map.X, 0f, map.Z);
                        spot.y = Ground(spot);
                        ItemDrop.ItemData mi = inv.GetAllItems().FirstOrDefault(i => TreasureItems.LevelOf(i) == 0);
                        if (mi == null) { prep += "no map item in the pack; "; digNote = prep; yield break; }
                        if (mi.m_gridPos.y == 0) p.UseHotbarItem(mi.m_gridPos.x + 1); else p.UseItem(null, mi, false);   // read the way a player reads it
                        yield return WaitFor(() => TreasureClient._have && Mathf.Abs(TreasureClient._spotX - map.X) < 1f && Mathf.Abs(TreasureClient._spotZ - map.Z) < 1f, 10f);
                        prep += $"a fresh map {map.Id} given ({gave}) and read, the server's spot {(waitOk ? "arrived" : "did not arrive")}; ";
                        yield return Sec(0.6f);
                    }
                    else prep += "the first map is still undug: dug again; ";
                    if (Minimap.IsOpen()) { mm.SetMapMode(Minimap.MapMode.Small); yield return Sec(0.6f); }
                }

                stand = new Vector3(map.X, WorldGenerator.instance.GetHeight(map.X, map.Z), map.Z - 3f);
                float hSpot = WorldGenerator.instance.GetHeight(map.X, map.Z), bestDiff = float.MaxValue;
                for (int i = 0; i < 8; i++)
                {
                    float a = i * 45f * Mathf.Deg2Rad;
                    float sx = map.X + Mathf.Sin(a) * 3f, sz = map.Z + Mathf.Cos(a) * 3f;
                    float h = WorldGenerator.instance.GetHeight(sx, sz);
                    if (h < water + 0.5f) continue;
                    float diff = Mathf.Abs(h - hSpot);
                    if (diff < bestDiff) { bestDiff = diff; stand = new Vector3(sx, h, sz); }
                }
                yield return TgMoveTo(new Vector3(stand.x, stand.y + 1f, stand.z), spot, true);
                arrivedAtSpot = tgMoveOk;
                seen = "";
                yield return WaitFor(() => TgServerSees(key, stand, 3.5f, out seen), 20f);
                serverAgrees = waitOk;
                yield return Sec(3f);   // the zones round the spot build
                // 2026-12-14 (run 20261214-064221): `spot.y` was taken when the player was thousands of metres away and no ground was loaded there, where GetGroundHeight answers 0. Every later look at
                // `spot` (the clearing of trees and rocks round it, "nothing solid within 9 m", "the player is N m from the spot") was done at height 0, underground: it cleared nothing, found nothing,
                // and measured the terrain's height as the distance ("30.8 m", "80.2 m", "44.0 m" were three heights). Read it again now that the ground round the spot is built.
                spot.y = Ground(spot);
                cleared = SsClearAround(spot, 12f, null) + "; " + SsClearAround(stand, 7f, null);
                // leaves have no collider, so SsClearAround cannot see them: the foliage whose box comes within 16 m of the spot or 10 m of the digger goes too (the camera stands within 3.2 m of the digger)
                cleared += "; " + SsClearFoliage(spot, 16f) + "; " + SsClearFoliage(stand, 10f);
                yield return Sec(0.8f);
                Face(spot - p.transform.position);

                if (pickPrefab == null)
                    foreach (string candidate in new[] { "PickaxeAntler", "PickaxeBronze", "PickaxeIron", "PickaxeBlackMetal" })
                    {
                        GameObject g = ObjectDB.instance.GetItemPrefab(candidate);
                        ItemDrop d = g != null ? g.GetComponent<ItemDrop>() : null;
                        if (d != null && d.m_itemData.m_shared.m_spawnOnHitTerrain != null && d.m_itemData.m_shared.m_skillType == Skills.SkillType.Pickaxes) { pickPrefab = candidate; break; }
                    }
                if (pickPrefab != null)
                {
                    if (st.Pick == null) st.Pick = inv.AddItem(pickPrefab, 1, 1, 0, 0L, "", false);
                    if (st.Pick != null && p.RightItem != st.Pick) p.EquipItem(st.Pick, false);
                    yield return WaitFor(() => st.Pick != null && p.RightItem == st.Pick, 6f);
                }
                picked = st.Pick != null && p.RightItem == st.Pick;
                if (!arrivedAtSpot || !serverAgrees || !picked) { digNote = DigSaid() + "; the dig could not be set up"; yield break; }

                // the camera: a little nearer (the scroll wheel), set before the swings; turned beside the digger after the last one
                if (!st.CamSet) { st.WasDistance = cam.m_distance; st.CamSet = true; }
                cam.m_distance = 3.2f;

                ssChest = null;
                StartCoroutine(SsWatchChest(map.Id));
                bool useFallback = false;
                while (swings < need + 16 && book.FindChest(map.Id) == null)
                {
                    swings++;
                    int c0 = TgDigCount(book, map.Id);
                    if (!useFallback)
                    {
                        p.m_stamina = p.GetMaxStamina();   // TEST-ONLY SETUP: a swing costs stamina (Attack.Start)
                        Face(spot - p.transform.position);
                        p.m_lookPitch = 25f;
                        p.SetMouseLook(Vector2.zero);
                        p.StartAttack(null, false);
                        yield return WaitFor(() => p.InAttack(), 1.5f);
                        yield return WaitFor(() => !p.InAttack() || book.FindChest(map.Id) != null, 5f);
                        if (book.FindChest(map.Id) == null) yield return Sec(0.4f);
                    }
                    else
                    {
                        Vector3 hit = p.transform.position + p.transform.forward * 2.4f;
                        hit.y = Ground(hit);
                        Attack.SpawnOnHitTerrain(hit, st.Pick.m_shared.m_spawnOnHitTerrain, p, 0f, st.Pick, null);
                        fallbacks++;
                        yield return Sec(0.8f);
                    }
                    int c1 = TgDigCount(book, map.Id);
                    bool counted = c1 > c0 || book.FindChest(map.Id) != null;
                    if (!useFallback) { if (counted) realCounted++; else if (swings >= 3 && realCounted == 0) useFallback = true; }
                }
                chest = book.FindChest(map.Id);
                if (chest == null) { digNote = DigSaid() + "; the server raised no chest"; yield break; }
                // the camera: aimed every frame (SsAimChest) so that the chest stands inside [0.3, 0.7] x [0.25, 0.75] of the screen with the digger beside it; 2026-12-14: a fixed 65 degree turn
                // put the chest at the frame's edge (viewport x 0.03, run 20261214-061519 try 3). The body keeps facing the spot; only the camera's look is moved.
                p.m_lookPitch = 14f;
                p.SetMouseLook(Vector2.zero);
                yield return WaitFor(() => ssChest != null, 6f);
                ssAimEpoch++;
                ssAimSettled = false;
                StartCoroutine(SsAimChest(ssAimEpoch));
                yield return WaitFor(() => ssAimSettled, 2.5f);   // the chest stays where it is; the effect of its coming lasts a few seconds: no more than this may go on the aim
                // the line from the camera to the chest must be clear of foliage (no collider says so); when it is not, the camera is moved nearer the digger in two steps (the scroll wheel), and the
                // capture's own check refuses the frame if it is still blocked
                string lineSaid = SsLineBlockersNow(out int leaves0);
                camNote = lineSaid.Length == 0 ? $"the camera's line to the chest is clear ({leaves0} foliage object(s) near)" : "";
                if (lineSaid.Length > 0)
                {
                    string first = lineSaid;
                    foreach (float dist in new[] { 2.6f, 2.0f })
                    {
                        cam.m_distance = dist;
                        yield return Sec(0.3f);
                        lineSaid = SsLineBlockersNow(out leaves0);
                        if (lineSaid.Length == 0) { camNote = $"the line was blocked ({SsCut(first, 160)}); the camera moved to {dist:0.0} m from the digger and it is clear"; break; }
                    }
                    if (lineSaid.Length > 0) camNote = $"the line is BLOCKED ({SsCut(first, 160)}) and still is with the camera at 2.0 m: {SsCut(lineSaid, 160)}";
                }
                SsClearCreatures(120f);   // a boar that wandered in during the dig is in the picture's creature check (run 20261214-064221: 'Boar 36 m')
                ageAtLook = ssChest != null ? ssChest.Age() : -1f;
                digOk = true;
                digNote = DigSaid() + "; " + camNote;
            }

            // one dig, its record kept by try (try k of the shot is dig k)
            IEnumerator Dig04(bool fresh)
            {
                yield return DigBody(fresh);
                digLog.Add(new KeyValuePair<bool, string>(digOk, digNote));
            }

            if (SsWanted(4))
            {
            yield return Dig04(false);
            yield return SsTake(sp4, f =>
            {
                float age = ssChest != null ? ssChest.Age() : -1f;
                // set into the ground as the game's buried chest is: the foot TreasureGround.ChestSunkMetres under the ground as it is now (the client's own raycast), leaning ChestLeanDegrees,
                // part of the model above the ground and part below it; the loot-spawn effect was played for it (TreasureChest.Played) and it is still young
                float groundAt = ssChest != null ? Ground(ssChest.transform.position) : 0f;
                float below = ssChest != null ? groundAt - ssChest.transform.position.y : 0f;
                float leanSeen = ssChest != null ? Vector3.Angle(ssChest.transform.up, Vector3.up) : 0f;
                float modelTop = float.MinValue, modelBottom = float.MaxValue;
                if (ssChest != null)
                    foreach (Renderer r in ssChest.GetComponentsInChildren<Renderer>())
                    {
                        if (r.GetType().Name == "ParticleSystemRenderer") continue;
                        modelTop = Mathf.Max(modelTop, r.bounds.max.y);
                        modelBottom = Mathf.Min(modelBottom, r.bounds.min.y);
                    }
                Camera c = Utils.GetMainCamera();
                Vector3 v = ssChest != null && c != null ? c.WorldToViewportPoint(ssChest.transform.position + Vector3.up * 0.4f) : Vector3.zero;
                bool inView = v.z > 0.5f && v.z < 14f && v.x >= FrameXLo && v.x <= FrameXHi && v.y >= FrameYLo && v.y <= FrameYHi;
                bool playerIn = SsPlayerInView(out string where);
                string creatures = SsCreaturesInView(80f);
                int guards = TreasureServer._world != null ? TreasureServer._world.GuardianCount : -1;
                // this try's own spot: the chest the server's table holds for this try's map (a retry reads a NEW map, so the spot changes); the ground height is the chest object's own
                Vector3 chestAt = ssChest != null ? ssChest.transform.position : new Vector3(chest != null ? chest.X : map.X, spot.y, chest != null ? chest.Z : map.Z);
                float tableX = chest != null ? chest.X : map.X, tableZ = chest != null ? chest.Z : map.Z;
                float flatToChest = TgFlat(p.transform.position, new Vector3(tableX, 0f, tableZ));
                int solid = SsSolidNear(chestAt, 9f);
                int leafCount = SsFoliageNear(chestAt, 9f).Count;
                string blockers = SsLineBlockersNow(out int leavesSeen);
                var l = new List<SsCheck>
                {
                    Ck("the dig was set up (the player at the spot the server's table agrees with, a pickaxe in hand) and the server raised the chest", digOk, digNote),
                    Ck("a level 0 chest is set in the ground at the buried depth (its foot 0.40 m under the ground, within 0.15 m; leaning as the game's buried chest does; part of it above the ground, part below), and the loot-spawn effect has just played (it is a few seconds old)",
                        ssChest != null && chest != null && chest.Level == 0 && Mathf.Abs(below - TreasureGround.ChestSunkMetres) <= 0.15f && Mathf.Abs(leanSeen - TreasureGround.ChestLeanDegrees) <= 1.0f
                        && modelTop - groundAt >= 0.15f && modelBottom < groundAt && ssChest.Played && age >= 0.8f && age < 6f,
                        ssChest != null ? $"the chest is {age:0.0} s old, its foot {below:0.00} m under the ground (wanted {TreasureGround.ChestSunkMetres:0.00}), leaning {leanSeen:0.0} degrees (wanted {TreasureGround.ChestLeanDegrees:0.0}), its model from {modelBottom - groundAt:0.00} to {modelTop - groundAt:0.00} m against the ground, the effect played {ssChest.Played}, level {chest?.Level}" : "no chest object"),
                    Ck("the chest is framed: inside 0.3-0.7 across and 0.25-0.75 up the screen, near the camera (a capture outside that is refused and retried)", inView, $"viewport {v.x:0.00},{v.y:0.00}, {v.z:0.0} m from the camera; the digger {where}"),
                    Ck("the player is beside it with a pickaxe in hand, drawn", playerIn && p.RightItem == st.Pick && flatToChest < 6f, $"{where}; pickaxe in hand {p.RightItem == st.Pick}; {flatToChest:0.0} m (on the flat) from the chest at {tableX:0},{tableZ:0} that the server's table holds for this try's map {map.Id}"),
                    Ck("the chest came from a real dig (map read, blows struck, put into the ground by the server)", chest != null && chest.Digger == key && book.FindMap(map.Id)?.Dug == true, $"{swings} strikes: {realCounted} real swing(s) counted by the server, {fallbacks} by the pickaxe's own operation; dug by {(chest != null && chest.Digger == key ? "this character" : "someone else or nobody")}"),
                    Ck("no guardian or other creature in the picture, none standing yet", creatures.Length == 0 && guards == 0, creatures.Length == 0 ? $"none in view; {guards} guardian(s) standing (Guardian Scale is set to 0 for this shot: at the game's setting they come {TreasureRules.GuardianDelaySeconds:0} s after the chest, too soon to frame it)" : creatures),
                    Ck("open meadow: no solid collider and no tree, bush or leaves (no collider: counted by their renderers) within 9 m of the chest", solid == 0 && leafCount == 0, $"{solid} solid collider(s) and {leafCount} foliage object(s) within 9 m of the chest at {chestAt.x:0},{chestAt.y:0},{chestAt.z:0}; cleared before the dig: {cleared}"),
                    Ck("the camera sees the chest: no tree, bush or leaves on the line from the camera to the chest, none within 2 m of the camera (a blocked frame is refused and retried)", blockers.Length == 0, blockers.Length == 0 ? $"clear: {leavesSeen} foliage object(s) near the camera; {camNote}" : $"BLOCKED: {blockers}; {camNote}"),
                    Ck("no pinned-quests panel and no window", PanelRect().width <= 0f && !QuestWindows.WindowOpen && !Minimap.IsOpen(), $"panel {PanelRect().width:0} px wide; a quest window {QuestWindows.WindowOpen}; the map {Minimap.IsOpen()}"),
                };
                return l;
            }, () => Rect.MinMaxRect(Mathf.Min(SsPlayerOnScreen().xMin, ChestScreen().xMin), Mathf.Min(SsPlayerOnScreen().yMin, ChestScreen().yMin), Mathf.Max(SsPlayerOnScreen().xMax, ChestScreen().xMax), Mathf.Max(SsPlayerOnScreen().yMax, ChestScreen().yMax)), 90f, 16f / 9f,
                $"a level 0 map read and dug at its spot with real pickaxe swings ({need} blows), the chest put into the ground by the server; the ground round the spot cleared of trees and rocks in the test world; the camera set nearer (GameCamera.m_distance 3.2) and aimed every frame after the last blow so the chest stands inside 0.3-0.7 across and 0.25-0.75 up the screen with the digger beside it; midday, clear weather; taken {ageAtLook:0.0} s into the rise, before the guardians come", true,
                0.3f, () => ssChest != null && ssChest.Age() >= 1.3f && SsChestFramed(),
                restage: k => Dig04(true), retryCost: 100f,
                restageDoes: "a fresh dig: the old chest and its guardians cleared (quest_treasure_clear), creatures near removed, a NEW treasure map given by the admin command and read (a new spot; the first map again if it raised no chest), the player taken to the new spot and the server's table checked, the ground round it cleared, the pickaxe in hand, real swings struck until the server raises the chest, the camera aimed again so the chest is framed (SsAimChest), and the capture timed inside the new rise window");

            // the setup line is the KEPT try's (the try whose frame is written)
            int keptDig = ssKeptTry - 1;
            bool keptDigOk = keptDig >= 0 && keptDig < digLog.Count && digLog[keptDig].Key;
            Check(keptDigOk, "S0 the player stands at the treasure's spot, where the server's own table puts them, with a pickaxe in hand, and the server raises the chest (setup for shot 04)",
                $"kept try {ssKeptTry} of {ssTriesTaken}: {(keptDig >= 0 && keptDig < digLog.Count ? digLog[keptDig].Value : "no record of that dig")}");
            }
            yield return Sec(0.2f);
        }

        // ---- shot 05, retaken "easier to see" (owner, 2026-12-14): the sign on bare ground (no grass over it), the camera closer so the sign and its hover text stand out
        static string ssBareNote = "";
        const float SignWantPx = 300f;   // the sign's height on the 1080-high screen: about two thirds of the 440 px the frame is cut to

        /// <summary>Grass is not an object (the game's ClutterSystem draws it over every patch of ground that is not "cleared"), so the ground under the sign and on the line to the camera is
        /// cleared the way a player's hoe does it: the game's own path terrain operation (path_v2, a TerrainOp: its Awake paints the ground and destroys the object, as the pickaxe's does), then
        /// the clutter patches round it are made again (ClutterSystem.ResetGrass). Foliage objects (bushes, trees, no collider) within reach of the camera's view are removed too (SsClearFoliage,
        /// the helper shot 04 uses). The test world keeps the bare patch (a private copy of the game).</summary>
        IEnumerator SsBareGround(Vector3 site, Vector3 standAt, Vector3 fwd)
        {
            ssBareNote = "";
            GameObject paint = ZNetScene.instance.GetPrefab("path_v2");
            string said = "";
            int placed = 0;
            if (paint == null || paint.GetComponent<TerrainOp>() == null) said = "no path_v2 terrain operation in this game: the ground is left as it is";
            else
            {
                Vector3 right = Vector3.Cross(Vector3.up, fwd);
                float along = Vector3.Distance(new Vector3(standAt.x, 0f, standAt.z), new Vector3(site.x, 0f, site.z));
                for (float d = -1.5f; d <= along + 3.0f; d += 1.5f)
                    for (int c = -1; c <= 1; c++)
                    {
                        Vector3 at = site - fwd * d + right * (c * 1.6f);
                        at.y = Ground(at);
                        try { UnityEngine.Object.Instantiate(paint, at, Quaternion.identity); placed++; }
                        catch (Exception e) { said = "a path operation failed: " + e.Message; }
                    }
                yield return null;
                try { if (ClutterSystem.instance != null) ClutterSystem.instance.ResetGrass(site, along + 10f); }
                catch (Exception e) { said += " ResetGrass failed: " + e.Message; }
                yield return Sec(1.5f);
            }
            string foliage = SsClearFoliage(site, 12f) + "; " + SsClearFoliage(standAt, 8f);
            yield return Sec(0.4f);
            ssBareNote = $"{placed} path_v2 operation(s) painted the ground from 1.5 m behind the sign to 3 m behind the camera, three wide; {(said.Length > 0 ? said + "; " : "")}{foliage}";
        }

        /// <summary>The sign's box on the screen, top-left origin, as pixels of the capture.</summary>
        static Rect SsSignScreen(GameObject sign)
        {
            Camera c = Utils.GetMainCamera();
            if (c == null || sign == null) return new Rect(0f, 0f, 0f, 0f);
            Bounds b = new Bounds(sign.transform.position, Vector3.zero);
            bool any = false;
            foreach (Renderer r in sign.GetComponentsInChildren<Renderer>())
            {
                if (r.GetType().Name == "ParticleSystemRenderer") continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (!any) return new Rect(0f, 0f, 0f, 0f);
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 sp = c.WorldToScreenPoint(corner);
                if (sp.z <= 0f) return new Rect(0f, 0f, 0f, 0f);   // a corner behind the camera: the sign is not framed
                float sy = Screen.height - sp.y;
                x0 = Mathf.Min(x0, sp.x); x1 = Mathf.Max(x1, sp.x); y0 = Mathf.Min(y0, sy); y1 = Mathf.Max(y1, sy);
            }
            return new Rect(x0, y0, x1 - x0, y1 - y0);
        }

        /// <summary>Moves the camera (the scroll wheel's own value, GameCamera.m_distance) until the sign stands about SignWantPx high on the screen. The first change is remembered for S99.</summary>
        IEnumerator SsFitSign(SsState st, GameObject sign)
        {
            GameCamera cam = GameCamera.instance;
            Camera c = Utils.GetMainCamera();
            if (cam == null || c == null || sign == null) yield break;
            if (!st.CamSet) { st.WasDistance = cam.m_distance; st.CamSet = true; }
            for (int i = 0; i < 6; i++)
            {
                Rect r = SsSignScreen(sign);
                if (r.height >= SignWantPx * 0.85f && r.height <= SignWantPx * 1.15f) break;
                float have = Mathf.Max(30f, r.height);
                float total = Vector3.Distance(c.transform.position, TgCenter(sign));
                float want = total * have / SignWantPx;   // the picture's size is in inverse proportion to the distance
                cam.m_distance = Mathf.Clamp(cam.m_distance + (want - total), 0.5f, 8f);
                yield return Sec(0.4f);
            }
        }

        /// <summary>Of the points round the sign's foot and along the line to the camera, how many stand on ground the game counts as cleared (no grass drawn there).</summary>
        static string SsGroundBare(GameObject sign, out int bare, out int total)
        {
            bare = 0; total = 0;
            Camera c = Utils.GetMainCamera();
            if (c == null || sign == null) return "no camera or no sign";
            Vector3 foot = new Vector3(sign.transform.position.x, 0f, sign.transform.position.z);
            Vector3 cam = new Vector3(c.transform.position.x, 0f, c.transform.position.z);
            var pts = new List<Vector3>();
            for (int i = 0; i < 8; i++) pts.Add(foot + new Vector3(Mathf.Sin(i * 45f * Mathf.Deg2Rad), 0f, Mathf.Cos(i * 45f * Mathf.Deg2Rad)) * 1.0f);
            pts.Add(foot);
            for (int i = 1; i <= 5; i++) pts.Add(Vector3.Lerp(foot, cam, i / 6f));
            var notBare = new List<string>();
            foreach (Vector3 q in pts)
            {
                Vector3 at = new Vector3(q.x, Ground(q), q.z);
                Heightmap hm = Heightmap.FindHeightmap(at);
                total++;
                if (hm != null && hm.IsCleared(at)) bare++; else notBare.Add($"{at.x:0.0},{at.z:0.0}");
            }
            return notBare.Count == 0 ? "every sampled point is cleared ground" : "grass may grow at " + string.Join(" ", notBare.Take(6).ToArray());
        }

        // ---- foliage: what a camera sees through without a collider in the way (2026-12-14, run 20261214-064221: the kept frame of shot 04 had the camera inside a tree's leaves and the chest
        // could not be seen; "nothing solid within 9 m" counts COLLIDERS only, and leaves have none). Foliage here is every LODGroup in the scene (trees, bushes, rocks and logs are built so) that
        // is not a creature, a player or the chest, and every renderer on the vegetation layer that is not part of one; each is a world-space box round all its renderers.
        sealed class SsLeaf { internal string Name; internal Bounds B; internal GameObject Go; internal Renderer[] Rends; }

        /// <summary>Something built or placed, never foliage: a piece (the bound signs are), a sign, a container, an item on the ground. Run 20261214-082540 cleared the herald's sign as
        /// "foliage" (a piece carries an LODGroup) and the aim that followed threw on the destroyed object.</summary>
        static bool SsBuilt(Component c) =>
            c.GetComponentInParent<Piece>() != null || c.GetComponentInParent<Sign>() != null || c.GetComponentInParent<Container>() != null || c.GetComponentInParent<ItemDrop>() != null;

        static List<SsLeaf> SsFoliageNear(Vector3 centre, float radius)
        {
            var list = new List<SsLeaf>();
            float r2 = radius * radius;
            foreach (LODGroup g in UnityEngine.Object.FindObjectsOfType<LODGroup>())
            {
                try
                {
                    if (g == null || !g.gameObject.activeInHierarchy) continue;
                    if (g.GetComponentInParent<Character>() != null || g.GetComponentInParent<Player>() != null || g.GetComponentInParent<TreasureChest>() != null || SsBuilt(g)) continue;
                    var rends = new List<Renderer>();
                    bool any = false;
                    Bounds b = new Bounds();
                    foreach (LOD lod in g.GetLODs())
                        foreach (Renderer r in lod.renderers)
                        {
                            if (r == null) continue;
                            rends.Add(r);
                            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                        }
                    if (!any || b.size.magnitude > 60f || b.SqrDistance(centre) > r2) continue;
                    ZNetView nv = g.GetComponentInParent<ZNetView>();
                    GameObject root = nv != null ? nv.gameObject : g.gameObject;
                    list.Add(new SsLeaf { Name = Utils.GetPrefabName(root), B = b, Go = root, Rends = rends.ToArray() });
                }
                catch { }
            }
            int veg = LayerMask.NameToLayer("vegetation");
            if (veg >= 0)
                foreach (Renderer r in UnityEngine.Object.FindObjectsOfType<Renderer>())
                {
                    try
                    {
                        if (r == null || r.gameObject.layer != veg || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                        if (r.GetComponentInParent<LODGroup>() != null || r.GetComponentInParent<Character>() != null || r.GetComponentInParent<Player>() != null || SsBuilt(r)) continue;
                        Bounds b = r.bounds;
                        if (b.size.magnitude > 60f || b.SqrDistance(centre) > r2) continue;
                        ZNetView nv = r.GetComponentInParent<ZNetView>();
                        GameObject root = nv != null ? nv.gameObject : r.gameObject;
                        list.Add(new SsLeaf { Name = Utils.GetPrefabName(root), B = b, Go = root, Rends = new[] { r } });
                    }
                    catch { }
                }
            return list;
        }

        /// <summary>What stands between a camera and a point, or in the camera's face: foliage (and anything with a renderer in an LODGroup) whose box holds the camera, lies within `nearCam` m of it,
        /// or is crossed by the line to the point before the last half metre. Empty text: the line is clear. `count` is how many foliage boxes were looked at.</summary>
        static string SsLineBlockers(Vector3 from, Vector3 to, float nearCam, out int count)
        {
            Vector3 d = to - from;
            float len = d.magnitude;
            var found = new List<string>();
            List<SsLeaf> leaves = SsFoliageNear(from, len + nearCam + 4f);
            count = leaves.Count;
            if (len < 0.1f) return "";
            var ray = new Ray(from, d / len);
            foreach (SsLeaf l in leaves)
            {
                Bounds b = l.B;
                b.Expand(0.3f);
                if (b.Contains(from)) { found.Add($"the camera is inside {l.Name}'s box ({b.size.x:0.0}x{b.size.y:0.0}x{b.size.z:0.0} m at {b.center.x:0},{b.center.z:0})"); continue; }
                float near = Mathf.Sqrt(b.SqrDistance(from));
                if (near < nearCam) { found.Add($"{l.Name} {near:0.0} m from the camera"); continue; }
                if (b.IntersectRay(ray, out float hit) && hit < len - 0.5f) found.Add($"{l.Name} on the line at {hit:0.0} m of {len:0.0} m");
            }
            return string.Join("; ", found.Take(5).ToArray()) + (found.Count > 5 ? $"; and {found.Count - 5} more" : "");
        }

        static string SsLineBlockersNow(out int count)
        {
            count = 0;
            Camera c = Utils.GetMainCamera();
            if (c == null || ssChest == null) return "no camera or no chest";
            return SsLineBlockers(c.transform.position, SsChestPoint(), 2f, out count);
        }

        /// <summary>Removes the foliage whose box lies within `radius` m of a point from the test world (the same licence as SsClearAround): an object with a network view is destroyed through the scene, one
        /// without has its renderers switched off (put back by SsHideMe(false)). Never a location part, never the chest.</summary>
        static string SsClearFoliage(Vector3 at, float radius)
        {
            int cleared = 0, hidden = 0, locations = 0;
            var kinds = new Dictionary<string, int>();
            foreach (SsLeaf l in SsFoliageNear(at, radius))
            {
                try
                {
                    if (l.Go == null) continue;
                    ZNetView nv = l.Go.GetComponent<ZNetView>();
                    if (l.Go.GetComponentInParent<LocationProxy>() != null || l.Go.GetComponentInParent<Location>() != null) { locations++; continue; }
                    kinds[l.Name] = kinds.TryGetValue(l.Name, out int kn) ? kn + 1 : 1;
                    if (nv != null && nv.IsValid() && ZNetScene.instance != null) { ZNetScene.instance.Destroy(l.Go); cleared++; }
                    else foreach (Renderer r in l.Rends) if (r != null && r.enabled) { r.enabled = false; ssHidden.Add(r); hidden++; }
                }
                catch { }
            }
            string what = kinds.Count == 0 ? "nothing" : string.Join(", ", kinds.OrderByDescending(k => k.Value).Take(6).Select(k => $"{k.Key} x{k.Value}").ToArray());
            return $"{cleared} foliage object(s) removed and {hidden} renderer(s) hidden within {radius:0} m ({what}); {locations} location part(s) left alone";
        }

        // ---- the chest framed: aimed every frame, and a refusal to capture it anywhere else
        static int ssAimEpoch;
        static bool ssAimSettled;
        const float FrameXLo = 0.3f, FrameXHi = 0.7f, FrameYLo = 0.25f, FrameYHi = 0.75f;

        static Vector3 SsChestPoint() => ssChest != null ? ssChest.transform.position + Vector3.up * 0.4f : Vector3.zero;

        /// <summary>The chest's place on the main camera's viewport (z is the distance in metres); false when there is no chest or camera.</summary>
        static bool SsChestViewport(out Vector3 v)
        {
            v = Vector3.zero;
            Camera c = Utils.GetMainCamera();
            if (ssChest == null || c == null) return false;
            v = c.WorldToViewportPoint(SsChestPoint());
            return true;
        }

        static bool SsChestFramed() => SsChestViewport(out Vector3 v) && v.z > 0.5f && v.z < 14f && v.x >= FrameXLo && v.x <= FrameXHi && v.y >= FrameYLo && v.y <= FrameYHi;

        /// <summary>Every frame, turns the player's look (the camera orbits it) so the chest sits at about 0.64 across and 0.45 up the screen, the digger (the camera's target) beside it. Stops when
        /// a newer dig starts or the phase ends. ssAimSettled says the chest is well inside the frame bounds now.</summary>
        IEnumerator SsAimChest(int epoch)
        {
            float t0 = Time.realtimeSinceStartup, gain = 1f, lastErr = float.MaxValue;
            while (epoch == ssAimEpoch && !ssChestStop && !finished && Time.realtimeSinceStartup - t0 < 120f)
            {
                Player p = Player.m_localPlayer;
                Camera c = Utils.GetMainCamera();
                if (p != null && c != null && ssChest != null)
                {
                    Vector3 pt = SsChestPoint();
                    Vector3 v = c.WorldToViewportPoint(pt);
                    Vector3 fwd = c.transform.forward; fwd.y = 0f;
                    Vector3 to = pt - c.transform.position; to.y = 0f;
                    if (fwd.sqrMagnitude > 1e-6f && to.sqrMagnitude > 1e-6f)
                    {
                        float ang = Vector3.SignedAngle(fwd.normalized, to.normalized, Vector3.up);   // + : the chest is to the right of where the camera looks
                        float tanH = Mathf.Tan(c.fieldOfView * 0.5f * Mathf.Deg2Rad) * c.aspect;
                        float want = Mathf.Atan((0.64f - 0.5f) * 2f * tanH) * Mathf.Rad2Deg;
                        float yaw = p.m_lookYaw.eulerAngles.y + 0.6f * (ang - want);
                        p.m_lookYaw = Quaternion.Euler(0f, yaw, 0f);
                        // the pitch: the sign of its effect is found by trying (a step that made the error worse flips it)
                        float err = Mathf.Abs(v.y - 0.45f);
                        if (err > lastErr + 0.01f) gain = -gain;
                        lastErr = err;
                        p.m_lookPitch = Mathf.Clamp(p.m_lookPitch + gain * Mathf.Clamp((v.y - 0.45f) * 30f, -2f, 2f), 4f, 40f);
                        p.SetMouseLook(Vector2.zero);
                    }
                    ssAimSettled = v.z > 0.5f && v.x > FrameXLo + 0.05f && v.x < FrameXHi - 0.05f && v.y > FrameYLo + 0.05f && v.y < FrameYHi - 0.05f;
                }
                yield return null;
            }
        }

        // Where the chest is on the screen (a box round it), top-left origin.
        static Rect ChestScreen()
        {
            Camera c = Utils.GetMainCamera();
            if (ssChest == null || c == null) return new Rect(Screen.width / 2f - 150f, Screen.height / 2f - 100f, 300f, 200f);
            Vector3 a = c.WorldToScreenPoint(ssChest.transform.position + Vector3.up * 1.0f), b = c.WorldToScreenPoint(ssChest.transform.position - Vector3.up * 0.1f);
            float h = Mathf.Max(80f, Mathf.Abs(a.y - b.y));
            return new Rect(b.x - h * 0.9f, Screen.height - Mathf.Max(a.y, b.y), h * 1.8f, h);
        }

        // ================================================================================================================ the undo: after the body whatever it did. This one waits (the body's guard let it get here).
        IEnumerator SUndo(SsState st)
        {
            ssChestStop = true;
            ssAimEpoch++;
            Player p = Player.m_localPlayer;
            Inventory inv = p != null ? p.GetInventory() : null;
            Localization loc = Localization.instance;
            ServerQuestSource server = QuestSources.Server;
            TreasureBook book = TreasureServer.Book;
            var store = QuestServer.Session?.Disk?.Store;
            try { if (rbHarmony != null) rbHarmony.UnpatchSelf(); } catch { }
            try { if (QuestWindows.DialogWindow.IsOpen) server.CloseDialog(); } catch { }
            try { if (QuestWindows.JournalWindow.IsOpen) QuestWindows.ToggleJournalFromOutside(); } catch { }
            try { QuestWindows._showFinished = false; } catch { }
            try { SsHideMe(st, false); } catch { }
            foreach (string id in st.BoundIds.ToList()) { try { RbRun("quest_unbind " + id); } catch { } }
            foreach (GameObject go in st.Pieces) { try { if (go != null) ZNetScene.instance.Destroy(go); } catch { } }
            foreach (GameObject b in st.Boars) { try { if (b != null) ZNetScene.instance.Destroy(b); } catch { } }
            foreach (string q in st.PinnedByMe.ToList()) { try { if (QuestPins.IsPinned(q)) QuestWindows.TogglePin(q); } catch { } }
            // the three quests this phase accepted or finished are put back to "never taken" while the real book still serves (the next phase finds them offered)
            qsClean = true; qsNote = "phase S never reached its set-up";
            if (st.Key != null && st.SettingsSet) yield return QsClear(SsQuests);
            bool questsBack = qsClean; string questsSay = qsNote;
            try { if (ssHostLog != null) BepInEx.Logging.Logger.Listeners.Remove(ssHostLog); } catch { }
            try { if (st.CamSet && GameCamera.instance != null) GameCamera.instance.m_distance = st.WasDistance; } catch { }
            try { if (st.ZoomSet && Minimap.instance != null) Minimap.instance.LargeZoom = st.WasZoom; } catch { }
            try { if (Minimap.instance != null && Minimap.IsOpen()) Minimap.instance.SetMapMode(Minimap.MapMode.Small); } catch { }
            try { if (book != null && st.TreasureUsed) TgRun("quest_treasure_clear"); } catch { }
            try { if (st.GuardScaleSet && QuestConfig.TreasureGuardianScale != null) { QuestConfig.TreasureGuardianScale.Value = st.WasGuardScale; st.GuardScaleSet = false; } } catch { }
            try { SsClockBack(st); } catch { }
            int revoked = 0;
            try
            {
                if (book != null && st.Key != null)
                    foreach (MapRecord m in book.Maps.Where(m => m.Holder == st.Key && !m.Dug && !m.Read).ToList())
                        if (book.Revoke(m.Id)) revoked++;
            }
            catch { }
            try { if (p != null && st.Pick != null && p.RightItem == st.Pick) p.UnequipItem(st.Pick, false); } catch { }
            yield return Sec(0.4f);
            try { loc.SetLanguage(st.OriginalLanguage); } catch { }
            try { TreasureClient.Forget(); } catch { }
            int removedKinds = 0;
            try
            {
                if (inv != null && st.PackBase != null)
                    foreach (KeyValuePair<string, int> kv in TgPack(inv).ToList())
                    {
                        int extra = kv.Value - TgCount(st.PackBase, kv.Key);
                        if (extra > 0) { inv.RemoveItem(kv.Key, extra); removedKinds++; }
                    }
            }
            catch { }
            if (p != null && (st.Moved || TgFlat(p.transform.position, st.Home) > 2f))
            {
                var back = new Vector3(st.Home.x, st.Home.y + 0.3f, st.Home.z);
                yield return TgMoveTo(back, back + st.HomeRot * Vector3.forward, true);
            }
            yield return Sec(1.0f);
            try { SsLightRestore(st); } catch { }
            if (st.SettingsSet)
            {
                QuestConfig.TestQuests.Value = st.WasTestQuests;
                QuestConfig.QuestBook.Value = st.WasBook;
                if (QuestConfig.TreasureLog != null) QuestConfig.TreasureLog.Value = st.WasLog;
            }
            bool packSame = inv != null && st.PackBase != null && TgSamePack(TgPack(inv), st.PackBase);
            bool home = p != null && TgFlat(p.transform.position, st.Home) <= 3f;
            int chestObjects = TreasureServer._world != null ? TreasureServer._world.ChestObjects : -1;
            int guardians = TreasureServer._world != null ? TreasureServer._world.GuardianCount : -1;
            bool english = loc != null && loc.GetSelectedLanguage() == st.OriginalLanguage && QText.Language == st.OriginalLanguage;
            bool unbound = store == null || !store.BoundGivers.Keys.Any(k => k.StartsWith("meadowstead.", StringComparison.OrdinalIgnoreCase));
            bool pinsGone = !QuestPins.IsPinned(RbBoarsQuest) && !QuestPins.IsPinned(RbHidesQuest);
            EnvMan e = EnvMan.instance;
            bool lightBack = e == null || (e.m_debugTimeOfDay == ssDbgDay && Mathf.Approximately(e.m_debugTime, ssDbgTime));
            Check(st.SettingsSet && questsBack && QuestConfig.TestQuests.Value == st.WasTestQuests && QuestConfig.QuestBook.Value == st.WasBook && packSame && home && english && unbound && pinsGone && lightBack
                  && !Minimap.IsOpen() && chestObjects <= 0 && guardians <= 0 && !QuestWindows.WindowOpen && ssHidden.Count == 0 && !st.Pieces.Any(g => g != null),
                "S99 what the phase set up is undone: settings, language, midday and weather, the signs and their bindings, the pins, the three quests it took (abandoned or dropped from the record), the boars, the pack, the pickaxe, the chest and guardians, the map, the camera, the player's place",
                $"Test Quests {QuestConfig.TestQuests.Value} (was {st.WasTestQuests}), Quest Book {QuestConfig.QuestBook.Value} (was {st.WasBook}); language {loc?.GetSelectedLanguage()} (was {st.OriginalLanguage}); the pack is as before {packSame} ({removedKinds} kind(s) of item taken out); "
                + $"meadowstead bindings left {(store == null ? 0 : store.BoundGivers.Keys.Count(k => k.StartsWith("meadowstead.", StringComparison.OrdinalIgnoreCase)))}; pins left {!pinsGone}; chest objects left {chestObjects}, guardians left {guardians}; the large map open {Minimap.IsOpen()}; "
                + $"the player is back at its place {home}; the debug day/time put back {lightBack}; {revoked} unread map(s) taken back from the server's record. "
                + $"the three quests (news, hides, boars) are back to never taken: {questsBack} ({questsSay}). "
                + $"STAYS: the dug map and the chest's record in the run's own saves folder, which goes with the run unless it was kept (-Keep); the pictures and shots-taken.json in the run's shots folder");
        }
    }
}
