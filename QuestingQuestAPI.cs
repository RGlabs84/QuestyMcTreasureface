using System;
using QuestMod.Configuration;
using QuestMod.Quests;
using QuestMod.Quests.Server;
using QuestMod.UI;
using UnityEngine;

namespace QuestMod
{
    /// <summary>
    /// THE ONE DOOR BETWEEN THE QUEST MOD AND EVERY OTHER MOD (the owner, 2026-12-13: "API replaces the hooks"). Other mods call
    /// this class; the quest mod looks for no other mod and calls none. The contract, the rules a caller may rely on and who
    /// depends on whom: docs/QUESTINGQUEST-API.md. The exact member list of a built DLL: docs/QUESTINGQUEST-API.contract.txt,
    /// which the rig checks on every run.
    ///
    /// Found by reflection through the plugin id "wubarrk.questymctreasureface", then the type "QuestMod.QuestingQuestAPI";
    /// never compiled against. Primitive types, strings, UnityEngine.Vector2 and System delegates only. Check ApiVersion == 1
    /// before any call, and ask Has("word") for what this build can do. Nothing in version 1 is ever removed or changed in
    /// meaning; additions keep the version.
    ///
    /// Everything is on Unity's main thread. No member throws into a caller: each answers false, null, zero or nothing when
    /// there is no world, no quests, or the caller is early. A listener's or a delegate's exception is caught here.
    ///
    /// WHAT THIS BUILD DOES: the client half ("journal", "pinned") and, since milestone 4, the givers ("givers", "marks"), the quests other mods
    /// bring ("quests", "outside-tasks") and the areas that map quest sets ("areas"). For each member, where it runs and who decides is written beside it: the SERVER decides everything that changes a
    /// quest or a place, a client member only asks the server over the quest channel or reads what the server last sent, and nothing a caller says about a
    /// player's place, a quest or an amount is taken from a packet.
    /// </summary>
    public static class QuestingQuestAPI
    {
        public const int ApiVersion = 1;

        public const int MarkNone = 0, MarkOffer = 1, MarkReady = 2, MarkInProgress = 3;

        private const float ClaimSilenceSeconds = 2f;
        private const int ClaimSilenceFrames = 10;

        private static string _pinnedOwner;
        private static float _pinnedAskedAt;
        private static int _pinnedAskedFrame;
        private static string _stamp = "";
        private static string _dialogNpc;
        private static int _marksRevision;
        private static bool _raising;

        /// <summary>What this build can do: "journal", "pinned", "givers", "marks", "quests", "outside-tasks", "areas". False for a word it does not know.</summary>
        public static bool Has(string feature)
        {
            return feature == "journal" || feature == "pinned" || feature == "givers" || feature == "marks" || feature == "quests" || feature == "outside-tasks" || feature == "areas";
        }

        // ---- reading, on a client -----------------------------------------------------------------------------------------------------

        /// <summary>This character's journal has arrived from the server.</summary>
        public static bool Ready => Guard(() => QuestWindows.JournalReadyForApi);

        /// <summary>The journal document (version 1), or null.</summary>
        public static string GetJournalJson() => Guard(() => QuestWindows.JournalTextForApi);

        /// <summary>The open giver's dialog document, or null.</summary>
        public static string GetDialogJson() => Guard(() => QuestWindows.DialogTextForApi);

        /// <summary>The journal, the pins, the marks, JournalAvailable or the words changed (a language change included). Raised
        /// from this mod's Update, at most once a frame, never inside a GUI pass.</summary>
        public static event Action Changed;

        /// <summary>A giver's id when a dialog opens or updates; null when it closes.</summary>
        public static event Action<string> DialogChanged;

        // ---- the journal window, on a client --------------------------------------------------------------------------------------------

        /// <summary>There are quests in this world and the journal can open.</summary>
        public static bool JournalAvailable => Guard(() => QuestWindows.JournalReadyForApi);

        public static bool JournalOpen => Guard(() => QuestWindows.JournalOpenForApi);

