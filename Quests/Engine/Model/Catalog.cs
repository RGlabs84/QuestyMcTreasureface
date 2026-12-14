// Came from VALtimaOnline, Quests/Core/Model/Catalog.cs.
// Changed: namespace, and a comment that said YAML.
using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // THE COMPILED QUEST SET: every quest and giver the loader accepted, with the diagnostics of the load. It is swapped in one step on a reload
    // (the old catalog stays when a file fails to parse), so nothing holds a half-loaded catalog. Quests the validator switched off stay in it
    // with Enabled = false: a player who holds one keeps it frozen (retired) instead of losing it.
    internal sealed class Catalog
    {
        internal static readonly Catalog Empty = new Catalog();

        private readonly Dictionary<string, QuestDef> _quests = new Dictionary<string, QuestDef>(StringComparer.Ordinal);
        private readonly Dictionary<string, GiverDef> _givers = new Dictionary<string, GiverDef>(StringComparer.Ordinal);

        internal readonly List<QuestDef> Quests = new List<QuestDef>();
        internal readonly List<GiverDef> Givers = new List<GiverDef>();
        internal DiagnosticList Diagnostics = new DiagnosticList();

        /// <summary>Files that could not be parsed as JSON at all. A reload with any keeps the old catalog (design section 4.4: a parse error changes nothing).</summary>
        internal int SyntaxErrors;

        /// <summary>A hash of the client view (Format/ClientCatalog.cs): a client that sees a new revision reads the synced catalog again.</summary>
        internal string Revision = "";

        internal int EnabledCount
        {
            get
            {
                int n = 0;
                foreach (QuestDef q in Quests)
                    if (q.Enabled) n++;
                return n;
            }
        }

        // Who wrote the quests that are on, with how many each ("Nomadicwar x286"), for the log line of a load and for `vq status`. Empty when no quest
        // names an author.
        internal string CreditSummary()
        {
            var counts = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (QuestDef q in Quests)
            {
                if (!q.Enabled || string.IsNullOrEmpty(q.Credit)) continue;
                counts.TryGetValue(q.Credit, out int n);
                counts[q.Credit] = n + 1;
            }
            var parts = new List<string>();
            foreach (var kv in counts) parts.Add(kv.Key + " x" + kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return string.Join(", ", parts);
        }

        internal bool AddQuest(QuestDef quest)
        {
            if (_quests.ContainsKey(quest.Id)) return false;
            _quests.Add(quest.Id, quest);
            Quests.Add(quest);
            return true;
        }

        internal bool AddGiver(GiverDef giver)
        {
            if (_givers.ContainsKey(giver.Id)) return false;
            _givers.Add(giver.Id, giver);
            Givers.Add(giver);
            return true;
        }

        internal void ReplaceQuest(QuestDef quest)
        {
            int at = Quests.FindIndex(q => q.Id == quest.Id);
            if (at < 0)
            {
                AddQuest(quest);
                return;
            }
            Quests[at] = quest;
            _quests[quest.Id] = quest;
        }

        internal void ReplaceGiver(GiverDef giver)
        {
            int at = Givers.FindIndex(g => g.Id == giver.Id);
            if (at < 0)
            {
                AddGiver(giver);
                return;
            }
            Givers[at] = giver;
            _givers[giver.Id] = giver;
        }

        internal QuestDef Find(string id) => id != null && _quests.TryGetValue(id, out QuestDef q) ? q : null;

        internal GiverDef FindGiver(string id) => id != null && _givers.TryGetValue(id, out GiverDef g) ? g : null;

        // The givers that bind this NPC (by id or by role). More than one can: two giver definitions may share a role.
        internal List<GiverDef> GiversMatching(NpcInfo npc)
        {
            var list = new List<GiverDef>();
            if (npc == null) return list;
            foreach (GiverDef g in Givers)
                if (g.Matches(npc)) list.Add(g);
            return list;
        }

        // Whether this NPC is one of the givers in a list of giver ids.
        internal bool NpcMatchesAny(NpcInfo npc, IReadOnlyList<string> giverIds)
        {
            if (npc == null) return false;
            foreach (string id in giverIds)
            {
                GiverDef g = FindGiver(id);
                if (g != null && g.Matches(npc)) return true;
            }
            return false;
        }

        internal bool OffersFrom(QuestDef quest, NpcInfo npc) => NpcMatchesAny(npc, quest.GiverIds);

        internal bool TakesInAt(QuestDef quest, NpcInfo npc) => NpcMatchesAny(npc, quest.EffectiveTurnIn());

        // A target of a talk objective: does this NPC satisfy it?
        internal bool TargetMatches(TargetRef target, NpcInfo npc)
        {
            if (target == null || npc == null) return false;
            if (target.Npc != null) return string.Equals(target.Npc, npc.Id, StringComparison.OrdinalIgnoreCase);
            if (target.Role != null) return target.Role.Value.Matches(npc);
            if (target.Giver != null)
            {
                GiverDef g = FindGiver(target.Giver);
                return g != null && g.Matches(npc);
            }
            return false;
        }

        // The name to show for "who", from a giver id: the giver's name, its role, or the id.
        internal string GiverName(string giverId)
        {
            GiverDef g = FindGiver(giverId);
            return g != null ? g.DisplayName() : giverId ?? "";
        }

        // A name a PLAYER can read for "who gave this quest", from the quest files' givers: the giver's name, else its first role. Never an id: "" when the files hold neither.
        internal string GiverLabel(IReadOnlyList<string> giverIds)
        {
            if (giverIds == null) return "";
            foreach (string id in giverIds)
            {
                GiverDef g = FindGiver(id);
                if (g == null) continue;
                if (!string.IsNullOrEmpty(g.Name)) return g.Name;
                if (g.Roles.Count > 0) return g.Roles[0].ToString();
            }
            return "";
        }

        internal string GiverNames(IReadOnlyList<string> giverIds)
        {
            if (giverIds == null || giverIds.Count == 0) return "";
            return GiverName(giverIds[0]);
        }
    }
}
