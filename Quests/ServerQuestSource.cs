using System;
using System.Collections.Generic;
using QuestMod.Quests.Server;
using UnityEngine;

namespace QuestMod.Quests
{
    // THE MOD'S OWN QUEST SOURCE: the client's end of the channel to the server (Server/QuestServer.cs).
    //
    // It holds a copy of the two documents the server last sent, and sends the player's requests. It decides nothing. In a
    // single-player or hosted world the "server" is this same program, and the request is handed over directly instead of
    // sent; the code that decides is the same either way.
    //
    // It asks, the server answers: a Hello when the player has arrived, then a Refresh every ten seconds while the server has
    // quests (a time limit counts down on the server, and nothing else would tell the client). A server without the mod never
    // answers; after six asks the client slows to one a minute and stays unavailable.
    //
    // THE HAND-IN AND THE REWARDS (protocol 2). The server may also send a TAKE REQUEST (take these items from your pack) and
    // numbered REWARDS (grants). This class passes them to the player's own pack through the contract in IQuestPack.cs and
    // answers: Taken (did it or could not, with the pack's reason) and Ack (the ids that were applied). The server decides
    // everything; the pack only does the work on this player's own inventory and says no when it cannot. A grant is
    // acknowledged only when the pack says it applied it, so an unacknowledged one comes again.
    internal sealed class ServerQuestSource : IQuestSource
    {
        private const float AskEvery = 5f;
        private const float AskEverySlow = 60f;
        private const float RefreshEvery = 10f;
        private const int FastAsks = 6;

        private readonly QuestChannelClient _channel = new QuestChannelClient();
        private readonly HashSet<string> _spoken = new HashSet<string>(StringComparer.Ordinal);
        private bool _answered, _available, _inWorld;
        private string _journal, _dialog;
        private float _nextAsk;
        private int _asks;

        public string Name => "the server";

        public bool Available => _inWorld && _answered && _available;

        public string Problem =>
            !_inWorld ? "not in a world"
            : !_answered ? (_asks == 0 ? "the server has not been asked yet" : "the server has not answered (it may not run this mod)")
            : !_available ? "the server has no quests to serve"
            : "";

        public bool Ready => Available && _journal != null;

        // The documents as the windows, the pinned panel and the API read them: the server's, with each collect objective counted from THIS
        // player's own pack (Quests/CollectCounts.cs). The server writes no count for those (the items are in the pack, which only this
        // client can read), so without this a collect step read 0/N whatever the player carried and the Complete button never opened. Display
        // and that button only: the count is never sent, and the hand-in is still the server's two-step take. Counted again when a new document
        // arrives and at most a quarter of a second after the last count, so a pickup moves the number within a moment.
        private readonly CountedDocument _countedJournal = new CountedDocument(), _countedDialog = new CountedDocument();
        private static readonly long CountEvery = System.Diagnostics.Stopwatch.Frequency / 4;

        public string JournalJson() => Available ? Counted(_countedJournal, _journal) : null;

        // The server's own journal, exactly as it arrived (no count from the pack in it). The marks' refinement (Client/MarkRefine.cs) compares it with JournalJson() to see which
        // quests the count lowered from ready.
        internal string RawJournalJson() => Available ? _journal : null;
        public string DialogJson() => Available ? Counted(_countedDialog, _dialog) : null;

        private static string Counted(CountedDocument cache, string raw)
        {
            IQuestPack pack = QuestPacks.Current;
            if (raw == null || pack == null || pack is NoPack) return raw;   // no pack of ours (a dedicated server): the server's words stand
            return cache.Get(raw, pack.Count, System.Diagnostics.Stopwatch.GetTimestamp(), CountEvery);
        }

        public bool OpenDialog(string giverId) => Available && Send(QuestRequest.OpenDialog, giverId, 0);
        public bool CloseDialog() => Available && Send(QuestRequest.CloseDialog, "", 0);
        public bool Accept(string questId) => Ask(QuestRequest.Accept, questId, 0);
        public bool Decline(string questId) => Ask(QuestRequest.Decline, questId, 0);
        public bool Abandon(string questId) => Ask(QuestRequest.Abandon, questId, 0);
        public bool TurnIn(string questId, int rewardChoice) => Ask(QuestRequest.TurnIn, questId, rewardChoice);
        public bool Track(string questId, bool on) => Ask(QuestRequest.Track, questId, on ? 1 : 0);

