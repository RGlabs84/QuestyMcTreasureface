// Phase M: THE TWO-PLAYER TEST (Order of Ops v1 step 9; Autotester Standard v2.2 section 5). The real Valheim CLIENT joins a real
// DEDICATED SERVER over the network (127.0.0.1) and plays the real book through the real channel; the server's half is
// MpServerMain below (QUEST_AUTOTEST_MODE=mpserver). Only tools\run-mp.ps1 starts either; the single-player autotest never reaches
// phase M (AutoTest.cs: the row is there so the phase table is whole, and without QUEST_MP_TARGET it is a "not selected" line).
//
// COPIED FROM Fatty's tools\fatty-autotest\src\Multiplayer.cs (itself Njord's): the join (MpJoin), the one routed-RPC ask-and-answer
// channel for the TEST (QuestMP_Cmd / QuestMP_Reply; the mod's own channel is NOT routed: QuestMod_C2S on the connection's own ZRpc), the stop
// request that saves, the server role's shape. The stand-in second player is the server's own stand-in connection from PhaseServer.cs
// (two clients on one Steam account show the server the same Steam id, so the server plays the second party: Autotester Standard section 5).
//
// THREE CLIENT SESSIONS (QUEST_MP_SESSION), the server restarted between the second and the third:
//   refuse  the ServerSync handshake REFUSES a mismatched client: the client's own copy of QuestConfig.Sync.CurrentVersion is set below the
//           server's MinimumRequiredVersion before it joins (the same setting ServerSync sends in its version message), and it must never
//           reach the world; the status is ErrorVersion.
//   play    M1-M17: a matching client joins and is let in; the real book is served under the character's key (the server's own owner check of
//           the character ZDO); an admin binds three givers from the client through vanilla RemoteCommand; a SECOND player (the server's
//           stand-in) holds a hand-in token and an unacknowledged reward; the client forges requests (a frame naming the other player's key
//           after its own fields, the other player's token in a "taken", the other player's reward id in an acknowledgement, the other
//           player's character id as its own) and none of it touches the other player; then the client plays two quests to the end with
//           a real item taken from the real pack and real coins paid; the world save holds the client's record; the admin list is emptied
//           and the admin command is refused.
//   again   after the server was stopped WITH A SAVE and started again: the same character gets the same key, its two finished quests and
//           the three bound givers, read from the quest file the first server run wrote.
//
// WHAT IT CANNOT SHOW (said in every report): two real clients at once (one Steam account), a second player's own input or screen,
// a client that does not run the mod at all, an older DLL (the "mismatched" client is this build telling the server an older version), the
// range of a giver (the server does not check where a client stands: Quests/Server/EngineQuestBook.cs says so in its header), and a second human's judgement.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using QuestMod;
using QuestMod.Configuration;
using QuestMod.Quests;
using QuestMod.Quests.Server;
using UnityEngine;
using QE = QuestMod.Quests.Engine;

namespace QuestAutoTest
{
    public partial class AutoTest
    {
        static string MpTarget => Environment.GetEnvironmentVariable("QUEST_MP_TARGET");
        static string MpSession => Environment.GetEnvironmentVariable("QUEST_MP_SESSION") ?? "play";
        static string MpStateFile => Path.Combine(Environment.GetEnvironmentVariable("QUEST_MP_STATE") ?? Out, "mp-state.txt");

        const string MpHostB = "Steam_90000000000000002";   // the second player's connection (a stand-in on the server: no such account exists)
        const long MpCharB = 7770002L, MpUidB = 9202L;
        static string MpKeyB => "p:" + MpHostB + ":" + MpCharB.ToString(CultureInfo.InvariantCulture);

        // ================================================================================================================== the server role

        static AutoTest mpSelf;
        static StandIn mpB;
        static ZDO mpZdoB;
        static string mpClientHost = "", mpClientBare = "";   // read from the real peer; never written to a result (Redact)

        IEnumerator MpServerMain()
        {
            phase = "MS";
            mpSelf = this;
            try { File.WriteAllLines(Path.Combine(Out, "phases.txt"), new[] { "MS" }); } catch { }
            Log($"QuestAutoTest (two-player server role): results in {Out}");
            yield return WaitFor(() => ZNet.instance != null && ZRoutedRpc.instance != null && ZNet.instance.IsServer() && ZoneSystem.instance != null && ZDOMan.instance != null, 900f);
            if (!waitOk) { Result("FAIL", "MS0 a server world", "no ZNet server within 900 s"); WriteDone("no world"); finished = true; yield break; }
            yield return WaitFor(() => QuestServer.Session != null && QuestServer.Book is EngineQuestBook, 180f);
            bool up = waitOk;
            EngineQuestBook book = Real;
            QuestSession session = QuestServer.Session;
            string folder = ServeRules.QuestFolderOf(BepInEx.Paths.ConfigPath);
            Check(up && book != null && session != null && book.QuestCount == 3 && session.Last != null && session.Last.Summary.Quests == 3 && File.Exists(Path.Combine(folder, ServeRules.StarterFileName))
                  && Path.GetFullPath(session.SavePath).StartsWith(Path.GetFullPath(Utils.GetSaveDataPath(FileHelpers.FileSource.Local)), StringComparison.OrdinalIgnoreCase),
                "MS1 the server serves the real book (Quest Book = Files, the starter set): 3 quests on of 3 (kills are credited since milestone 3), saving beside the world in this run's own save folder",
                $"up {up}; {QuestServer.Describe()}; starter file {(File.Exists(Path.Combine(folder, ServeRules.StarterFileName)) ? "there" : "MISSING")}; save file {session?.SavePath}");

            ZRoutedRpc.instance.Register<string>("QuestMP_Cmd", (sender, cmd) => mpSelf.StartCoroutine(Flat(MpServerDo(sender, cmd), "server command " + cmd)));
            Log("two-player server role: listening for QuestMP_Cmd");

            // A hidden Windows server cannot be sent Ctrl+C: the runner drops stop-request.txt, the server saves and quits (Njord's, Fatty's).
            string stopReq = Path.Combine(Out, "stop-request.txt"), stopSaved = Path.Combine(Out, "stop-saved.txt");
            while (!finished)
            {
                yield return Sec(1f);
                if (!File.Exists(stopReq)) continue;
                try { File.Delete(stopReq); } catch { }
                string how;
                try { ZNet.instance.Save(true); how = "saved (ZNet.Save sync)"; }
                catch (Exception e) { how = "save threw: " + e.Message; }
                Log("server: stop requested; " + how);
                try { File.WriteAllText(stopSaved, how + "\n"); } catch { }
                ReportErrors(0, "log over the whole server run");
                finished = true;
                WriteDone("server stopped by the runner");
                yield return Sec(2f);
                Application.Quit();
                yield break;
            }
        }