        /// <summary>The journal key's own toggle. False when it cannot open (no quests, the mod switched off, no world).</summary>
        public static bool ToggleJournal()
        {
            return Guard(() => QuestWindows.JournalReadyForApi && QuestWindows.ToggleJournalFromOutside());
        }

        /// <summary>"Journal", in the player's language.</summary>
        public static string JournalLabel => Guard(() => QText.L("qst_title_journal")) ?? "Journal";

        public static string JournalTip => Guard(() => QText.L("qst_ui_journal_tip")) ?? "";

        // ---- the pinned quests, drawn inside another mod's HUD widget -------------------------------------------------------------------

        /// <summary>The caller hosts the pinned quests: this mod's own readout stands down. True to the first owner and to the
        /// same owner again; FALSE to any other owner while the claim stands. A claim never outlives a world.</summary>
        public static bool ClaimPinned(string owner)
        {
            if (string.IsNullOrEmpty(owner) || owner.Length > 64 || Plugin.Headless) return false;
            if (ZNet.instance == null) return false;
            DropSilentClaim();
            if (_pinnedOwner != null && _pinnedOwner != owner) return false;
            if (_pinnedOwner == null) Plugin.Log?.LogInfo($"QuestingQuestAPI: the pinned quests are now drawn by {owner}.");
            _pinnedOwner = owner;
            _pinnedAskedAt = Time.unscaledTime;
            _pinnedAskedFrame = Time.frameCount;
            return true;
        }

        public static void ReleasePinned(string owner)
        {
            if (_pinnedOwner == null || _pinnedOwner != owner) return;
            _pinnedOwner = null;
            Plugin.Log?.LogInfo($"QuestingQuestAPI: {owner} gave the pinned quests back.");
        }

        /// <summary>Who holds the claim, or null.</summary>
        public static string PinnedOwner
        {
            get
            {
                DropSilentClaim();
                return _pinnedOwner;
            }
        }

        /// <summary>The widget's name for a layout editor, in the player's language.</summary>
        public static string PinnedLabel => Guard(() => QText.L("qst_hud_preview_title")) ?? "Pinned quests";

        /// <summary>The pinned quests' size in pixels at this scale; zero when there is nothing to draw (a stand-in size when
        /// preview is true, in a world). Call it inside OnGUI, in any event pass: it is worked out once a frame and kept.</summary>
        public static Vector2 MeasurePinned(float scale, bool preview)
        {
            try
            {
                if (_pinnedOwner != null) { _pinnedAskedAt = Time.unscaledTime; _pinnedAskedFrame = Time.frameCount; }
                if (Plugin.Headless || ZNet.instance == null || !QuestWindows.Active) return Vector2.zero;
                return QuestTrackerReadout.Measure(scale, preview);
            }
            catch (Exception ex)
            {
                Fault("MeasurePinned", ex);
                return Vector2.zero;
            }
        }

        /// <summary>Draws the pinned quests with their top-left at (x, y). Only draws: no window, no control, no event used;
        /// GUI.color is left as it was found. The host owns the mouse.</summary>
        public static void DrawPinned(float x, float y, float width, float height, float scale, bool preview)
        {
            try
            {
                if (Plugin.Headless || ZNet.instance == null || !QuestWindows.Active) return;
                QuestTrackerReadout.Paint(x, y, width, height, scale, preview, false);
            }
            catch (Exception ex)
            {
                Fault("DrawPinned", ex);
            }
        }

        // ---- quest givers that another mod owns --------------------------------------------------------------------------------------------