        // The test book's own request (the console command quest_test advance). The server refuses it unless its test book is on.
        public bool TestAdvance() => Available && Send(QuestRequest.TestAdvance, "", 0);

        // A creature this client owns has died (the death hook, Server/KillGame.cs). Sent as one frame; the server checks it against its own
        // copy of the creature and decides who is credited. True when SENT. Not used by the host's own game: it IS the server and reports to it.
        internal bool ReportKill(QuestMod.Quests.Engine.KillReport report)
        {
            try
            {
                return Available && report != null && SendFrame(w => QuestFrames.WriteKill(w, report));
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"quests: a kill report could not be sent (non-fatal). Reason: {ex.Message}");
                return false;
            }
        }

        // A treasure map's request (milestone 5: read a map, a blow of the pick, use a chest). A pointer the server checks; sent as one frame, or handed over in memory
        // when this program is the server. True when SENT.
        internal bool SendTreasure(Treasure.TreasureRequest request)
        {
            try
            {
                return Available && request != null && SendFrame(w => Treasure.TreasureFrames.WriteRequest(w, request));
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"quests: a treasure request could not be sent (non-fatal). Reason: {ex.Message}");
                return false;
            }
        }

        // The mod's own windows are the only quest windows this source has: there is nothing to take from anybody.
        public bool Acquire() => Available;
        public void Release()
        {
        }
        public string HeldBy => null;

        public bool SourceJournalKeyPressed() => false;
        public string SourceJournalKeyText() => null;

        public event Action Changed;
        public event Action<string> DialogChanged;
#pragma warning disable CS0067   // the server has no journal key of its own: the interface's event is never raised by this source
        public event Action JournalRequested;
