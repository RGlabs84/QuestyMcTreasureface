// Came from VALtimaOnline, Quests/Core/State/ClientLedger.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;
using System.Text;

namespace QuestMod.Quests.Engine
{
    // THE REWARD LEDGER, THE CLIENT'S HALF. The server sends a grant again every few seconds until it is acknowledged; this keeps the ids of the
    // grants this character has already applied, in the character's own save (Player.m_customData, key valtima.q1.grants), so a grant that arrives
    // twice is applied once. The ids are removed when the server confirms the acknowledgement, because from then on it never sends that grant
    // again. Applied-and-saved together with the items themselves: a crash before the save loses the items AND the id, and the server's re-send
    // then pays the reward again, which is right.
    internal sealed class ClientLedger
    {
        // The ids kept in the save: more than this is a ledger that is never confirmed, and the oldest are dropped.
        internal const int MaxIds = 500;

        private readonly List<string> _ids = new List<string>();
        private readonly HashSet<string> _set = new HashSet<string>(StringComparer.Ordinal);

        internal int Count => _ids.Count;

        // From the saved text: ids separated by commas. Anything unreadable is simply an empty ledger.
        internal static ClientLedger Parse(string saved)
        {
            var l = new ClientLedger();
            if (string.IsNullOrEmpty(saved)) return l;
            foreach (string part in saved.Split(','))
            {
                string id = part.Trim();
                if (id.Length > 0) l.MarkApplied(id);
            }
            return l;
        }

        internal string Serialize() => string.Join(",", _ids);

        internal bool Has(string id) => id != null && _set.Contains(id);

        internal void MarkApplied(string id)
        {
            if (string.IsNullOrEmpty(id) || !_set.Add(id)) return;
            _ids.Add(id);
            while (_ids.Count > MaxIds)
            {
                _set.Remove(_ids[0]);
                _ids.RemoveAt(0);
            }
        }

        // The server confirmed these acknowledgements: they will not be sent again.
        internal void Prune(IEnumerable<string> ids)
        {
            foreach (string id in ids)
            {
                if (id == null || !_set.Remove(id)) continue;
                _ids.Remove(id);
            }
        }
    }

    // What applying a grant does on the player's game (Quests/Game/QuestClient.cs): items into the pack, skill experience, keys, messages.
    internal interface IGrantApplier
    {
        /// <summary>Applies the whole grant. False when it cannot be applied now (no player yet): it is left for the next send, not acknowledged.</summary>
        bool Apply(Grant grant);
    }

    internal static class GrantApplication
    {
        // For each grant, in order: one the ledger already has is not applied again (it is only acknowledged again); a new one is applied and then
        // recorded. Returns the ids to acknowledge to the server.
        internal static List<string> Process(IEnumerable<Grant> grants, ClientLedger ledger, IGrantApplier applier)
        {
            var acks = new List<string>();
            foreach (Grant g in grants)
            {
                if (g == null || string.IsNullOrEmpty(g.Id)) continue;
                if (ledger.Has(g.Id))
                {
                    acks.Add(g.Id);
                    continue;
                }
                bool applied;
                try
                {
                    applied = applier.Apply(g);
                }
                catch (Exception)
                {
                    applied = false;
                }
                if (!applied) continue;
                ledger.MarkApplied(g.Id);
                acks.Add(g.Id);
            }
            return acks;
        }
    }
}