        static ZNetPeer MpRealPeer()
        {
            ZNet net = ZNet.instance;
            if (net == null) return null;
            foreach (ZNetPeer p in net.GetPeers())
                if (p != null && p.IsReady() && p.m_socket != null && p.m_socket.GetHostName() != MpHostB) return p;
            return null;
        }

        static string Redact(string text)
        {
            if (text == null) return "";
            if (mpClientHost.Length > 0) text = text.Replace(mpClientHost, "<account>");
            if (mpClientBare.Length > 0) text = text.Replace(mpClientBare, "<id>");
            return text;
        }

        // The key the server holds for the real client right now (made by the mod's own code from the connection and the character ZDO), or null.
        static string MpClientKey()
        {
            ZNetPeer real = MpRealPeer();
            if (real == null) return null;
            KeyResult kr = ServerGame.KeyOf(real, true, out _);
            return kr.Status == KeyStatus.Ready ? kr.Key : null;
        }

        static string MpRecordLine(string key)
        {
            EngineQuestBook book = Real;
            QE.CharacterRecord r = key == null || book == null ? null : book.Store.Find(key);
            if (r == null) return "found=False";
            string denial = book.LastDenial(key);
            return $"found=True; active={string.Join(",", r.Active.Keys.OrderBy(x => x, StringComparer.Ordinal))}; done={string.Join(",", r.Done.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + ":" + x.Value.Count))}; "
                   + $"tracked={r.Tracked ?? ""}; grants={string.Join(",", r.Grants.Keys.OrderBy(x => x, StringComparer.Ordinal))}; turnin={(r.TurnIn != null ? r.TurnIn.QuestId + "@" + r.TurnIn.Token : "none")}; seq={r.GrantSeq}; name={r.Name}; denial={denial}";
        }

        static IEnumerator MpServerDo(long sender, string cmd)
        {
            yield return null;   // never inside the RPC handler's own call (a stand-in peer is listed in ZNet's table for a moment)
            phase = "MS";
            string[] a = (cmd ?? "").Split(' ');
            string reply;
            ZNetPeer real = MpRealPeer();
            if (real != null) { mpClientHost = real.m_socket.GetHostName(); mpClientBare = mpClientHost.IndexOf('_') >= 0 ? mpClientHost.Substring(mpClientHost.IndexOf('_') + 1) : mpClientHost; }
            try
            {
                switch (a[0])
                {
                    case "who": reply = MpWho(); break;
                    case "givers": reply = MpGivers(); break;
                    case "rec":
                    {
                        string who = a.Length > 1 ? a[1] : "client";
                        string key = who == "B" ? MpKeyB : who == "claimed" && mpClientHost.Length > 0 ? "p:" + mpClientHost + ":" + MpCharB.ToString(CultureInfo.InvariantCulture) : MpClientKey();
                        reply = MpRecordLine(key);
                        break;
                    }
                    case "records": reply = "count=" + (Real?.Store.Characters.Count ?? -1); break;
                    case "other": reply = MpOther(); break;
                    case "save": reply = MpSave(); break;
                    case "deadmin": reply = MpDeadmin(); break;
                    case "makeadmin": reply = MpMakeAdmin(); break;
                    case "cleanup": reply = MpCleanup(); break;
                    default: reply = "unknown command " + a[0]; break;
                }
            }
            catch (Exception e) { reply = "threw " + e.GetType().Name + ": " + e.Message; Result("FAIL", "MS the server command '" + a[0] + "' threw", e.ToString()); }
            reply = Redact(reply);
            Log($"server: '{cmd}' from {sender}: {reply}");
            Result("INFO", "server command " + a[0], reply);
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, "QuestMP_Reply", reply);
        }

