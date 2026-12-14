using System;
using System.Collections.Generic;
using BepInEx;
using HarmonyLib;
using QuestMod.Configuration;
using QuestMod.Quests.Engine;
using UnityEngine;

namespace QuestMod.Quests.Server
{
    // THE SERVER'S HALF: it holds the quest book, takes requests, decides, and sends the two documents back.
    //
    // HARD RULE 3, in the three places it bites:
    //   1. The server owns the state. Accepting, progress, completion and rewards are the book's (IQuestBook), and a book
    //      exists only on the server: a dedicated server, or the player's own game when it hosts the world. A client holds a
    //      copy of the two documents and nothing else.
    //   2. A client only asks. Every request goes through QuestRules.Apply, which refuses what the book's state does not allow.
    //   3. WHO asked is read from the connection, never from the packet. The channel is a method registered on each peer's own
    //      ZRpc (ZNet.OnNewConnection, ZNet.cs:850), so a request arrives with the ZRpc it came in on; the peer is the one whose
    //      m_rpc is that object (ZNet.GetPeer(ZRpc), ZNet.cs:1730), and its key is its socket's platform id. The packet has no
    //      sender field at all, so there is nothing for a client to forge. This is NOT a routed RPC: a routed RPC's sender id is
    //      the client's own claim (libs-Tools/ROUTED-RPC-SENDER-AND-COMPANION-LINK-FACTS.md, section 1).
    //      With the real book the key is also per CHARACTER (owner's q12): the platform id from the socket plus the character's own id,
    //      read from the character ZDO the SERVER holds for that peer (ServerGame.KeyOf; QuestRules.CharacterKeyOf says what a client can
    //      and cannot claim). A request before the character is known is not applied and not answered; the client asks again.
    //
    // THE FRAMES AND THE RULES THAT NEED NO GAME are in QuestChannel.cs (QuestChannelServer): this class only brings the connection's
    // player key to it, and sends what it answers. Since protocol 2 the channel also carries the two-step hand-in: a take request
    // and the player's unacknowledged rewards go out from here, every QuestChannelServer.ResendSeconds, until the client answers.
    //
    // A client without the mod never sends on this channel, and a server without it never answers: an unknown method on a
    // ZRpc is dropped in silence by vanilla (ZRpc.HandlePackage, ZRpc.cs:211-230).
    internal static class QuestServer
    {
        private static IQuestBook _book;

        // The key each connection last spoke with, so a player who leaves can be forgotten (their open dialog, a waiting take
        // request, the channel's resend timers). Filled only from keys the server itself made from that connection.
        private static readonly Dictionary<long, string> KeyOfPeer = new Dictionary<long, string>();
        private static QuestBookMode _mode = QuestBookMode.Off;   // the book in force: Off (none), Test, or Files (_session holds it)
        private static QuestSession _session;                    // the real book's files, in Files mode only
        private static World _sessionWorld;                      // the world the session was opened for
        private static World _failedWorld;                       // a world the real book could not start for: not retried every frame
        private static ZNet _stoppedFor;                         // the ZNet that was shut down: nothing starts for it again
        private static readonly QuestChannelServer Channel = new QuestChannelServer(() => Time.realtimeSinceStartup, 60, 10.0);
        private static readonly HashSet<string> Warned = new HashSet<string>(StringComparer.Ordinal);
        private const float PumpEvery = 1f;   // how often what is owed is looked at; each player's own resend clock is QuestChannelServer.ResendSeconds
        private const float WatchEvery = 5f;  // how often the quest folder is looked at for a change
        private static float _nextPump, _nextWatch, _nextKills, _nextGivers;

        // KILLS (milestone 3): the registry decides who a kill is credited to (KillRules.cs), the world is the game's side of it (KillGame.cs).
        // Both exist only while the real book is on.
        private static KillRegistry _kills;
        private static ServerKillWorld _killWorld;
        private const float KillEvery = 0.2f;   // how often waiting kill reports are looked at again (only while some are waiting)

