// Phase R: THE REAL BOOK, in the real client, with real items and drawn words. In single player the host is the server, so the real book
// (Quest Book = Files, Test Quests off) is served to the host's own player under the key "p:<platform>:<character>". This phase plays
// a player's part through the doors a player has: the console commands (quest_bindzdo, quest_talk, quest_unbind: the host is its own admin),
// the quest source's requests (what the windows' buttons send: open, accept, turn in) and the windows themselves. TEST-ONLY SETUP is named
// where it is used: Test Quests / Quest Book settings, three pieces spawned through the scene (the stand-in givers), deer hides added to
// the pack, and the journal's Finished tab set (the tab is a click in a real window). Nothing here writes quest state; the server decides.
//
// R1  the starter file was written into the test client's own config folder and the real book is serving it (3 quests on of 3; 2 before milestone 3)
// R2  three bound givers (herald, tanner, huntmaster), the store holds them, quest_talk opens each one's dialog
// R3  the talk quest end to end: accept at the herald, talk to the huntmaster, hand in; the REAL pack answers the take request, 10 Coins arrive,
//     the grant is acknowledged and its id is in the character's ledger
// R5  (before R4) a hand-in with 4 hides: the pack refuses, nothing leaves, no coins, the quest stays, the reason is on the screen in the language
// R5b the same refusal in German, read from the same place
// R4  a hand-in with the 5 hides: exactly 5 leave, 40 Coins arrive
// R6  German, R7 Japanese: the herald's "nothing" line and the journal's finished tab are the language file's words, drawn (not the token, not
//     English); pictures R-dialog-de, R-journal-de, R-dialog-ja, R-journal-ja
// R8  what the phase set up is undone, and what stays
//
// HOW "DRAWN" IS SEEN. The windows are IMGUI. A Harmony prefix on GUI.DoLabel and GUI.DoButton (the two calls every label and button reaches, and
// too long for the JIT to inline) records the text of every label and button painted in a Repaint pass. If that cannot be installed, or paints
// nothing while a window is open, the "drawn" lines are SKIP (NOT ASSESSED) with the reason, and the resolver lines (what the window's own code
// turns the token into) still stand on their own evidence.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BepInEx;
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
        // ---- the three givers and the quests of the starter file (Quests\Server\StarterQuests\first-steps.json) -----------------------------------
        const string RbHerald = "meadowstead.herald", RbTanner = "meadowstead.tanner", RbHuntmaster = "meadowstead.huntmaster";
        const string RbTalkQuest = "meadowstead_herald_news", RbHidesQuest = "meadowstead_tanner_hides", RbBoarsQuest = "meadowstead_huntmaster_boars";
        const string RbCoins = "$item_coins", RbHide = "$item_deerhide";

        // ---- what is seen -------------------------------------------------------------------------------------------------------------------
        static readonly HashSet<string> rbDrawn = new HashSet<string>(StringComparer.Ordinal);
        static int rbDrawCalls;
        static List<string> rbSnapshot = new List<string>();
        static Harmony rbHarmony;
        static string rbCaptureProblem;
        static readonly List<string> rbHud = new List<string>();

        /// <summary>The text of every label and button painted (Repaint pass only: the windows draw nothing in a layout pass).</summary>
        static class RbDrawCapture
        {
            internal static void Label(GUIContent content) => Note(content);
            internal static void Button(GUIContent content) => Note(content);

            static void Note(GUIContent content)
            {
                try
                {
                    Event e = Event.current;
                    if (e == null || e.type != EventType.Repaint || content == null || string.IsNullOrEmpty(content.text)) return;
                    lock (rbDrawn) { rbDrawn.Add(content.text); rbDrawCalls++; }
                }
                catch { }
            }
        }

        /// <summary>What the REAL pack was asked and answered (a postfix on PlayerPack's own two doors).</summary>
        static class RbPackWatch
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

            internal static void AfterApply(QE.Grant grant, bool __result)
            {
                try { if (__result) ApplyCalls++; }
                catch { }
            }
        }

        static bool RbInstall()
        {
            try
            {
                rbHarmony = new Harmony("wubarrk.questautotest.phase-r");
                MethodInfo label = AccessTools.Method(typeof(GUI), "DoLabel", new[] { typeof(Rect), typeof(GUIContent), typeof(GUIStyle) });
                MethodInfo button = AccessTools.Method(typeof(GUI), "DoButton", new[] { typeof(Rect), typeof(int), typeof(GUIContent), typeof(GUIStyle) });
                if (label == null) rbCaptureProblem = "GUI.DoLabel was not found";
                else rbHarmony.Patch(label, prefix: new HarmonyMethod(typeof(RbDrawCapture).GetMethod("Label", BindingFlags.Static | BindingFlags.NonPublic)));
                if (button != null) rbHarmony.Patch(button, prefix: new HarmonyMethod(typeof(RbDrawCapture).GetMethod("Button", BindingFlags.Static | BindingFlags.NonPublic)));
            }
            catch (Exception e) { rbCaptureProblem = "the screen capture could not be installed: " + e.Message; }

            bool pack = false;
            try
            {
                MethodInfo take = AccessTools.Method(typeof(PlayerPack), nameof(PlayerPack.TryTake));
                MethodInfo apply = AccessTools.Method(typeof(PlayerPack), nameof(PlayerPack.Apply));
                if (rbHarmony != null && take != null && apply != null)
                {
                    rbHarmony.Patch(take, postfix: new HarmonyMethod(typeof(RbPackWatch).GetMethod("AfterTake", BindingFlags.Static | BindingFlags.NonPublic)));
                    rbHarmony.Patch(apply, postfix: new HarmonyMethod(typeof(RbPackWatch).GetMethod("AfterApply", BindingFlags.Static | BindingFlags.NonPublic)));
                    pack = true;
                }
            }
            catch (Exception e) { Log("phase R: the pack watch could not be installed: " + e.Message); }
            Log($"phase R: screen capture {(rbCaptureProblem == null ? "installed" : "NOT installed (" + rbCaptureProblem + ")")}; pack watch {(pack ? "installed" : "NOT installed")}");
            rbPackWatched = pack;
            return rbCaptureProblem == null;
        }
        static bool rbPackWatched;

        // The top-left message line, as it is on the screen: every different text it showed.
        IEnumerator RbWatchHud()
        {
            string last = null;
            while (!finished)
            {
                string t = null;
                try { t = MessageHud.instance != null && MessageHud.instance.m_messageText != null ? MessageHud.instance.m_messageText.text : null; } catch { }
                if (!string.IsNullOrEmpty(t) && t != last) lock (rbHud) rbHud.Add(t);
                last = t;
                yield return null;
            }
        }
        static bool RbHudHas(string text) { lock (rbHud) return rbHud.Contains(text); }
        static string RbHudList() { lock (rbHud) return rbHud.Count == 0 ? "nothing" : string.Join(" || ", rbHud.Skip(Math.Max(0, rbHud.Count - 4)).Select(s => "'" + s + "'")); }

        // Clears what was seen, lets the windows paint for a while, keeps a copy.
        IEnumerator RbPaint(float seconds)
        {
            lock (rbDrawn) { rbDrawn.Clear(); rbDrawCalls = 0; }
            yield return Sec(seconds);
            lock (rbDrawn) rbSnapshot = new List<string>(rbDrawn);
        }
        static bool RbCaptureAlive => rbCaptureProblem == null && rbDrawCalls > 0;
        static string RbDrawnList() => rbSnapshot.Count == 0 ? "nothing" : string.Join(" || ", rbSnapshot.Where(s => s.Length > 0).Take(8).Select(s => "'" + (s.Length > 60 ? s.Substring(0, 60) + "..." : s) + "'")) + (rbSnapshot.Count > 8 ? $" (+{rbSnapshot.Count - 8} more)" : "");

        // ---- small readers ----------------------------------------------------------------------------------------------------------------------
        static string RbKey() { KeyResult k = ServerGame.LocalKeyOf(out _); return k.Status == KeyStatus.Ready ? k.Key : null; }
        static QE.CharacterRecord RbRec() { string k = RbKey(); return k == null ? null : QuestServer.Session?.Disk?.Store?.Find(k); }
        static QuestDialog RbDialog(string json) => !string.IsNullOrEmpty(json) && QuestJson.TryParseDialog(json, out QuestDialog d, out _) ? d : null;
        static QuestJournal RbJournal(string json) => !string.IsNullOrEmpty(json) && QuestJson.TryParseJournal(json, out QuestJournal j, out _) ? j : null;
        static int RbHave(string shared) => Player.m_localPlayer.GetInventory().CountItems(shared);
        static string RbEntries(QuestDialog d) => d == null ? "no dialog" : d.Entries.Count == 0 ? "no entries, nothing text '" + d.NothingText + "'" : string.Join(", ", d.Entries.Select(e => e.QuestId + "=" + e.State));

        static string RbFill(string text, params object[] words)
        {
            if (text == null) return null;
            for (int i = words.Length - 1; i >= 0; i--) text = text.Replace("$" + (i + 1), Convert.ToString(words[i], CultureInfo.InvariantCulture));
            return text;
        }

        // The language file's words (the repository's own Translations folder, read here, not through the mod): English under the language.
        static Dictionary<string, string> RbFileWords(string language)
        {
            string dir = Environment.GetEnvironmentVariable("QUEST_AUTOTEST_TRANSLATIONS");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
            Dictionary<string, string> words = QFlatJson.Parse(File.ReadAllText(Path.Combine(dir, "English", "quests.json")));
            if (language != "English")
                foreach (var kv in QFlatJson.Parse(File.ReadAllText(Path.Combine(dir, language, "quests.json"))))
                    if (!string.IsNullOrEmpty(kv.Value)) words[kv.Key] = kv.Value;
            return words;
        }

        // A console command, run as the host (its own admin). What it printed in the console is returned.
        static string RbRun(string line)
        {
            global::Console c = global::Console.instance;
            if (c == null) return "no console";
            c.TryRunCommand(line, false, true);
            var lines = c.m_chatBuffer.Skip(Math.Max(0, c.m_chatBuffer.Count - 3)).Where(s => s.IndexOf("quest_", StringComparison.Ordinal) >= 0).ToList();
            return lines.Count == 0 ? "(the console printed nothing)" : string.Join(" / ", lines.Select(s => Regex.Replace(s, "<[^>]+>", "")));
        }

        // The dialog of a giver, asked for the way the console stand-in does it (quest_talk), shut first when another is up.
        static bool rbTalkOk;
        static string rbTalkSaid = "";
        IEnumerator RbTalkTo(string id)
        {
            ServerQuestSource server = QuestSources.Server;
            if (QuestWindows.DialogWindow.IsOpen)
            {
                server.CloseDialog();
                yield return WaitFor(() => !QuestWindows.DialogWindow.IsOpen, 5f);
            }
            rbTalkSaid = RbRun("quest_talk " + id);
            yield return WaitFor(() => QuestWindows.DialogWindow.IsOpen && RbDialog(server.DialogJson())?.NpcId == id, 8f);
            rbTalkOk = waitOk;
            yield return Sec(0.3f);
        }

        // ------------------------------------------------------------------------------------------------------------------------------------------
        IEnumerator PhaseR()
        {
            Player p = Player.m_localPlayer;
            Inventory inv = p.GetInventory();
            ServerQuestSource server = QuestSources.Server;
            Localization loc = Localization.instance;
            string originalLanguage = loc.GetSelectedLanguage();
            bool wasTest = QuestConfig.TestQuests.Value;
            QuestBookMode wasBook = QuestConfig.QuestBook.Value;
            int coinsBase = inv.CountItems(RbCoins), hidesBase = inv.CountItems(RbHide);
            var spawned = new List<GameObject>();
            var boundIds = new List<string>();
            bool captureOn = RbInstall();
            Coroutine hud = StartCoroutine(RbWatchHud());
            string stays = "";
            bool survived = false;
            try
            {
                // ================================================================================================================ R1
                // TEST-ONLY SETUP: the settings, as Q1 and P1 set them. Test Quests off, Quest Book Files: the book a real server runs.
                QuestConfig.TestQuests.Value = false;
                QuestConfig.QuestBook.Value = QuestBookMode.Files;
                yield return WaitFor(() => QuestServer.Session != null && QuestServer.Book is EngineQuestBook && server.Ready && QuestWindows.Active && RbKey() != null, 30f);
                bool serving = waitOk;
                QuestSession session = QuestServer.Session;
                string folder = ServeRules.QuestFolderOf(Paths.ConfigPath);
                string file = Path.Combine(folder, ServeRules.StarterFileName);
                bool inRig = Paths.ConfigPath.IndexOf("autotest-", StringComparison.OrdinalIgnoreCase) >= 0;
                bool sameFile = File.Exists(file) && File.ReadAllText(file) == ServeRules.StarterText();
                int jsonFiles = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories).Length : -1;
                int total = session?.Last?.Summary?.Quests ?? -1, on = session?.Last?.Summary?.Enabled ?? -1;
                string key = RbKey();
                bool keyShape = key != null && Regex.IsMatch(key, @"^p:.+:-?\d+$");
                string saves = Utils.GetSaveDataPath(FileHelpers.FileSource.Local);
                bool savesOwn = session != null && Path.GetFullPath(session.SavePath).StartsWith(Path.GetFullPath(saveDir ?? "?"), StringComparison.OrdinalIgnoreCase);
                Check(serving && inRig && sameFile && jsonFiles == 1 && total == 3 && on == 3 && (QuestServer.Book?.QuestCount ?? -1) == 3 && keyShape && savesOwn,
                    "R1 with Test Quests off and Quest Book = Files the host's world serves the real book: the starter file is in the test client's own config folder, 3 quests on of 3",
                    $"serving {serving}; {QuestServer.Describe()}; quest folder {folder} (in the rig's own game folder: {inRig}); first-steps.json is the embedded starter text: {sameFile}, {jsonFiles} json file(s) there; quests {total}, on {on}; "
                    + $"host key '{key}' (shape p:<platform>:<character>: {keyShape}); save file {session?.SavePath} inside the run's saves ({saves}): {savesOwn}");
                if (!serving || session == null)
                {
                    Result("SKIP", "R2-R8 the rest of the phase", "the real book is not serving, so there is nothing to bind or hand in");
                    yield break;
                }

                // ================================================================================================================ R2
                // TEST-ONLY SETUP: three simple pieces through the scene, each a stand-in giver (one object, one id: the store keeps one binding per
                // object, so the huntmaster's giver is a third object).
                Vector3 fwd = p.transform.forward; fwd.y = 0f; fwd = fwd.sqrMagnitude < 1e-4f ? Vector3.forward : fwd.normalized;
                Vector3 right = Vector3.Cross(Vector3.up, fwd);
                GameObject prefab = null;
                string prefabName = null;
                foreach (string candidate in new[] { "sign", "piece_workbench", "piece_chest_wood" })
                {
                    prefab = ZNetScene.instance.GetPrefab(candidate);
                    if (prefab != null && prefab.GetComponent<ZNetView>() != null) { prefabName = candidate; break; }
                    prefab = null;
                }
                if (prefab == null) { Result("FAIL", "R2 three pieces to stand for the givers", "none of sign, piece_workbench, piece_chest_wood is in the scene"); yield break; }

                string[] ids = { RbHerald, RbTanner, RbHuntmaster };
                string[] roles = { "Herald", "Tanner", "Huntmaster" };
                string[] names = { "Sigrid the Herald", "Tilda the Tanner", "Brann the Huntmaster" };
                var said = new List<string>();
                var zdos = new List<ZDO>();
                for (int i = 0; i < 3; i++)
                {
                    Vector3 at = OnGround(p.transform.position + fwd * 6f + right * (i - 1) * 4f);
                    GameObject go = UnityEngine.Object.Instantiate(prefab, at, Quaternion.LookRotation(-fwd));
                    spawned.Add(go);
                    yield return null;
                    ZDO zdo = go.GetComponent<ZNetView>()?.GetZDO();
                    zdos.Add(zdo);
                    if (zdo == null) continue;
                    // the command path a host uses: the admin command with the object's ZDO id (quest_bind is this, with the id read off the crosshair)
                    said.Add(RbRun($"quest_bindzdo {zdo.m_uid.UserID.ToString(CultureInfo.InvariantCulture)} {zdo.m_uid.ID.ToString(CultureInfo.InvariantCulture)} {ids[i]} {roles[i]} meadowstead {names[i]}"));
                    boundIds.Add(ids[i]);
                }
                yield return Sec(0.3f);
                var store = QuestServer.Session.Disk.Store;
                var heldBy = new List<string>();
                bool allBound = true;
                for (int i = 0; i < 3; i++)
                {
                    bool has = store.BoundGivers.TryGetValue(ids[i], out QE.BoundGiver b);
                    bool exact = has && zdos[i] != null && b.ZdoUser == zdos[i].m_uid.UserID && b.ZdoId == zdos[i].m_uid.ID && b.Role == roles[i] && b.Town == "meadowstead" && b.Name == names[i] && b.Prefab == prefabName;
                    heldBy.Add($"{ids[i]}={(exact ? "held" : has ? "held, wrong" : "missing")}" + (has ? $" ({b.Prefab} {b.ZdoUser}:{b.ZdoId}, {b.Role}@{b.Town})" : ""));
                    allBound &= exact;
                    if (!has) boundIds.Remove(ids[i]);
                }
                bool npcsFound = ids.All(id => (QuestServer.Book as EngineQuestBook)?.Npcs.Find(id) != null);

                // quest_talk on each: the dialog opens with what the server shows this character
                var talk = new List<string>();
                bool talkAll = true;
                for (int i = 0; i < 3; i++)
                {
                    yield return RbTalkTo(ids[i]);
                    QuestDialog d = RbDialog(server.DialogJson());
                    bool shape = i == 0 ? d != null && d.Entries.Count == 1 && d.Entries[0].QuestId == RbTalkQuest && d.Entries[0].State == "offer"
                        : i == 1 ? d != null && d.Entries.Count == 1 && d.Entries[0].QuestId == RbHidesQuest && d.Entries[0].State == "offer"
                        : d != null && d.Entries.Count == 0 && d.NothingText == "qst_eng_nothing";
                    bool named = d != null && d.NpcName == names[i] && d.NpcRole == roles[i] && d.NpcTown == "meadowstead";
                    talkAll &= rbTalkOk && shape && named;
                    talk.Add($"{ids[i]}: window {rbTalkOk}, {RbEntries(d)}, named '{d?.NpcName}' ({d?.NpcRole}@{d?.NpcTown})");
                    if (i == 0) yield return Shot("R-dialog-herald-offer");
                }
                Check(zdos.All(z => z != null) && allBound && npcsFound && talkAll, "R2 each of the three givers is bound to a real object (the store holds it) and quest_talk opens its dialog",
                    $"{prefabName} x3 spawned; the console said: {string.Join(" | ", said)}; store: {string.Join("; ", heldBy)}; quest_talk: {string.Join("; ", talk)}");

                // ================================================================================================================ R3
                QE.CharacterRecord rec = RbRec();
                int seq0 = rec?.GrantSeq ?? 0;
                string ledger0 = null;
                p.m_customData.TryGetValue(PackGrants.DataKey, out ledger0);
                int ledgerCount0 = QE.ClientLedger.Parse(ledger0).Count;
                int coins0 = RbHave(RbCoins);
                int takes0 = RbPackWatch.TakeCalls, applies0 = RbPackWatch.ApplyCalls;

                yield return RbTalkTo(RbHerald);
                server.Accept(RbTalkQuest);
                yield return WaitFor(() => RbRec()?.Active.ContainsKey(RbTalkQuest) == true, 5f);
                bool accepted = waitOk;
                yield return RbTalkTo(RbHuntmaster);   // the talk objective: the server hears that this player opened the huntmaster's dialog
                yield return WaitFor(() => RbDialog(server.DialogJson())?.Entries.Any(e => e.QuestId == RbTalkQuest && e.State == "report") == true, 5f);
                bool report = waitOk;
                QuestDialog dw = RbDialog(server.DialogJson());
                yield return Shot("R-dialog-huntmaster-report");

                server.TurnIn(RbTalkQuest, 0);   // what the window's Complete button sends; the take request and the rewards follow on the channel
                yield return WaitFor(() => RbHave(RbCoins) == coins0 + 10 && RbRec() != null && RbRec().Grants.Count == 0 && RbRec().Done.ContainsKey(RbTalkQuest), 15f);
                bool paid = waitOk;
                rec = RbRec();
                int coins1 = RbHave(RbCoins);
                var ids3 = new List<string>();
                for (int n = seq0 + 1; n <= (rec?.GrantSeq ?? 0); n++) ids3.Add(PackGrants.ScopedId(ZNet.World.m_uid, "g-" + n.ToString("D6", CultureInfo.InvariantCulture)));
                p.m_customData.TryGetValue(PackGrants.DataKey, out string ledger1);
                QE.ClientLedger led = QE.ClientLedger.Parse(ledger1);
                bool inLedger = ids3.Count >= 1 && ids3.All(led.Has);
                bool realPack = QuestPacks.Current is PlayerPack && (!rbPackWatched || (RbPackWatch.TakeCalls == takes0 + 1 && RbPackWatch.LastTakeOk && RbPackWatch.ApplyCalls >= applies0 + ids3.Count));   // the watch is evidence when it could be installed; coins and ledger stand without it
                Check(accepted && report && paid && coins1 - coins0 == 10 && rec != null && rec.Grants.Count == 0 && rec.TurnIn == null && !rec.Active.ContainsKey(RbTalkQuest)
                      && rec.Done[RbTalkQuest].Count == 1 && inLedger && realPack && RbJournal(server.JournalJson())?.Done.Any(d => d.Id == RbTalkQuest) == true,
                    "R3 the talk quest end to end: accept at the herald, talk to the huntmaster, hand in; the real pack answers the take request, 10 Coins arrive, the grant is acknowledged and is in the character's ledger",
                    $"accepted {accepted}, the huntmaster's dialog showed 'report' {report} ({RbEntries(dw)}); Coins {coins0} -> {coins1} (want +10); server: no grant owed {rec?.Grants.Count == 0}, hand-in token spent {rec?.TurnIn == null}, "
                    + $"done {(rec != null && rec.Done.TryGetValue(RbTalkQuest, out var dr) ? dr.Count : 0)} time(s); grant ids {string.Join(",", ids3)} in the character's '{PackGrants.DataKey}' ledger: {inLedger} ({ledgerCount0} ids before, {led.Count} now); "
                    + $"pack in use {QuestPacks.Current?.GetType().Name}, watched {rbPackWatched}, TryTake called {RbPackWatch.TakeCalls - takes0}x (ok {RbPackWatch.LastTakeOk}), Apply {RbPackWatch.ApplyCalls - applies0}x for {ids3.Count} grant(s)");

                // ================================================================================================================ R5 (before R4)
                // The tanner: accept, hold FOUR hides (test-only setup: Inventory.AddItem), hand in. The hand-in can only be done once (a repeat
                // is an hour away), so the short round comes first and the full one after it, on the same accepted quest.
                yield return RbTalkTo(RbTanner);
                server.Accept(RbHidesQuest);
                yield return WaitFor(() => RbRec()?.Active.ContainsKey(RbHidesQuest) == true, 5f);
                bool tannerOn = waitOk;
                inv.AddItem("DeerHide", 4, 1, 0, 0L, "", false);
                yield return Sec(0.3f);
                yield return Shot("R-dialog-tanner-report");

                Dictionary<string, string> wordsNow = RbFileWords(QText.Language);
                string langNow = QText.Language;
                int hides4 = RbHave(RbHide), coins2 = RbHave(RbCoins), takes1 = RbPackWatch.TakeCalls;
                lock (rbHud) rbHud.Clear();
                server.TurnIn(RbHidesQuest, 0);
                string wantNow = wordsNow == null ? null : RbFill(wordsNow["qst_pack_missing"], 4, loc.Localize(RbHide), 5);
                yield return WaitFor(() => wantNow != null && RbHudHas(wantNow), 12f);
                bool shownNow = waitOk;
                yield return Sec(0.3f);
                rec = RbRec();
                bool kept = RbHave(RbHide) == hides4 && RbHave(RbCoins) == coins2 && rec != null && rec.Active.ContainsKey(RbHidesQuest) && !rec.Done.ContainsKey(RbHidesQuest) && rec.TurnIn == null && rec.Grants.Count == 0
                            && (!rbPackWatched || (RbPackWatch.TakeCalls == takes1 + 1 && !RbPackWatch.LastTakeOk));
                string denial = (QuestServer.Book as EngineQuestBook)?.LastDenial(RbKey()) ?? "?";
                if (wordsNow == null) Result("SKIP", "R5 the pack refuses a hand-in with 4 of 5 hides", "QUEST_AUTOTEST_TRANSLATIONS is not set: the language file's words are not known to the driver");
                else
                    Check(tannerOn && hides4 == 4 && kept && shownNow, "R5 with only 4 of the 5 deer hides the real pack refuses: nothing leaves, no coins, the quest stays, and the reason is on the screen in the player's language",
                        $"hides {hides4} -> {RbHave(RbHide)} (want 4), Coins {coins2} -> {RbHave(RbCoins)}, quest still active {rec?.Active.ContainsKey(RbHidesQuest)}, token spent {rec?.TurnIn == null}, TryTake {RbPackWatch.TakeCalls - takes1}x refused {!RbPackWatch.LastTakeOk} "
                        + $"({RbPackWatch.LastTake}); the screen ({langNow}) wants '{wantNow}', it showed {RbHudList()}; the server was told '{denial}'");

                // the same refusal in German: switched the way the game's settings do it, read from the same place
                loc.SetLanguage("German");
                yield return null;
                yield return Sec(0.4f);
                Dictionary<string, string> wordsDe = RbFileWords("German");
                if (wordsDe == null || QText.Language != "German") Result("SKIP", "R5b the same refusal in German", wordsDe == null ? "the translation files are not known to the driver" : $"the language is {QText.Language}, not German");
                else
                {
                    string wantDe = RbFill(wordsDe["qst_pack_missing"], 4, loc.Localize(RbHide), 5);
                    int takes2 = RbPackWatch.TakeCalls;
                    lock (rbHud) rbHud.Clear();
                    server.TurnIn(RbHidesQuest, 0);
                    yield return WaitFor(() => RbHudHas(wantDe), 12f);
                    bool shownDe = waitOk;
                    rec = RbRec();
                    Check(shownDe && wantDe != wantNow && RbHave(RbHide) == 4 && rec != null && rec.Active.ContainsKey(RbHidesQuest) && (!rbPackWatched || RbPackWatch.TakeCalls == takes2 + 1),
                        "R5b the same refusal with the game in German is drawn in German, with the game's own German item name",
                        $"the screen wants '{wantDe}' (item '{loc.Localize(RbHide)}'), it showed {RbHudList()}; hides {RbHave(RbHide)}, quest still active {rec?.Active.ContainsKey(RbHidesQuest)}");
                }
                loc.SetLanguage(originalLanguage);
                yield return null;
                yield return Sec(0.4f);

                // ================================================================================================================ R4
                inv.AddItem("DeerHide", 2, 1, 0, 0L, "", false);   // 4 + 2: one more than the quest needs, so "exactly 5 leave" can be seen
                yield return Sec(0.3f);
                int hides6 = RbHave(RbHide), coins3 = RbHave(RbCoins), takes3 = RbPackWatch.TakeCalls, applies3 = RbPackWatch.ApplyCalls;
                int seq3 = RbRec()?.GrantSeq ?? 0;
                server.TurnIn(RbHidesQuest, 0);
                yield return WaitFor(() => RbHave(RbCoins) == coins3 + 40 && RbRec() != null && RbRec().Grants.Count == 0 && RbRec().Done.ContainsKey(RbHidesQuest), 15f);
                bool paid2 = waitOk;
                rec = RbRec();
                var ids4 = new List<string>();
                for (int n = seq3 + 1; n <= (rec?.GrantSeq ?? 0); n++) ids4.Add(PackGrants.ScopedId(ZNet.World.m_uid, "g-" + n.ToString("D6", CultureInfo.InvariantCulture)));
                p.m_customData.TryGetValue(PackGrants.DataKey, out string ledger2);
                QE.ClientLedger led2 = QE.ClientLedger.Parse(ledger2);
                int hidesLeft = RbHave(RbHide);
                Check(paid2 && hides6 == 6 && hides6 - hidesLeft == 5 && RbHave(RbCoins) - coins3 == 40 && rec != null && rec.Grants.Count == 0 && rec.TurnIn == null && !rec.Active.ContainsKey(RbHidesQuest)
                      && ids4.Count >= 1 && ids4.All(led2.Has) && QuestPacks.Current is PlayerPack && (!rbPackWatched || (RbPackWatch.TakeCalls == takes3 + 1 && RbPackWatch.LastTakeOk && RbPackWatch.LastTake.Contains("DeerHide x5") && RbPackWatch.ApplyCalls >= applies3 + ids4.Count)),
                    "R4 with 5 deer hides in the pack the hand-in takes exactly 5 from the real pack and pays 40 Coins",
                    $"hides {hides6} -> {hidesLeft} ({hides6 - hidesLeft} left the pack, want 5), Coins {coins3} -> {RbHave(RbCoins)} (want +40); the pack was asked to take: {RbPackWatch.LastTake} (ok {RbPackWatch.LastTakeOk}); "
                    + $"no grant owed {rec?.Grants.Count == 0}; grant ids {string.Join(",", ids4)} in the ledger {ids4.All(led2.Has)}; quest done {rec?.Done.ContainsKey(RbHidesQuest)}");
                yield return Sec(0.5f);
                yield return Shot("R-dialog-tanner-cooldown");

                // ================================================================================================================ R6, R7
                yield return RbLanguageRound("German", "de", "R6");
                yield return RbLanguageRound("Japanese", "ja", "R7");

                // ================================================================================================================ R9
                // No phase leaks quest state to the next (2026-12-14: R left the Tanner's hides quest on its one-hour cooldown and J, which runs next, found nothing to offer). The two
                // quests R handed in go back to "never taken" while the real book still serves: QsClear abandons an active one through the server's Abandon request and drops a done
                // record and its cooldown from the in-process server's own record (TEST-ONLY SETUP: no command does the second; a single-player game is its own server).
                yield return QsClear(new[] { RbTalkQuest, RbHidesQuest });
                Check(qsClean, "R9 the two quests this phase handed in are put back to never taken (the herald's news and the tanner's hides: no active, done or cooldown record left for the next phase)", qsNote);
                survived = true;
            }
            finally
            {
                // UNDO, as far as the test client's own world allows. Nothing here waits (a finally cannot).
                try { StopCoroutine(hud); } catch { }
                try { if (QuestWindows.DialogWindow.IsOpen) server.CloseDialog(); } catch { }
                try { if (QuestWindows.JournalWindow.IsOpen) QuestWindows.ToggleJournalFromOutside(); } catch { }
                try { QuestWindows._showFinished = false; } catch { }
                try { loc.SetLanguage(originalLanguage); } catch { }
                foreach (string id in boundIds) { try { RbRun("quest_unbind " + id); } catch { } }
                foreach (GameObject go in spawned) { try { if (go != null) ZNetScene.instance.Destroy(go); } catch { } }
                try
                {
                    int extraCoins = inv.CountItems(RbCoins) - coinsBase, extraHides = inv.CountItems(RbHide) - hidesBase;
                    if (extraCoins > 0) inv.RemoveItem(RbCoins, extraCoins);
                    if (extraHides > 0) inv.RemoveItem(RbHide, extraHides);
                }
                catch { }
                try { rbHarmony?.UnpatchSelf(); } catch { }
                QuestConfig.TestQuests.Value = wasTest;
                QuestConfig.QuestBook.Value = wasBook;
            }

            // ================================================================================================================ R8
            yield return Sec(1.0f);
            var left = QuestServer.Session?.Disk?.Store?.BoundGivers;
            QE.CharacterRecord last = RbRec();
            p.m_customData.TryGetValue(PackGrants.DataKey, out string finalLedger);
            stays = $"the character's record in the world's quest file ({last?.Done.Count ?? 0} quests done, {last?.GrantSeq ?? 0} grants made) and {QE.ClientLedger.Parse(finalLedger).Count} applied-grant id(s) in the character's '{PackGrants.DataKey}'; "
                    + $"the starter file in {ServeRules.QuestFolderOf(Paths.ConfigPath)}; all of it lives in this run's own folders (the saves in {saveDir}, the config in the mirrored client) and goes with them unless the run was kept (-Keep)";
            Check(QuestConfig.TestQuests.Value == wasTest && QuestConfig.QuestBook.Value == wasBook && !spawned.Any(g => g != null) && (left == null || !left.Keys.Any(k => k.StartsWith("meadowstead.", StringComparison.OrdinalIgnoreCase)))
                  && RbHave(RbCoins) == coinsBase && RbHave(RbHide) == hidesBase && loc.GetSelectedLanguage() == originalLanguage && QText.Language == originalLanguage && !QuestWindows.WindowOpen,
                "R8 what the phase set up is undone: settings, language, the three pieces, the three bindings, the coins and hides, the windows",
                $"Test Quests {QuestConfig.TestQuests.Value} (was {wasTest}), Quest Book {QuestConfig.QuestBook.Value} (was {wasBook}); pieces left {spawned.Count(g => g != null)}; meadowstead.* bindings left {left?.Keys.Count(k => k.StartsWith("meadowstead.", StringComparison.OrdinalIgnoreCase)) ?? 0}; "
                + $"Coins {RbHave(RbCoins)} (base {coinsBase}), hides {RbHave(RbHide)} (base {hidesBase}); language {loc.GetSelectedLanguage()} (was {originalLanguage}); phase ran to its end {survived}. STAYS: {stays}");
        }

        // One language, two windows: the herald with nothing left to offer, and the journal's Finished tab, each as a picture and as words.
        IEnumerator RbLanguageRound(string language, string tag, string id)
        {
            ServerQuestSource server = QuestSources.Server;
            Localization loc = Localization.instance;
            loc.SetLanguage(language);
            yield return null;
            yield return Sec(0.5f);
            Dictionary<string, string> words = RbFileWords(language);
            Dictionary<string, string> english = RbFileWords("English");
            if (words == null || QText.Language != language)
            {
                Result("SKIP", id + " the real windows in " + language, words == null ? "QUEST_AUTOTEST_TRANSLATIONS is not set: the language file's words are not known to the driver" : $"the language is {QText.Language}, not {language}");
                yield break;
            }

            // ---- (a) the herald's dialog, with nothing to offer: his only quest is done and does not repeat. (Until milestone 3 this was the
            // huntmaster's giver; with kills credited the huntmaster now offer the boars' quest once the herald's is done.)
            yield return RbTalkTo(RbHerald);
            bool opened = rbTalkOk;
            QuestDialog d = RbDialog(server.DialogJson());
            string token = QuestWindows._dialog?.NothingText ?? "";
            string wantNothing = words["qst_eng_nothing"], enNothing = english["qst_eng_nothing"];
            string resolved = QE.EngineText.Resolve(token);
            Check(opened && d != null && d.Entries.Count == 0 && token == "qst_eng_nothing" && resolved == wantNothing && wantNothing != token && wantNothing != enNothing,
                id + "a in " + language + " the herald, with nothing left to offer, sends the token qst_eng_nothing and the window turns it into the language file's words",
                $"dialog {RbEntries(d)}; the window holds the token '{token}'; its own resolver gives '{resolved}'; the {language} file says '{wantNothing}' (English '{enNothing}')");
            yield return RbPaint(0.8f);
            if (!RbCaptureAlive)
                Result("SKIP", id + "b in " + language + " the nothing line is drawn on the screen in " + language, rbCaptureProblem ?? "the screen capture saw nothing painted while the window was open");
            else
            {
                bool drawn = rbSnapshot.Contains(wantNothing);
                bool noToken = !rbSnapshot.Any(s => s.IndexOf("qst_", StringComparison.Ordinal) >= 0 || s == enNothing);
                Check(drawn && noToken, id + "b in " + language + " the window paints the language file's words for it, not the token and not English",
                    $"wanted '{wantNothing}' painted {drawn}; no token or English line painted {noToken}; {rbSnapshot.Count} different labels and buttons were painted: {RbDrawnList()}");
            }
            yield return Shot("R-dialog-" + tag);
            server.CloseDialog();
            yield return WaitFor(() => !QuestWindows.DialogWindow.IsOpen, 5f);

            // ---- (b) the journal, on its Finished tab (the tab is a click in the real window: here its flag is set, test-only setup)
            QuestWindows.ToggleJournalFromOutside();
            yield return WaitFor(() => QuestWindows.JournalWindow.IsOpen, 5f);
            QuestWindows._showFinished = true;
            yield return Sec(0.4f);
            QuestJournal j = RbJournal(server.JournalJson());
            string activeLabel = RbFill(words["qst_tab_active"], (j?.Active.Count ?? 0) + (j != null && j.MaxActive > 0 ? "/" + j.MaxActive : ""));
            string finishedLabel = RbFill(words["qst_tab_finished"], j?.Done.Count ?? 0);
            string findWork = words["qst_find_work"];
            string enFinished = RbFill(english["qst_tab_finished"], j?.Done.Count ?? 0), enWork = english["qst_find_work"];
            string viaMod = QText.L("qst_tab_finished", j?.Done.Count ?? 0), workViaMod = QText.L("qst_find_work");
            Check(j != null && j.Done.Count == 2 && j.Active.Count == 0 && j.Done.Any(x => x.Id == RbTalkQuest) && j.Done.Any(x => x.Id == RbHidesQuest) && viaMod == finishedLabel && workViaMod == findWork && finishedLabel != enFinished && findWork != enWork,
                id + "c in " + language + " the journal holds the two finished quests and the mod's lookup gives the language file's words for its Finished tab and its empty-pane line",
                $"journal: {j?.Active.Count} active, {j?.Done.Count} finished ({string.Join(", ", j?.Done.Select(x => x.Title) ?? new string[0])}); tab '{viaMod}' (file '{finishedLabel}', English '{enFinished}'); pane line '{workViaMod}' (file '{findWork}')");
            yield return RbPaint(0.8f);
            if (!RbCaptureAlive)
                Result("SKIP", id + "d in " + language + " the journal is drawn on the screen in " + language, rbCaptureProblem ?? "the screen capture saw nothing painted while the window was open");
            else
            {
                bool tabs = rbSnapshot.Contains(finishedLabel) && rbSnapshot.Contains(activeLabel);
                bool work = rbSnapshot.Contains(findWork);
                bool titles = rbSnapshot.Contains("News for the Huntmaster") && rbSnapshot.Contains("Hides for the Drying Racks");   // starter rewrite 2026-12-13; the quests' own titles: the author's words, shown as they are
                bool noEnglish = !rbSnapshot.Any(s => s.IndexOf("qst_", StringComparison.Ordinal) >= 0 || s == enFinished || s == enWork);
                Check(tabs && work && titles && noEnglish, id + "d in " + language + " the journal paints the language file's words (tabs and pane line), with the quests' own titles as written, and no token or English line",
                    $"tabs '{activeLabel}' + '{finishedLabel}' painted {tabs}; pane line '{findWork}' painted {work}; the two finished titles painted {titles}; no token or English {noEnglish}; {rbSnapshot.Count} different labels and buttons were painted: {RbDrawnList()}");
            }
            yield return Shot("R-journal-" + tag);
            QuestWindows.ToggleJournalFromOutside();
            yield return WaitFor(() => !QuestWindows.JournalWindow.IsOpen, 5f);
            QuestWindows._showFinished = false;
        }
    }
}