        // Who the server says the connection is: read from the server's own tables, never from a packet.
        static string MpWho()
        {
            ZNet net = ZNet.instance;
            ZNetPeer real = MpRealPeer();
            if (real == null) return "peers=0";
            string host = real.m_socket.GetHostName();
            ZDO z = !real.m_characterID.IsNone() ? ZDOMan.instance.GetZDO(real.m_characterID) : null;
            bool zok = z != null && z.IsValid();
            long owner = zok ? z.GetOwner() : 0L;
            long pid = zok ? z.GetLong(ZDOVars.s_playerID, 0L) : 0L;
            string pname = zok ? z.GetString(ZDOVars.s_playerName, "") : "";
            KeyResult kr = ServerGame.KeyOf(real, true, out string cname);
            string key = kr.Status == KeyStatus.Ready ? kr.Key : null;
            long keyChar = 0;
            if (key != null) long.TryParse(key.Substring(key.LastIndexOf(':') + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out keyChar);
            bool shape = key != null && key == "p:" + host + ":" + pid.ToString(CultureInfo.InvariantCulture);
            bool ownAccount = key != null && key.StartsWith("p:" + host + ":", StringComparison.Ordinal);
            bool held = key != null && QuestServer.KeyOfPeer.TryGetValue(real.m_uid, out string h) && h == key;
            QE.CharacterRecord rec = key != null && Real != null ? Real.Store.Find(key) : null;
            bool admin = net.IsAdmin(host);
            int peers = net.GetPeers().Count(p => p != null && p.IsReady() && p.m_socket != null && p.m_socket.GetHostName() != MpHostB);
            string line = $"peers={peers}; uid={real.m_uid}; charZdo={zok}; charOwnedByPeer={owner == real.m_uid && owner != 0}; pid={pid}; pname={pname}; keyStatus={kr.Status}; keyIsAccountAndCharacter={shape}; keyOwnAccount={ownAccount}; keyChar={keyChar}; keyHeld={held}; admin={admin}; record={rec != null}; recName={rec?.Name}";
            if (kr.Status == KeyStatus.Ready && !mpWhoChecked)
            {
                mpWhoChecked = true;
                Check(zok && owner == real.m_uid && owner != 0 && shape && held && rec != null && peers == 1,
                    "MS2 the server made the connection's key itself: its own table says this peer owns the character ZDO it named, the key is p:<the socket's platform id>:<that ZDO's player id>, and a record exists under it",
                    Redact(line));
            }
            return line;
        }
        static bool mpWhoChecked;

        static string MpGivers()
        {
            EngineQuestBook book = Real;
            if (book == null) return "n=-1";
            var parts = book.Store.BoundGivers.Values.OrderBy(g => g.NpcId, StringComparer.OrdinalIgnoreCase)
                .Select(g => $"{g.NpcId}={g.Prefab}:{g.ZdoUser}:{g.ZdoId}:{g.Role}@{g.Town}");
            return $"n={book.Store.BoundGivers.Count}; " + string.Join("; ", parts);
        }

        // The SECOND PLAYER: a stand-in connection with a character of its own (SETUP, said so: a second real client cannot exist on one Steam account).
        // It finishes the herald's quest and leaves its reward UNACKNOWLEDGED, then takes the tanner's quest and hands in, leaving the take request
        // UNANSWERED: the second player holds a reward id and a hand-in token for the real client to forge against.
        static string MpOther()
        {
            EngineQuestBook book = Real;
            if (book == null) return "no real book";
            if (mpB != null) return "already set up";
            mpB = new StandIn(MpHostB, MpUidB);
            mpZdoB = MakeZdo("Player", new Vector3(6000f, 30f, -6600f), MpUidB, MpCharB, "Otherplayer");
            mpB.Peer.m_characterID = mpZdoB.m_uid;
            // SETUP: the server places the second player where its character ZDO is, and milestone 4's reach rule (Giver Range, 8 m: EngineQuestBook.InReach,
            // GiverReach.Check) refuses a dialog, an accept or a hand-in from further than that: the first run left it at (6000, -6600), far from every giver, and
            // the server refused each request ("too far from the giver"; the record shows only the last denial, qst_eng_not_on). So the stand-in is put by each giver
            // before it speaks to it, as a player walking up would be. Every request is still the real one.
            string why = MpStandAt(RbHerald);
            if (why != null) return why;
            From(mpB.Peer, QuestRequest.OpenDialog, RbHerald, 0);
            From(mpB.Peer, QuestRequest.Accept, RbTalkQuest, 0);
            why = MpStandAt(RbHuntmaster);
            if (why != null) return why;
            From(mpB.Peer, QuestRequest.OpenDialog, RbHuntmaster, 0);
            From(mpB.Peer, QuestRequest.TurnIn, RbTalkQuest, 0);
            QE.TakeRequest t1 = book.PendingTake(MpKeyB);
            if (t1 == null) return "the second player's hand-in made no take request: " + MpRecordLine(MpKeyB);
            var pkg = new ZPackage();
            QuestFrames.WriteTaken(new ZPackageWire(pkg), t1.Token, true, "");
            SendFrame(mpB, pkg.GetArray());                                   // the stand-in's "taken": the quest finishes and a reward is owed, never acknowledged
            why = MpStandAt(RbTanner);
            if (why != null) return why;
            From(mpB.Peer, QuestRequest.OpenDialog, RbTanner, 0);
            From(mpB.Peer, QuestRequest.Accept, RbHidesQuest, 0);
            From(mpB.Peer, QuestRequest.TurnIn, RbHidesQuest, 0);               // a take request is now waiting; no answer is ever sent
            QE.CharacterRecord r = book.Store.Find(MpKeyB);
            QE.TakeRequest t2 = book.PendingTake(MpKeyB);
            List<QE.Grant> owed = book.UnackedGrants(MpKeyB);
            if (r == null || t2 == null || r.TurnIn == null || owed.Count == 0) return "the second player's setup is incomplete: " + MpRecordLine(MpKeyB);
            return $"keyB={MpKeyB}; charB={MpCharB}; tokenB={r.TurnIn.Token}; grantB={owed[0].Id}; owed={owed.Count}; {MpRecordLine(MpKeyB)}";
        }

        // SETUP: the second player's character ZDO is moved to 1 m from a bound giver's own object (read from the server's table), the place the server then
        // reads for the reach rule. Null when it was done, else why it could not be.
        static string MpStandAt(string npcId)
        {
            EngineQuestBook book = Real;
            if (book == null || !book.Store.BoundGivers.TryGetValue(npcId, out QE.BoundGiver b)) return "the second player cannot be put by '" + npcId + "': no such bound giver";
            ZDO g = ZDOMan.instance.GetZDO(new ZDOID(b.ZdoUser, b.ZdoId));
            if (g == null || !g.IsValid()) return "the second player cannot be put by '" + npcId + "': its object is not in the server's table";
            Vector3 p = g.GetPosition();
            mpZdoB.SetPosition(new Vector3(p.x + 1f, p.y, p.z));
            return null;
        }

        static string MpSave()
        {
            QuestSession session = QuestServer.Session;
            EngineQuestBook book = Real;
            if (session == null || book == null) return "no session";
            string key = MpClientKey();
            int before = session.Disk.Saves;
            ZNet.instance.Save(true);   // the game's own world save: the mod's postfix writes the quest file with it (QuestSavePatch)
            int after = session.Disk.Saves;
            string file = Path.GetFullPath(session.SavePath);
            bool exists = File.Exists(file);
            QE.QuestStore store = null; string why = "";
            if (exists) { try { store = QE.StoreJson.Read(File.ReadAllText(file)); } catch (Exception e) { why = e.Message; } }
            QE.CharacterRecord rec = null;
            bool holdsClient = store != null && key != null && store.Characters.TryGetValue(key, out rec);
            QE.CharacterRecord recB = null;
            bool holdsB = store != null && store.Characters.TryGetValue(MpKeyB, out recB);
            int clientDone = rec != null ? rec.Done.Count(x => x.Value.Count > 0) : -1;
            bool inRun = file.StartsWith(Path.GetFullPath(Utils.GetSaveDataPath(FileHelpers.FileSource.Local)), StringComparison.OrdinalIgnoreCase);
            string line = $"saves={before}>{after}; fileExists={exists}; fileBytes={(exists ? new FileInfo(file).Length : 0)}; insideRunSaves={inRun}; validJson={store != null}{(why.Length > 0 ? " (" + why + ")" : "")}; holdsClient={holdsClient}; clientDone={clientDone}; clientGrantsOwed={(rec != null ? rec.Grants.Count : -1)}; holdsB={holdsB}; bGrantsOwed={(recB != null ? recB.Grants.Count : -1)}; bTurnIn={(recB != null && recB.TurnIn != null)}; givers={(store != null ? store.BoundGivers.Count : -1)}";
            Check(after == before + 1 && exists && inRun && store != null && holdsClient && clientDone == 2 && holdsB && store.BoundGivers.Count == 3,
                "MS3 a world save writes the quest file beside the world, and the file holds the real client's record with its two finished quests, the second player's record and the three bound givers",
                Redact(line));
            return line;
        }

        // Setup (2026-12-13): the run starts with an empty admin list so the client joins as an ORDINARY player; after the settings checks the
        // server puts this connection on its own list (SyncedList.Add writes adminlist.txt) for the admin steps.
        static string MpMakeAdmin()
        {
            ZNetPeer real = MpRealPeer();
            if (real == null) return "no real peer";
            string host = real.m_socket.GetHostName();
            bool before = ZNet.instance.IsAdmin(host);
            if (!before) ZNet.instance.m_adminList.Add(host);
            return $"before={before}; admin={ZNet.instance.IsAdmin(host)}";
        }

        static string MpDeadmin()
        {
            ZNetPeer real = MpRealPeer();
            if (real == null) return "no real peer";
            string host = real.m_socket.GetHostName();
            string bare = host.IndexOf('_') >= 0 ? host.Substring(host.IndexOf('_') + 1) : host;
            bool before = ZNet.instance.IsAdmin(host);
            ZNet.instance.m_adminList.Remove(host);
            ZNet.instance.m_adminList.Remove(bare);
            bool after = ZNet.instance.IsAdmin(host);
            Check(before && !after, "MS4 the server's own admin list is what decides who is an admin: taking the client off it (setup) makes vanilla's IsAdmin say no", $"admin before {before}, after {after}");
            return $"admin={after}";
        }

        static string MpCleanup()
        {
            string said = "";
            try { if (mpB != null && ZNet.instance != null) ZNet.instance.Disconnect(mpB.Peer); said += "the second player's connection dropped; "; } catch (Exception e) { said += "disconnect threw " + e.Message + "; "; }
            try { Cleanup(); said += "stand-in ZDOs destroyed; "; } catch (Exception e) { said += "cleanup threw " + e.Message + "; "; }
            return said.Trim();
        }

        // ================================================================================================================== the client role

        static string mpReply;

        static IEnumerator MpAsk(string cmd, float timeout = 40f)
        {
            mpReply = null;
            ZRoutedRpc.instance.InvokeRoutedRPC("QuestMP_Cmd", cmd);
            yield return WaitFor(() => mpReply != null, timeout);
            if (mpReply == null) mpReply = "(no reply in " + timeout + " s)";
            Log($"asked '{cmd}': {mpReply}");
        }

        // One field of a server reply ("k=v; k2=v2"), or null.
        static string MpF(string reply, string key)
        {
            Match m = Regex.Match(reply ?? "", "(?:^|; )" + Regex.Escape(key) + "=([^;]*)");
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }
        static bool MpT(string reply, string key) => MpF(reply, key) == "True";
        static List<string> MpList(string reply, string key) => (MpF(reply, key) ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();

        // A frame on the real channel, as a real client sends one (ServerQuestSource.SendFrame), but any bytes the test chooses.
        static bool MpSendRaw(Action<ZPackage> build)
        {
            ZNet net = ZNet.instance;
            ZNetPeer server = net != null ? net.GetServerPeer() : null;
            if (server == null || server.m_rpc == null || !server.IsReady()) return false;
            var pkg = new ZPackage();
            build(pkg);
            server.m_rpc.Invoke(QuestRules.ClientToServer, pkg);
            return true;
        }

        static string mpJoinProblem;

        // Joins the throwaway server by address (Fatty's MpJoin). Returns with Player.m_localPlayer in a loaded world, or with mpJoinProblem set.
        IEnumerator MpJoin(bool expectRefusal)
        {
            mpJoinProblem = null;
            var profile = EnsureCharacter();
            Game.SetProfile(profile.GetFilename(), profile.m_fileSource);
            string target = MpTarget;
            int c = target.LastIndexOf(':');
            string pw = Environment.GetEnvironmentVariable("QUEST_MP_PASSWORD") ?? "";
            typeof(FejdStartup).GetProperty("ServerPassword", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                .GetSetMethod(true).Invoke(null, new object[] { pw });
            ZNet.m_onlineBackend = OnlineBackendType.Steamworks;
            ZNet.SetServer(false, false, false, "", pw, null);
            ZNet.SetServerHost(target.Substring(0, c), int.Parse(target.Substring(c + 1), IC), OnlineBackendType.Steamworks);
            FejdStartup.instance.LoadMainScene();
            float t0 = Time.realtimeSinceStartup;
            if (expectRefusal)
            {
                yield return WaitFor(() => Player.m_localPlayer != null || ZNet.GetConnectionStatus() == ZNet.ConnectionStatus.ErrorVersion, 150f);
                if (Player.m_localPlayer != null) mpJoinProblem = "the client reached the world although its version was refused";
                else if (!waitOk) mpJoinProblem = $"no answer within 150 s (status {ZNet.GetConnectionStatus()})";
                yield break;
            }
            yield return WaitFor(() => Player.m_localPlayer != null && ZoneSystem.instance != null && ZoneSystem.instance.IsActiveAreaLoaded() && !Player.m_localPlayer.IsTeleporting(), 600f);
            if (!waitOk) { mpJoinProblem = $"not in the server's world within 600 s (status {ZNet.GetConnectionStatus()})"; yield break; }
            ZRoutedRpc.instance.Register<string>("QuestMP_Reply", (sender, r) => mpReply = r);
            yield return Sec(6f);
            Player.m_localPlayer.SetGodMode(true);
            Player.m_localPlayer.SetGhostMode(true);
            inWorld = true;
            mpJoinSeconds = Time.realtimeSinceStartup - t0;
        }
        static float mpJoinSeconds;

        // The entry in the one phase table (AutoTest.cs): which session this process is decides what it does.
        IEnumerator PhaseM()
        {
            string session = MpSession;
            if (session == "refuse") yield return MpRefuse();
            else if (session == "again") yield return MpAgain();
            else yield return MpPlay();
        }

        // ---------------------------------------------------------------------------------------------------- session "refuse"
        IEnumerator MpRefuse()
        {
            string was = QuestConfig.Sync.CurrentVersion;
            const string Older = "0.0.0";
            QuestConfig.Sync.CurrentVersion = Older;   // ServerSync's VersionCheck copies it into the version message at every new connection (ServerSync.cs: VersionCheck.Initialize)
            yield return MpJoin(true);
            ZNet.ConnectionStatus status = ZNet.GetConnectionStatus();
            string panel = "";
            yield return Sec(4f);
            try { if (FejdStartup.instance != null && FejdStartup.instance.m_connectionFailedError != null) panel = FejdStartup.instance.m_connectionFailedError.text; } catch { }
            QuestConfig.Sync.CurrentVersion = was;
            Check(mpJoinProblem == null && status == ZNet.ConnectionStatus.ErrorVersion && Player.m_localPlayer == null,
                "M0 the ServerSync handshake REFUSES a client whose version is below the server's minimum: it never reaches the world, and the status is ErrorVersion",
                $"this client told the server it is version {Older} (the server requires {ModInfo.Version}); connection status {status}; in a world {Player.m_localPlayer != null}; the error panel says '{Regex.Replace(panel ?? "", "\\s+", " ")}'{(mpJoinProblem != null ? "; PROBLEM: " + mpJoinProblem : "")}");
            yield return Shot("M-refused");
        }

        // ---------------------------------------------------------------------------------------------------- session "again"
        IEnumerator MpAgain()
        {
            Dictionary<string, string> st = File.Exists(MpStateFile) ? File.ReadAllLines(MpStateFile).Where(l => l.Contains('=')).ToDictionary(l => l.Split('=')[0], l => l.Substring(l.IndexOf('=') + 1)) : new Dictionary<string, string>();
            if (!st.ContainsKey("id")) { Result("FAIL", "M20 state from the first session", "no " + MpStateFile); yield break; }
            yield return MpJoin(false);
            if (mpJoinProblem != null) { Result("FAIL", "M20 join after the server restart", mpJoinProblem); yield break; }
            Player p = Player.m_localPlayer;
            ServerQuestSource q = QuestSources.Server;
            yield return WaitFor(() => q.Ready, 120f);
            bool served = waitOk;
            yield return MpAsk("who");
            string who = mpReply;
            QuestJournal j = RbJournal(q.JournalJson());
            Check(served && MpT(who, "charOwnedByPeer") && MpF(who, "keyStatus") == "Ready" && MpF(who, "keyChar") == st["id"] && p.GetPlayerID().ToString(IC) == st["id"] && MpT(who, "record") && MpT(who, "keyOwnAccount"),
                "M20 after a server restart the same character gets the same key: the server rebuilt it from the connection and the character ZDO, and found the record it saved",
                $"served {served}; this character's id {p.GetPlayerID()} (first session {st["id"]}); the server's key has character {MpF(who, "keyChar")}, status {MpF(who, "keyStatus")}, own account {MpF(who, "keyOwnAccount")}, record found {MpF(who, "record")}");
            Check(j != null && j.Active.Count == 0 && j.Done.Count == 2 && j.Done.Any(d => d.Id == RbTalkQuest) && j.Done.Any(d => d.Id == RbHidesQuest),
                "M21 the client's journal after the restart holds its two finished quests: they were read back from the quest file the first server run wrote",
                $"journal: {j?.Active.Count} active, {j?.Done.Count} finished ({string.Join(", ", j?.Done.Select(d => d.Id) ?? new string[0])})");
            yield return MpAsk("givers");
            string givers = mpReply;
            q.OpenDialog(RbHerald);
            yield return WaitFor(() => RbDialog(q.DialogJson())?.NpcId == RbHerald, 20f);
            QuestDialog d = RbDialog(q.DialogJson());
            Check(MpF(givers, "n") == "3" && givers.Contains(RbHerald + "=sign:") && givers.Contains(RbTanner + "=sign:") && givers.Contains(RbHuntmaster + "=sign:") && d != null && d.NpcId == RbHerald && !d.Entries.Any(e => e.QuestId == RbTalkQuest && e.State == "offer"),
                "M22 the three bound givers survived the restart (read back from the quest file) and the herald still serves its dialog, with the finished quest no longer on offer",
                $"the server holds {MpF(givers, "n")} givers; the herald's dialog: {(d == null ? "none" : RbEntries(d))}");
            yield return Shot("M-again");
        }

        // ---------------------------------------------------------------------------------------------------- session "play"
        IEnumerator MpTalk(string id)
        {
            ServerQuestSource q = QuestSources.Server;
            q.OpenDialog(id);
            yield return WaitFor(() => RbDialog(q.DialogJson())?.NpcId == id, 20f);
            mpTalkOk = waitOk;
            yield return Sec(0.3f);
        }
        static bool mpTalkOk;

        static string MpRecOf(string reply, string field) => MpF(reply, field) ?? "";

        IEnumerator MpPlay()
        {
            ServerQuestSource q = QuestSources.Server;
            long myId = 0; string myName = "";
            var spawned = new List<GameObject>();
            long originalId = 0;
            ZDO myZdo = null;
            int coinsBase = 0, hidesBase = 0;
            try
            {
                // ---- M1 join: the handshake lets a matching client in, and the server's own setting is the one in force here ----------------
                yield return MpJoin(false);
                if (mpJoinProblem != null) { Result("FAIL", "M1 join", mpJoinProblem); yield break; }
                Player p = Player.m_localPlayer;
                Inventory inv = p.GetInventory();
                myId = p.GetPlayerID(); myName = p.GetPlayerName();
                originalId = myId;
                myZdo = p.m_nview != null ? p.m_nview.GetZDO() : null;
                coinsBase = inv.CountItems(RbCoins); hidesBase = inv.CountItems(RbHide);
                // This client's own cfg says Quest Book = Off (the runner wrote it); the server's value, Files, is what is in force (hard rule 4).
                string inForce = QuestConfig.QuestBook.Value.ToString();
                Check(inForce == QuestBookMode.Files.ToString(),
                    "M1 a client of the same version joins (the ServerSync handshake lets it in), and the server's Quest Book setting, not this client's own cfg (Off), is what runs here",
                    $"in the server's world after {mpJoinSeconds:0} s as {myName} ({myId}), {ModInfo.Name} {ModInfo.Version}; Quest Book in force '{inForce}' (this client's cfg file says Off)");

                // ---- M2, M3: served under the character's key; admin ------------------------------------------------------------------
                yield return WaitFor(() => q.Ready, 120f);
                bool served = waitOk;
                yield return MpAsk("who");
                string who = mpReply;
                QuestJournal j0 = RbJournal(q.JournalJson());
                Check(served && j0 != null && j0.MaxActive > 0 && j0.Active.Count == 0 && j0.Done.Count == 0
                      && MpT(who, "charZdo") && MpT(who, "charOwnedByPeer") && MpF(who, "keyStatus") == "Ready" && MpT(who, "keyIsAccountAndCharacter") && MpT(who, "keyHeld")
                      && MpF(who, "keyChar") == myId.ToString(IC) && MpF(who, "pid") == myId.ToString(IC) && MpF(who, "pname") == myName && MpT(who, "record") && MpF(who, "recName") == myName,
                    "M2 the client is served the real book under its per-character key: the server's own table says this peer owns the character ZDO, the key is p:<platform id>:<character id>, and the record carries the character's name",
                    $"journal arrived {served} ({j0?.Active.Count} active, {j0?.Done.Count} finished, up to {j0?.MaxActive} at once); server: {who}; this client's own character id {myId}, name {myName}");
                // ---- M1b an ORDINARY player first: not an admin, and its own cfg file still holds its own value while the server's is in force ----
                bool wasAdmin = MpT(who, "admin");
                string cfgPath = Path.Combine(BepInEx.Paths.ConfigPath, ModInfo.Guid + ".cfg");
                string cfgText = File.Exists(cfgPath) ? File.ReadAllText(cfgPath) : "";
                bool fileOwn = System.Text.RegularExpressions.Regex.IsMatch(cfgText, @"(?m)^\s*Quest Book\s*=\s*Off\s*$");
                Check(!wasAdmin && fileOwn && QuestConfig.QuestBook.Value == QuestBookMode.Files,
                    "M1b as an ORDINARY player (not on the server's admin list) the server's Quest Book (Files) is in force while this client's own cfg file keeps its own value (Off)",
                    $"admin {wasAdmin}; in force {QuestConfig.QuestBook.Value}; the file says '{System.Text.RegularExpressions.Regex.Match(cfgText, @"(?m)^\s*Quest Book\s*=.*$").Value.Trim()}'");
                yield return MpAsk("makeadmin");
                yield return Sec(1f);
                yield return MpAsk("who");
                who = mpReply;
                bool admin = MpT(who, "admin");
                Check(admin && !wasAdmin, "M3 after the ordinary-player checks the server puts this client on its own admin list (setup) and vanilla's IsAdmin says yes (the id is never printed)", $"the server's IsAdmin for this connection: {MpF(who, "admin")}");

                // ---- M4 an admin binds three givers from the client, through vanilla RemoteCommand --------------------------------------
                Vector3 fwd = p.transform.forward; fwd.y = 0f; fwd = fwd.sqrMagnitude < 1e-4f ? Vector3.forward : fwd.normalized;
                Vector3 right = Vector3.Cross(Vector3.up, fwd);
                GameObject prefab = ZNetScene.instance.GetPrefab("sign");
                string[] ids = { RbHerald, RbTanner, RbHuntmaster };
                string[] roles = { "Herald", "Tanner", "Huntmaster" };
                string[] names = { "Sigrid the Herald", "Tilda the Tanner", "Brann the Huntmaster" };
                var zdos = new List<ZDO>();
                if (prefab == null) Result("FAIL", "M4 three pieces to stand for the givers", "the 'sign' prefab is not in the scene");
                else
                {
                    for (int i = 0; i < 3; i++)
                    {
                        Vector3 at = OnGround(p.transform.position + fwd * 6f + right * (i - 1) * 4f);
                        GameObject go = UnityEngine.Object.Instantiate(prefab, at, Quaternion.LookRotation(-fwd));
                        spawned.Add(go);
                        yield return null;
                        zdos.Add(go.GetComponent<ZNetView>()?.GetZDO());
                    }
                }
                string given = "";
                string givers = "";
                bool bound = false;
                if (!admin) Result("SKIP", "M4 an admin binds three givers from the client through vanilla RemoteCommand", "NOT ASSESSED: the client is not on the server's admin list (M3)");
                else if (zdos.Count == 3 && zdos.All(z => z != null))
                {
                    var lines = new List<string>();
                    for (int i = 0; i < 3; i++)
                        lines.Add($"quest_bindzdo {zdos[i].m_uid.UserID.ToString(IC)} {zdos[i].m_uid.ID.ToString(IC)} {ids[i]} {roles[i]} meadowstead {names[i]}");
                    float t0 = Time.realtimeSinceStartup; int round = 0;
                    do
                    {
                        // the CLIENT'S OWN console command: the mod routes it to the server through ZNet.RemoteCommand (QuestCommands.RouteToServer); the server's
                        // vanilla RPC_RemoteCommand tests its admin list against this connection and runs it (ZNet.cs:3156)
                        for (int i = 0; i < 3; i++) if (givers.IndexOf(ids[i] + "=", StringComparison.Ordinal) < 0) given = RbRun(lines[i]);
                        yield return Sec(4f);
                        yield return MpAsk("givers");
                        givers = mpReply;
                        round++;
                    } while (MpF(givers, "n") != "3" && Time.realtimeSinceStartup - t0 < 60f && round < 6);
                    bound = true;
                    for (int i = 0; i < 3; i++)
                        bound &= givers.Contains($"{ids[i]}=sign:{zdos[i].m_uid.UserID.ToString(IC)}:{zdos[i].m_uid.ID.ToString(IC)}:{roles[i]}@meadowstead");
                    Check(bound && MpF(givers, "n") == "3",
                        "M4 an admin binds three givers from the client through vanilla RemoteCommand: the server finds each object in ITS OWN ZDO table and reads the prefab from there",
                        $"the client's console said '{given}'; the server then holds {givers} (wanted sign objects with the ZDO ids this client's pieces have, after {round} round(s))");
                }
                else Result("FAIL", "M4 three pieces to stand for the givers", $"{zdos.Count(z => z != null)} of 3 pieces have a ZDO");
                yield return Sec(0.3f);
                if (!bound) { Result("SKIP", "M5-M16 the quests and the forged requests", "NOT ASSESSED: the three givers are not bound, so nothing can be handed in"); yield break; }

                // ---- M5 a SECOND player holds a reward and a hand-in token on the server (setup) ------------------------------------------
                yield return MpAsk("other", 90f);
                string other = mpReply;
                string tokenB = MpF(other, "tokenB"), grantB = MpF(other, "grantB");
                bool otherOk = !string.IsNullOrEmpty(tokenB) && !string.IsNullOrEmpty(grantB) && MpList(other, "active").Contains(RbHidesQuest) && MpF(other, "done") == RbTalkQuest + ":1" && MpF(other, "turnin") != null && MpF(other, "turnin").StartsWith(RbHidesQuest + "@", StringComparison.Ordinal);
                Check(otherOk, "M5 (setup) the server holds a second player's record: the herald's quest finished with its reward still owed, the tanner's quest handed in with the take request unanswered",
                    $"the server says: {other}");
                if (!otherOk) { Result("SKIP", "M6-M10 the forged requests", "NOT ASSESSED: the second player could not be set up (M5)"); }

                // ---- M6 the client takes the tanner's quest through its real window path ----------------------------------------------------
                yield return MpTalk(RbTanner);
                QuestDialog dt = RbDialog(q.DialogJson());
                bool tannerOffers = mpTalkOk && dt != null && dt.Entries.Any(e => e.QuestId == RbHidesQuest && e.State == "offer");
                q.Accept(RbHidesQuest);
                yield return WaitFor(() => RbJournal(q.JournalJson())?.Find(RbHidesQuest) != null, 15f);
                bool inJournal = waitOk;
                yield return MpAsk("rec client");
                string mine = mpReply;
                Check(tannerOffers && inJournal && MpList(mine, "active").Contains(RbHidesQuest) && MpF(mine, "done") == "",
                    "M6 the client opens the bound tanner's dialog over the real connection, takes the quest, and the server's record shows it active under the client's key",
                    $"the dialog: {RbEntries(dt)}; in the client's journal {inJournal}; server record: {mine}");

                if (otherOk)
                {
                    // ---- M7 a frame that NAMES another player's key after its own fields ------------------------------------------------------
                    yield return MpAsk("rec B");
                    string bBefore = mpReply;
                    string keyB = MpF(other, "keyB");
                    MpSendRaw(pkg =>
                    {
                        QuestFrames.WriteRequest(new ZPackageWire(pkg), QuestRequest.Track, RbHidesQuest, 1);   // the sender's own request: pin the hides quest
                        pkg.Write(keyB);                                                                         // ...then another player's key as extra bytes
                        pkg.Write(MpCharB);
                    });
                    yield return WaitFor(() => RbJournal(q.JournalJson())?.Tracked == RbHidesQuest, 15f);
                    bool pinnedMine = waitOk;
                    yield return Sec(1f);
                    yield return MpAsk("rec B");
                    string bAfter = mpReply;
                    yield return MpAsk("rec client");
                    mine = mpReply;
                    Check(pinnedMine && MpF(mine, "tracked") == RbHidesQuest && MpF(bAfter, "tracked") == MpF(bBefore, "tracked") && MpF(bAfter, "active") == MpF(bBefore, "active") && MpF(bAfter, "done") == MpF(bBefore, "done") && MpF(bAfter, "turnin") == MpF(bBefore, "turnin"),
                        "M7 a request frame that names another player's key in extra bytes is heard as the SENDER'S request and nothing else: the protocol has no sender field, so the claim buys nothing",
                        $"the sender's own record now tracks '{MpF(mine, "tracked")}' (journal {pinnedMine}); the second player's record before: [{bBefore}] after: [{bAfter}]");

                    // ---- M8 a "taken" carrying another player's token ------------------------------------------------------------------------------
                    int coinsBeforeForge = inv.CountItems(RbCoins), hidesBeforeForge = inv.CountItems(RbHide);
                    MpSendRaw(pkg => QuestFrames.WriteTaken(new ZPackageWire(pkg), tokenB, true, ""));    // "I took the items": the other player's token, claimed as taken
                    MpSendRaw(pkg => QuestFrames.WriteTaken(new ZPackageWire(pkg), tokenB, false, "cancel"));   // and the same token claimed as NOT taken (to cancel the other's hand-in)
                    yield return Sec(3f);
                    yield return MpAsk("rec B");
                    bAfter = mpReply;
                    yield return MpAsk("rec client");
                    mine = mpReply;
                    Check(MpF(bAfter, "turnin") == MpF(bBefore, "turnin") && MpList(bAfter, "active").Contains(RbHidesQuest) && MpF(bAfter, "done") == MpF(bBefore, "done") && MpF(bAfter, "grants") == MpF(bBefore, "grants")
                          && MpF(mine, "done") == "" && MpF(mine, "grants") == "" && MpF(mine, "turnin") == "none" && MpList(mine, "active").Contains(RbHidesQuest) && inv.CountItems(RbCoins) == coinsBeforeForge && inv.CountItems(RbHide) == hidesBeforeForge,
                        "M8 a 'taken' (and a 'not taken') with ANOTHER player's token is refused: the second player's hand-in is still waiting, the sender has no quest finished and no reward owed",
                        $"second player's record after: [{bAfter}] (before: turnin {MpF(bBefore, "turnin")}); the sender's record: [{mine}]; coins {coinsBeforeForge} -> {inv.CountItems(RbCoins)}, hides {hidesBeforeForge} -> {inv.CountItems(RbHide)}");

                    // ---- M9 an acknowledgement naming another player's reward id ----------------------------------------------------------------
                    MpSendRaw(pkg => QuestFrames.WriteAck(new ZPackageWire(pkg), new List<string> { grantB }));
                    yield return Sec(3f);
                    yield return MpAsk("rec B");
                    bAfter = mpReply;
                    Check(MpList(bAfter, "grants").Contains(grantB) && MpF(bAfter, "grants") == MpF(bBefore, "grants"),
                        "M9 an acknowledgement naming ANOTHER player's reward id changes nothing: the server only drops ids that are the sender's own, so the second player's reward is still owed",
                        $"the id sent {grantB}; the second player's rewards owed afterwards: '{MpF(bAfter, "grants")}' (before: '{MpF(bBefore, "grants")}')");

                    // ---- M10 the client names ANOTHER CHARACTER ID as its own -----------------------------------------------------------------
                    yield return MpAsk("records");
                    int recordsBefore = int.Parse(MpF(mpReply, "count") ?? "-1", IC);
                    bool claimed = false; string claimWho = "", claimRec = "";
                    QuestJournal jClaim = null;
                    if (myZdo != null && myZdo.IsValid())
                    {
                        myZdo.Set(ZDOVars.s_playerID, MpCharB);   // the client's own character ZDO says it is the second player's character (it owns that ZDO, so the server's owner check passes)
                        // the claim reaches the server with the next ZDO update; ask again every 3 s until the answer is the fresh record's
                        for (int tries = 0; tries < 12; tries++)
                        {
                            MpSendRaw(pkg => QuestFrames.WriteRequest(new ZPackageWire(pkg), QuestRequest.Refresh, "", 0));
                            yield return Sec(3f);
                            QuestJournal jj = RbJournal(q.JournalJson());
                            if (jj != null && jj.Active.Count == 0 && jj.Tracked == "") break;
                        }
                        yield return Sec(1f);
                        yield return MpAsk("who");
                        claimWho = mpReply;
                        yield return MpAsk("rec claimed");
                        claimRec = mpReply;
                        jClaim = RbJournal(q.JournalJson());
                        claimed = true;
                        myZdo.Set(ZDOVars.s_playerID, originalId);   // put back at once (and again in the finally below)
                    }
                    yield return MpAsk("rec B");
                    bAfter = mpReply;
                    yield return MpAsk("records");
                    int recordsAfter = int.Parse(MpF(mpReply, "count") ?? "-1", IC);
                    Check(claimed && MpF(claimWho, "keyChar") == MpCharB.ToString(IC) && MpT(claimWho, "keyOwnAccount") && MpT(claimWho, "keyIsAccountAndCharacter") && MpF(claimRec, "found") == "True" && MpF(claimRec, "active") == "" && MpF(claimRec, "done") == ""
                          && jClaim != null && jClaim.Active.Count == 0 && jClaim.Done.Count == 0 && MpF(bAfter, "active") == MpF(bBefore, "active") && MpF(bAfter, "done") == MpF(bBefore, "done") && MpF(bAfter, "turnin") == MpF(bBefore, "turnin") && recordsAfter == recordsBefore + 1,
                        "M10 a client that claims ANOTHER character's id gets a fresh record under ITS OWN platform id, never the other player's: the key is p:<the socket's platform id>:<claimed id>",
                        $"claimed {claimed}; the server's key then: character {MpF(claimWho, "keyChar")}, own account {MpF(claimWho, "keyOwnAccount")}; the record under it: [{claimRec}]; this client's journal while it claimed: {jClaim?.Active.Count} active, {jClaim?.Done.Count} finished (the second player has 1 active and 1 finished); " +
                        $"the second player's record unchanged {MpF(bAfter, "active") == MpF(bBefore, "active") && MpF(bAfter, "done") == MpF(bBefore, "done")}; records on the server {recordsBefore} -> {recordsAfter}");
                    // back to its own identity: the same key as before, its own quest still there
                    myZdo.Set(ZDOVars.s_playerID, originalId);
                    bool backHome = false;
                    for (int tries = 0; tries < 12 && !backHome; tries++)
                    {
                        MpSendRaw(pkg => QuestFrames.WriteRequest(new ZPackageWire(pkg), QuestRequest.Refresh, "", 0));
                        yield return Sec(3f);
                        backHome = RbJournal(q.JournalJson())?.Find(RbHidesQuest) != null;
                    }
                    yield return MpAsk("who");
                    Check(backHome && MpF(mpReply, "keyChar") == originalId.ToString(IC) && MpT(mpReply, "keyHeld"), "M11 with its own character id put back the client is served its own record again (the tanner's quest is still active)", $"journal has the quest {backHome}; server: {mpReply}");
                }

                // ---- M12 the herald's quest, end to end: accept at the herald, talk to the huntmaster, hand in; 10 Coins from the real pack ----------------
                int coins0 = RbHave(RbCoins);
                yield return MpTalk(RbHerald);
                q.Accept(RbTalkQuest);
                yield return WaitFor(() => RbJournal(q.JournalJson())?.Find(RbTalkQuest) != null, 15f);
                bool heraldOn = waitOk;
                yield return MpTalk(RbHuntmaster);
                yield return WaitFor(() => RbDialog(q.DialogJson())?.Entries.Any(e => e.QuestId == RbTalkQuest && e.State == "report") == true, 15f);
                bool report = waitOk;
                q.TurnIn(RbTalkQuest, 0);
                yield return WaitFor(() => RbHave(RbCoins) == coins0 + 10, 30f);
                bool paid = waitOk;
                yield return Sec(2f);
                yield return MpAsk("rec client");
                mine = mpReply;
                Check(heraldOn && report && paid && MpList(mine, "done").Contains(RbTalkQuest + ":1") && MpF(mine, "grants") == "" && MpF(mine, "turnin") == "none" && QuestPacks.Current is QuestMod.Quests.Client.PlayerPack,
                    "M12 the herald's quest end to end over the real connection: accepted, talked, handed in; the client's real pack answers the take request, 10 Coins arrive, the reward is acknowledged and the server's record shows it finished",
                    $"accepted {heraldOn}, the huntmaster's dialog showed 'report' {report}; Coins {coins0} -> {RbHave(RbCoins)} (want +10); server record: [{mine}]; pack in use {QuestPacks.Current?.GetType().Name}");
                yield return Shot("M-herald-done");

                // ---- M13 the tanner's quest: a REAL item taken from the real pack, a real reward paid ------------------------------------------------
                inv.AddItem("DeerHide", 5, 1, 0, 0L, "", false);   // SETUP: the pack holds what the quest asks for
                yield return Sec(0.5f);
                int hides0 = RbHave(RbHide), coins1 = RbHave(RbCoins);
                yield return MpTalk(RbTanner);
                q.TurnIn(RbHidesQuest, 0);
                yield return WaitFor(() => RbHave(RbCoins) == coins1 + 40 && RbHave(RbHide) == hides0 - 5, 30f);
                bool paid2 = waitOk;
                yield return Sec(2f);
                yield return MpAsk("rec client");
                mine = mpReply;
                Check(paid2 && hides0 - RbHave(RbHide) == 5 && RbHave(RbCoins) - coins1 == 40 && MpList(mine, "done").Contains(RbHidesQuest + ":1") && MpF(mine, "grants") == "" && MpF(mine, "turnin") == "none" && MpList(mine, "active").Count == 0,
                    "M13 the tanner's quest over the real connection: the pack holds 5 deer hides, the hand-in takes exactly 5 from it, 40 Coins arrive, and the server's record shows both quests finished and nothing owed",
                    $"hides {hides0} -> {RbHave(RbHide)} (5 left the pack), Coins {coins1} -> {RbHave(RbCoins)} (want +40); server record: [{mine}]");
                yield return Shot("M-tanner-done");

                // ---- M14 the world save --------------------------------------------------------------------------------------------------------
                yield return MpAsk("save", 90f);
                string save = mpReply;
                Check(MpT(save, "fileExists") && MpT(save, "validJson") && MpT(save, "holdsClient") && MpF(save, "clientDone") == "2" && MpT(save, "holdsB") && MpF(save, "givers") == "3" && MpT(save, "insideRunSaves"),
                    "M14 after a world save the server's quest file holds this client's record with both finished quests (read by the server from the file it wrote)",
                    $"server: {save}");

                // ---- M15 not an admin any more: the admin command is refused ----------------------------------------------------------------------
                yield return MpAsk("deadmin");
                bool off = MpF(mpReply, "admin") == "False";
                int chat0 = global::Console.instance != null ? global::Console.instance.m_chatBuffer.Count : 0;
                RbRun($"quest_bindzdo {zdos[0].m_uid.UserID.ToString(IC)} {zdos[0].m_uid.ID.ToString(IC)} denied.giver Herald meadowstead Nobody");
                yield return WaitFor(() => global::Console.instance != null && global::Console.instance.m_chatBuffer.Skip(chat0).Any(l => l.IndexOf("You are not admin", StringComparison.Ordinal) >= 0), 15f);
                bool printed = waitOk;
                yield return Sec(1f);
                yield return MpAsk("givers");
                Check(off && printed && !mpReply.Contains("denied.giver") && MpF(mpReply, "n") == "3",
                    "M15 once the server's admin list no longer holds this client, its quest_bindzdo is refused by vanilla ('You are not admin' comes back to its console) and no giver is added",
                    $"admin list says {MpF(mpReply, "admin")} after the server's change; the refusal reached this client's console {printed}; the server's givers: {mpReply}");
                yield return Shot("M-end");

                // ---- state for the restarted server's session --------------------------------------------------------------------------------------------
                File.WriteAllText(MpStateFile, $"id={myId.ToString(IC)}\nname={myName}\n");
                Result("PASS", "M16 state for the third session written", "the character id and name, for the check after the server's restart");
            }
            finally
            {
                try { if (myZdo != null && myZdo.IsValid() && originalId != 0) myZdo.Set(ZDOVars.s_playerID, originalId); } catch { }
                try { ZRoutedRpc.instance?.InvokeRoutedRPC("QuestMP_Cmd", "cleanup"); } catch { }
                foreach (GameObject go in spawned) { try { if (go != null) ZNetScene.instance.Destroy(go); } catch { } }
            }
            yield return Sec(2f);
        }

    }
}
