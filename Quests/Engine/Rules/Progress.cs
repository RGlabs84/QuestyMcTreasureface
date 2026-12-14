// Came from VALtimaOnline, Quests/Core/Rules/Progress.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // COUNTING. What happened in the world (a talk, a kill) becomes progress on the objectives that want it. Every kill credits every active quest
    // that wants it, but only one objective per quest per kill (a kill credits one objective of each quest). Counters never pass
    // their need. Collect objectives are not counted here at all: their items are taken at the turn-in, where the client's inventory is the truth.
    internal sealed class ProgressEvent
    {
        internal string QuestId;
        internal string ObjectiveId;
        internal int Have;
        internal int Need;

        /// <summary>This event is the one that made the quest ready to turn in.</summary>
        internal bool NowReady;
    }

    internal static class Progress
    {
        internal static bool IsMet(ObjectiveDef o, ActiveQuest a) => a.Counter(o.Id) >= o.Need;

        // Whether the quest can be turned in: every objective that is counted as it happens is met ("any": one of them). Collect objectives are
        // left to the turn-in, so a quest with only collect objectives is ready as soon as it is accepted.
        internal static bool ComputeReady(QuestDef q, ActiveQuest a)
        {
            bool anyCounted = false;
            bool allMet = true;
            bool anyMet = false;
            foreach (ObjectiveDef o in q.Objectives)
            {
                if (o.IsSettledAtTurnIn) continue;
                anyCounted = true;
                bool met = IsMet(o, a);
                allMet &= met;
                anyMet |= met;
            }
            if (!anyCounted) return true;
            return q.Mode == ObjectiveMode.Any ? anyMet : allMet;
        }

        // The player spoke with an NPC: every active quest with an unmet talk objective at this NPC moves on.
        internal static List<ProgressEvent> OnTalk(Catalog catalog, CharacterRecord c, NpcInfo npc)
        {
            var events = new List<ProgressEvent>();
            foreach (ActiveQuest a in OrderedActive(c))
            {
                QuestDef q = catalog.Find(a.Id);
                if (q == null || !q.Enabled) continue;
                foreach (ObjectiveDef o in q.Objectives)
                {
                    if (o.Kind != ObjectiveKind.Talk || IsMet(o, a) || !catalog.TargetMatches(o.Target, npc)) continue;
                    events.Add(Advance(q, a, o, o.Need));
                    break;
                }
            }
            return events;
        }

        // One creature was killed and the player is credited with it.
        internal static List<ProgressEvent> OnKill(Catalog catalog, CharacterRecord c, string prefab, int stars)
        {
            var events = new List<ProgressEvent>();
            foreach (ActiveQuest a in OrderedActive(c))
            {
                QuestDef q = catalog.Find(a.Id);
                if (q == null || !q.Enabled) continue;
                foreach (ObjectiveDef o in q.Objectives)
                {
                    if (o.Kind != ObjectiveKind.Kill || IsMet(o, a)) continue;
                    if (!string.Equals(o.Prefab, prefab, StringComparison.Ordinal) || stars < o.MinStars) continue;
                    events.Add(Advance(q, a, o, a.Counter(o.Id) + 1));
                    break;
                }
            }
            return events;
        }

        // Another mod reports that `amount` of an outside objective happened for this character (QuestingQuestAPI.ReportProgress, on the server).
        // Null when there is nothing to move: no such active quest, no such objective, not an outside objective, already met, or an amount of nothing.
        // The counter never passes what the objective asks.
        internal static ProgressEvent OnOutside(Catalog catalog, CharacterRecord c, string questId, string objectiveId, int amount)
        {
            if (amount <= 0 || questId == null || !c.Active.TryGetValue(questId, out ActiveQuest a)) return null;
            QuestDef q = catalog.Find(questId);
            if (q == null || !q.Enabled) return null;
            ObjectiveDef o = q.FindObjective(objectiveId);
            if (o == null || o.Kind != ObjectiveKind.Outside || IsMet(o, a)) return null;
            long to = (long)a.Counter(o.Id) + amount;
            return Advance(q, a, o, to > o.Need ? o.Need : (int)to);
        }

        private static ProgressEvent Advance(QuestDef q, ActiveQuest a, ObjectiveDef o, int to)
        {
            bool wasReady = a.Ready;
            int have = Math.Min(to, o.Need);
            a.Objectives[o.Id] = have;
            a.Ready = ComputeReady(q, a);
            return new ProgressEvent { QuestId = q.Id, ObjectiveId = o.Id, Have = have, Need = o.Need, NowReady = a.Ready && !wasReady };
        }

        // Oldest first, so the same kill always credits the quests in the same order.
        private static List<ActiveQuest> OrderedActive(CharacterRecord c)
        {
            var list = new List<ActiveQuest>(c.Active.Values);
            list.Sort((x, y) =>
            {
                int d = x.AcceptedUtc.CompareTo(y.AcceptedUtc);
                return d != 0 ? d : string.CompareOrdinal(x.Id, y.Id);
            });
            return list;
        }
    }
}