        static QuestServer()
        {
            Channel.Warn = why =>
            {
                if (Warned.Add("long")) Plugin.Log?.LogWarning($"quests: {why} (logged once).");
            };
        }

        public static bool IsServer => ZNet.instance != null && ZNet.instance.IsServer();

        // The book in force, or null when this server has no quests to serve.
        public static IQuestBook Book => _book;

        // The real book's session (Files mode), or null.
        internal static QuestSession Session => _session;

        // The connected players as the server knows them: its own peer id (ZNetPeer.m_uid) to the key made from that connection. For the givers (Server/GiverGame.cs):
        // where a player stands, and which player a peer id in the API names. Read-only; filled only from keys the server made.
        internal static IReadOnlyDictionary<long, string> PeerKeys => KeyOfPeer;

        // The host's own player's key in a world a player hosts; null on a dedicated server or before the character is known.
        internal static string LocalPlayerKey() => LocalKey();

        // Whether the key of a player is per character: the real book keys per character (q12), the test book by the connection alone.
        private static bool PerCharacter => _mode == QuestBookMode.Files;

        public static string Describe()
        {
            if (!IsServer) return "not a server";
            if (_book == null)
                return QuestConfig.QuestBook != null && QuestConfig.QuestBook.Value == QuestBookMode.Files && _failedWorld != null
                    ? "serving nothing (the real book could not start for this world: see the log)"
                    : "serving nothing (Quest Book is " + (QuestConfig.QuestBook != null ? QuestConfig.QuestBook.Value.ToString() : "unset") + ", Test Quests is off)";
            if (_session == null) return "serving " + _book;
            string kills = _kills == null ? "" : $"; kills: {_kills.CountedKills} counted, {_kills.RefusedKills} refused, {_kills.DroppedKills} dropped, {_kills.WaitingCount} waiting";
            return $"serving {_book} ({_book.QuestCount} quests on; saves to {_session.SavePath}{(_session.Disk.ReadOnly ? ", READ-ONLY: " + _session.Disk.ReadOnlyReason : "")}; {_session.Disk.Store.Characters.Count} characters, {_session.Disk.Store.BoundGivers.Count} bound givers{kills})";
        }

        // ---- every Update, on whichever program is the server ---------------------------------------------------------------------

        public static void Tick()
        {
            if (!IsServer)
            {
                if (_book != null || _session != null) Reset();
                return;
            }
            if (ReferenceEquals(ZNet.instance, _stoppedFor)) return;   // the world is being shut down: nothing new starts

            // The server-owned settings choose the book (ServeRules.Choose: Test Quests, which the rigs flip, wins over Quest Book). When it
            // changes, every connected client is told at once: its windows follow the documents, so quests that are gone close them.
            QuestBookMode want = ServeRules.Choose(QuestConfig.TestQuests != null && QuestConfig.TestQuests.Value,
                QuestConfig.QuestBook != null ? QuestConfig.QuestBook.Value : ServeRules.DefaultBook);

            if (want == QuestBookMode.Files)
            {
                if (_mode == QuestBookMode.Files && _session != null && ReferenceEquals(_sessionWorld, ZNet.World))
                {
                    TickSession();
                    TickKills();
                    Treasure.TreasureServer.Tick();
                    Pump();
                    return;
                }
                if (_session != null) CloseSession("the world changed");
                StartFiles();
                return;
            }

            if (want == _mode)
            {
                if (_book != null) Pump();
                return;
            }

            CloseSession("the quest book was switched");
            if (want == QuestBookMode.Test)
            {
                _book = new TestQuestBook(() => Time.realtimeSinceStartup);
                _mode = QuestBookMode.Test;
                Plugin.Log?.LogInfo($"quests: server ready, {_book.Name} is on ({_book.QuestCount} test quests, nothing is paid and nothing is saved).");
            }
            else
            {
                _book = null;
                _mode = QuestBookMode.Off;
                Plugin.Log?.LogInfo("quests: the quest book is off; this server now serves no quests.");
            }
            TellEveryone();
        }