#pragma warning restore CS0067

        public void Tick()
        {
            if (ZNet.instance == null || Player.m_localPlayer == null)
            {
                if (ZNet.instance == null && _inWorld) Reset();
                return;
            }

            _inWorld = true;
            float now = Time.unscaledTime;
            if (now < _nextAsk) return;

            if (!_answered)
            {
                _asks++;
                _nextAsk = now + (_asks <= FastAsks ? AskEvery : AskEverySlow);
                Send(QuestRequest.Hello, "", 0);
            }
            else
            {
                _nextAsk = now + RefreshEvery;
                if (_available) Send(QuestRequest.Refresh, "", 0);
            }
        }

        public void Reset()
        {
            bool hadDialog = _dialog != null;
            _answered = false;
            _available = false;
            _inWorld = false;
            _journal = null;
            _dialog = null;
            _nextAsk = 0f;
            _asks = 0;
            _channel.Reset();
            _spoken.Clear();
            QuestMod.Quests.Client.GiverClient.Clear();
            if (hadDialog) Raise(() => DialogChanged?.Invoke(null));
        }

        public string Describe()
        {
            if (!Available) return "not serving: " + Problem;
            return $"serving, journal {(_journal != null ? _journal.Length + " characters" : "not arrived")}, dialog {(_dialog != null ? "open" : "closed")}";
        }

        // ---- sending ---------------------------------------------------------------------------------------------------------------

        private bool Ask(QuestRequest kind, string questId, int arg)
        {
            return Available && !string.IsNullOrEmpty(questId) && questId.Length <= QuestRules.MaxIdLength && Send(kind, questId, arg);
        }

        private bool Send(QuestRequest kind, string id, int arg)
        {
            try
            {
                ZNet net = ZNet.instance;
                if (net == null) return false;

                if (net.IsServer())
                {
                    QuestServer.HandleLocal(kind, id ?? "", arg);
                    return true;
                }

                return SendFrame(w => QuestFrames.WriteRequest(w, kind, id, arg));
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"quests: a quest request could not be sent (non-fatal). Reason: {ex.Message}");
                return false;
            }
        }

        // One frame to the server: over the connection, or, for the host's own player, in memory to the same code.
        private bool SendFrame(FrameWriter frame)
        {
            ZNet net = ZNet.instance;
            if (net == null) return false;

            var pkg = new ZPackage();
            frame(new ZPackageWire(pkg));

            if (net.IsServer())
            {
                pkg.SetPos(0);
                QuestServer.HandleLocalFrame(pkg);
                return true;
            }

            ZNetPeer server = net.GetServerPeer();
            if (server == null || server.m_rpc == null || !server.IsReady()) return false;
            server.m_rpc.Invoke(QuestRules.ClientToServer, pkg);
            return true;
        }

        // ---- receiving ---------------------------------------------------------------------------------------------------------------

        // Registered on the connection to the server (QuestServer.NewConnectionPatch). Whatever arrives is the server's word.
        public void OnMessage(ZRpc rpc, ZPackage pkg)
        {
            try
            {
                if (pkg == null) return;
                ClientResult result = _channel.Handle(QuestPacks.Current, new ZPackageWire(pkg));
                switch (result.Status)
                {
                    case ServerFrameStatus.State:
                        OnState(result.Available, result.Journal, result.Dialog);
                        break;

                    case ServerFrameStatus.Marks:
                        QuestMod.Quests.Client.GiverClient.Apply(result.Marks);   // the server's table of what each giver has for this player; the API raises MarksChanged from Update
                        break;

                    case ServerFrameStatus.Take:
                    case ServerFrameStatus.Grants:
                        foreach (string said in result.Said) Tell(said);
                        foreach (FrameWriter reply in result.Replies) SendFrame(reply);
                        if (result.Why.Length > 0) Plugin.Log?.LogWarning($"quests: the pack failed on what the server sent (non-fatal). Reason: {result.Why}");
                        if (result.NotApplied > 0 && _spoken.Add("grants")) Plugin.Log?.LogInfo($"quests: {result.NotApplied} reward(s) could not be applied yet; the server will send them again (logged once).");
                        break;

                    case ServerFrameStatus.Treasure:
                        Treasure.TreasureClient.OnNote(result.Treasure);   // what the server shows: a pin, a line of text, a map used up
                        break;

                    case ServerFrameStatus.WrongProtocol:
                        if (_spoken.Add("protocol")) Plugin.Log?.LogWarning($"quests: the server's quest frame speaks protocol {result.FoundProtocol}, this client speaks {QuestRules.Protocol}; it was dropped (logged once).");
                        break;

                    default:
                        Plugin.Log?.LogWarning($"quests: the server's quest message could not be read (non-fatal, the last state stands). Reason: {result.Why}");
                        break;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"quests: the server's quest answer could not be read (non-fatal, the last one stands). Reason: {ex.Message}");
            }
        }

        // The pack's own words (a refusal's reason is display text in the player's language), at the top left like the game's own messages.
        private static void Tell(string text)
        {
            try
            {
                Player me = Player.m_localPlayer;
                if (me != null && !string.IsNullOrEmpty(text)) me.Message(MessageHud.MessageType.TopLeft, QText.L(text));   // the pack's text passes through unchanged; only its NoPack token (qst_pack_none) is a key
            }
            catch (Exception)
            {
            }
        }

        // The server's answer: whether it has quests, and the two documents ("" is none).
        internal void OnState(bool available, string journal, string dialog)
        {
            bool hadDialog = _dialog != null;
            bool wasAvailable = _available;

            _inWorld = true;
            _answered = true;
            _available = available;
            _journal = available && !string.IsNullOrEmpty(journal) ? journal : null;
            _dialog = available && !string.IsNullOrEmpty(dialog) ? dialog : null;

            if (available && !wasAvailable) Plugin.Log?.LogInfo("quests: the server has quests; the quest windows are on.");
            if (!available && wasAvailable) Plugin.Log?.LogInfo("quests: the server has no quests any more.");

            Raise(() => Changed?.Invoke());
            if (hadDialog != (_dialog != null)) Raise(() => DialogChanged?.Invoke(_dialog != null ? "open" : null));
        }

        private static void Raise(Action raise)
        {
            try
            {
                raise();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"quests: a handler of the server's quest answer failed (non-fatal). Reason: {ex.Message}");
            }
        }
    }
}