        /// <summary>RUNS ON THE SERVER (a registration may be made at any time, even before a world exists, and lasts for the process; on a client process it is kept
        /// and never read). THE SERVER DECIDES: nothing in a packet registers a person, and what a registered person may give is the quest rules' own. Who can give
        /// quests and where each stands. peopleJson answers a JSON array of { "id", "role", "town", "name", "x", "y", "z" } (the POST; unknown fields are
        /// ignored); it is asked when quests load and after GiversChanged, never per reach check. positionOf answers a live position for an id as { x, y, z }, or
        /// null; the server believes it only within 50 m of the post. Both are called on the main thread only. A person's set (the town the quests' `Job@set`
        /// names) comes from the admin's quest-sets.json or from areas registered with RegisterAreas; a quest set neither maps is offered by every person of the job it names, wherever they
        /// stand. False for no owner name or no peopleJson.</summary>
        public static bool RegisterGivers(string owner, Func<string> peopleJson, Func<string, float[]> positionOf)
        {
            try
            {
                return GiverHub.Instance.Givers.Register(owner, peopleJson, positionOf);
            }
            catch (Exception ex)
            {
                Fault("RegisterGivers", ex);
                return false;
            }
        }

        /// <summary>RUNS ON THE SERVER ONLY; THE SERVER DECIDES. Registers circles on the ground that belong to quest sets, the same thing as an `area` entry of the admin's quest-sets.json:
        /// a quest set that no quest-sets.json entry and no registered area maps is offered by every giver whose job a quest names, wherever they stand; a mapped set is offered only by
        /// the givers inside its towns and areas. areasJson is { "format": 1, "areas": [ { "set": "slug", "name": "display name", "x": 0.0, "z": 0.0, "radius": 0.0 } ] } (x and z are world
        /// metres, the radius above 0; unknown fields are ignored). A second call from the same owner (its name is trimmed, at most 64 characters) REPLACES everything that owner registered
        /// before, and an empty list ("[]" or { "format": 1, "areas": [] }) CLEARS it. Where quest-sets.json maps the same set, the FILE's entries win and the registered circles of that
        /// set are left out. True when the document was read and is now the owner's whole list; false, and nothing changed, on a client (or a game with no world yet that is not a dedicated
        /// server), for no owner, and for a document with any mistake in it (not JSON, a set name with an @ sign, a radius of nothing: the owner's old areas stand and the reason is logged).
        /// The admin's `quest_sets` lists the registered areas with their owner.</summary>
        public static bool RegisterAreas(string owner, string areasJson)
        {
            try
            {
                return GiverHub.Instance.Areas.Register(owner, areasJson, GiverGame.IsServerProcess());
            }
            catch (Exception ex)
            {
                Fault("RegisterAreas", ex);
                return false;
            }
        }

        /// <summary>SERVER. True when this owner had registered.</summary>
        public static bool UnregisterGivers(string owner)
        {
            try
            {
                return GiverHub.Instance.Givers.Unregister(owner);
            }
            catch (Exception ex)
            {
                Fault("UnregisterGivers", ex);
                return false;
            }
        }

        /// <summary>SERVER. "My people changed": the server asks peopleJson again (on its next look, within a second).</summary>
        public static void GiversChanged(string owner)
        {
            try
            {
                GiverHub.Instance.Givers.Changed(owner);
            }
            catch (Exception ex)
            {
                Fault("GiversChanged", ex);
            }
        }

        /// <summary>RUNS ON A CLIENT; THE SERVER DECIDES. The local player used a giver. True when this giver has something for THIS player (by the table the server last
        /// sent) and a request to open its dialog was sent over the quest channel; false, and nothing sent, otherwise. The server then checks the reach and what the
        /// giver may show, and the dialog arrives as the server's answer.</summary>
        public static bool Talk(string giverId)
        {
            try
            {
                if (Plugin.Headless) return false;
                return QuestMod.Quests.Client.GiverClient.Talk(giverId, QuestWindows.Active && QuestSources.Server.Available, QuestSources.Server.OpenDialog);
            }
            catch (Exception ex)
            {
                Fault("Talk", ex);
                return false;
            }
        }

        /// <summary>RUNS ON A CLIENT, from the table the server sent; allocates nothing and never throws. Says what this client's copy of the server's word says.</summary>
        public static bool HasWork(string giverId)
        {
            try
            {
                return !Plugin.Headless && QuestMod.Quests.Client.GiverClient.HasWork(giverId);
            }
            catch (Exception)
            {
                return false;
            }
        }