        // ---- the real book: its folder, its file, its end ---------------------------------------------------------------------------

        // Opens the real book once the world has loaded: the quest folder (the starter set is written when the folder is new), the world's
        // save file, the first read. A failure keeps this world without quests and says why once; it never throws into Update.
        private static void StartFiles()
        {
            if (!ServerGame.WorldReady()) return;
            World world = ZNet.World;
            if (ReferenceEquals(_failedWorld, world)) return;

            try
            {
                string folder = ServeRules.QuestFolderOf(Paths.ConfigPath);
                string savePath = ServeRules.SavePath(ServerGame.WorldsRoot(), ServerGame.WorldName(world));
                QuestSession session = QuestSession.Open(folder, savePath, world.m_name ?? ServerGame.WorldName(world), world.m_uid,
                    npcs => new GameIndex(npcs), SystemClock.Instance, new SystemRandom(), new EngineOptions(), GiverHub.Instance, GiverGame.LimitsNow);
                session.Book.Facts = ServerFacts.Instance;
                GiverGame.Attach(session);
                foreach (string m in session.Messages) LogSession(m);
                LogDiagnostics(session.Last);

                _session = session;
                _sessionWorld = world;
                _book = session.Book;
                _mode = QuestBookMode.Files;
                AttachKills();
                Treasure.TreasureServer.Attach(world, ServerGame.WorldsRoot(), ServerGame.WorldName(world));   // the treasure maps' own file beside the quest file (milestone 5)
                _nextWatch = Time.realtimeSinceStartup + WatchEvery;
                Plugin.Log?.LogInfo($"quests: server ready, the quest files are on ({_book.QuestCount} quests on, saved to {savePath}).");
                TellEveryone();
            }
            catch (Exception ex)
            {
                _failedWorld = world;
                _session = null;
                _book = null;
                _mode = QuestBookMode.Off;
                Plugin.Log?.LogError($"quests: the real quest book could not start; this world has no quests until the server restarts. Reason: {ex}");
            }
        }

        // Every update while the real book is on: notice a change in the quest folder (every few seconds), and save what moved (about once a minute).
        private static void TickSession()
        {
            QuestSession session = _session;
            float now = Time.realtimeSinceStartup;
            try
            {
                if (now >= _nextWatch)
                {
                    _nextWatch = now + WatchEvery;
                    ReloadResult r = session.PollFolder();
                    if (r != null) AfterReload(r, "the quest files changed");
                }
                if (now >= _nextGivers)
                {
                    _nextGivers = now + 1f;
                    GiverGame.Tick(session);
                }
                if (!session.Autosave()) WarnSaveFailed(session);
            }
            catch (Exception ex)
            {
                if (Warned.Add("session")) Plugin.Log?.LogWarning($"quests: watching the quest files or saving failed (non-fatal, logged once). Reason: {ex.Message}");
            }
        }

        // `quest_reload` (and the poll) end here. A file that is not valid JSON left the old catalog in place: say so loudly.
        internal static string ReloadFiles(string why)
        {
            if (_session == null) return "the real quest book is not running";
            ReloadResult r = _session.Reload();
            AfterReload(r, why);
            return r.Summary;
        }

        private static void AfterReload(ReloadResult r, string why)
        {
            if (r.KeptOld) Plugin.Log?.LogError($"quests: the reload ({why}) failed: {r.Summary}");
            else Plugin.Log?.LogInfo($"quests: {r.Summary} [{why}]");
            LogDiagnostics(r.Load);
            foreach (string line in r.Messages)
            {
                if (line.StartsWith("WARNING: ", StringComparison.Ordinal)) Plugin.Log?.LogWarning("quests: " + line.Substring(9));
                else Plugin.Log?.LogInfo("quests: " + line);
            }
            if (r.Applied) TellEveryone();
        }

