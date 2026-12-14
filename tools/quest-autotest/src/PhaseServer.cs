// The SERVER role: the driver rides along with the server smoke on a real dedicated server (QUEST_AUTOTEST_MODE=server) and
// checks the server's half of hard rule 3 where it actually runs. No client joins a smoke, so the connections are stand-ins:
// a ZNetPeer over a socket this file makes, which answers with a platform id the test chose and keeps what the server sends.
// A stand-in peer is in ZNet's peer list only inside one method, never across a frame.
//
// What this cannot show, and says so: a REAL client's packets (the two-player rig's job).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using HarmonyLib;
using QuestMod;
using QuestMod.Configuration;
using QuestMod.Quests;
using QuestMod.Quests.Server;
using QuestMod.Quests.Treasure;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace QuestAutoTest
{
    public partial class AutoTest
    {
        // A connection that goes nowhere: it says who it is, and remembers what was sent down it.
        sealed class StandInSocket : ISocket
        {
            readonly string host;
            public readonly List<ZPackage> Sent = new List<ZPackage>();
            public StandInSocket(string hostName) { host = hostName; }
            public bool IsConnected() => true;
            public void Send(ZPackage pkg) => Sent.Add(new ZPackage(pkg.GetArray()));
            public ZPackage Recv() => null;
            public int GetSendQueueSize() => 0;
            public int GetCurrentSendRate() => 0;
            public bool IsHost() => false;
            public void Dispose() { }
            public bool GotNewData() => false;
            public void Close() { }
            public string GetEndPointString() => host;
            public void GetAndResetStats(out int totalSent, out int totalRecv) { totalSent = 0; totalRecv = 0; }
            public void GetConnectionQuality(out float localQuality, out float remoteQuality, out int ping, out float outByteSec, out float inByteSec) { localQuality = remoteQuality = 1f; ping = 0; outByteSec = inByteSec = 0f; }
            public ISocket Accept() => null;
            public int GetHostPort() => 0;
            public bool Flush() => true;
            public string GetHostName() => host;
            public void VersionMatch() { }
        }

        static ZPackage Request(QuestRequest kind, string id, int arg, byte protocol = QuestRules.Protocol)
        {
            var p = new ZPackage();
            p.Write(protocol);
            p.Write((byte)kind);
            p.Write(id ?? "");
            p.Write(arg);
            return new ZPackage(p.GetArray());   // a fresh package positioned at its start, as one off the wire is
        }

        // Sends one request as if it came in on `peer`'s connection, with the peer in ZNet's list for exactly that call.
        static void From(ZNetPeer peer, QuestRequest kind, string id, int arg, bool listed = true)
        {
            ZNet net = ZNet.instance;
            if (listed) net.m_peers.Add(peer);
            try { QuestServer.OnRequest(peer.m_rpc, Request(kind, id, arg)); }
            finally { if (listed) net.m_peers.Remove(peer); }
        }

        // The server's last answer on a stand-in connection: (it has quests, the journal, the dialog), or null when it sent nothing.
        static Tuple<bool, string, string> LastAnswer(StandInSocket socket)
        {
            // Protocol 2 (slice 2): the protocol byte, then a frame-kind byte (QuestChannel.WriteState). The last packet may be a Take or
            // a Grants frame, so the newest STATE frame is the answer.
            for (int i = socket.Sent.Count - 1; i >= 0; i--)
            {
                ZPackage p = new ZPackage(socket.Sent[i].GetArray());
                int method = p.ReadInt();                      // ZRpc.Invoke writes the method's hash first (ZRpc.cs:274)
                if (method != QuestRules.ServerToClient.GetStableHashCode()) continue;
                ZPackage body = p.ReadPackage();
                if (body.ReadByte() != QuestRules.Protocol) continue;
                if (body.ReadByte() != (byte)ServerFrame.State) continue;
                return Tuple.Create(body.ReadBool(), body.ReadString(), body.ReadString());
            }
            return null;
        }

        static QuestJournal ReadJournal(string json) => !string.IsNullOrEmpty(json) && QuestJson.TryParseJournal(json, out QuestJournal j, out _) ? j : null;
        static QuestDialog ReadDialog(string json) => !string.IsNullOrEmpty(json) && QuestJson.TryParseDialog(json, out QuestDialog d, out _) ? d : null;

        IEnumerator ServerMain()
        {
            phase = "S";
            Log($"QuestAutoTest (server role): results in {Out}");
            yield return WaitFor(() => ZNet.instance != null && ZNet.instance.IsServer() && ZoneSystem.instance != null, 600f);
            if (!waitOk) { Result("FAIL", "S0 a server world", "no ZNet server within 600 s"); WriteDone("no world"); finished = true; yield break; }
            yield return Sec(5f);

            LineWatch.Install();
            int mark = ErrorWatch.Mark();
            try { ServerChecks(); }
            catch (Exception e) { Result("FAIL", "S the server checks threw", e.ToString()); }
            yield return Sec(1f);

            // S13 to S20: the real book, on the same server, after the test book's checks (the book is switched at run time).
            yield return RealBookMain();
            yield return Sec(2f);
            ReportErrors(mark, "log during the server checks");
            finished = true;

            // The shutdown write (the smoke script checks it after the server is gone): the state the script compares against is
            // written BEFORE done.txt, then the server is ended the way its owner ends it, Application.Quit, which runs the game's own
            // OnApplicationQuit -> Game.Shutdown -> ZNet.Shutdown (Game.cs:397-420, ZNet.cs:649). Only when the script asks (QUEST_AUTOTEST_QUIT=1).
            bool quit = Environment.GetEnvironmentVariable("QUEST_AUTOTEST_QUIT") == "1";
            WriteShutdownState();
            WriteDone(null);
            if (quit)
            {
                yield return Sec(3f);
                Log("Application.Quit (the server's own shutdown, for the shutdown-save check)");
                Application.Quit();
                yield return Sec(90f);
                Log("the server did not exit within 90 s of Application.Quit; killing it");
                System.Diagnostics.Process.GetCurrentProcess().Kill();
            }
        }

        static void ServerChecks()
        {
            Check(BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(ModInfo.Guid, out var info) && info.Metadata.Version.ToString() == ModInfo.Version,
                "S1 the mod is loaded on the dedicated server", info != null ? $"{info.Metadata.Name} {info.Metadata.Version}" : "not in the chainloader");

            Patches patches = Harmony.GetPatchInfo(AccessTools.Method(typeof(ZNet), "OnNewConnection"));
            bool channel = patches != null && patches.Postfixes.Any(p => p.owner == ModInfo.Guid);
            Check(channel, "S2 the quest channel is registered on every new connection", channel ? "a postfix of the mod on ZNet.OnNewConnection" : "no postfix of the mod on ZNet.OnNewConnection");

            Check(Plugin.Headless && Harmony.GetPatchInfo(AccessTools.Method(typeof(Menu), "Show")) == null, "S3 nothing that draws is patched on a server",
                $"headless {Plugin.Headless}, Menu.Show patched by {(Harmony.GetPatchInfo(AccessTools.Method(typeof(Menu), "Show"))?.Owners.Count ?? 0)} owner(s)");

            var book = QuestServer.Book as TestQuestBook;
            Check(QuestConfig.TestQuests.Value && book != null && book.QuestCount == 3, "S4 with the server's Test Quests setting on, the server holds the test book",
                $"Test Quests {QuestConfig.TestQuests.Value}, {QuestServer.Describe()}");
            if (book == null) return;

            const string HostA = "Steam_90000000000000001", HostB = "Steam_90000000000000002";
            var sockA = new StandInSocket(HostA);
            var sockB = new StandInSocket(HostB);
            var a = new ZNetPeer(sockA, false);
            var b = new ZNetPeer(sockB, false);

            // A connection ZNet does not know: dropped, unanswered.
            From(a, QuestRequest.Hello, "", 0, listed: false);
            Check(sockA.Sent.Count == 0 && book.PlayerCount == 0, "S5 a request on a connection that is no peer is dropped", $"{sockA.Sent.Count} answer(s), {book.PlayerCount} player(s) in the book");

            // A peer that has not finished the handshake (no uid yet) is not a player.
            From(a, QuestRequest.Hello, "", 0);
            Check(sockA.Sent.Count == 0 && book.PlayerCount == 0, "S6 a request before the handshake is finished is dropped", $"{sockA.Sent.Count} answer(s), {book.PlayerCount} player(s) in the book");

            a.m_uid = 9001; b.m_uid = 9002;
            From(a, QuestRequest.Hello, "", 0);
            Tuple<bool, string, string> ans = LastAnswer(sockA);
            QuestJournal j = ans != null ? ReadJournal(ans.Item2) : null;
            Check(ans != null && ans.Item1 && j != null && j.Active.Count == 0 && ans.Item3 == "", "S7 a player's Hello is answered with the journal, on that player's own connection",
                ans == null ? "no answer" : $"has quests {ans.Item1}, journal {(j != null ? j.Active.Count + " active" : "unreadable")}, dialog '{ans.Item3}', {sockB.Sent.Count} packet(s) to the other connection");

            // The whole loop, asked for by A. Every step is the server's decision.
            From(a, QuestRequest.OpenDialog, TestQuestBook.GiverId, 0);
            From(a, QuestRequest.Accept, "test_gather", 0);
            From(a, QuestRequest.TurnIn, "test_gather", 0);                 // too early: refused
            QuestJournal early = ReadJournal(LastAnswer(sockA).Item2);
            for (int i = 0; i < 3; i++) From(a, QuestRequest.TestAdvance, "", 0);
            From(a, QuestRequest.TurnIn, "test_gather", 0);
            ans = LastAnswer(sockA);
            j = ReadJournal(ans.Item2);
            Check(early != null && early.Active.Count == 1 && early.Done.Count == 0 && j != null && j.Active.Count == 0 && j.Done.Count == 1,
                "S8 the server refuses an early hand-in and accepts it once the objectives are done",
                $"after the early hand-in: {early?.Active.Count} active, {early?.Done.Count} finished; after the real one: {j?.Active.Count} active, {j?.Done.Count} finished");

            // WHO asked is the connection. B's connection asks; nothing in B's packet can name A, and B gets B's own state.
            From(b, QuestRequest.Hello, "", 0);
            QuestJournal jb = ReadJournal(LastAnswer(sockB).Item2);
            From(b, QuestRequest.TestAdvance, "", 0);
            From(b, QuestRequest.Abandon, "test_gather", 0);
            From(a, QuestRequest.Refresh, "", 0);
            QuestJournal ja = ReadJournal(LastAnswer(sockA).Item2);
            Check(jb != null && jb.Active.Count == 0 && jb.Done.Count == 0 && ja != null && ja.Done.Count == 1 && book.PlayerCount == 2,
                "S9 a second connection has its own journal and cannot touch the first one's",
                $"B: {jb?.Active.Count} active, {jb?.Done.Count} finished; A afterwards: {ja?.Done.Count} finished; {book.PlayerCount} players in the book, keyed by the connections' platform ids");

            // A packet of another protocol, and one that is not a request at all, are dropped without a throw.
            int before = sockA.Sent.Count;
            ZNet.instance.m_peers.Add(a);
            try
            {
                QuestServer.OnRequest(a.m_rpc, Request(QuestRequest.Accept, "test_choice", 0, protocol: 99));
                QuestServer.OnRequest(a.m_rpc, new ZPackage(new byte[] { 1 }));
                QuestServer.OnRequest(a.m_rpc, new ZPackage(new byte[4096]));
            }
            finally { ZNet.instance.m_peers.Remove(a); }
            From(a, QuestRequest.Refresh, "", 0);
            ja = ReadJournal(LastAnswer(sockA).Item2);
            Check(sockA.Sent.Count == before + 1 && ja != null && ja.Active.Count == 0, "S10 an unknown protocol, a cut-short packet and an over-long one are dropped",
                $"{sockA.Sent.Count - before - 1} answer(s) to the three bad packets; the journal still has {ja?.Active.Count} active");

            // The budget: a flood on one connection is dropped past the cap, and the other connection is still served.
            before = sockA.Sent.Count;
            for (int i = 0; i < 200; i++) From(a, QuestRequest.Refresh, "", 0);
            int answered = sockA.Sent.Count - before;
            int bBefore = sockB.Sent.Count;
            From(b, QuestRequest.Refresh, "", 0);
            Check(answered > 0 && answered < 200 && sockB.Sent.Count == bBefore + 1, "S11 a flood of requests on one connection is cut off, and another player is still served",
                $"{answered} of 200 answered; the other connection got {sockB.Sent.Count - bBefore} answer");

            Check(!ZNet.instance.m_peers.Contains(a) && !ZNet.instance.m_peers.Contains(b), "S12 the stand-in connections are gone from the server's peer list", $"{ZNet.instance.m_peers.Count} peer(s) listed");
        }

        // ======================================================================================================================
        // S13 TO S20: THE REAL BOOK, on the same server, by the same stand-in connections, after the test book's checks (S1-S12).
        //
        // HARD RULE 3, in the rig: the only doors used are the ones a real client has. A request is a call on a connection's own
        // method (QuestServer.OnRequest, registered per connection by the mod); an admin command is vanilla's own RPC_RemoteCommand,
        // reached by the same bytes ZNet.RemoteCommand sends (ZNet.cs:3149-3154) and handed to the stand-in's ZRpc (ZRpc.HandlePackage,
        // ZRpc.cs:211) where vanilla's handler is registered the way OnNewConnection registers it (ZNet.cs:1148). What is SETUP
        // (test-only, on the server's side, and named as such below): the settings that switch the book, the server's admin list, the
        // character and object ZDOs the stand-ins stand for, and a stand-in pack answering "taken" and "applied".
        //
        // Facts, with their source: the key is p:<platform id>:<character id> (QuestRules.CharacterKeyOf, Quests/Server/QuestRules.cs:90),
        // read from the ZDO the peer's m_characterID names only when that ZDO's owner is the peer's uid (QuestRules.CharacterIdFrom;
        // ServerGame.KeyOf), the player id being ZDOVars.s_playerID (libs-Tools/PLAYER-IDENTITY-FACTS.md sections 1, 2, 7; decompile
        // ZDOVars.cs:215); RPC_RemoteCommand tests ListContainsId(m_adminList, socket host name) (ZNet.cs:3156-3163; libs-Tools/
        // CONSOLE-COMMAND-ROUTING-FACTS.md, "The pipe vanilla already provides"); the list is a SyncedList on <savedir>/adminlist.txt
        // (ZNet.cs:361; assembly_utils SyncedList); ZNet.Save(sync, ...) is the one save (ZNet.cs:1401); ZNet.Disconnect(ZNetPeer) is the
        // one place a peer is dropped (ZNet.cs:1242); Application.Quit runs Game.OnApplicationQuit -> Shutdown -> ZNet.Shutdown (Game.cs:397).
        // ======================================================================================================================

        const string HostA = "Steam_90000000000000001", HostB = "Steam_90000000000000002", HostC = "Steam_90000000000000003";
        const string AdminBareA = "90000000000000001";                  // an adminlist.txt line as server owners write it: the bare id (ZNet.ListContainsId falls back to it)
        const long CharA = 4242001L, CharC = 777L;
        const string News = "meadowstead_herald_news", Hides = "meadowstead_tanner_hides", ExtraId = "meadowstead_extra";
        const string HeraldId = "meadowstead.herald", HuntmasterId = "meadowstead.huntmaster", TannerId = "meadowstead.tanner";
        // The quest file the reload check adds: the same one the offline rig's V16b uses (tools/quest-offline/ServeTests.cs).
        const string ExtraQuestFile = "{ \"format\": 1, \"quests\": [ { \"id\": \"meadowstead_extra\", \"title\": \"Extra\", \"giver\": \"meadowstead_herald\", \"turn_in\": \"meadowstead_huntmaster\", \"text\": { \"offer\": \"o\", \"progress\": \"p\", \"complete\": \"c\" }, \"objectives\": [ { \"id\": \"x\", \"talk\": { \"giver\": \"meadowstead_huntmaster\" } } ] } ] }";

        static StandIn sa, sb, sc;
        static readonly List<ZDO> madeZdos = new List<ZDO>();
        static ZDO zdoCharA, zdoHerald, zdoHuntmaster, zdoTanner;
        static bool haveConsole;
        static string savedKeyA, savedPath;

        static EngineQuestBook Real => QuestServer.Book as EngineQuestBook;
        static string KeyA => "p:" + HostA + ":" + CharA.ToString(CultureInfo.InvariantCulture);

        static void Step(string name, Action body)
        {
            try { body(); }
            catch (Exception e) { Result("FAIL", name + " threw", e.ToString()); }
        }

        static void NotAssessed(string name, string why) => Result("SKIP", name, why);

        IEnumerator RealBookMain()
        {
            string folder = null;
            bool absentBefore = false;
            Step("S13 setup", () =>
            {
                folder = ServeRules.QuestFolderOf(BepInEx.Paths.ConfigPath);
                absentBefore = !Directory.Exists(folder);
                // SETUP: the server's own settings, switched at run time (the book follows them every frame: QuestServer.Tick).
                QuestConfig.QuestBook.Value = QuestBookMode.Files;
                QuestConfig.TestQuests.Value = false;
            });
            yield return WaitFor(() => QuestServer.Session != null && QuestServer.Book is EngineQuestBook, 60f);
            bool up = waitOk;
            Step("S13", () => S13(folder, absentBefore, up));
            if (Real == null) { Result("INFO", "S14-S20", "not run: the real book did not start (S13)"); yield break; }
            yield return Sec(0.5f);

            Step("S14", S14);
            Step("S15", S15);
            Step("S16", S16);
            Step("S17", S17);
            Step("S18", S18);
            yield return Sec(0.5f);
            Step("S19", S19);
            yield return Sec(0.5f);
            Step("S20", S20);
            yield return Sec(0.5f);

            // S22 to S34 (new 2026-12-13): the treasure maps (milestone 5) and the givers (milestone 4) on the same real world, with new stand-ins.
            yield return TreasureAndGiversMain();
            // S35, S36 (2026-12-14): the notice board on a dedicated server (PhaseServerBoard.cs)
            Step("S35", S35);
            Step("S36", S36);
            Step("cleanup", Cleanup);
        }

        // ---- S13 ----------------------------------------------------------------------------------------------------------
        static void S13(string folder, bool absentBefore, bool up)
        {
            QuestSession session = QuestServer.Session;
            EngineQuestBook book = Real;
            string starter = folder == null ? "" : Path.Combine(folder, ServeRules.StarterFileName);
            string cleared = Environment.GetEnvironmentVariable("QUEST_AUTOTEST_FOLDER_CLEARED") ?? "not reported";
            bool wrote = session != null && session.Messages.Any(m => m.IndexOf("did not exist: wrote the starter quests", StringComparison.Ordinal) >= 0);
            string off = session?.Last == null ? "" : string.Join(" | ", session.Last.Diagnostics.Items
                .Where(d => d.Severity == QuestMod.Quests.Engine.Severity.Error).Select(d => d.ToString()));
            bool ok = up && session != null && book != null && absentBefore && Directory.Exists(folder) && File.Exists(starter) && wrote
                      && book.QuestCount == 3 && session.Last != null && session.Last.Summary.Quests == 3 && session.Last.Summary.Enabled == 3
                      && off.Length == 0;   // expectation edited with milestone 3 (kills are credited): all 3 on, no error, the kill quest included
            Check(ok, "S13 the real book is switched on at run time and starts: the quest folder is made with the starter file and serves 3 quests of 3",
                $"switched up {up}; folder absent before the switch {absentBefore} (the smoke starts a fresh profile and clears the folder first if one is there: it cleared {cleared} file(s)); " +
                $"after: folder {(folder != null && Directory.Exists(folder))}, {ServeRules.StarterFileName} {(File.Exists(starter) ? new FileInfo(starter).Length + " bytes" : "missing")}, " +
                $"the starter written message {wrote}; {(session?.Last != null ? session.Last.Summary.Enabled + " on of " + session.Last.Summary.Quests : "no read")}; quests switched off with an error: {(off.Length == 0 ? "none" : off)}; {QuestServer.Describe()}");
        }

        // ---- the stand-ins ---------------------------------------------------------------------------------------------------
        // A ZDO the server's own table holds (SETUP: a real client's player would have made its own character ZDO; the server learns of it
        // through ZDO sync). Far from the world's origin, so no scene object is made for it; not persistent, so no world save takes it.
        // Moves a stand-in character's ZDO to a giver's place (the server places a player from this ZDO; Giver Range is 8 m).
        static void Near(ZDO who, ZDO giver)
        {
            if (who != null && giver != null) who.SetPosition(giver.GetPosition());
        }

        static ZDO MakeZdo(string prefab, Vector3 at, long owner, long playerId, string name)
        {
            int hash = prefab.GetStableHashCode();
            ZDO z = ZDOMan.instance.CreateNewZDO(at, hash);
            z.SetPrefab(hash);
            z.Persistent = false;
            if (playerId != 0)
            {
                z.Set(ZDOVars.s_playerID, playerId);                // the id vanilla writes into the character's ZDO (Player.cs, PLAYER-IDENTITY-FACTS.md s.2)
                z.Set(ZDOVars.s_playerName, name ?? "");
            }
            if (owner != 0) z.SetOwner(owner);
            madeZdos.Add(z);
            return z;
        }

        static Tuple<bool, string, string> LastState(StandInSocket socket)
        {
            for (int i = socket.Sent.Count - 1; i >= 0; i--)
            {
                ZPackage p = new ZPackage(socket.Sent[i].GetArray());
                if (p.ReadInt() != QuestRules.ServerToClient.GetStableHashCode()) continue;
                ZPackage body = p.ReadPackage();
                if (body.ReadByte() != QuestRules.Protocol || body.ReadByte() != (byte)ServerFrame.State) continue;
                return Tuple.Create(body.ReadBool(), body.ReadString(), body.ReadString());
            }
            return null;
        }

        static QuestJournal J(StandIn s) => ReadJournal(LastState(s.Socket)?.Item2);
        static QuestDialog D(StandIn s) => ReadDialog(LastState(s.Socket)?.Item3);

        // What the server printed back to this connection (ZNet.RemotePrint -> rpc.Invoke("RemotePrint", text), ZNet.cs:2912), from packet `from` on.
        static List<string> Printed(StandInSocket socket, int from)
        {
            var list = new List<string>();
            for (int i = from; i < socket.Sent.Count; i++)
            {
                ZPackage p = new ZPackage(socket.Sent[i].GetArray());
                if (p.ReadInt() == "RemotePrint".GetStableHashCode()) list.Add(p.ReadString());
            }
            return list;
        }

        static void SendFrame(StandIn s, byte[] bytes)
        {
            ZNet net = ZNet.instance;
            net.m_peers.Add(s.Peer);
            try { QuestServer.OnRequest(s.Peer.m_rpc, new ZPackage(bytes)); }
            finally { net.m_peers.Remove(s.Peer); }
        }

        // The client's half, as the mod's own QuestChannelClient does it (the code a real client runs), over the stand-in's own pack:
        // every server frame on the connection that was not looked at yet is handled; a take request is answered "taken" and a grants
        // frame is acknowledged, each as a request on the connection, and what the server answers to those is handled in turn.
        static void Deliver(StandIn s)
        {
            for (int guard = 0; guard < 60 && s.Read < s.Socket.Sent.Count; guard++)
            {
                ZPackage p = new ZPackage(s.Socket.Sent[s.Read++].GetArray());
                if (p.ReadInt() != QuestRules.ServerToClient.GetStableHashCode()) continue;
                byte[] frame = p.ReadPackage().GetArray();
                if (frame.Length < 2 || frame[0] != QuestRules.Protocol) continue;
                var kind = (ServerFrame)frame[1];
                if (kind == ServerFrame.State) s.StateFrames++;
                else if (kind == ServerFrame.Take) s.TakeFrames++;
                else if (kind == ServerFrame.Grants) s.GrantFrames++;
                ClientResult r = s.Client.Handle(s.Pack, new ZPackageWire(new ZPackage(frame)));
                foreach (FrameWriter w in r.Replies)
                {
                    var pkg = new ZPackage();
                    w(new ZPackageWire(pkg));
                    byte[] bytes = pkg.GetArray();
                    if (kind == ServerFrame.Take) { s.TakenSent++; s.LastTaken = bytes; }
                    else s.AckSent++;
                    SendFrame(s, bytes);
                }
            }
        }

        // A real client's RemoteCommand(text): the bytes ZNet.RemoteCommand sends (rpc.Invoke("RPC_RemoteCommand", command), ZNet.cs:3153),
        // made here by a ZRpc over a throw-away socket (so the real serializer writes them) and handed to the stand-in's own ZRpc, where
        // vanilla's RPC_RemoteCommand runs: it tests the admin list against this connection's host name, and either prints "You are not
        // admin" back on the connection or runs the command through Console.instance.TryRunCommand (ZNet.cs:3156-3170).
        static List<string> RunRemote(StandIn who, string text, out string failure)
        {
            failure = null;
            var clientSocket = new StandInSocket(who.Host);
            new ZRpc(clientSocket).Invoke("RPC_RemoteCommand", text);
            int from = who.Socket.Sent.Count;
            try { who.Peer.m_rpc.HandlePackage(new ZPackage(clientSocket.Sent[0].GetArray())); }
            catch (Exception e) { failure = e.GetType().Name + ": " + e.Message; }
            return Printed(who.Socket, from);
        }

        static string BindLine(ZDO z, string giver, string role, string town, string name) =>
            "quest_bindzdo " + z.m_uid.UserID.ToString(CultureInfo.InvariantCulture) + " " + z.m_uid.ID.ToString(CultureInfo.InvariantCulture) + " " + giver + " " + role + " " + town + (name.Length > 0 ? " " + name : "");   // the line QuestCommands.RunBind sends (QuestCommands.cs:149)

        // Binds a giver through the admin's command; when the command did not do it, binds it directly (SETUP, said in the result) so the
        // checks after it still run.
        static string BindVia(StandIn admin, ZDO z, string giver, string role, string town, string name)
        {
            List<string> printed = RunRemote(admin, BindLine(z, giver, role, town, name), out string failure);
            if (Real.Store.BoundGivers.ContainsKey(giver)) return "bound by the admin's command";
            Vector3 at = z.GetPosition();
            BoundGiverRules.Bind(Real.Store, giver, role, town, name, "sign", z.m_uid.UserID, z.m_uid.ID, at.x, at.y, at.z, out _);
            Real.Touch();
            return "the command did not bind it (" + (failure ?? string.Join(" / ", printed)) + "); bound directly as test setup";
        }

        // ---- S14 ----------------------------------------------------------------------------------------------------------
        static void S14()
        {
            EngineQuestBook book = Real;
            sa = new StandIn(HostA, 9101);
            sb = new StandIn(HostB, 9102);
            sc = new StandIn(HostC, 9103);
            int records = book.Store.Characters.Count;

            // a ready peer (it has a uid) whose character the server does not know yet: not applied, not answered
            From(sa.Peer, QuestRequest.Hello, "", 0);
            bool silent = sa.Socket.Sent.Count == 0 && book.Store.Characters.Count == records && !QuestServer.KeyOfPeer.ContainsKey(9101);

            // SETUP: the character ZDO a real client's player has made, owned by that peer; the peer then reports it (ZNet.RPC_CharacterID)
            zdoCharA = MakeZdo("Player", new Vector3(6000f, 30f, -6000f), sa.Peer.m_uid, CharA, "Questtester");
            sa.Peer.m_characterID = zdoCharA.m_uid;
            From(sa.Peer, QuestRequest.Hello, "", 0);
            Tuple<bool, string, string> ans = LastState(sa.Socket);
            QuestJournal j = ans != null ? ReadJournal(ans.Item2) : null;
            string got = QuestServer.KeyOfPeer.TryGetValue(9101, out string k) ? k : "none";
            bool known = book.Store.Characters.TryGetValue(KeyA, out QuestMod.Quests.Engine.CharacterRecord rec) && rec.Name == "Questtester";
            Check(silent && ans != null && ans.Item1 && j != null && j.Active.Count == 0 && got == KeyA && known && sb.Socket.Sent.Count == 0,
                "S14 a Hello before the character is known is not served; after it is, the player is served under p:<platform id>:<character id>",
                $"before the character ZDO existed: {(silent ? "no answer, no record, no key" : "ANSWERED or recorded")}; after: has quests {ans?.Item1}, journal {(j != null ? j.Active.Count + " active" : "unreadable")}, " +
                $"the key the server holds for this connection '{got}' (wanted '{KeyA}'), the record's name {(known ? "Questtester" : "missing")}, {sb.Socket.Sent.Count} packet(s) to the other connection");
        }

        // ---- S15 ----------------------------------------------------------------------------------------------------------
        static void S15()
        {
            EngineQuestBook book = Real;
            int records = book.Store.Characters.Count;
            QuestMod.Quests.Engine.CharacterRecord recA = book.Store.Find(KeyA);

            // C reports A's character ZDO as its own (RPC_CharacterID stores any id a client sends, ZNet.cs:2118): the owner check refuses it
            sc.Peer.m_characterID = zdoCharA.m_uid;
            From(sc.Peer, QuestRequest.Hello, "", 0);
            bool refused = sc.Socket.Sent.Count == 0 && !QuestServer.KeyOfPeer.ContainsKey(9103) && book.Store.Characters.Count == records
                           && !book.Store.Characters.Keys.Any(x => x.StartsWith("p:" + HostC + ":", StringComparison.Ordinal));

            // control: the same connection with a character of its own is served, so the refusal above was the owner check and nothing else
            ZDO own = MakeZdo("Player", new Vector3(6000f, 30f, -6100f), sc.Peer.m_uid, CharC, "Impostor");
            sc.Peer.m_characterID = own.m_uid;
            From(sc.Peer, QuestRequest.Hello, "", 0);
            string keyC = "p:" + HostC + ":" + CharC.ToString(CultureInfo.InvariantCulture);
            bool served = LastState(sc.Socket) != null && QuestServer.KeyOfPeer.TryGetValue(9103, out string k1) && k1 == keyC;

            // and a character of its own that carries A's player id (a client can name any id): it is C's record under C's platform id, never A's
            ZDO twin = MakeZdo("Player", new Vector3(6000f, 30f, -6200f), sc.Peer.m_uid, CharA, "Twin");
            sc.Peer.m_characterID = twin.m_uid;
            From(sc.Peer, QuestRequest.Hello, "", 0);
            string keyTwin = "p:" + HostC + ":" + CharA.ToString(CultureInfo.InvariantCulture);
            bool apart = QuestServer.KeyOfPeer.TryGetValue(9103, out string k2) && k2 == keyTwin && keyTwin != KeyA
                         && ReferenceEquals(book.Store.Find(KeyA), recA) && book.Store.Characters.ContainsKey(keyTwin);
            Check(refused && served && apart, "S15 a connection that points at another player's character is not served under it (the server's own owner check)",
                $"pointing at A's character ZDO (owner uid 9101) from uid 9103: {(refused ? "no answer, no key, no record" : "SERVED or recorded")}; with its own character: served under '{keyC}' {served}; " +
                $"with its own character that carries A's player id: kept apart under '{keyTwin}' {apart}");
        }

        // ---- S16 ----------------------------------------------------------------------------------------------------------
        static void S16()
        {
            EngineQuestBook book = Real;
            QuestSession session = QuestServer.Session;
            haveConsole = global::Console.instance != null;

            // SETUP: the server's admin list (vanilla's SyncedList on <savedir>/adminlist.txt): A is an admin, B is not. Added in the two forms
            // an owner writes (the bare id and the qualified one); vanilla's own IsAdmin is then asked, and the file read back.
            ZNet.instance.m_adminList.Add(AdminBareA);
            ZNet.instance.m_adminList.Add(HostA);
            bool aAdmin = ZNet.instance.IsAdmin(HostA), bAdmin = ZNet.instance.IsAdmin(HostB);
            string listFile = Utils.GetSaveDataPath(FileHelpers.FileSource.Local) + "/adminlist.txt";
            string listText = File.Exists(listFile) ? File.ReadAllText(listFile) : "";
            // SETUP: vanilla's handler on each stand-in's own ZRpc, as ZNet.OnNewConnection registers it on a real connection (ZNet.cs:1148)
            sa.Peer.m_rpc.Register<string>("RPC_RemoteCommand", ZNet.instance.RPC_RemoteCommand);
            sb.Peer.m_rpc.Register<string>("RPC_RemoteCommand", ZNet.instance.RPC_RemoteCommand);

            // THE RACE WITH THE 5 s POLL, AND HOW IT IS AVOIDED: the server's poll (QuestServer.TickSession, every 5 s) runs in Update on the main
            // thread, and so does this whole method, in ONE step with no yield. The poll cannot run between the file being written, B's refused
            // command and A's command, so "B changed nothing" is not a poll that has not come yet, and "A changed it" is not the poll having come:
            // the reload's own log line carries the reason, "[quest_reload]" for the command and "[the quest files changed]" for the poll.
            int on0 = book.QuestCount;
            int mark = LineWatch.Mark();
            File.WriteAllText(Path.Combine(session.QuestFolder, "extra.json"), ExtraQuestFile);   // SETUP: an admin edits the quest folder
            bool changedOnDisk = session.FolderChanged();

            List<string> pB = RunRemote(sb, "quest_reload", out string fB);
            int onB = book.QuestCount;
            bool extraB = book._engine.Catalog.Find(ExtraId) != null;
            bool linesB = LineWatch.Since(mark).Any(l => l.IndexOf("[quest_reload]", StringComparison.Ordinal) >= 0 || l.IndexOf("quest_reload:", StringComparison.Ordinal) >= 0);
            bool bRefused = fB == null && pB.Any(x => x.IndexOf("You are not admin", StringComparison.Ordinal) >= 0) && onB == on0 && !extraB && !linesB;

            string detailA;
            bool aDone = false;
            if (haveConsole)
            {
                List<string> pA = RunRemote(sa, "quest_reload", out string fA);
                int onA = book.QuestCount;
                bool extraA = book._engine.Catalog.Find(ExtraId) != null;
                bool lineA = LineWatch.Since(mark).Any(l => l.IndexOf("[quest_reload]", StringComparison.Ordinal) >= 0);
                aDone = fA == null && onA == on0 + 1 && extraA && lineA;
                detailA = $"A (admin): {onA} on (was {on0}), the new quest in the served catalog {extraA}, the reload's log line names the command {lineA}{(fA != null ? ", vanilla threw " + fA : "")}{(pA.Count > 0 ? ", printed: " + string.Join(" / ", pA) : "")}";
            }
            else detailA = "A (admin): not run, there is no Console on this server for vanilla's RemoteCommand to run a command in (Console.instance is null)";

            string common = $"admin list: vanilla's IsAdmin says A {aAdmin}, B {bAdmin}; adminlist.txt {(listText.IndexOf(AdminBareA, StringComparison.Ordinal) >= 0 ? "holds A's id" : "does NOT hold A's id")}; the file change was seen on disk {changedOnDisk}; " +
                            $"B (not admin): {(pB.Count > 0 ? "printed '" + string.Join(" / ", pB) + "'" : "printed nothing")}, {onB} on (was {on0}), the new quest in the catalog {extraB}, a reload logged {linesB}{(fB != null ? ", vanilla threw " + fB : "")}; ";
            bool setupOk = aAdmin && !bAdmin && changedOnDisk;
            if (!haveConsole && setupOk && bRefused) NotAssessed("S16 quest_reload from a non-admin is refused and changes nothing; from an admin it reloads", common + detailA + ": B's refusal is shown, A's reload is NOT ASSESSED");
            else Check(setupOk && bRefused && aDone, "S16 quest_reload from a non-admin is refused and changes nothing; from an admin it reloads", common + detailA);
        }

        // ---- S17 ----------------------------------------------------------------------------------------------------------
        static void S17()
        {
            EngineQuestBook book = Real;
            // SETUP: placed objects, as the server's table holds them (a real admin looks at a sign and the client sends its ZDO id)
            zdoHerald = MakeZdo("sign", new Vector3(6100f, 30f, -6000f), 0, 0, null);
            zdoHuntmaster = MakeZdo("sign", new Vector3(6200f, 30f, -6000f), 0, 0, null);
            zdoTanner = MakeZdo("sign", new Vector3(6300f, 30f, -6000f), 0, 0, null);
            int givers0 = book.Store.BoundGivers.Count;

            List<string> pB = RunRemote(sb, BindLine(zdoHerald, "denied.giver", "Herald", "meadowstead", "Nobody"), out string fB);
            bool bRefused = fB == null && pB.Any(x => x.IndexOf("You are not admin", StringComparison.Ordinal) >= 0) && book.Store.BoundGivers.Count == givers0 && !book.Store.BoundGivers.ContainsKey("denied.giver");
            From(sa.Peer, QuestRequest.OpenDialog, "denied.giver", 0);
            bool noDialogForDenied = D(sa) == null;

            string detailA;
            bool aBound = false, serves = false;
            if (haveConsole)
            {
                int mark = LineWatch.Mark();
                List<string> pA = RunRemote(sa, BindLine(zdoHerald, HeraldId, "Herald", "meadowstead", "Sigrid the Herald"), out string fA);
                bool bound = book.Store.BoundGivers.TryGetValue(HeraldId, out QuestMod.Quests.Engine.BoundGiver g);
                bool fromTable = bound && g.Prefab == "sign" && g.ZdoUser == zdoHerald.m_uid.UserID && g.ZdoId == zdoHerald.m_uid.ID;
                bool lineA = LineWatch.Since(mark).Any(l => l.IndexOf("quest_bind: Bound", StringComparison.Ordinal) >= 0);
                aBound = fA == null && bound && fromTable;
                Near(zdoCharA, zdoHerald);   // the server's range check (milestone 4): the stand-in player stands at the giver, as the server's own ZDO table places it
                From(sa.Peer, QuestRequest.OpenDialog, HeraldId, 0);
                QuestDialog d = D(sa);
                serves = d != null && d.NpcId == HeraldId && d.Entries.Any(e => e.QuestId == News && e.State == "offer") && d.Entries.Any(e => e.QuestId == ExtraId && e.State == "offer");
                detailA = $"A (admin): {(pA.Count > 0 ? "printed '" + string.Join(" / ", pA) + "', " : "")}bound {bound}{(bound ? " as a '" + g.Prefab + "' read from the server's own ZDO table (" + fromTable + ")" : "")}, the command's log line {lineA}{(fA != null ? ", vanilla threw " + fA : "")}; the dialog the server then serves A at '{HeraldId}': " +
                          (d == null ? "none" : $"{d.Entries.Count} entr{(d.Entries.Count == 1 ? "y" : "ies")} ({string.Join(", ", d.Entries.Select(e => e.QuestId + ":" + e.State))})");
            }
            else detailA = "A (admin): not run, there is no Console on this server for vanilla's RemoteCommand to run a command in (Console.instance is null)";

            string common = $"B (not admin) quest_bindzdo: {(pB.Count > 0 ? "printed '" + string.Join(" / ", pB) + "'" : "printed nothing")}, {book.Store.BoundGivers.Count - givers0} giver(s) added, a dialog for the giver B named {(noDialogForDenied ? "none" : "SERVED")}{(fB != null ? ", vanilla threw " + fB : "")}; ";
            if (!haveConsole && bRefused && noDialogForDenied) NotAssessed("S17 quest_bindzdo from a non-admin is refused; from an admin it binds a giver the server then serves a dialog for", common + detailA + ": B's refusal is shown, A's bind is NOT ASSESSED");
            else Check(bRefused && noDialogForDenied && aBound && serves, "S17 quest_bindzdo from a non-admin is refused; from an admin it binds a giver the server then serves a dialog for", common + detailA);
        }

        // ---- S18 ----------------------------------------------------------------------------------------------------------
        static void S18()
        {
            EngineQuestBook book = Real;
            StandIn a = sa;
            string how1 = Real.Store.BoundGivers.ContainsKey(HeraldId) ? "herald: bound" : BindVia(a, zdoHerald, HeraldId, "Herald", "meadowstead", "Sigrid the Herald");
            string how2 = BindVia(a, zdoHuntmaster, HuntmasterId, "Huntmaster", "meadowstead", "Gorm the Huntmaster");
            string how3 = BindVia(a, zdoTanner, TannerId, "Tanner", "meadowstead", "Tilda the Tanner");

            Near(zdoCharA, zdoHerald);
            From(a.Peer, QuestRequest.OpenDialog, HeraldId, 0);
            QuestDialog d1 = D(a);
            bool offered = d1 != null && d1.Entries.Any(e => e.QuestId == News && e.State == "offer");
            From(a.Peer, QuestRequest.Accept, News, 0);
            JournalQuest q1 = J(a)?.Find(News);
            bool accepted = q1 != null && !q1.IsReady;
            Near(zdoCharA, zdoHuntmaster);
            From(a.Peer, QuestRequest.OpenDialog, HuntmasterId, 0);                // the talk objective: speaking with the huntmaster
            JournalQuest q2 = J(a)?.Find(News);
            bool talked = q2 != null && q2.IsReady;
            From(a.Peer, QuestRequest.TurnIn, News, 0);                          // at the huntmaster: the server asks the client to take (the reward has an item: coins)
            QuestMod.Quests.Engine.TakeRequest pending = book.PendingTake(KeyA);
            bool stillActive = J(a)?.Find(News) != null;
            Deliver(a);                                                          // the client takes (stand-in pack), answers "taken"; the server completes and numbers the grant; the client applies it and acknowledges
            QuestJournal j4 = J(a);
            bool done = j4 != null && j4.Find(News) == null && j4.Done.Any(x => x.Id == News && x.Times == 1);
            bool grantApplied = a.Pack.Applied.Count == 1 && a.Pack.Applied[0].StartsWith("g-", StringComparison.Ordinal);
            bool ledgerEmpty = book.UnackedGrants(KeyA).Count == 0;
            bool flow = a.TakeFrames == 1 && a.Pack.TakeCalls == 1 && a.TakenSent == 1 && a.GrantFrames >= 1 && a.AckSent >= 1;

            // the same "taken" sent again changes nothing (the token is spent): no second completion, no second grant
            if (a.LastTaken != null) SendFrame(a, a.LastTaken);
            Deliver(a);
            QuestMod.Quests.Engine.CharacterRecord rec = book.Store.Find(KeyA);
            bool replayHarmless = rec != null && rec.Done.TryGetValue(News, out QuestMod.Quests.Engine.DoneRecord dr) && dr.Count == 1 && rec.GrantSeq == 1 && a.Pack.Applied.Count == 1;

            Check(offered && accepted && talked && pending != null && stillActive && done && grantApplied && ledgerEmpty && flow && replayHarmless,
                "S18 a whole talk quest through the real book over the channel: accept, talk, hand-in, the take request answered, a numbered grant sent and acknowledged",
                $"givers: {how1}; {how2}; {how3}. Herald's dialog offers it {offered}; accepted {accepted}; speaking with the huntmaster readies it {talked}; the hand-in: a take request is pending {pending != null} " +
                $"and the quest is still active until it is answered {stillActive}; client half: {a.TakeFrames} take frame(s) (stand-in pack asked {a.Pack.TakeCalls}x, {a.Pack.LastTakes} item(s) to take, {a.Pack.LastMayGive} the reward may give), {a.TakenSent} 'taken' sent; " +
                $"then finished {done} (journal: {j4?.Active.Count} active, {j4?.Done.Count} finished); {a.GrantFrames} grants frame(s), grant(s) applied [{string.Join(",", a.Pack.Applied)}], {a.AckSent} acknowledgement(s) sent, server ledger empty {ledgerEmpty}; " +
                $"the same 'taken' sent again changed nothing {replayHarmless}");
        }

        // ---- S19 ----------------------------------------------------------------------------------------------------------
        static void S19()
        {
            QuestSession session = QuestServer.Session;
            string path = session.SavePath;
            int savesBefore = session.Disk.Saves;
            bool existedBefore = File.Exists(path);

            // the game's own world save, the one the periodic save, the console and the shutdown go through (ZNet.cs:1401); the mod's postfix
            // writes the quest file with it (QuestSavePatch, ServerGame.cs:203)
            ZNet.instance.Save(true);

            int savesAfter = session.Disk.Saves;
            string root = Path.GetFullPath(ServerGame.WorldsRoot()).TrimEnd('\\', '/');
            string worldDir = Path.GetFullPath(ZNet.World.GetSaveDirectory(FileHelpers.FileSource.Local)).TrimEnd('\\', '/');
            string file = Path.GetFullPath(path);
            bool beside = string.Equals(Path.GetDirectoryName(file), root, StringComparison.OrdinalIgnoreCase) && string.Equals(Path.GetDirectoryName(worldDir), root, StringComparison.OrdinalIgnoreCase)
                          && file.EndsWith(ServeRules.SaveSuffix, StringComparison.OrdinalIgnoreCase);
            bool worldDirExists = Directory.Exists(worldDir);
            string[] inside = worldDirExists ? Directory.GetFiles(worldDir, "*questmod*", SearchOption.AllDirectories) : new string[0];
            bool exists = File.Exists(file);
            string why = null;
            QuestMod.Quests.Engine.QuestStore store = null;
            if (exists)
            {
                try { store = QuestMod.Quests.Engine.StoreJson.Read(File.ReadAllText(file)); }
                catch (Exception e) { why = e.Message; }
            }
            QuestMod.Quests.Engine.CharacterRecord rec = null;
            bool holds = store != null && store.Characters.TryGetValue(KeyA, out rec) && rec.Done.TryGetValue(News, out QuestMod.Quests.Engine.DoneRecord dr) && dr.Count == 1 && rec.Name == "Questtester";
            savedKeyA = KeyA;
            savedPath = file;
            Check(savesAfter == savesBefore + 1 && beside && exists && inside.Length == 0 && store != null && holds && store.BoundGivers.Count >= 3,
                "S19 a world save writes <world>.questmod.json beside the world's folder: valid JSON, with the character's record and its finished quest",
                $"saves of the quest file {savesBefore} -> {savesAfter} (file existed before {existedBefore}); {file}; beside the world's folder (parent '{root}', world folder {(worldDirExists ? "exists" : "not made by the world save")}) {beside}; " +
                $"quest files inside the world folder {inside.Length}; {(exists ? new FileInfo(file).Length + " bytes" : "NO FILE")}; {(store != null ? "reads back as valid JSON: " + store.Characters.Count + " character(s), " + store.BoundGivers.Count + " bound giver(s)" : "does not read back: " + why)}; " +
                $"A's record ({KeyA}) {(holds ? "holds " + News + " finished once, name " + rec.Name : "is missing or lacks the finished quest")}");
        }

        // ---- S20 ----------------------------------------------------------------------------------------------------------
        static void S20()
        {
            EngineQuestBook book = Real;
            StandIn a = sa;
            // give A something held only while connected: an open dialog and a take request waiting for its answer (the tanner's collect quest)
            Near(zdoCharA, zdoTanner);
            From(a.Peer, QuestRequest.OpenDialog, TannerId, 0);
            From(a.Peer, QuestRequest.Accept, Hides, 0);
            From(a.Peer, QuestRequest.TurnIn, Hides, 0);                         // not answered: the take request is left waiting
            bool heldDialog = book._talkingTo.ContainsKey(KeyA);
            bool heldTake = book.PendingTake(KeyA) != null;
            bool heldKey = QuestServer.KeyOfPeer.TryGetValue(9101, out string k) && k == KeyA;
            bool heldChannel = QuestServer.Channel._known.Contains(KeyA);

            ZNet.instance.Disconnect(a.Peer);                                    // vanilla's own drop of a peer (ZNet.cs:1242), which the mod's prefix hooks

            bool goneKey = !QuestServer.KeyOfPeer.ContainsKey(9101);
            bool goneDialog = !book._talkingTo.ContainsKey(KeyA);
            bool goneTake = book.PendingTake(KeyA) == null && !book._take.ContainsKey(KeyA);
            bool goneChannel = !QuestServer.Channel._known.Contains(KeyA) && !QuestServer.Channel._sent.ContainsKey(KeyA);
            QuestMod.Quests.Engine.CharacterRecord rec = book.Store.Find(KeyA);
            bool progressKept = rec != null && rec.Done.ContainsKey(News) && rec.Active.ContainsKey(Hides);
            bool graceKept = rec != null && rec.TurnIn != null;                  // by design: the engine keeps the hand-in token for its grace window (EngineQuestBook.Forget)
            bool otherKept = QuestServer.KeyOfPeer.ContainsKey(9103);            // C was not disconnected: its key is still held
            Check(heldDialog && heldTake && heldKey && heldChannel && goneKey && goneDialog && goneTake && goneChannel && progressKept && otherKept,
                "S20 a disconnect forgets what the server held for the player: the key, the open dialog, the waiting take request, the channel's timers; the progress stays",
                $"before: key held {heldKey}, dialog open {heldDialog}, take request waiting {heldTake}, channel knows the player {heldChannel}; after ZNet.Disconnect: key dropped {goneKey}, dialog closed {goneDialog}, take request dropped {goneTake}, channel timers dropped {goneChannel}; " +
                $"the saved progress is still there {progressKept} (finished {News}, active {Hides}), the engine's hand-in token kept for its grace window {graceKept}, another connection's key untouched {otherKept}");
        }

        // ======================================================================================================================
        // S22 TO S34 (new 2026-12-13): THE TREASURE MAPS (milestone 5) AND THE GIVERS (milestone 4), on the same real world, after S20, with two NEW
        // stand-in players (A: HostTA, an admin; B: HostTB, not) so S14 to S20's state is left as it was. S21 stays the script's (the shutdown write).
        //
        // THE SAME DOORS AS S13 TO S20, AND NO OTHER: a request is a call on a connection's own method (QuestServer.OnRequest), an admin command is vanilla's
        // RPC_RemoteCommand over the stand-in's own ZRpc (RunRemote), a world save is ZNet.Save, a mod's call is QuestingQuestAPI itself. SETUP (test-only,
        // named as such where it is done): the admin list line, the character ZDOs the stand-ins stand for, WHERE the server places a stand-in (its character
        // ZDO's position: the server places a player from that ZDO and nothing a request says), the guardian setting (0, so a chest can be opened at once),
        // the log setting (on, so the treasure log lines exist), quest-sets.json (the admin's file), and a stand-in pack that says "applied".
        //
        // Facts, with their source (libs-Tools first, then the 1.0.32 decompile, assembly_valheim):
        //   the world is read with WorldGenerator.GetBiome(x, z) / GetHeight(x, z) (noise reads, no zone needed: libs-Tools VANILLA-SPAWN-TABLES-AND-BIOME-LOOKUP-FACTS.md,
        //     IMPLEMENTATIONS/MistsofAvalor.md:651; WorldGenerator.cs:779, :998, worldSize 10000 :172), the sea is ZoneSystem.m_waterLevel (ZoneSystem.cs:472),
        //     places are ZoneSystem.m_locationInstances (ZoneSystem.cs:549; LocationInstance :264; ZoneLocation m_prefabName :155, m_interiorRadius :191, m_exteriorRadius :193),
        //     a piece a player placed carries ZDOVars.s_creator (ZDOVars.cs:69), the server's table is ZDOMan.m_objectsByID (ZDOMan.cs:98);
        //   a command is vanilla's: RPC_RemoteCommand -> InternalCommand -> Console.TryRunCommand (ZNet.cs:3156-3170, Terminal.cs:2848); a command marked onlyServer runs when
        //     ZNet.IsServer (Terminal.cs:243-258);
        //   the world's time is ZNet.GetTimeSeconds, the m_netTime that FixedUpdate advances ONLY WHILE THE SERVER HAS A PLAYER (ZNet.cs:2823, :1253, :1294-1305): the book's gaps are in it, so the rig waits in it and moves it on itself (TickClock);
        //   a stand-in is in ZNet's peer list only inside one call (From, SendFrame, RunRemoteListed): the server finds a player through that list (ZNet.GetPeers, ZNet.cs:2907).
        // ======================================================================================================================

        const string N22 = "S22 the spot chooser picks a spot at every map level the world has, and each spot obeys every rule when the world is read again";
        const string N23 = "S23 the spot chooser keeps clear of a piece a player placed (read from the server's own ZDO table)";
        const string N24 = "S24 an admin's treasure command makes a map for one player: recorded on the server for that player only, sent as a numbered grant that the player's pack applies";
        const string N25 = "S25 a Read request is answered with a pin frame for the map's holder, and the same Read from another player is refused";
        const string N26 = "S26 a Blow from far away is refused, and so is a Blow from a player who has read no map";
        const string N27 = "S27 the configured number of blows at the spot, from where the server places the player, put a chest the server made into the ground at once, at its buried height and lean";
        const string N28 = "S28 a chest opens once, for the one who dug it: another player is refused, the loot is a numbered grant, and a second Open counts nothing";
        const string N29 = "S29 a world save writes <world>.questmod-treasure.json beside the world: valid JSON holding the map and the chest, and the treasure log lines hold no error";
        const string N30 = "S30 QuestingQuestAPI.RegisterGivers, called on the server as another mod calls it, puts a person with a job, a town and a post in the server's directory";
        const string N31 = "S31 a quest-sets.json with one bad entry: that entry is switched off (said in the log) and the rest of the file still maps the person to its set";
        const string N32 = "S32 quest_sets from an admin prints the mapping, from a non-admin it is refused";
        const string N33 = "S33 the server sends the player a marks frame that shows the registered person with work: at once, with NO quest-sets.json (a set nothing maps is open to every giver of the job, 2026-12-14), and still once the set is mapped to the person's town";
        const string N34 = "S34 the reach check: a giver 7 m away opens its dialog, the same request 9 m away (Giver Range 8 m) is refused, by the server's own place for the player";

        const string HostTA = "Steam_90000000000000011", HostTB = "Steam_90000000000000012";
        const long CharTA = 4242011L, CharTB = 4242012L;
        const string NameTA = "TreasureA", NameTB = "TreasureB";
        const string SmokeMod = "QuestSmokeMod", PersonId = "questsmoke.herald", PersonRole = "Herald", PersonTown = "smoketown", PersonName = "Sigrun the Smoke Herald";
        const float PostX = 6600f, PostY = 30f, PostZ = -6600f;

        static StandIn tA, tB;
        static ZDO zdoTA, zdoTB;
        static string keyTA = "", keyTB = "";
        static bool haveSaved;
        static float savedScale;
        static bool savedLog;
        static int tMark;
        static readonly SpotResult[] foundSpots = new SpotResult[TreasureRules.Levels];
        static MapRecord mapA;
        static ChestRecord chestRec;
        static ZDO chestZdo;
        static List<MarkEntry> marksBefore;
        static int marksFramesBefore;

        static string F(double v, string format = "0") => v.ToString(format, CultureInfo.InvariantCulture);
        static double Flat2(double ax, double az, double bx, double bz) => Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

        // Vanilla's RemoteCommand over a stand-in's ZRpc as RunRemote does, with some stand-ins in ZNet's peer list for exactly that call (a command that looks a
        // player up, as the server's own table lists them, finds them there).
        static List<string> RunRemoteListed(StandIn who, string text, out string failure, params StandIn[] listed)
        {
            ZNet net = ZNet.instance;
            foreach (StandIn s in listed) if (!net.m_peers.Contains(s.Peer)) net.m_peers.Add(s.Peer);
            try { return RunRemote(who, text, out failure); }
            finally { foreach (StandIn s in listed) net.m_peers.Remove(s.Peer); }
        }

        // A treasure request as a real client writes it (TreasureFrames.WriteRequest, the code a client runs), on the stand-in's connection.
        static void SendTreasure(StandIn s, TreasureRequest r)
        {
            var pkg = new ZPackage();
            TreasureFrames.WriteRequest(new ZPackageWire(pkg), r);
            SendFrame(s, pkg.GetArray());
        }

        // The server's frames of one kind on a stand-in's connection from packet `from` on, read as the client's half reads them (the frame, minus the protocol and kind bytes).
        static IEnumerable<ZPackageWire> FramesOf(StandInSocket socket, int from, ServerFrame kind)
        {
            for (int i = from; i < socket.Sent.Count; i++)
            {
                ZPackage p = new ZPackage(socket.Sent[i].GetArray());
                if (p.ReadInt() != QuestRules.ServerToClient.GetStableHashCode()) continue;
                byte[] frame = p.ReadPackage().GetArray();
                if (frame.Length < 2 || frame[0] != QuestRules.Protocol || frame[1] != (byte)kind) continue;
                var wire = new ZPackageWire(new ZPackage(frame));
                wire.ReadByte();
                wire.ReadByte();
                yield return wire;
            }
        }

        static List<TreasureNote> TreasureNotes(StandInSocket socket, int from)
        {
            var list = new List<TreasureNote>();
            foreach (ZPackageWire w in FramesOf(socket, from, ServerFrame.Treasure)) list.Add(TreasureFrames.ReadNote(w));
            return list;
        }

        static string NoteList(List<TreasureNote> notes) =>
            notes.Count == 0 ? "no treasure frame" : string.Join(", ", notes.Select(n => n.Show + (n.Key.Length > 0 ? " " + n.Key : "")));

        // The newest marks table the server sent on a connection (null: none), and how many marks frames there were in all.
        static List<MarkEntry> LastMarks(StandInSocket socket, out int frames)
        {
            List<MarkEntry> last = null;
            frames = 0;
            foreach (ZPackageWire w in FramesOf(socket, 0, ServerFrame.Marks)) { frames++; last = QuestFrames.ReadMarks(w); }
            return last;
        }

        // Waits in the WORLD'S time (ZNet.GetTimeSeconds), the clock the treasure book's gaps are measured in.
        // THE CLOCK: a server's m_netTime moves only while the server has a player (ZNet.UpdateNetTime, ZNet.cs:1294-1305: "if (GetNrOfPlayers() > 0) m_netTime += dt";
        // GetNrOfPlayers is m_players.Count, ZNet.cs:2755), and the stand-ins are never in that list. The first run's world clock stood still: every NetSec timed out
        // after 18 s (S26 to S27 took 108 s for five waits of 0.8 s), and the book's own gap between two blows of one player (0.2 s, TreasureBook.Blow) saw each blow at
        // the very time of the last one, so S27's six blows were all dropped as "too soon": a rig fault, the mod's clock is right for a server with a player on it.
        // So, while a wait runs, the rig moves the clock on by the frame's time exactly as UpdateNetTime does for a player's presence, and only then (it stands still
        // between waits, so nothing else in a run is moved by it).
        static void TickClock()
        {
            ZNet net = ZNet.instance;
            if (net != null && net.GetNrOfPlayers() == 0) net.SetNetTime(net.GetTimeSeconds() + Time.deltaTime);
        }

        static IEnumerator NetWaitFor(Func<bool> cond, float realTimeout)
        {
            float start = Time.realtimeSinceStartup;
            while (true)
            {
                bool ok = false;
                try { ok = cond(); } catch { }
                if (ok) { waitOk = true; yield break; }
                if (Time.realtimeSinceStartup - start > realTimeout) { waitOk = false; yield break; }
                TickClock();
                yield return null;
            }
        }

        static IEnumerator NetSec(double seconds)
        {
            double t0 = ZNet.instance.GetTimeSeconds();
            yield return NetWaitFor(() => ZNet.instance.GetTimeSeconds() - t0 >= seconds, (float)(seconds * 10.0 + 10.0));
        }

        static ZDO FindChestZdo(MapRecord map)
        {
            int hash = TreasureRules.ChestPrefab(map.Level).GetStableHashCode();
            foreach (ZDO z in ZDOMan.instance.m_objectsByID.Values)
                if (z.GetPrefab() == hash && z.GetString(TreasureChest.KeyId, "") == map.Id) return z;
            return null;
        }

        static int TierOf(Heightmap.Biome b)
        {
            switch (b)
            {
                case Heightmap.Biome.Meadows: return 0;
                case Heightmap.Biome.BlackForest: return 1;
                case Heightmap.Biome.Swamp: return 2;
                case Heightmap.Biome.Mountain: return 3;
                case Heightmap.Biome.Plains: return 4;
                case Heightmap.Biome.Mistlands: return 5;
                case Heightmap.Biome.AshLands: return 6;
                case Heightmap.Biome.DeepNorth: return 6;
                default: return -1;
            }
        }

        // One spot, read against the real world rule by rule (docs/TREASURE-SPOTS.md section 2), with the world's own calls and the server's own settings. True when every
        // rule holds; the detail says what was read.
        static bool VerifySpot(int level, float x, float z, out string detail)
        {
            WorldGenerator wg = WorldGenerator.instance;
            ZoneSystem zs = ZoneSystem.instance;
            var bad = new List<string>();
            float water = zs.m_waterLevel;
            float startClear = QuestConfig.TreasureStartClear.Value, buildClear = QuestConfig.TreasureBuildingClear.Value;

            // 1 the habitable disc
            double centre = Math.Sqrt((double)x * x + (double)z * z);
            if (centre > WorldGenerator.worldSize) bad.Add("past the world's edge");

            // 2 and 8: the start, and every placed location (its radius and 20 m)
            Vector3 start = Vector3.zero;
            bool haveStart = false;
            double nearestMargin = double.MaxValue;
            string nearestName = "none";
            foreach (ZoneSystem.LocationInstance li in zs.m_locationInstances.Values)
            {
                if (li.m_location == null) continue;
                if (!haveStart && li.m_location.m_prefabName == "StartTemple") { start = li.m_position; haveStart = true; }
                double radius = Math.Max(li.m_location.m_exteriorRadius, li.m_location.m_interiorRadius);
                double margin = Flat2(x, z, li.m_position.x, li.m_position.z) - radius;
                if (margin < nearestMargin) { nearestMargin = margin; nearestName = li.m_location.m_prefabName; }
            }
            double fromStart = Flat2(x, z, start.x, start.z);
            if (fromStart < startClear - 0.01) bad.Add("start " + F(fromStart) + " m (the setting asks " + F(startClear) + ")");
            if (nearestMargin < 20.0 - 0.01) bad.Add("inside " + nearestName + "'s radius plus 20 m (" + F(nearestMargin, "0.0") + " m outside it)");

            // 3 and 4: the map's own biome at the point and a margin (8 m) each side
            Heightmap.Biome here = wg.GetBiome(x, z);
            if (TierOf(here) != level) bad.Add("biome " + here + " is not level " + level + "'s");
            float[][] edge = { new[] { 8f, 0f }, new[] { -8f, 0f }, new[] { 0f, 8f }, new[] { 0f, -8f } };
            int edgeOk = 0;
            foreach (float[] o in edge) if (TierOf(wg.GetBiome(x + o[0], z + o[1])) == level) edgeOk++;
            if (edgeOk != 4) bad.Add("only " + edgeOk + " of 4 points 8 m away are the same biome");

            // 5 and 6: dry ground over the point and the ring 3 m round it, and not steep
            float y = wg.GetHeight(x, z), e = wg.GetHeight(x + 3f, z), w = wg.GetHeight(x - 3f, z), n = wg.GetHeight(x, z + 3f), s = wg.GetHeight(x, z - 3f);
            float low = Math.Min(Math.Min(Math.Min(y, e), Math.Min(w, n)), s);
            float dryNeeded = level == 2 ? 0.3f : 1f;   // docs/TREASURE-SPOTS.md rule 5: 1 m, and 0.3 m for the Swamp map (level 2) alone
            if (low < water + dryNeeded - 0.001f) bad.Add("ground " + F(low, "0.0") + " m is under sea + " + F(dryNeeded, "0.0") + " m (" + F(water + dryNeeded, "0.0") + ")");
            double slope = Math.Atan(Math.Sqrt(((e - w) / 6.0) * ((e - w) / 6.0) + ((n - s) / 6.0) * ((n - s) / 6.0))) * 180.0 / Math.PI;
            if (slope > 25.0 + 0.01) bad.Add("slope " + F(slope, "0.0") + " degrees");

            // 7 the players' pieces (an object whose creator is not 0)
            int pieces = 0;
            double nearestPiece = double.MaxValue;
            foreach (ZDO zdo in ZDOMan.instance.m_objectsByID.Values)
            {
                if (zdo.GetLong(ZDOVars.s_creator, 0L) == 0L) continue;
                pieces++;
                Vector3 p = zdo.GetPosition();
                nearestPiece = Math.Min(nearestPiece, Flat2(x, z, p.x, p.z));
            }
            if (pieces > 0 && nearestPiece < buildClear - 0.01) bad.Add("a placed piece " + F(nearestPiece) + " m away (the setting asks " + F(buildClear) + ")");

            detail = (bad.Count == 0 ? "8 of 8 rules hold" : bad.Count + " rule(s) broken: " + string.Join("; ", bad)) +
                     $" [{here}, ground {F(y, "0.0")} m over sea {F(water)}, lowest of the ring {F(low, "0.0")}, slope {F(slope, "0.0")} deg, {F(fromStart)} m from the {(haveStart ? "start temple" : "centre")}, " +
                     $"{(pieces == 0 ? "0 placed pieces in the world" : "nearest of " + pieces + " pieces " + F(nearestPiece) + " m")}, nearest place {nearestName} {F(nearestMargin, "0")} m outside its radius]";
            return bad.Count == 0;
        }

        IEnumerator TreasureAndGiversMain()
        {
            tMark = LineWatch.Mark();
            Step("S22 setup", TSetup);
            yield return Sec(0.5f);   // a frame or two: the server's tick reads the two settings that were just changed
            Step("S22", S22);
            yield return S23();
            if (!TreasureServer.Active || tA == null || tB == null)
            {
                foreach (string name in new[] { N24, N25, N26, N27, N28, N29 })
                    NotAssessed(name, "the treasure maps are not running on this server, or the stand-in players could not be made (S22), so nothing of them could be tried");
            }
            else
            {
                Step("S24", S24);
                yield return Sec(0.3f);
                Step("S25", S25);
                yield return NetSec(0.8);
                Step("S26", S26);
                yield return NetSec(0.8);
                yield return S27();
                yield return S28();
                Step("S29", S29);
            }

            if (tA == null || tB == null || QuestServer.Session == null || Real == null)
            {
                foreach (string name in new[] { N30, N31, N32, N33, N34 }) NotAssessed(name, "the stand-in players or the real book are not there (see S22 and S13)");
            }
            else
            {
                yield return GiversMain();
            }
            Step("S22-S34 tidy", TTidy);
        }

        // ---- setup ---------------------------------------------------------------------------------------------------------------------
        static void TSetup()
        {
            tA = new StandIn(HostTA, 9211);
            tB = new StandIn(HostTB, 9212);
            tA.Peer.m_playerName = NameTA;     // SETUP: what ZNet stores at the handshake (ZNet.cs:1133), which the server's player list reads
            tB.Peer.m_playerName = NameTB;
            keyTA = "p:" + HostTA + ":" + CharTA.ToString(CultureInfo.InvariantCulture);
            keyTB = "p:" + HostTB + ":" + CharTB.ToString(CultureInfo.InvariantCulture);
            // SETUP: the character ZDOs the two players' clients would have made (far from anything), owned by their peers, reported as their characters
            zdoTA = MakeZdo("Player", new Vector3(7000f, 40f, -7000f), tA.Peer.m_uid, CharTA, NameTA);
            zdoTB = MakeZdo("Player", new Vector3(7000f, 40f, -7100f), tB.Peer.m_uid, CharTB, NameTB);
            tA.Peer.m_characterID = zdoTA.m_uid;
            tB.Peer.m_characterID = zdoTB.m_uid;
            // SETUP: A is an admin (vanilla's SyncedList), B is not; vanilla's handler on each stand-in's own ZRpc as ZNet.OnNewConnection registers it
            ZNet.instance.m_adminList.Add(HostTA);
            tA.Peer.m_rpc.Register<string>("RPC_RemoteCommand", ZNet.instance.RPC_RemoteCommand);
            tB.Peer.m_rpc.Register<string>("RPC_RemoteCommand", ZNet.instance.RPC_RemoteCommand);
            From(tA.Peer, QuestRequest.Hello, "", 0);
            From(tB.Peer, QuestRequest.Hello, "", 0);
            // SETUP: no guardians (a chest of any level may be opened at once) and the treasure log lines on: two server-owned settings, put back at the end
            haveSaved = true;
            savedScale = QuestConfig.TreasureGuardianScale.Value;
            savedLog = QuestConfig.TreasureLog.Value;
            QuestConfig.TreasureGuardianScale.Value = 0f;
            QuestConfig.TreasureLog.Value = true;
        }

        static void TTidy()
        {
            try { QuestingQuestAPI.UnregisterGivers(SmokeMod); } catch (Exception e) { Log("tidy: the people: " + e.Message); }
            try { string sets = QuestServer.Session?.SetsPath; if (sets != null && File.Exists(sets)) File.Delete(sets); } catch (Exception e) { Log("tidy: quest-sets.json: " + e.Message); }
            try { ZNet.instance.m_adminList.Remove(HostTA); } catch (Exception e) { Log("tidy: the admin list: " + e.Message); }
            try
            {
                if (haveSaved)
                {
                    QuestConfig.TreasureGuardianScale.Value = savedScale;
                    QuestConfig.TreasureLog.Value = savedLog;
                }
            }
            catch (Exception e) { Log("tidy: the settings: " + e.Message); }
            try { if (tA != null) ZNet.instance.Disconnect(tA.Peer); if (tB != null) ZNet.instance.Disconnect(tB.Peer); } catch (Exception e) { Log("tidy: the stand-ins: " + e.Message); }
            Log("tidy done: the stand-in mod's person, quest-sets.json, the admin line, the two settings and the two stand-in connections put back");
        }

        // ---- S22 ----------------------------------------------------------------------------------------------------------------------
        static void S22()
        {
            if (!TreasureServer.Active || TreasureServer._world == null)
            {
                Check(false, N22, "the treasure maps are not running on this server after the real book started: " + string.Join(" / ", TreasureServer.StatusLines()));
                return;
            }
            GameTreasureWorld world = TreasureServer._world;
            TreasureBook book = TreasureServer.Book;
            WorldGenerator wg = WorldGenerator.instance;

            // what the world has: one biome read every 250 m over the disc (about 5000 reads), counted per map level
            int[] census = new int[TreasureRules.Levels];
            // and, for the Swamp (level 2), how much of it is dry ground: the point and the ring 3 m round it (the chooser's rule 5) at 1 m and at 0.3 m over the sea.
            // MEASURED on this world, read by the next run: the answer to "what share of the Swamp does the 0.3 m rule admit" (docs/TREASURE-SPOTS.md rule 5)
            int swampN = 0, swampDry1 = 0, swampDry03 = 0;
            float seaLevel = ZoneSystem.instance != null ? ZoneSystem.instance.m_waterLevel : 30f;
            for (int gx = -10000; gx <= 10000; gx += 250)
                for (int gz = -10000; gz <= 10000; gz += 250)
                {
                    if ((long)gx * gx + (long)gz * gz > 100000000L) continue;
                    int t = TierOf(wg.GetBiome(gx, gz));
                    if (t >= 0) census[t]++;
                    if (t == 2)
                    {
                        swampN++;
                        float lo = Math.Min(Math.Min(Math.Min(wg.GetHeight(gx, gz), wg.GetHeight(gx + 3f, gz)), Math.Min(wg.GetHeight(gx - 3f, gz), wg.GetHeight(gx, gz + 3f))), wg.GetHeight(gx, gz - 3f));
                        if (lo >= seaLevel + 1f) swampDry1++;
                        if (lo >= seaLevel + 0.3f) swampDry03++;
                    }
                }
            string swampShare = $"the Swamp on the census grid: {swampN} point(s), {swampDry03} dry by 0.3 m on the point and the ring (the Swamp map's rule), {swampDry1} dry by 1 m (the old rule)";

            // the scan of the world's places and the players' pieces, read once and timed (the search itself is timed after it)
            world._scannedAt = -1e9f;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            world.Refresh();
            sw.Stop();
            double scanMs = sw.Elapsed.TotalMilliseconds;
            string scan = $"scan of the world {F(scanMs, "0.0")} ms ({world._places.Count} places, {world._buildings.Count} building points)";

            var parts = new List<string>();
            bool broke = false, sameAll = true;
            int found = 0;
            double msTotal = 0, msMax = 0;
            for (int level = 0; level < TreasureRules.Levels; level++)
            {
                ulong seed = SeededRandom.Seed(book.WorldSeed, 0, level);   // the seed the admin's quest_treasure_spots uses for this level
                sw.Restart();
                SpotResult r = world.FindSpot(level, seed, new List<SpotPoint>());
                sw.Stop();
                double ms = sw.Elapsed.TotalMilliseconds;
                msTotal += ms;
                msMax = Math.Max(msMax, ms);
                foundSpots[level] = r;
                if (!r.Found)
                {
                    parts.Add($"L{level}: no spot in {r.Tries} tries, {F(ms, "0.0")} ms, the world has {census[level]} census points of its biome, rejected [{string.Join(" ", Enum.GetNames(typeof(SpotReject)).Select((nm, i) => nm.ToLowerInvariant() + " " + r.Rejected[i]))}]");
                    continue;
                }
                found++;
                SpotResult again = world.FindSpot(level, seed, new List<SpotPoint>());
                bool same = again.Found && again.X == r.X && again.Z == r.Z;
                sameAll &= same;
                bool ok = VerifySpot(level, r.X, r.Z, out string d);
                broke |= !ok;
                parts.Add($"L{level}: ({F(r.X)} {F(r.Z)}) after {r.Tries} tries, {F(ms, "0.0")} ms, census {census[level]}, same again {same}, {d}");
            }

            // the admin's own command runs the same search for every level and says how long each took
            int cmdLines = -1;
            string cmdWhy = "";
            if (haveConsole)
            {
                int mark = LineWatch.Mark();
                RunRemote(tA, "quest_treasure_at spots", out string f);
                List<string> lines = LineWatch.Since(mark).Where(l => l.StartsWith("treasure: level ", StringComparison.Ordinal)).ToList();
                cmdLines = lines.Count;
                cmdWhy = f != null ? "vanilla threw " + f : "its lines: " + string.Join(" | ", lines.Select(l => l.Replace("treasure: ", "")).Take(7));
            }

            bool bigMissing = false;
            for (int level = 0; level < TreasureRules.Levels; level++)
                if (census[level] >= 100 && (foundSpots[level] == null || !foundSpots[level].Found)) bigMissing = true;
            bool l0 = foundSpots[0] != null && foundSpots[0].Found;
            bool ok22 = !broke && l0 && !bigMissing && sameAll && (!haveConsole || cmdLines == TreasureRules.Levels);
            Check(ok22, N22,
                $"{found} of {TreasureRules.Levels} levels found a spot (census per level {string.Join("/", census)}; a level whose biome has 100 or more census points must find one, level 0 always); {swampShare}; {scan}; " +
                $"search for all {TreasureRules.Levels} levels {F(msTotal, "0.0")} ms, the slowest {F(msMax, "0.0")} ms, at {QuestConfig.TreasureTries.Value} tries per level (the first real measure of the search cost); " +
                $"quest_treasure_at spots from the admin printed {(haveConsole ? cmdLines + " level line(s)" : "nothing: no Console on this server")}{(cmdWhy.Length > 0 ? " (" + cmdWhy + ")" : "")}; " +
                string.Join("; ", parts));
        }

        // ---- S23 ----------------------------------------------------------------------------------------------------------------------
        // The piece is taken away the way vanilla does (ZDOMan.DestroyZDO), which only QUEUES its id: ZDOMan.Update sends it (ZDOMan.cs:871, SendDestroyed :988) and
        // HandleDestroyedZDO takes it out of m_objectsByID (:1014, :1032), a frame later. The first run read the world again in the same frame, saw the piece still in
        // the table, and so chose the second spot again: a rig fault (the chooser is deterministic: the seed, the serial and the level, and what the world holds). So the
        // rig now waits until the table no longer holds the piece, and says whether it did.
        static ZDOID s23Piece;
        static bool s23Armed, s23Moved;
        static string s23Said = "";
        static double s23Clear;

        IEnumerator S23()
        {
            s23Armed = false;
            if (!TreasureServer.Active || foundSpots[0] == null || !foundSpots[0].Found) { NotAssessed(N23, "no level 0 spot to put a piece on (S22)"); yield break; }
            Step("S23 setup", S23Place);
            if (!s23Armed) yield break;
            yield return WaitFor(() => ZDOMan.instance.GetZDO(s23Piece) == null, 10f);
            bool gone = waitOk;
            Step("S23", () => S23Back(gone));
        }

        static void S23Place()
        {
            GameTreasureWorld world = TreasureServer._world;
            ulong seed = SeededRandom.Seed(TreasureServer.Book.WorldSeed, 0, 0);
            SpotResult p0 = foundSpots[0];

            // SETUP: a piece a player placed, ON the spot S22 found (an object whose creator is not 0), in the server's own table; the world is read again
            ZDO piece = MakeZdo("wood_floor", new Vector3(p0.X, p0.Y, p0.Z), 0, 0, null);
            piece.Set(ZDOVars.s_creator, 1L);
            world._scannedAt = -1e9f;
            SpotResult r = world.FindSpot(0, seed, new List<SpotPoint>());
            double away = r.Found ? Flat2(r.X, r.Z, p0.X, p0.Z) : -1;
            s23Clear = QuestConfig.TreasureBuildingClear.Value;
            s23Moved = r.Found && away >= s23Clear - 0.01 && r.Rejected[(int)SpotReject.Buildings] >= 1;
            s23Said = $"with a placed piece on S22's level 0 spot ({F(p0.X)} {F(p0.Z)}) the same seed chose {(r.Found ? "(" + F(r.X) + " " + F(r.Z) + "), " + F(away) + " m from the piece (the setting asks " + F(s23Clear) + " m), after turning " + r.Rejected[(int)SpotReject.Buildings] + " point(s) away for buildings" : "no spot (" + r.Describe(0) + ")")}; ";

            // SETUP undone: the piece goes, the way vanilla removes one (the table lets go of it a frame later: see above)
            s23Piece = piece.m_uid;
            madeZdos.Remove(piece);
            piece.SetOwner(ZDOMan.GetSessionID());
            ZDOMan.instance.DestroyZDO(piece);
            s23Armed = true;
        }

        static void S23Back(bool gone)
        {
            GameTreasureWorld world = TreasureServer._world;
            ulong seed = SeededRandom.Seed(TreasureServer.Book.WorldSeed, 0, 0);
            SpotResult p0 = foundSpots[0];
            world._scannedAt = -1e9f;
            SpotResult back = world.FindSpot(0, seed, new List<SpotPoint>());
            bool restored = back.Found && back.X == p0.X && back.Z == p0.Z;
            Check(s23Moved && gone && restored, N23,
                s23Said + $"the piece left the server's table {(gone ? "within the wait" : "NOT within 10 s")}; with the piece gone and the world read again the same seed chose " +
                (back.Found ? "(" + F(back.X) + " " + F(back.Z) + ")" : "no spot") + $", the first spot again {restored}");
        }

        // ---- S24 ----------------------------------------------------------------------------------------------------------------------
        static void S24()
        {
            TreasureBook book = TreasureServer.Book;
            EngineQuestBook qb = Real;
            ZNet net = ZNet.instance;
            int mapsBefore = book.MapCount;
            int markA = LineWatch.Mark();
            int a0 = tA.Socket.Sent.Count;

            // B is not an admin: vanilla refuses the command and nothing is made
            List<string> pB = RunRemoteListed(tB, "quest_treasure_at give 0 " + NameTB, out string fB, tB);
            bool bRefused = fB == null && pB.Any(x => x.IndexOf("You are not admin", StringComparison.Ordinal) >= 0) && book.MapCount == mapsBefore && !book.Maps.Any(m => m.Holder == keyTB);

            // A is an admin: the mod's own command (what quest_treasure_give sends to the server) makes a level 0 map for the player called TreasureA and grants it
            string fA = null;
            List<string> pA = new List<string>();
            if (haveConsole) pA = RunRemoteListed(tA, "quest_treasure_at give 0 " + NameTA, out fA, tA);
            mapA = book.Maps.FirstOrDefault(m => m.Holder == keyTA);
            bool viaCommand = mapA != null;
            string how = viaCommand ? "made by the admin's command" : haveConsole ? "the admin's command made NO map" + (fA != null ? " (vanilla threw " + fA + ")" : "") : "no Console on this server, so the command could not run";
            if (mapA == null)
            {
                // SETUP, said in the result: the same function the command calls is called directly, so S25 to S29 still run
                net.m_peers.Add(tA.Peer);
                try { how += "; setup: TreasureServer.AdminGive called directly: " + TreasureServer.AdminGive(0, NameTA); }
                finally { net.m_peers.Remove(tA.Peer); }
                mapA = book.Maps.FirstOrDefault(m => m.Holder == keyTA);
            }
            if (mapA == null) { Check(false, N24, how + "; B's attempt refused " + bRefused + ": no map was made for A, so there is nothing more to check"); return; }

            string says = string.Join(" | ", LineWatch.Since(markA).Where(l => l.IndexOf("treasure: gave", StringComparison.Ordinal) >= 0).Select(l => l.Replace("treasure: ", "")).Take(2));

            // the player's own connection: the next answer carries what is owed (the server's stand-in clients are not in its list between calls, so the player asks)
            From(tA.Peer, QuestRequest.Refresh, "", 0);
            List<QuestMod.Quests.Engine.Grant> owed = qb.UnackedGrants(keyTA);
            QuestMod.Quests.Engine.Grant g = owed.FirstOrDefault(x => x.QuestId == TreasureGrants.MapTag(mapA.Id));
            bool recorded = g != null && g.Lines.Count == 1 && g.Lines[0].Name == TreasureRules.MapPrefab(0) && g.Id.StartsWith("g-", StringComparison.Ordinal);
            int owedToB = qb.UnackedGrants(keyTB).Count(x => x.QuestId.StartsWith("treasure:", StringComparison.Ordinal));
            int grantFramesBefore = tA.GrantFrames;
            Deliver(tA);
            bool applied = g != null && tA.Pack.Applied.Contains(g.Id);
            bool ledgerEmpty = qb.UnackedGrants(keyTA).Count == 0;
            List<TreasureNote> notes = TreasureNotes(tA.Socket, a0);
            bool gotNote = notes.Any(n => n.Show == TreasureShow.Notice && n.Key == TreasureRules.KeyGotMap && n.Level == 0);
            bool onlyA = book.Maps.Count(m => m.Holder == keyTA) == 1 && !book.Maps.Any(m => m.Holder == keyTB) && book.MapCount == mapsBefore + 1 && mapA.Level == 0 && !mapA.Dug && !mapA.Read;
            bool spotOk = VerifySpot(mapA.Level, mapA.X, mapA.Z, out string spotDetail);

            bool core = bRefused && recorded && owedToB == 0 && tA.GrantFrames > grantFramesBefore && applied && ledgerEmpty && gotNote && onlyA && spotOk;
            string detail = $"B (not admin): {(pB.Count > 0 ? "printed '" + string.Join(" / ", pB) + "'" : "printed nothing")}, {(bRefused ? "no map made" : "A MAP WAS MADE or vanilla threw " + fB)}; A: map {mapA.Id} level {mapA.Level} {how}{(pA.Count > 0 ? ", printed '" + string.Join(" / ", pA) + "'" : "")}{(says.Length > 0 ? ", the log says '" + says + "'" : "")}; " +
                            $"recorded in the server's treasure state for A only {onlyA} (A holds {book.Maps.Count(m => m.Holder == keyTA)}, B {book.Maps.Count(m => m.Holder == keyTB)}, the book went {mapsBefore} -> {book.MapCount}); " +
                            $"the spot ({F(mapA.X)} {F(mapA.Z)}): {spotDetail}; the grant the server owed A: {(g != null ? g.Id + " tagged " + g.QuestId + " holding " + string.Join(",", g.Lines.Select(l => l.Name + " x" + l.Count)) : "NONE")}, owed to B {owedToB}; " +
                            $"{tA.GrantFrames - grantFramesBefore} grants frame(s) on A's connection, applied by A's pack [{string.Join(",", tA.Pack.AppliedLines)}] {applied}, server ledger empty after the acknowledgement {ledgerEmpty}; notice frames to A: {NoteList(notes)}";
            if (!haveConsole && core) NotAssessed(N24, detail + ": NOT ASSESSED for the command itself, there is no Console on this server for vanilla's RemoteCommand to run it in; the rest above is shown");
            else Check(core && viaCommand, N24, detail);
        }

        // ---- S25 ----------------------------------------------------------------------------------------------------------------------
        static void S25()
        {
            if (mapA == null) { NotAssessed(N25, "no map was made (S24)"); return; }
            TreasureBook book = TreasureServer.Book;
            int a0 = tA.Socket.Sent.Count, b0 = tB.Socket.Sent.Count;
            SendTreasure(tA, new TreasureRequest { Op = TreasureOp.Read, Level = mapA.Level });
            List<TreasureNote> nA = TreasureNotes(tA.Socket, a0);
            SendTreasure(tB, new TreasureRequest { Op = TreasureOp.Read, Level = mapA.Level });
            List<TreasureNote> nB = TreasureNotes(tB.Socket, b0);
            int a1 = tA.Socket.Sent.Count;
            SendTreasure(tA, new TreasureRequest { Op = TreasureOp.Read, Level = 3 });   // A holds no level 3 map
            List<TreasureNote> nA3 = TreasureNotes(tA.Socket, a1);

            TreasureNote pin = nA.LastOrDefault(n => n.Show == TreasureShow.Spot);
            bool pinOk = pin != null && pin.Level == mapA.Level && pin.X == mapA.X && pin.Z == mapA.Z && pin.Key == TreasureRules.KeyReadShown;
            bool bNone = !nB.Any(n => n.Show == TreasureShow.Spot) && nB.Any(n => n.Show == TreasureShow.Center && n.Key == TreasureRules.KeyBlank);
            bool a3None = !nA3.Any(n => n.Show == TreasureShow.Spot) && nA3.Any(n => n.Show == TreasureShow.Center && n.Key == TreasureRules.KeyBlank);
            bool kept = mapA.Read && book._active.TryGetValue(keyTA, out string act) && act == mapA.Id && !book._active.ContainsKey(keyTB);
            Check(pinOk && bNone && a3None && kept, N25,
                $"A's Read of level {mapA.Level}: {NoteList(nA)}{(pin != null ? " (pin at " + F(pin.X) + " " + F(pin.Z) + " level " + pin.Level + ", the server's record says " + F(mapA.X) + " " + F(mapA.Z) + ")" : "")}; " +
                $"B's Read of the same level: {NoteList(nB)}; A's Read of level 3, which A holds no map of: {NoteList(nA3)}; the server marked the map read {mapA.Read} and holds it as A's active map {kept} (B has none)");
        }

        // ---- S26 ----------------------------------------------------------------------------------------------------------------------
        static void S26()
        {
            if (mapA == null) { NotAssessed(N26, "no map was made (S24)"); return; }
            TreasureBook book = TreasureServer.Book;
            // SETUP: where the server places the two players (their character ZDOs): A 300 m from the spot, B right at it (B has read no map)
            zdoTA.SetPosition(new Vector3(mapA.X + 300f, 40f, mapA.Z));
            zdoTB.SetPosition(new Vector3(mapA.X + 2f, 40f, mapA.Z));
            int a0 = tA.Socket.Sent.Count, b0 = tB.Socket.Sent.Count;
            int chests0 = book.ChestCount;
            SendTreasure(tA, new TreasureRequest { Op = TreasureOp.Blow, X = mapA.X, Z = mapA.Z });
            SendTreasure(tB, new TreasureRequest { Op = TreasureOp.Blow, X = mapA.X, Z = mapA.Z });
            List<TreasureNote> nA = TreasureNotes(tA.Socket, a0);
            List<TreasureNote> nB = TreasureNotes(tB.Socket, b0);
            bool aRefused = nA.Any(n => n.Show == TreasureShow.Center && n.Key == TreasureRules.KeyTooFar) && book.ChestCount == chests0 && !book._digs.ContainsKey(mapA.Id) && !mapA.Dug;
            bool bRefused = nB.Any(n => n.Show == TreasureShow.Center && n.Key == TreasureRules.KeyNoActive) && book.ChestCount == chests0 && !book._digs.ContainsKey(mapA.Id);
            Check(aRefused && bRefused, N26,
                $"A, 300 m from the spot as the server places A, strikes at the spot: {NoteList(nA)}, no dig begun {!book._digs.ContainsKey(mapA.Id)}, chests {chests0} -> {book.ChestCount}; " +
                $"B, standing at the spot but with no map read, strikes: {NoteList(nB)}");
        }

        // ---- S27 ----------------------------------------------------------------------------------------------------------------------
        IEnumerator S27()
        {
            if (mapA == null) { NotAssessed(N27, "no map was made (S24)"); yield break; }
            TreasureBook book = TreasureServer.Book;
            int need = QuestConfig.TreasureDigBlows.Value;
            int a0 = tA.Socket.Sent.Count;
            var counts = new List<string>();
            bool early = false;
            // SETUP: the server places A 3 m from the spot (over the 1.5 m "on top" rule, inside the 6 m dig distance)
            Step("S27 setup", () => zdoTA.SetPosition(new Vector3(mapA.X + 3f, WorldGenerator.instance.GetHeight(mapA.X + 3f, mapA.Z), mapA.Z)));
            for (int i = 1; i <= need; i++)
            {
                int blow = i;
                Step("S27 blow " + blow, () =>
                {
                    SendTreasure(tA, new TreasureRequest { Op = TreasureOp.Blow, X = mapA.X, Z = mapA.Z });
                    counts.Add(blow + ":" + (book._digs.TryGetValue(mapA.Id, out var dig) ? dig.Count.ToString(CultureInfo.InvariantCulture) : "-") + (book.FindChest(mapA.Id) != null ? "+chest" : ""));
                    if (blow < need && book.FindChest(mapA.Id) != null) early = true;
                });
                if (blow < need) yield return NetSec(0.8);   // inside the dig's 6 s pause, outside the 0.5 s a pick cannot beat
            }
            Step("S27", () =>
            {
                chestRec = book.FindChest(mapA.Id);
                chestZdo = chestRec != null ? FindChestZdo(mapA) : null;
                List<TreasureNote> notes = TreasureNotes(tA.Socket, a0);
                bool zOk = chestZdo != null && chestZdo.m_uid.UserID == ZDOMan.GetSessionID() && Math.Abs(chestZdo.GetPosition().x - mapA.X) < 0.05f && Math.Abs(chestZdo.GetPosition().z - mapA.Z) < 0.05f
                           && chestZdo.Persistent && chestZdo.GetInt(TreasureChest.KeyLevel, -1) == mapA.Level;
                bool begun = notes.Any(n => n.Show == TreasureShow.Notice && n.Key == TreasureRules.KeyDigBegin);
                bool spent = notes.Any(n => n.Show == TreasureShow.Spent && n.Key == TreasureRules.KeyChestUp);
                // set into the ground at once (owner, 2026-12-14): the object's own place is the live ground less TreasureGround.ChestSunkMetres, leaning TreasureGround.ChestLeanDegrees
                float generatedG = WorldGenerator.instance.GetHeight(mapA.X, mapA.Z);
                float liveG = new LiveGround().HeightAt(mapA.X, mapA.Z, generatedG);
                float wantFoot = TreasureGround.ChestFootHeight(liveG);
                float footY = chestZdo != null ? chestZdo.GetPosition().y : float.NaN;
                float leanSeen = chestZdo != null ? Vector3.Angle(chestZdo.GetRotation() * Vector3.up, Vector3.up) : float.NaN;
                bool sunkOk = chestZdo != null && Math.Abs(footY - wantFoot) < 0.05f && Math.Abs(leanSeen - TreasureGround.ChestLeanDegrees) < 0.5f;
                bool ok = !early && chestRec != null && mapA.Dug && mapA.DugBy == keyTA && chestRec.Digger == keyTA && zOk && begun && spent && sunkOk;
                Check(ok, N27,
                    $"{need} blows (Dig Blows) from 3 m, each {F(0.8, "0.0")} s of world time after the last, as the server places A: dig count after each blow [{string.Join(" ", counts)}], a chest before the last blow {early}; " +
                    $"the chest object stands at once {F(footY, "0.00")} m, the live ground {F(liveG, "0.00")} m less {TreasureGround.ChestSunkMetres:0.00} m is {F(wantFoot, "0.00")} m, leaning {F(leanSeen, "0.0")} degrees (the buried chest's {TreasureGround.ChestLeanDegrees:0.0}): {sunkOk}; " +
                    $"then the map is dug {mapA.Dug} (by {(mapA.DugBy == keyTA ? "A" : "'" + mapA.DugBy + "'")}), the chest record {(chestRec != null ? chestRec.Id + " level " + chestRec.Level + " at " + F(chestRec.X) + " " + F(chestRec.Z) + " y " + F(chestRec.Y, "0.0") : "MISSING")}, " +
                    $"the chest object {(chestZdo != null ? "ZDO " + chestZdo.m_uid + " made by the server's own session " + (chestZdo.m_uid.UserID == ZDOMan.GetSessionID()) + ", persistent " + chestZdo.Persistent + ", at " + F(chestZdo.GetPosition().x, "0.0") + " " + F(chestZdo.GetPosition().z, "0.0") : "NOT in the server's ZDO table (the level " + mapA.Level + " chest prefab may not be registered: see the treasure log lines)")}; notice frames to A: {NoteList(notes)}");
            });
        }

        // ---- S28 ----------------------------------------------------------------------------------------------------------------------
        IEnumerator S28()
        {
            if (mapA == null || chestRec == null) { NotAssessed(N28, "no chest was raised (S27)"); yield break; }
            // there is no rise to wait out: the chest is there at once. The rig waits only the guardians' two seconds (and a half), so that the chest is in the state it was in when it
            // was first opened here: its guardians have come
            yield return NetWaitFor(() => ZNet.instance.GetTimeSeconds() - chestRec.RaisedAt >= TreasureRules.GuardianDelaySeconds + 0.5, 90f);
            bool risen = waitOk;
            Action<bool, double> finish = null;
            Step("S28", () => finish = S28Body(risen));
            if (finish == null) yield break;
            // The chest's object leaves the server's table a frame AFTER the open: the book asks ZDOMan.DestroyZDO, which only queues the id; ZDOMan.Update sends it
            // (ZDOMan.cs:871, SendDestroyed :988) and HandleDestroyedZDO takes it out of m_objectsByID (:1039). The first run read the table in the same call as the open, saw
            // the chest still there, and failed a chest the server had removed (the same lesson as S23). So the rig waits until the table no longer holds it, and says how long.
            float t0 = Time.realtimeSinceStartup;
            yield return NetWaitFor(() => ChestObjectGone(), 10f);
            bool gone = waitOk;
            double waited = Time.realtimeSinceStartup - t0;
            Step("S28 end", () => finish(gone, waited));
        }

        static bool ChestObjectGone()
        {
            if (chestZdo == null) return true;
            ZDO now = ZDOMan.instance.GetZDO(chestZdo.m_uid);
            return now == null || !now.IsValid();
        }

        // Everything of S28 that the open decides, read in the call of the open; the returned finisher adds the object's removal, which happens a frame later.
        static Action<bool, double> S28Body(bool risen)
        {
            TreasureBook book = TreasureServer.Book;
            EngineQuestBook qb = Real;
            // SETUP: B within the opener's reach (8 m) of the chest, as the server places a player; A is still 3 m from it
            zdoTB.SetPosition(new Vector3(chestRec.X + 2f, 40f, chestRec.Z));
            int owedB0 = qb.UnackedGrants(keyTB).Count;

            // B asks to open A's chest: refused, nothing granted, the chest stands
            int b0 = tB.Socket.Sent.Count;
            SendTreasure(tB, new TreasureRequest { Op = TreasureOp.Open, ChestId = chestRec.Id });
            List<TreasureNote> nB = TreasureNotes(tB.Socket, b0);
            bool bRefused = nB.Any(n => n.Show == TreasureShow.Center && n.Key == TreasureRules.KeyNotYours) && !chestRec.Opened && qb.UnackedGrants(keyTB).Count == owedB0 && FindChestZdo(mapA) != null;

            // A opens it: granted once
            int a0 = tA.Socket.Sent.Count;
            SendTreasure(tA, new TreasureRequest { Op = TreasureOp.Open, ChestId = chestRec.Id });
            List<TreasureNote> nA = TreasureNotes(tA.Socket, a0);
            bool opened = nA.Any(n => n.Show == TreasureShow.Notice && n.Key == TreasureRules.KeyOpened) && chestRec.Opened;
            From(tA.Peer, QuestRequest.Refresh, "", 0);   // the loot is a numbered grant: the next answer on A's connection carries it
            List<QuestMod.Quests.Engine.Grant> owed = qb.UnackedGrants(keyTA).Where(x => x.QuestId == TreasureGrants.ChestTag(chestRec.Id)).ToList();
            bool numbered = owed.Count >= 1 && owed.All(x => x.Id.StartsWith("g-", StringComparison.Ordinal)) && owed.Sum(x => x.Lines.Count) >= 1;
            string lootLines = string.Join(",", owed.SelectMany(x => x.Lines).Select(l => l.Name + " x" + l.Count));
            int appliedBefore = tA.Pack.Applied.Count;
            Deliver(tA);
            bool applied = numbered && owed.All(x => tA.Pack.Applied.Contains(x.Id)) && qb.UnackedGrants(keyTA).Count == 0;
            bool goneAtOnce = ChestObjectGone();   // reported only: the removal is queued by the open and done a frame later

            // a second Open of the same chest counts nothing: no new grant, nothing opened twice
            int appliedAfter = tA.Pack.Applied.Count;
            int seq0 = qb.Store.Find(keyTA).GrantSeq;
            int openedBefore = book.Chests.Count(c => c.Opened);
            int a1 = tA.Socket.Sent.Count;
            SendTreasure(tA, new TreasureRequest { Op = TreasureOp.Open, ChestId = chestRec.Id });
            List<TreasureNote> nA2 = TreasureNotes(tA.Socket, a1);
            From(tA.Peer, QuestRequest.Refresh, "", 0);
            Deliver(tA);
            bool second = nA2.Any(n => n.Show == TreasureShow.Center && n.Key == TreasureRules.KeyGone) && tA.Pack.Applied.Count == appliedAfter && qb.Store.Find(keyTA).GrantSeq == seq0
                          && qb.UnackedGrants(keyTA).Count == 0 && book.Chests.Count(c => c.Opened) == openedBefore;

            string said = $"after the guardians' {TreasureRules.GuardianDelaySeconds:0} s of world time (waited: {risen}); B, 2 m from the chest, asks to open it: {NoteList(nB)}, opened {chestRec.Opened}, nothing granted to B {qb.UnackedGrants(keyTB).Count == owedB0}; " +
                $"A asks: {NoteList(nA)}, opened {opened}; the loot as {owed.Count} numbered grant(s) [{string.Join(",", owed.Select(x => x.Id))}] holding {lootLines}; applied by A's pack {applied} ({tA.Pack.Applied.Count - appliedBefore} new, ledger empty); " +
                $"A asks again: {NoteList(nA2)}, no new grant {tA.Pack.Applied.Count == appliedAfter && qb.Store.Find(keyTA).GrantSeq == seq0}, chests opened still {book.Chests.Count(c => c.Opened)} (was {openedBefore})";
            bool before = risen && bRefused && opened && numbered && applied && second;
            return (gone, waited) => Check(before && gone, N28,
                said + $"; the chest object is gone from the server's table: in the call of the open {goneAtOnce} (the removal is queued), after {waited:0.00} s of waiting {gone}");
        }

        // ---- S29 ----------------------------------------------------------------------------------------------------------------------
        static void S29()
        {
            if (mapA == null) { NotAssessed(N29, "no map was made (S24)"); return; }
            string path = TreasureServer.SavePath;
            DateTime before = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            int mark = tMark;
            ZNet.instance.Save(true);   // the game's own world save, which the mod's postfix writes the treasure file with (QuestSavePatch -> QuestServer.OnWorldSave -> TreasureServer.Flush)

            string worlds = Path.GetFullPath(ServerGame.WorldsRoot()).TrimEnd('\\', '/');
            string file = Path.GetFullPath(path);
            bool exists = File.Exists(file);
            bool beside = string.Equals(Path.GetDirectoryName(file), worlds, StringComparison.OrdinalIgnoreCase) && file.EndsWith(".questmod-treasure.json", StringComparison.OrdinalIgnoreCase);
            bool moved = exists && File.GetLastWriteTimeUtc(file) > before;
            string text = exists ? File.ReadAllText(file) : "";
            TreasureSnapshot snap = null;
            string why = null;
            int format = -1;
            try
            {
                JObject plain = JObject.Parse(text);
                format = (int?)plain["format"] ?? -1;
                snap = TreasureJson.Read(text, out string w, out long uid);
            }
            catch (Exception e) { why = e.Message; }
            bool holds = snap != null && format == 1 && snap.Serial >= 1
                         && snap.Maps.Any(m => m.Id == mapA.Id && m.Holder == keyTA && m.Dug && m.DugBy == keyTA && m.Level == mapA.Level && m.X == mapA.X && m.Z == mapA.Z)
                         && (chestRec == null || snap.Chests.Any(c => c.Id == chestRec.Id && c.Opened && c.Digger == keyTA));

            List<KeyValuePair<BepInEx.Logging.LogLevel, string>> seen = LineWatch.SinceWithLevel(mark).Where(kv => kv.Value.StartsWith("treasure:", StringComparison.Ordinal)).ToList();
            int errors = seen.Count(kv => (kv.Key & (BepInEx.Logging.LogLevel.Error | BepInEx.Logging.LogLevel.Fatal)) != 0);
            int warnings = seen.Count(kv => kv.Key == BepInEx.Logging.LogLevel.Warning);
            bool gaveSaid = seen.Any(kv => kv.Value.IndexOf("gave ", StringComparison.Ordinal) >= 0);   // only when the admin's command ran (S24); not required
            bool said = seen.Any(kv => kv.Value.IndexOf("dug up the level", StringComparison.Ordinal) >= 0) && seen.Any(kv => kv.Value.IndexOf("opened the level", StringComparison.Ordinal) >= 0);
            Check(exists && beside && moved && snap != null && holds && errors == 0 && said, N29,
                $"{file}: {(exists ? new FileInfo(file).Length + " bytes" : "NO FILE")}, beside the world's folder (parent '{worlds}') {beside}, written by this save {moved}; " +
                $"{(snap != null ? "reads back as valid JSON (format " + format + ", serial " + snap.Serial + ", " + snap.Maps.Count + " map(s), " + snap.Chests.Count + " chest(s))" : "does NOT read back: " + why)}, holds A's dug map {mapA.Id} and its opened chest {holds}; " +
                $"treasure log lines since the treasure steps began: {seen.Count} ({errors} at error level, {warnings} warning(s)), the dig and the opening each logged {said} (the give {gaveSaid}){(warnings > 0 ? "; first warning: " + seen.First(kv => kv.Key == BepInEx.Logging.LogLevel.Warning).Value : "")}");
        }

        // ---- the givers (milestone 4) ---------------------------------------------------------------------------------------------------
        IEnumerator GiversMain()
        {
            Step("S30", S30);
            yield return Sec(1.3f);   // the server never works a player's marks out twice within a second (EngineQuestBook.MarkMinGapSeconds)
            Step("S33 before", S33Before);
            Step("S31", S31);
            Step("S32", S32);
            yield return Sec(1.3f);
            Step("S33", S33);
            Step("S34", S34);
        }

        // ---- S30 ----------------------------------------------------------------------------------------------------------------------
        static void S30()
        {
            QuestSession session = QuestServer.Session;
            string json = "[{\"id\":\"" + PersonId + "\",\"role\":\"" + PersonRole + "\",\"town\":\"" + PersonTown + "\",\"name\":\"" + PersonName + "\",\"x\":" + F(PostX) + ",\"y\":" + F(PostY) + ",\"z\":" + F(PostZ) + "}]";
            int owners0 = GiverHub.Instance.Givers.OwnerCount;
            bool registered = QuestingQuestAPI.RegisterGivers(SmokeMod, () => json, null);   // as a mod calls it, on the server's process
            QuestMod.Quests.Engine.NpcInfo inList = session.Givers.Resolved().FirstOrDefault(n => n.Id == PersonId);
            QuestMod.Quests.Engine.NpcInfo served = Real._npcs.Find(PersonId);
            bool ok = registered && GiverHub.Instance.Givers.OwnerCount == owners0 + 1 && inList != null && served != null && served.Role == PersonRole && served.Name == PersonName
                      && served.HasPosition && served.X == PostX && served.Y == PostY && served.Z == PostZ;
            Check(ok, N30,
                $"RegisterGivers('{SmokeMod}', one person, no live position source) returned {registered}; owners {owners0} -> {GiverHub.Instance.Givers.OwnerCount}; the directory's list holds it {inList != null}, the book's own lookup finds '{PersonId}': " +
                (served != null ? $"role {served.Role}, name '{served.Name}', post {F(served.X)} {F(served.Y)} {F(served.Z)}, set '{served.Town}' (empty until quest-sets.json maps its town '{PersonTown}': S31)" : "NOT FOUND"));
        }

        static void S33Before()
        {
            // the next answer on A's connection: the server works A's table out again (the person is registered now) and sends it when it differs from the last
            From(tA.Peer, QuestRequest.Refresh, "", 0);
            marksBefore = LastMarks(tA.Socket, out marksFramesBefore);
        }

        // ---- S31 ----------------------------------------------------------------------------------------------------------------------
        static void S31()
        {
            QuestSession session = QuestServer.Session;
            // SETUP: the admin's server-owned file, one good entry (the person's town to the set the starter quests use) and one bad one (a set with no town or area)
            string text = "{ \"format\": 1, \"sets\": [ { \"set\": \"meadowstead\", \"town\": \"" + PersonTown + "\" }, { \"set\": \"badset\" } ] }";
            File.WriteAllText(session.SetsPath, text);
            int mark = LineWatch.Mark();
            string how;
            if (haveConsole)
            {
                RunRemote(tA, "quest_reload", out string f);
                how = "the admin's quest_reload" + (f != null ? " (vanilla threw " + f + ")" : "");
            }
            else
            {
                QuestServer.ReloadFiles("smoke");
                how = "SETUP: QuestServer.ReloadFiles called directly (no Console on this server for the admin's command)";
            }
            List<string> lines = LineWatch.Since(mark);
            string badLine = lines.FirstOrDefault(l => l.IndexOf("entry 2", StringComparison.Ordinal) >= 0 && l.IndexOf("switched off", StringComparison.Ordinal) >= 0);
            QuestMod.Quests.Engine.NpcInfo p = Real._npcs.Find(PersonId);
            string meadow = session.Givers.Map.Describe("meadowstead");
            string bad = session.Givers.Map.Describe("badset");
            bool ok = badLine != null && p != null && p.Town == "meadowstead" && meadow.IndexOf(PersonTown, StringComparison.Ordinal) >= 0 && bad.Length == 0;
            Check(ok, N31,
                $"quest-sets.json ({text.Length} chars) at {session.SetsPath}, read by {how}; the log says of the bad entry: {(badLine != null ? "'" + badLine + "'" : "NOTHING about entry 2")}; " +
                $"the good entry kept: set 'meadowstead' is mapped to [{meadow}], the person '{PersonId}' is now in set '{(p != null ? p.Town : "?")}'; the bad entry's set 'badset' maps to [{bad}] (empty: switched off)");
        }

        // ---- S32 ----------------------------------------------------------------------------------------------------------------------
        static void S32()
        {
            int markB = LineWatch.Mark();
            List<string> pB = RunRemote(tB, "quest_sets", out string fB);
            bool bRefused = fB == null && pB.Any(x => x.IndexOf("You are not admin", StringComparison.Ordinal) >= 0) && !LineWatch.Since(markB).Any(l => l.StartsWith("quest sets:", StringComparison.Ordinal));
            if (!haveConsole)
            {
                if (bRefused) NotAssessed(N32, "B's refusal is shown (vanilla: '" + string.Join(" / ", pB) + "'), A's quest_sets is NOT ASSESSED: there is no Console on this server for vanilla's RemoteCommand to run a command in");
                else Check(false, N32, "B (not admin) was not refused: printed '" + string.Join(" / ", pB) + "'" + (fB != null ? ", vanilla threw " + fB : ""));
                return;
            }
            int markA = LineWatch.Mark();
            RunRemote(tA, "quest_sets", out string fA);
            List<string> lines = LineWatch.Since(markA);
            string head = lines.FirstOrDefault(l => l.StartsWith("quest sets: the quests use", StringComparison.Ordinal));
            string meadowLine = lines.FirstOrDefault(l => l.IndexOf("meadowstead: mapped to", StringComparison.Ordinal) >= 0 && l.IndexOf(PersonTown, StringComparison.Ordinal) >= 0);
            bool badNotMapped = !lines.Any(l => l.IndexOf("badset: mapped", StringComparison.Ordinal) >= 0);
            bool mistake = lines.Any(l => l.IndexOf("entry 2", StringComparison.Ordinal) >= 0 && l.IndexOf("switched off", StringComparison.Ordinal) >= 0);
            bool fromMod = head != null && head.IndexOf(SmokeMod, StringComparison.Ordinal) >= 0;
            Check(bRefused && fA == null && head != null && meadowLine != null && badNotMapped && mistake && fromMod, N32,
                $"B (not admin): printed '{string.Join(" / ", pB)}', no 'quest sets:' line printed {bRefused}; A (admin) printed {lines.Count} line(s): head '{head ?? "NONE"}', the mapping '{(meadowLine ?? "NONE").Trim()}', " +
                $"the registering mod named in the head {fromMod}, 'badset' not shown as mapped {badNotMapped}, the file's mistake listed {mistake}{(fA != null ? "; vanilla threw " + fA : "")}");
        }

        // ---- S33 ----------------------------------------------------------------------------------------------------------------------
        static void S33()
        {
            // the next answer on A's connection carries the new table (the reload moved the catalog and the people; a second has passed)
            From(tA.Peer, QuestRequest.Refresh, "", 0);
            List<MarkEntry> after = LastMarks(tA.Socket, out int frames);
            MarkEntry mine = after?.FirstOrDefault(e => string.Equals(e.Id, PersonId, StringComparison.OrdinalIgnoreCase));
            MarkEntry before = marksBefore?.FirstOrDefault(e => string.Equals(e.Id, PersonId, StringComparison.OrdinalIgnoreCase));
            bool offeredBefore = before != null && before.Kind == GiverKind.Offer && !before.HasZdo;   // no quest-sets.json existed: the starter set is open, so the Herald offers at once
            bool offer = mine != null && mine.Kind == GiverKind.Offer && !mine.HasZdo;
            Check(offeredBefore && offer && frames >= marksFramesBefore && frames > 0, N33,
                $"the marks table the server sent A before any quest-sets.json existed ({marksFramesBefore} marks frame(s) so far): {(marksBefore != null ? marksBefore.Count + " entr" + (marksBefore.Count == 1 ? "y" : "ies") + " [" + string.Join(", ", marksBefore.Select(e => e.Id + ":" + e.Kind)) + "], the person shown with an offer " + offeredBefore : "none sent")}; " +
                $"after: {frames} marks frame(s) on A's connection, the newest has {(after != null ? after.Count : 0)} entr{(after != null && after.Count == 1 ? "y" : "ies")} [{(after != null ? string.Join(", ", after.Select(e => e.Id + ":" + e.Kind + (e.HasZdo ? "(zdo)" : ""))) : "")}], " +
                $"'{PersonId}' {(mine != null ? "shown with kind " + mine.Kind + " (1 = something to take here now)" : "NOT shown")}");
        }

        // ---- S34 ----------------------------------------------------------------------------------------------------------------------
        static void S34()
        {
            EngineQuestBook qb = Real;
            float range = QuestConfig.GiverRange.Value;
            // SETUP: where the server places A (its character ZDO): 9 m from the person's post, then 7 m. Giver Range is 8 m by default.
            zdoTA.SetPosition(new Vector3(PostX + 9f, PostY, PostZ));
            From(tA.Peer, QuestRequest.OpenDialog, PersonId, 0);
            QuestDialog far = D(tA);
            string denial = qb.LastDenial(keyTA);
            bool refused = far == null && denial.IndexOf("too far", StringComparison.Ordinal) >= 0;

            zdoTA.SetPosition(new Vector3(PostX + 7f, PostY, PostZ));
            From(tA.Peer, QuestRequest.OpenDialog, PersonId, 0);
            QuestDialog near = D(tA);
            bool served = near != null && string.Equals(near.NpcId, PersonId, StringComparison.OrdinalIgnoreCase) && near.Entries.Any(e => e.State == "offer");
            Check(Math.Abs(range - GiverReach.DefaultRange) < 0.001f && refused && served && qb.LastDenial(keyTA).Length == 0, N34,
                $"Giver Range {F(range, "0.#")} m; A placed 9 m from '{PersonId}' (by A's character ZDO in the server's table): OpenDialog {(refused ? "refused" : "NOT refused")}, no dialog {far == null}, the server's reason '{denial}'; " +
                $"A placed 7 m away: OpenDialog {(served ? "served" : "NOT served")}, dialog {(near != null ? near.NpcId + " with " + near.Entries.Count + " entr" + (near.Entries.Count == 1 ? "y" : "ies") + " (" + string.Join(", ", near.Entries.Select(e => e.QuestId + ":" + e.State)) + ")" : "none")}");
        }

        // ---- the end ----------------------------------------------------------------------------------------------------
        static void Cleanup()
        {
            // SETUP undone: the admin list lines, and the ZDOs the stand-ins stood for (owned back by the server's own session, then destroyed
            // the way vanilla does, ZDOMan.DestroyZDO)
            try { ZNet.instance.m_adminList.Remove(AdminBareA); ZNet.instance.m_adminList.Remove(HostA); } catch (Exception e) { Log("cleanup: the admin list: " + e.Message); }
            foreach (ZDO z in madeZdos)
            {
                try { z.SetOwner(ZDOMan.GetSessionID()); ZDOMan.instance.DestroyZDO(z); } catch (Exception e) { Log("cleanup: a ZDO: " + e.Message); }
            }
            madeZdos.Clear();
            Log("cleanup done: stand-in ZDOs destroyed, admin list lines removed");
        }

        // What the smoke script needs after the server has exited, to check that the server's OWN shutdown wrote the quest file: where it is
        // and when it was last written now (so a later write is a write by the shutdown), whose record it must hold, and what for.
        static void WriteShutdownState()
        {
            try
            {
                QuestSession session = QuestServer.Session;
                string path = savedPath ?? session?.SavePath;
                if (path == null) { File.WriteAllText(Path.Combine(Out, "shutdown-state.txt"), "none\nthe real book was not running\n"); return; }
                long ticks = File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0;
                File.WriteAllText(Path.Combine(Out, "shutdown-state.txt"), path + "\n" + ticks.ToString(CultureInfo.InvariantCulture) + "\n" + (savedKeyA ?? "") + "\n" + News + "\n");
            }
            catch (Exception e) { Log("could not write shutdown-state.txt: " + e.Message); }
        }

        // A stand-in player: the connection, and the client's half of the channel over a stand-in pack (the mod's own QuestChannelClient).
        sealed class StandIn
        {
            public readonly string Host;
            public readonly StandInSocket Socket;
            public readonly ZNetPeer Peer;
            public int Read;                                    // how many of Socket.Sent the client half has looked at
            public readonly QuestChannelClient Client = new QuestChannelClient();
            public readonly StandInPack Pack = new StandInPack();
            public int StateFrames, TakeFrames, GrantFrames, TakenSent, AckSent;
            public byte[] LastTaken;
            public StandIn(string host, long uid)
            {
                Host = host;
                Socket = new StandInSocket(host);
                Peer = new ZNetPeer(Socket, false) { m_uid = uid };
            }
        }

        // The player's own pack, stood in for: it says "taken" to every take request and "applied" to every grant (SETUP: a real client's
        // pack checks its inventory and its room; that is the client rig's job, not this one's).
        sealed class StandInPack : IQuestPack
        {
            public int TakeCalls, LastTakes = -1, LastMayGive = -1;
            public readonly List<string> Applied = new List<string>();
            public readonly List<string> AppliedLines = new List<string>();   // what each applied grant held ("Coins x120"), for S24 and S28
            public int Count(string prefab, int quality, bool exact) => 0;
            public bool TryTake(IList<QuestMod.Quests.Engine.GrantLine> takes, IList<QuestMod.Quests.Engine.GrantLine> mayGive, out string reason)
            {
                TakeCalls++;
                LastTakes = takes != null ? takes.Count : 0;
                LastMayGive = mayGive != null ? mayGive.Count : 0;
                reason = "";
                return true;
            }
            public bool Apply(QuestMod.Quests.Engine.Grant grant, out string reason)
            {
                reason = "";
                if (!Applied.Contains(grant.Id))
                {
                    Applied.Add(grant.Id);
                    foreach (QuestMod.Quests.Engine.GrantLine l in grant.Lines) AppliedLines.Add(l.Name + " x" + l.Count.ToString(CultureInfo.InvariantCulture));
                }
                return true;
            }
            public bool WasApplied(string grantId) => Applied.Contains(grantId);
        }
    }

    /// <summary>Every line any BepInEx log source writes while the server driver runs: the console commands answer in the log (Say, QuestCommands.cs:236),
    /// and the reload's line says whether the command or the poll made it.</summary>
    internal sealed class LineWatch : BepInEx.Logging.ILogListener
    {
        static readonly List<string> lines = new List<string>();
        static readonly List<BepInEx.Logging.LogLevel> levels = new List<BepInEx.Logging.LogLevel>();   // the level of each line, same index (new 2026-12-13, for S29)
        static bool installed;
        internal static void Install() { if (installed) return; installed = true; BepInEx.Logging.Logger.Listeners.Add(new LineWatch()); }
        internal static int Mark() { lock (lines) return lines.Count; }
        internal static List<string> Since(int mark) { lock (lines) return lines.Skip(mark).ToList(); }
        internal static List<KeyValuePair<BepInEx.Logging.LogLevel, string>> SinceWithLevel(int mark)
        {
            lock (lines)
            {
                var list = new List<KeyValuePair<BepInEx.Logging.LogLevel, string>>();
                for (int i = Math.Max(0, mark); i < lines.Count; i++) list.Add(new KeyValuePair<BepInEx.Logging.LogLevel, string>(levels[i], lines[i]));
                return list;
            }
        }
        public void LogEvent(object sender, BepInEx.Logging.LogEventArgs e)
        {
            try { string text = e.Data != null ? e.Data.ToString() : ""; lock (lines) { lines.Add(text); levels.Add(e.Level); } }
            catch (Exception) { }
        }
        public void Dispose() { }
    }
}