        // The four words, in the player's language, kept until the language changes: a lookup is cheap, a translation of a token is not worth doing per frame.
        private static string _wordsFor;
        private static readonly string[] Hover = new string[5];
        private static readonly string[] Verbs = new string[5];

        private static void EnsureWords()
        {
            string lang = QText.Language;
            if (ReferenceEquals(_wordsFor, lang) || _wordsFor == lang) return;
            _wordsFor = lang;
            Hover[GiverKind.Offer] = QText.L("qst_giver_hover_offer");
            Hover[GiverKind.Ready] = QText.L("qst_giver_hover_ready");
            Hover[GiverKind.Progress] = QText.L("qst_giver_hover_progress");
            Hover[GiverKind.Talk] = QText.L("qst_giver_hover_talk");
            Verbs[GiverKind.Offer] = QText.L("qst_giver_verb_quests");
            Verbs[GiverKind.Ready] = QText.L("qst_giver_verb_handin");
            Verbs[GiverKind.Progress] = Verbs[GiverKind.Offer];
            Verbs[GiverKind.Talk] = Verbs[GiverKind.Offer];
        }

        /// <summary>RUNS ON A CLIENT, from the server's table. The line under a giver's name, in the player's language, or null when the giver has nothing for this player.</summary>
        public static string HoverLine(string giverId)
        {
            try
            {
                if (Plugin.Headless) return null;
                byte kind = QuestMod.Quests.Client.GiverClient.KindOf(giverId);
                if (!GiverKind.HasWork(kind)) return null;
                EnsureWords();
                return Hover[kind];
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>RUNS ON A CLIENT, from the server's table. The word after the use key ("Quests", "Hand in"), or null when the giver has nothing for this player (the caller
        /// then keeps its own word).</summary>
        public static string UseVerb(string giverId)
        {
            try
            {
                if (Plugin.Headless) return null;
                byte kind = QuestMod.Quests.Client.GiverClient.KindOf(giverId);
                if (!GiverKind.HasWork(kind)) return null;
                EnsureWords();
                return Verbs[kind];
            }
            catch (Exception)
            {
                return null;
            }
        }

        // ---- marks on givers, for whoever draws them ------------------------------------------------------------------------------------------

        /// <summary>RUNS ON A CLIENT, from the server's table: what the local player's mark on this giver is. A table lookup that never throws (a ready mark also reads the cached, counted journal).
        /// Ready over an offer over in progress (the server chose); a person a quest of the player's sends them to speak with shows as ready. The one change the client makes: a ready mark is shown as
        /// in progress while the counted journal proves no quest can truly be handed in (a collect step short in the pack); it reads ready again as the pack fills.</summary>
        public static int MarkFor(string giverId)
        {
            try
            {
                return Plugin.Headless ? MarkNone : QuestMod.Quests.Client.GiverClient.MarkOf(giverId);
            }
            catch (Exception)
            {
                return MarkNone;
            }
        }

        /// <summary>RUNS ON A CLIENT. The marks the server sent changed. Raised from this mod's Update, at most once a frame, never inside a GUI pass.</summary>
        public static event Action MarksChanged;

        // ---- what happened, on the server -------------------------------------------------------------------------------------------------------

        /// <summary>RUNS ON THE SERVER, from its update, after the server made and recorded the decision (never before). A connected player's peer id (the server's own
        /// ZNetPeer.m_uid) and the quest's id.</summary>
        public static event Action<long, string> QuestAccepted;
        public static event Action<long, string> QuestCompleted;
        public static event Action<long, string> QuestAbandoned;

        // ---- quests another mod supplies --------------------------------------------------------------------------------------------------------

        /// <summary>RUNS ON THE SERVER; THE SERVER DECIDES. questsJson answers one quest document in this mod's quest-file format; it goes through the same reader, validator and caps
        /// as a file, plus the rules for a quest another mod brings (its ids start with idPrefix; it pays coins only, within the admin's ceiling; its actions are messages
        /// and notices; it may hold an "outside" objective). A quest with a mistake is switched off and the reason is logged with the owner's name. False for no owner, a
        /// prefix that is not 3 to 32 characters of lower case letters, digits, underscore, dot and minus, no source, or a prefix another owner holds.</summary>
        public static bool RegisterQuests(string owner, string idPrefix, Func<string> questsJson)
        {
            try
            {
                return GiverHub.Instance.Outside.Register(owner, idPrefix, questsJson);
            }
            catch (Exception ex)
            {
                Fault("RegisterQuests", ex);
                return false;
            }
        }

        public static bool UnregisterQuests(string owner)
        {
            try
            {
                return GiverHub.Instance.Outside.Unregister(owner);
            }
            catch (Exception ex)
            {
                Fault("UnregisterQuests", ex);
                return false;
            }
        }

        /// <summary>SERVER. "My quests changed": the server reads questsJson again (within a few seconds).</summary>
        public static void QuestsChanged(string owner)
        {
            try
            {
                GiverHub.Instance.Outside.Changed(owner);
            }
            catch (Exception ex)
            {
                Fault("QuestsChanged", ex);
            }
        }

        /// <summary>RUNS ON THE SERVER; THE SERVER DECIDES. Moves a task of kind "outside" in a quest that the same owner registered, for a connected player (the server's own
        /// peer id) who has that quest active, never past what the task asks. True only when the count moved; false, and nothing changed, for anything else (no such
        /// quest, task or player, not this owner's quest, not an outside task, already done, an amount of nothing). On a client it is false: a client can never report.</summary>
        public static bool ReportProgress(string owner, long peerUid, string questId, string taskId, int amount)
        {
            try
            {
                return GiverGame.Report(owner, peerUid, questId, taskId, amount);
            }
            catch (Exception ex)
            {
                Fault("ReportProgress", ex);
                return false;
            }
        }

        // ---- this mod's own side ---------------------------------------------------------------------------------------------------------

        /// <summary>A host holds the pinned quests and is still asking for them: this mod's own readout stands down.</summary>
        internal static bool PinnedHeldByAHost
        {
            get
            {
                DropSilentClaim();
                return _pinnedOwner != null;
            }
        }

        // The safety net for a host that died or was switched off without letting go: two seconds AND at least ten frames without
        // MeasurePinned while the HUD is shown, and the claim is gone, so the player is never left without pinned quests. Frames
        // as well as time (the VikingOS worker's point, 2026-12-13): one frame longer than two seconds, a save or a zone load,
        // must not drop a living host's claim and double the readout for a frame.
        private static void DropSilentClaim()
        {
            if (_pinnedOwner == null) return;
            try
            {
                if (Hud.IsUserHidden()) { _pinnedAskedAt = Time.unscaledTime; _pinnedAskedFrame = Time.frameCount; return; }
                if (Time.unscaledTime - _pinnedAskedAt <= ClaimSilenceSeconds || Time.frameCount - _pinnedAskedFrame < ClaimSilenceFrames) return;
            }
            catch (Exception)
            {
                return;
            }
            Plugin.Log?.LogInfo($"QuestingQuestAPI: {_pinnedOwner} stopped asking for the pinned quests, so this mod draws them again.");
            _pinnedOwner = null;
        }

        /// <summary>From Plugin.Update on a client, every frame: raises Changed and DialogChanged when what a caller can read has changed.</summary>
        internal static void Tick()
        {
            if (_raising) return;
            string stamp, npc;
            try
            {
                string journal = QuestWindows.JournalTextForApi;
                stamp = (QuestWindows.JournalReadyForApi ? "1" : "0") + "|" + (journal != null ? journal.GetHashCode() : 0) + "|" + QuestWindows.PinsRevision
                        + "|" + QText.Language + "|" + (_pinnedOwner ?? "") + "|" + QuestMod.Quests.Client.GiverClient.Revision;
                npc = QuestWindows.DialogNpcForApi;
            }
            catch (Exception)
            {
                return;
            }

            if (stamp != _stamp)
            {
                _stamp = stamp;
                Raise(Changed, "Changed");
            }

            int marks = QuestMod.Quests.Client.GiverClient.RefinedRevision;   // the server's table, and whether the pack now lowers a ready mark (the hides picked up)
            if (marks != _marksRevision)
            {
                _marksRevision = marks;
                Raise(MarksChanged, "MarksChanged");
            }

            string dialogText = npc != null ? QuestWindows.DialogTextForApi : null;
            string dialogStamp = npc == null ? null : npc + "|" + (dialogText != null ? dialogText.GetHashCode() : 0);
            if (dialogStamp != _dialogNpc)
            {
                _dialogNpc = dialogStamp;
                RaiseDialog(npc);
            }
        }

        // Each subscriber of a server event is called in its own try/catch; one that throws is logged once with its assembly's name and, after five throws,
        // taken off the event for the session (the other subscribers and the quest engine carry on). Called by GiverGame.Tick, from the server's update.
        private static readonly System.Collections.Generic.Dictionary<Delegate, int> Throws = new System.Collections.Generic.Dictionary<Delegate, int>();

        internal static void RaiseQuestEvent(string kind, long peerUid, string questId)
        {
            Action<long, string> handlers = kind == QuestEvent.Accepted ? QuestAccepted : kind == QuestEvent.Completed ? QuestCompleted : kind == QuestEvent.Abandoned ? QuestAbandoned : null;
            if (handlers == null) return;
            foreach (Delegate d in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<long, string>)d)(peerUid, questId);
                }
                catch (Exception ex)
                {
                    Throws.TryGetValue(d, out int n);
                    Throws[d] = ++n;
                    string who = d.Method.DeclaringType?.Assembly.GetName().Name ?? "a subscriber";
                    if (Faulted.Add("event:" + kind + ":" + who)) Plugin.Log?.LogWarning($"QuestingQuestAPI: a subscriber from {who} threw on quest {kind} (non-fatal, logged once). Reason: {ex.Message}");
                    if (n >= 5)
                    {
                        if (kind == QuestEvent.Accepted) QuestAccepted -= (Action<long, string>)d;
                        else if (kind == QuestEvent.Completed) QuestCompleted -= (Action<long, string>)d;
                        else QuestAbandoned -= (Action<long, string>)d;
                        Plugin.Log?.LogWarning($"QuestingQuestAPI: the subscriber from {who} threw 5 times and is left out for the session.");
                    }
                }
            }
        }