        private static void LogDiagnostics(LoadResult r)
        {
            if (r == null) return;
            int warnings = 0;
            foreach (Diagnostic d in r.Diagnostics.Items)
            {
                // A quest this version cannot run yet (kills, until milestone 3) is switched off and said once as a WARNING: the shipped
                // starter set holds one, and an error line on every default start would be a false alarm (and fails the smoke's filter).
                if (d.Severity == Severity.Error && d.NotYet) Plugin.Log?.LogWarning($"quests: {d} (switched off until this version can run it)");
                else if (d.Severity == Severity.Error) Plugin.Log?.LogError($"quests: {d}");
                else if (d.Severity == Severity.Warning && ++warnings <= 25) Plugin.Log?.LogWarning($"quests: {d}");
            }
            if (warnings > 25) Plugin.Log?.LogWarning($"quests: ... and {warnings - 25} more warnings");
        }

        private static void LogSession(string line)
        {
            if (line.StartsWith("ERROR: ", StringComparison.Ordinal)) Plugin.Log?.LogError("quests: " + line.Substring(7));
            else if (line.StartsWith("WARNING: ", StringComparison.Ordinal) || line.Contains("could not be") || line.Contains("another world")) Plugin.Log?.LogWarning("quests: " + line);
            else Plugin.Log?.LogInfo("quests: " + line);
        }

        private static void WarnSaveFailed(QuestSession session)
        {
            if (Warned.Add("save:" + (int)(Time.realtimeSinceStartup / 600f))) Plugin.Log?.LogError($"quests: {session.LastError}");   // at most once in ten minutes
        }

        // The world was saved (ZNet.Save, see QuestSavePatch): the quest file is written too, whether or not anything moved.
        internal static void OnWorldSave()
        {
            QuestSession session = _session;
            if (session == null || !IsServer) return;
            if (!session.Flush(true)) WarnSaveFailed(session);
            Treasure.TreasureServer.Flush(true);
        }

        // The world is ending (ZNet.Shutdown, and the plugin's own quit hook): the last write, and nothing more starts for this ZNet.
        internal static void OnShutdown()
        {
            _stoppedFor = ZNet.instance;
            CloseSession("the world is shutting down");
        }

        private static void CloseSession(string why)
        {
            QuestSession session = _session;
            if (session == null) return;
            _session = null;
            _sessionWorld = null;
            DetachKills();
            Treasure.TreasureServer.Detach(why);
            bool ok = session.Close();
            if (ok) Plugin.Log?.LogInfo($"quests: the quest file was saved ({why}): {session.SavePath}");
            else Plugin.Log?.LogError($"quests: the quest file could not be saved ({why}): {session.LastError}");
            if (ReferenceEquals(_book, session.Book)) _book = null;
            if (_mode == QuestBookMode.Files) _mode = QuestBookMode.Off;
        }

        // The world ended on this program.
        public static void Reset()
        {
            CloseSession("the world ended");
            _book = null;
            _mode = QuestBookMode.Off;
            _failedWorld = null;
            _stoppedFor = null;
            DetachKills();
            Channel.Clear();
            Warned.Clear();
            KeyOfPeer.Clear();
            _nextPump = 0f;
            _nextWatch = 0f;
            _nextKills = 0f;
            _nextGivers = 0f;
        }

        // ---- a request from a connection --------------------------------------------------------------------------------------------

