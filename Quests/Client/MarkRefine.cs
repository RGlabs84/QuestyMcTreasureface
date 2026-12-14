using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace QuestMod.Quests.Client
{
    // THE ONE REFINEMENT THE CLIENT MAKES TO THE SERVER'S MARKS (2026-12-14): a "ready" mark that the player's own pack proves is not ready yet is shown as "in progress".
    //
    // THE FLAW. The server settles a collect step at the hand-in (it cannot see the pack), so it calls a collect-only quest ready the moment it is taken and marks the hand-in
    // person "ready" while the player holds 2 of 5 hides. CollectCounts already lowers such a quest to "active" in the documents the client reads; the marks were left alone
    // because the journal does not say which person a quest is handed in to (turnIn.npc is always null), so a ready mark could not be tied to a quest.
    //
    // WHY IT CAN BE DONE SOUNDLY ANYWAY. GiverMarks.Compute (Server/GiverMarks.cs) has exactly two rules that yield a ready mark, and both read the player's own record of active quests:
    //   1. GiverKind.Ready: a quest of the player's the server calls ready (ActiveQuest.Ready) that is handed in at this person (the journal's state "ready");
    //   2. GiverKind.Talk (shown as mark 2): an active quest has a talk step not yet done whose target is this person (the journal's objective kind "talk", done false).
    // Nothing else makes a mark 2: outside quests and outside tasks are ordinary entries of that same record (their state and their steps are in the journal like any quest's), and a
    // quest the catalog no longer has is skipped by the server (the journal's state "retired"). So when every quest the server called ready was lowered by the count (a counted
    // collect step is short), and no active quest holds an undone talk step, no person can truly have something to hand in, and a ready mark can only be the collect-only quest's.
    //
    // THE RULE (all must hold, or the server's mark stands). Never raised, never invented, nothing sent: the server decides at the hand-in.
    //   a. both documents exist and parse (the server's own journal and the counted copy of it);
    //   b. at least one quest the server called ready is "active" in the counted copy (the count lowered it), and that quest has a counted collect step that is short;
    //   c. no quest is "ready" in the counted copy (a truly ready quest keeps the mark), and every quest the server called ready is one the count lowered;
    //   d. no live quest has an undone step of kind "talk", and no live quest has a step whose kind is not written (a journal without its catalog's labels: we cannot tell);
    //   e. the two documents hold the same quests (a copy that does not match its source is not trusted).
    //
    // The offer, none and in-progress marks are never touched. A giver that would show "offer" were its quest not ready shows "in progress" until the pack fills: the journal does not
    // say what else that person offers, and in progress is never a raise.
    //
    // Pure and game-free like GiverClient: the two documents are handed in by the game (Plugin wires the sources), and the verdict is kept until either document changes, so a mark
    // lookup per giver per poll costs two reference compares.
    internal static class MarkRefine
    {
        /// <summary>The server's own journal document (before the pack was counted into it), or null. Wired by Plugin on a client; null offline unless a test sets it.</summary>
        internal static Func<string> RawJournal;

        /// <summary>The same document after CollectCounts (what ServerQuestSource.JournalJson answers), or null.</summary>
        internal static Func<string> CountedJournal;

        private static string _raw, _counted;
        private static bool _verdict;

        /// <summary>Whether the pack proves that a ready mark is not ready. Cached until a document changes (the counted copy is recounted a few times a second at most).</summary>
        internal static bool LowersReady()
        {
            try
            {
                Func<string> rawSource = RawJournal, countedSource = CountedJournal;
                if (rawSource == null || countedSource == null) return false;
                string raw = rawSource(), counted = countedSource();
                if (string.IsNullOrEmpty(raw) || string.IsNullOrEmpty(counted)) return _verdict = false;

                if (!Same(raw, _raw) || !Same(counted, _counted))
                {
                    _verdict = Judge(raw, counted);
                }
                _raw = raw;
                _counted = counted;
                return _verdict;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Forgets what was judged (a world ended).</summary>
        internal static void Clear()
        {
            _raw = _counted = null;
            _verdict = false;
        }

        private static bool Same(string a, string b) => ReferenceEquals(a, b) || (a != null && b != null && a.Length == b.Length && string.Equals(a, b, StringComparison.Ordinal));

        /// <summary>The rule above, over the two documents. Pure: the same two strings always give the same answer.</summary>
        internal static bool Judge(string rawJson, string countedJson)
        {
            try
            {
                if (string.IsNullOrEmpty(rawJson) || string.IsNullOrEmpty(countedJson)) return false;
                if (!(JToken.Parse(rawJson) is JObject raw) || !(JToken.Parse(countedJson) is JObject counted)) return false;
                if (!(raw["active"] is JArray rawQuests) || !(counted["active"] is JArray countedQuests)) return false;
                if (rawQuests.Count != countedQuests.Count) return false;                                        // e

                var serverReady = new HashSet<string>(StringComparer.Ordinal);
                var rawIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (JToken t in rawQuests)
                {
                    if (!(t is JObject q)) return false;
                    string id = Str(q, "id");
                    if (id.Length == 0 || !rawIds.Add(id)) return false;
                    if (Str(q, "state") == "ready") serverReady.Add(id);
                }
                if (serverReady.Count == 0) return false;                                                         // b: nothing explains a ready mark

                int lowered = 0;
                foreach (JToken t in countedQuests)
                {
                    if (!(t is JObject q)) return false;
                    string id = Str(q, "id"), state = Str(q, "state");
                    if (!rawIds.Contains(id)) return false;                                                       // e
                    if (state == "retired") continue;                                                             // the server skips a quest it no longer has
                    if (state == "ready") return false;                                                           // c: truly ready after counting
                    if (!(q["objectives"] is JArray objectives)) return false;

                    bool shortCollect = false;
                    foreach (JToken ot in objectives)
                    {
                        if (!(ot is JObject o)) return false;
                        string kind = Str(o, "kind").ToLowerInvariant();
                        bool done = o["done"] is JValue d && d.Type == JTokenType.Boolean && (bool)d;
                        if (kind.Length == 0) return false;                                                       // d: a step we cannot read
                        if (kind == "talk" && !done) return false;                                                // d: an undone talk step marks its person ready
                        if (kind == "collect" && !done && Str(o, "item").Length > 0) shortCollect = true;
                    }

                    if (serverReady.Contains(id))
                    {
                        if (state != "active" || !shortCollect) return false;                                     // c: a ready quest the count did not lower
                        lowered++;
                    }
                }
                return lowered == serverReady.Count;                                                              // b, c
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string Str(JObject o, string key) => o[key] is JValue v && v.Type == JTokenType.String ? (string)v : "";
    }
}
