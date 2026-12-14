// Came from VALtimaOnline, Quests/Core/State/GrantLedger.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace QuestMod.Quests.Engine
{
    // THE REWARD LEDGER (design section 3.4 and 6.1), the server's half. A grant is created when a quest is completed, kept until the client
    // acknowledges it, and sent again every few seconds meanwhile. The client's half records the ids it has applied in the character save, so
    // applying the same grant twice does nothing: a crash, a lost message or a disconnect can neither lose a reward nor pay it twice.
    internal static class GrantLedger
    {
        // More unacknowledged grants than this and the oldest are dropped (a client that never acknowledges must not grow the file for ever).
        internal const int MaxUnacked = 200;

        internal static Grant Create(CharacterRecord c, string questId, List<GrantLine> lines, DateTime now)
        {
            c.GrantSeq++;
            var g = new Grant
            {
                Id = "g-" + c.GrantSeq.ToString("D6", CultureInfo.InvariantCulture),
                QuestId = questId ?? "",
                CreatedUtc = now,
                Lines = new List<GrantLine>(lines)
            };
            c.Grants[g.Id] = g;
            if (c.Grants.Count > MaxUnacked)
            {
                List<Grant> all = Unacked(c);
                for (int i = 0; i < all.Count - MaxUnacked; i++) c.Grants.Remove(all[i].Id);
            }
            return g;
        }

        // Removes the acknowledged grants. Returns the ids it removed; an id it does not know (already removed) is not an error: an
        // acknowledgement can arrive twice.
        internal static List<string> Ack(CharacterRecord c, IEnumerable<string> ids)
        {
            var removed = new List<string>();
            foreach (string id in ids)
                if (id != null && c.Grants.Remove(id)) removed.Add(id);
            return removed;
        }

        // Oldest first: the order they were created in.
        internal static List<Grant> Unacked(CharacterRecord c)
        {
            var list = new List<Grant>(c.Grants.Values);
            list.Sort((a, b) =>
            {
                int d = a.CreatedUtc.CompareTo(b.CreatedUtc);
                return d != 0 ? d : string.CompareOrdinal(a.Id, b.Id);
            });
            return list;
        }
    }
}