        // Registered on each peer's ZRpc. `rpc` is the connection the packet came in on: the one fact a client cannot write.
        public static void OnRequest(ZRpc rpc, ZPackage pkg)
        {
            try
            {
                ZNet net = ZNet.instance;
                if (net == null || !net.IsServer() || rpc == null || pkg == null) return;

                ZNetPeer peer = net.GetPeer(rpc);
                if (peer == null || !peer.IsReady()) return;   // not through the handshake: not a player yet

                // Who: the socket's platform id, and (real book) the character the SERVER holds for this peer. No platform id: served nothing.
                // Character not known yet: not applied and not answered, no state changes; the client asks again (QuestRules.Resolve).
                KeyResult key = KeyOf(peer, out string characterName);
                if (key.Status == KeyStatus.NotReady)
                {
                    if (Warned.Add("notready")) Plugin.Log?.LogInfo("quests: a quest request arrived before that player's character was known; it was not answered and the client asks again (logged once).");
                    return;
                }
                if (key.Status != KeyStatus.Ready) return;
                string player = key.Key;
                KeyOfPeer[peer.m_uid] = player;
                (_book as EngineQuestBook)?.Know(player, characterName);

                var wire = new ZPackageWire(pkg);
                RequestResult result = Channel.Handle(_book, player, wire, pkg.Size());
                switch (result.Status)
                {
                    case RequestStatus.OverBudget:
                        if (Warned.Add(player)) Plugin.Log?.LogWarning("quests: a player is sending quest requests faster than any window can; the extra ones are dropped (logged once per player).");
                        return;
                    case RequestStatus.WrongProtocol:
                        if (Warned.Add("protocol:" + player)) Plugin.Log?.LogWarning($"quests: a player's quest frame speaks protocol {result.FoundProtocol}, this server speaks {QuestRules.Protocol}; it was dropped and that player gets no quests (logged once per player).");
                        return;
                    case RequestStatus.Unreadable:
                        if (Warned.Add("unreadable")) Plugin.Log?.LogWarning($"quests: an unreadable quest request was dropped (logged once). Reason: {result.Why}");
                        return;
                    case RequestStatus.Handled:
                        if (result.Kill != null) OnKillReport(player, result.Kill);   // `player` is the connection's key, never a field of the report
                        if (result.Treasure != null && _book is EngineQuestBook) Treasure.TreasureServer.OnRequest(player, result.Treasure);   // the same for a treasure request (milestone 5)
                        SendAll(peer, result.Frames);
                        return;
                    default:
                        return;   // too large, or no player: dropped in silence
                }
            }
            catch (Exception ex)
            {
                // A packet that cannot be read is dropped. Nothing a client sends may throw into ZNet's update.
                if (Warned.Add("unreadable")) Plugin.Log?.LogWarning($"quests: an unreadable quest request was dropped (logged once). Reason: {ex.Message}");
            }
        }

        // The host's own player, in a single-player or hosted world: the same decision, with no wire in between. The answer
        // goes straight to the client half.
        public static void HandleLocal(QuestRequest kind, string id, int arg)
        {
            if (!IsServer) return;
            string me = LocalKey();
            if (me == null) return;   // the host's character is not known yet: nothing is applied, and the client asks again
            QuestRules.Apply(_book, me, kind, id, arg);
            if (kind == QuestRequest.Hello) Channel.Forget(me);
            Channel.MarkKnown(me);
            StateDocs s = Channel.State(_book, me);
            QuestSources.Server.OnState(s.Available, s.Journal, s.Dialog);
            DeliverLocal(Channel.Due(_book, me));
        }

        // The key of the host's own player: "local" with the test book (and with no book), a character key (q12, like anyone) with the real one.
        // Null when the real book is on and the host's character is not known yet.
        private static string LocalKey()
        {
            if (!PerCharacter) return QuestRules.LocalPlayer;
            KeyResult key = ServerGame.LocalKeyOf(out string characterName);
            if (key.Status != KeyStatus.Ready) return null;
            (_book as EngineQuestBook)?.Know(key.Key, characterName);
            return key.Key;
        }

        private static KeyResult KeyOf(ZNetPeer peer, out string characterName) => ServerGame.KeyOf(peer, PerCharacter, out characterName);

