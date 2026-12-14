using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace QuestMod.Quests
{
    // WHAT THE PLAYER CARRIES, WRITTEN INTO THE DOCUMENTS (2026-12-14, the fix for "a collect step always reads 0/N").
    //
    // WHY. A collect objective is settled at the turn-in: the items are in the player's own pack, which lives on the player's machine, so the
    // SERVER writes no count for it (EngineQuestBook: have 0, done false) and says so ("item counts are the client's to know"). Nothing on the
    // client then filled them in, so a window read "DeerHide 0/5" with five hides in the pack and the Complete button stayed shut (found by the
    // client run 20261214-061519, shot SH02).
    //
    // WHAT. Before the windows (and the API, and the pinned panel) read a document, ServerQuestSource passes it through Fill: for each objective
    // of kind "collect" that carries the item to count ("item", with "quality" and "exact", which the server writes since this fix) it counts the
    // local pack and sets have (never past need) and done. Everything else is left exactly as the server wrote it: talk, kill and the rest are
    // the SERVER's counters, and a collect objective without "item" (a document from an older server) keeps its server value.
    //
    // READY FOLLOWS THE COUNT (2026-12-14, the second fix). The server settles a collect step at the hand-in, so it calls a collect-only quest ready ("ready" in the
    // journal, "report" in the dialog) the moment it is taken, and a window then read "2/5" beside "Ready - hand in to The Tanner". So Fill also judges the quest's
    // state from the counts it filled: a quest the server calls ready, with a collect step it COUNTED that is short, is written as "active" (journal) or "progress"
    // (dialog), which is what every reader keys on (the list tag, the Complete button, the pinned panel's "Ready" line, a partner reading GetJournalJson or
    // GetDialogJson). Only that one move is made: a quest the server calls anything else is never promoted (the server decides when a quest is ready), and a collect
    // step that could not be counted (an older server's document, no "item") is not judged. Taking the count back (the player picks the hides up) flips it again,
    // for the server's own document is unchanged underneath.
    //
    // WHAT IT IS NOT. Display and the Complete button's enabling only. The count is never sent to the server and is worth nothing there: the
    // hand-in is the two-step take (the server asks, the client takes from the pack and answers, the server decides). Pure on purpose: the pack
    // is a delegate, so the offline rig runs it with a fake one.
    internal static class CollectCounts
    {
        // The pack's own question: how many of `prefab` at `quality` (exactly, or at least). IQuestPack.Count has this shape.
        internal delegate int Counter(string prefab, int quality, bool exact);

        // Returns the document with the collect objectives counted, or the very same string when nothing needed changing (no collect objective,
        // not JSON, or the counts already agree). Never throws: a document this cannot read is handed back as it came.
        internal static string Fill(string json, Counter count)
        {
            if (string.IsNullOrEmpty(json) || count == null) return json;
            if (json.IndexOf("\"collect\"", StringComparison.Ordinal) < 0) return json;   // nothing to count: no parse at all

            try
            {
                if (!(JToken.Parse(json) is JObject root)) return json;

                bool changed = false;
                foreach (string list in new[] { "active", "entries" })   // the journal's quests, the dialog's entries
                {
                    if (!(root[list] is JArray quests)) continue;
                    string ready = list == "active" ? "ready" : "report", notReady = list == "active" ? "active" : "progress";
                    foreach (JToken q in quests)
                    {
                        if (!(q is JObject quest) || !(quest["objectives"] is JArray objectives)) continue;
                        bool anyShort = false;
                        foreach (JToken t in objectives)
                        {
                            if (!(t is JObject o)) continue;
                            if (FillOne(o, count, out bool isShort)) changed = true;
                            if (isShort) anyShort = true;
                        }
                        if (anyShort && string.Equals(Str(quest, "state"), ready, StringComparison.Ordinal))
                        {
                            quest["state"] = notReady;
                            changed = true;
                        }
                    }
                }
                return changed ? root.ToString(Formatting.None) : json;
            }
            catch (Exception)
            {
                return json;
            }
        }

        // `isShort`: this objective was counted here and the pack holds less than it needs.
        private static bool FillOne(JObject o, Counter count, out bool isShort)
        {
            isShort = false;
            if (!string.Equals(Str(o, "kind"), "collect", StringComparison.OrdinalIgnoreCase)) return false;
            string item = Str(o, "item");
            if (item.Length == 0) return false;

            int need = Math.Max(0, Int(o, "need", 0));
            int quality = Math.Max(1, Int(o, "quality", 1));
            bool exact = o["exact"] is JValue v && v.Type == JTokenType.Boolean && (bool)v;

            int carried = Math.Max(0, count(item, quality, exact));
            int have = Math.Min(carried, need);
            bool done = need > 0 && carried >= need;
            isShort = !done;

            bool changed = Int(o, "have", 0) != have || !(o["done"] is JValue d && d.Type == JTokenType.Boolean && (bool)d == done);
            if (changed)
            {
                o["have"] = have;
                o["done"] = done;
            }
            return changed;
        }

        private static string Str(JObject o, string key) => o[key] is JValue v && v.Type == JTokenType.String ? (string)v : "";

        private static int Int(JObject o, string key, int fallback) => o[key] is JValue v && v.Type == JTokenType.Integer ? (int)Math.Min(Math.Max((long)v, int.MinValue), int.MaxValue) : fallback;
    }

    // The counted copy of one document, kept so the windows' once-per-frame reads cost a string compare, not a parse and a pack walk.
    // Counted again when the server's document is a new one, or when `maxAgeTicks` have passed (the pack changes without the server
    // knowing: a pickup, a drop, a chest).
    internal sealed class CountedDocument
    {
        private string _raw, _counted;
        private long _at;

        internal string Get(string raw, CollectCounts.Counter count, long nowTicks, long maxAgeTicks)
        {
            if (raw == null)
            {
                _raw = _counted = null;
                return null;
            }
            if (_counted != null && ReferenceEquals(raw, _raw) && nowTicks - _at < maxAgeTicks && nowTicks >= _at) return _counted;

            _raw = raw;
            _at = nowTicks;
            _counted = CollectCounts.Fill(raw, count);
            return _counted;
        }

        internal void Clear() => _raw = _counted = null;
    }
}