        /// <summary>The world ended: a claim never outlives a world.</summary>
        internal static void WorldEnded()
        {
            if (_pinnedOwner != null) Plugin.Log?.LogInfo($"QuestingQuestAPI: the world ended; {_pinnedOwner}'s claim on the pinned quests is dropped.");
            _pinnedOwner = null;
        }

        private static void Raise(Action handlers, string name)
        {
            if (handlers == null) return;
            _raising = true;
            try
            {
                foreach (Delegate d in handlers.GetInvocationList())
                {
                    try
                    {
                        ((Action)d)();
                    }
                    catch (Exception ex)
                    {
                        Fault(name + " listener", ex);
                    }
                }
            }
            finally
            {
                _raising = false;
            }
        }

        private static void RaiseDialog(string npc)
        {
            Action<string> handlers = DialogChanged;
            if (handlers == null) return;
            _raising = true;
            try
            {
                foreach (Delegate d in handlers.GetInvocationList())
                {
                    try
                    {
                        ((Action<string>)d)(npc);
                    }
                    catch (Exception ex)
                    {
                        Fault("DialogChanged listener", ex);
                    }
                }
            }
            finally
            {
                _raising = false;
            }
        }

        private static readonly System.Collections.Generic.HashSet<string> Faulted = new System.Collections.Generic.HashSet<string>();

        private static void Fault(string where, Exception ex)
        {
            if (Faulted.Add(where)) Plugin.Log?.LogWarning($"QuestingQuestAPI: {where} failed (non-fatal, logged once). Reason: {ex.Message}");
        }

        private static T Guard<T>(Func<T> read)
        {
            try
            {
                return Plugin.Headless ? default : read();
            }
            catch (Exception)
            {
                return default;
            }
        }
    }
}