        // The host's own player answering a take request or acknowledging a reward: the same frames as on the wire (so the same
        // code reads them), handed over in memory. Not counted against the request budget: there is no connection to flood.
        public static void HandleLocalFrame(ZPackage pkg)
        {
            if (!IsServer || pkg == null) return;
            string me = LocalKey();
            if (me == null) return;
            RequestResult result = Channel.Handle(_book, me, new ZPackageWire(pkg), pkg.Size(), false);
            if (result.Status == RequestStatus.Handled)
            {
                if (result.Treasure != null && _book is EngineQuestBook) Treasure.TreasureServer.OnRequest(me, result.Treasure);
                DeliverLocal(result.Frames);
            }
        }

        private static void DeliverLocal(List<FrameWriter> frames)
        {
            foreach (FrameWriter frame in frames)
            {
                var pkg = new ZPackage();
                frame(new ZPackageWire(pkg));
                pkg.SetPos(0);
                QuestSources.Server.OnMessage(null, pkg);
            }
        }

        // ---- kills (milestone 3) ------------------------------------------------------------------------------------------------------

        private static void AttachKills()
        {
            DetachKills();
            _killWorld = new ServerKillWorld();
            _killWorld.Attach();
            _kills = new KillRegistry(_killWorld, () => Time.realtimeSinceStartup, KillLimitsNow);
        }

        private static void DetachKills()
        {
            _killWorld?.Detach();
            _killWorld = null;
            _kills?.Clear();
            _kills = null;
        }

        // The two server-owned settings, read each time so a change applies live.
        private static KillLimits KillLimitsNow() => new KillLimits
        {
            Range = QuestConfig.KillRange != null ? QuestConfig.KillRange.Value : KillRules.DefaultRange,
            WaitSeconds = QuestConfig.KillWait != null ? QuestConfig.KillWait.Value : KillRules.DefaultWait
        };

        // A kill report that came in on a connection. `player` is the key the server made from that connection.
        private static void OnKillReport(string player, KillReport report)
        {
            if (_kills == null || !(_book is EngineQuestBook)) return;   // nothing to credit with the test book or none
            HandleVerdict(_kills.Report(player, report));
        }

        // The server's own process owned the creature (a dedicated server's zone with nobody near, or the host's own player): the report never
        // crossed a connection, and the registry knows it is the server's own.
        public static void ReportKillLocal(KillReport report)
        {
            if (!IsServer || _kills == null || !(_book is EngineQuestBook)) return;
            HandleVerdict(_kills.Report(null, report));
        }

        private static void HandleVerdict(KillVerdict v)
        {
            if (v.Status == KillStatus.Refused)
            {
                // The reasons are a short fixed list (KillRules), so once each is enough and a hostile client cannot fill the log.
                if (Warned.Add("kill:" + v.Why)) Plugin.Log?.LogWarning($"quests: a kill report was refused: {v.Why} (logged once per reason; `quest_check` counts them).");
                return;
            }
            if (v.Status == KillStatus.Counted) ApplyKills(v.Credits);
        }

        private static void TickKills()
        {
            KillRegistry kills = _kills;
            if (kills == null || kills.WaitingCount == 0) return;
            float now = Time.realtimeSinceStartup;
            if (now < _nextKills) return;
            _nextKills = now + KillEvery;

            KillTick t = kills.Tick();
            foreach (string why in t.Dropped)
                if (Warned.Add("kill:dropped:" + why)) Plugin.Log?.LogWarning($"quests: a kill report was dropped: {why} (logged once per reason).");
            ApplyKills(t.Credits);
        }

        // Each credit goes to that character's quests through the book (which holds the rate cap); whoever's quests moved is sent the new documents
        // at once, not at their next refresh.
        private static void ApplyKills(List<KillCreditEvent> credits)
        {
            var book = _book as EngineQuestBook;
            if (book == null || credits == null || credits.Count == 0) return;

            Treasure.TreasureServer.OnKills(credits);   // a map may fall for one of the players credited (milestone 5)

            var moved = new HashSet<string>(StringComparer.Ordinal);
            foreach (KillCreditEvent c in credits)
            {
                if (!book.CreditKill(c.Player, c.Prefab, c.Stars)) continue;
                moved.Add(c.Player);
                Plugin.Log?.LogInfo($"quests: a {c.Prefab}{(c.Stars > 0 ? " (" + c.Stars + " star" + (c.Stars > 1 ? "s" : "") + ")" : "")} kill moved a quest on for {c.Player}.");
            }
            if (moved.Count > 0) PushState(moved);
        }

        internal static void PushState(HashSet<string> players)
        {
            ZNet net = ZNet.instance;
            if (net == null || _book == null) return;

            foreach (ZNetPeer peer in net.GetPeers())
            {
                try
                {
                    if (peer == null || !peer.IsReady() || peer.m_socket == null || peer.m_rpc == null) continue;
                    KeyResult key = KeyOf(peer, out _);
                    if (key.Status == KeyStatus.Ready && players.Contains(key.Key))
                        SendAll(peer, new List<FrameWriter> { QuestChannelServer.StateFrame(Channel.State(_book, key.Key)) });
                }
                catch (Exception ex)
                {
                    if (Warned.Add("push")) Plugin.Log?.LogWarning($"quests: a player could not be sent their new quest state (non-fatal, logged once). Reason: {ex.Message}");
                }
            }

            if (!net.IsDedicated())
            {
                string me = LocalKey();
                if (me != null && players.Contains(me)) HandleLocal(QuestRequest.Refresh, "", 0);
            }
        }

        // One frame to one player by key (a treasure note): over their connection, or in memory for the host's own player. Dropped when they are not here.
        internal static void SendFrameTo(string player, FrameWriter frame)
        {
            ZNet net = ZNet.instance;
            if (net == null || string.IsNullOrEmpty(player) || frame == null) return;
            foreach (ZNetPeer peer in net.GetPeers())
            {
                try
                {
                    if (peer == null || !peer.IsReady() || peer.m_socket == null || peer.m_rpc == null) continue;
                    KeyResult key = KeyOf(peer, out _);
                    if (key.Status != KeyStatus.Ready || !string.Equals(key.Key, player, StringComparison.Ordinal)) continue;
                    SendAll(peer, new List<FrameWriter> { frame });
                    return;
                }
                catch (Exception ex)
                {
                    if (Warned.Add("sendto")) Plugin.Log?.LogWarning($"quests: a frame could not be sent to a player (non-fatal, logged once). Reason: {ex.Message}");
                }
            }
            if (!net.IsDedicated())
            {
                string me = LocalKey();
                if (me != null && string.Equals(me, player, StringComparison.Ordinal)) DeliverLocal(new List<FrameWriter> { frame });
            }
        }

        // ---- what is owed -------------------------------------------------------------------------------------------------------

        // About once a second: for every connected player who speaks this protocol (and the host's own), send the take request or the
        // rewards that are due again. Each player's own clock is QuestChannelServer.ResendSeconds.
        private static void Pump()
        {
            float now = Time.realtimeSinceStartup;
            if (now < _nextPump) return;
            _nextPump = now + PumpEvery;

            ZNet net = ZNet.instance;
            if (net == null || _book == null) return;

            foreach (ZNetPeer peer in net.GetPeers())
            {
                try
                {
                    if (peer == null || !peer.IsReady() || peer.m_socket == null || peer.m_rpc == null) continue;
                    KeyResult key = KeyOf(peer, out _);
                    if (key.Status == KeyStatus.Ready) SendAll(peer, Channel.Due(_book, key.Key));
                }
                catch (Exception ex)
                {
                    if (Warned.Add("pump")) Plugin.Log?.LogWarning($"quests: what is owed to a player could not be sent (non-fatal, logged once). Reason: {ex.Message}");
                }
            }

            if (!net.IsDedicated() && Player.m_localPlayer != null)
            {
                string me = LocalKey();
                if (me != null) DeliverLocal(Channel.Due(_book, me));
            }
        }

        // ---- the answer -------------------------------------------------------------------------------------------------------------

        // Each frame is its own call on the connection's one method: the client reads the kind byte.
        private static void SendAll(ZNetPeer peer, List<FrameWriter> frames)
        {
            foreach (FrameWriter frame in frames)
            {
                var pkg = new ZPackage();
                frame(new ZPackageWire(pkg));
                peer.m_rpc.Invoke(QuestRules.ServerToClient, pkg);
            }
        }

        private static void TellEveryone()
        {
            ZNet net = ZNet.instance;
            if (net == null) return;

            foreach (ZNetPeer peer in net.GetPeers())
            {
                try
                {
                    if (peer == null || !peer.IsReady() || peer.m_socket == null) continue;
                    KeyResult key = KeyOf(peer, out _);
                    if (key.Status == KeyStatus.Ready) SendAll(peer, new List<FrameWriter> { QuestChannelServer.StateFrame(Channel.State(_book, key.Key)) });
                }
                catch (Exception)
                {
                }
            }

            if (!net.IsDedicated()) HandleLocal(QuestRequest.Refresh, "", 0);
        }

        // A player left: what was held only while connected goes (IQuestBook.Forget). The engine keeps a hand-in token for its
        // grace window on its own record, so a "taken" that arrives after a reconnect still counts (EngineQuestBook K16).
        // ZNet.Disconnect(ZNetPeer) is where vanilla drops a peer (libs-Tools\Decompiled_1.0.32\assembly_valheim\ZNet.cs:1242).
        [HarmonyPatch(typeof(ZNet), nameof(ZNet.Disconnect), new[] { typeof(ZNetPeer) })]
        internal static class DisconnectPatch
        {
            [HarmonyPrefix]
            private static void Prefix(ZNet __instance, ZNetPeer peer)
            {
                try
                {
                    if (peer == null || __instance == null || !__instance.IsServer()) return;
                    if (!KeyOfPeer.TryGetValue(peer.m_uid, out string player)) return;
                    KeyOfPeer.Remove(peer.m_uid);
                    _book?.Forget(player);
                    Channel.Forget(player);
                    Treasure.TreasureServer.Forget(player);
                }
                catch (Exception ex)
                {
                    Plugin.Log?.LogWarning($"quests: could not forget a player who left (non-fatal). Reason: {ex.Message}");
                }
            }
        }


        // ---- the channel, on every connection -----------------------------------------------------------------------------------------

        // ZNet.OnNewConnection registers vanilla's own per-connection methods (ZNet.cs:850-858); the mod's two go in after it.
        // A server registers the method it listens on, a client the one it is answered on.
        [HarmonyPatch(typeof(ZNet), nameof(ZNet.OnNewConnection))]
        internal static class NewConnectionPatch
        {
            [HarmonyPostfix]
            private static void Postfix(ZNet __instance, ZNetPeer peer)
            {
                try
                {
                    if (peer == null || peer.m_rpc == null) return;
                    if (__instance.IsServer()) peer.m_rpc.Register<ZPackage>(QuestRules.ClientToServer, OnRequest);
                    else peer.m_rpc.Register<ZPackage>(QuestRules.ServerToClient, QuestSources.Server.OnMessage);
                    NoticeBoardNet.OnNewConnection(__instance, peer);   // the notice board's requests ride the same connection (NoticeBoardNet.cs)
                }
                catch (Exception ex)
                {
                    Plugin.Log?.LogError($"quests: could not open the quest channel on a new connection (non-fatal: that player gets no quests). Reason: {ex}");
                }
            }
        }
    }
}
