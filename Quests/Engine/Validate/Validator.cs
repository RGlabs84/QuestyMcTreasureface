// Came from VALtimaOnline, Quests/Core/Validate/Validator.cs.
// Changed: namespace; the "cannot run yet" message no longer names the old mod.
using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // CHECKS A COMPILED CATALOG AGAINST THE GAME and switches off what cannot work (Oathbound's steps 3 and 4). An id that is named anywhere
    // (requires, next, give_quest, a giver, a talk target) and does not exist is an ERROR: KG's parser passes an unknown quest id in a condition,
    // and a misspelt chain silently skips a step. A quest with an error is switched off, and so is every quest that requires it. Warnings never
    // switch anything off: an unknown skill may only mean that skill's mod is missing on this server, an NPC may not be placed yet.
    internal static class Validator
    {
        internal sealed class Summary
        {
            internal int Quests;
            internal int Enabled;
            internal int Givers;
            internal int Errors;
            internal int Warnings;

            public override string ToString() => $"{Quests} quests, {Givers} givers, {Errors} errors, {Warnings} warnings";
        }

        internal static Summary Validate(Catalog catalog, IGameIndex index)
        {
            DiagnosticList diags = catalog.Diagnostics;
            foreach (QuestDef q in catalog.Quests) CheckQuest(catalog, q, index, diags);
            foreach (GiverDef g in catalog.Givers) CheckGiver(g, index, diags);
            CheckReachability(catalog, diags);
            CheckRenames(catalog, diags);
            FindCycles(catalog, diags);

            // a quest with an error is off; so is everything that needs it
            foreach (QuestDef q in catalog.Quests)
            {
                q.Enabled = !diags.HasErrorFor(q.Id);
                q.DisabledReason = q.Enabled ? null : "it has errors (see vq why " + q.Id + ")";
            }
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (QuestDef q in catalog.Quests)
                {
                    if (!q.Enabled || q.Requires == null) continue;
                    var deps = new List<string>();
                    q.Requires.CollectQuestDependencies(deps);
                    foreach (string d in deps)
                    {
                        QuestDef dep = catalog.Find(d);
                        if (dep == null || dep.Enabled) continue;
                        q.Enabled = false;
                        q.DisabledReason = $"it requires '{d}', which is switched off";
                        diags.Error(q.Pos, q.Id, $"switched off because it requires '{d}', which is switched off");
                        changed = true;
                        break;
                    }
                }
            }

            var summary = new Summary { Quests = catalog.Quests.Count, Givers = catalog.Givers.Count, Errors = diags.Errors, Warnings = diags.Warnings };
            summary.Enabled = catalog.EnabledCount;
            return summary;
        }

        // ---- one quest ------------------------------------------------------------------------------------------------------------------

        private static void CheckQuest(Catalog catalog, QuestDef q, IGameIndex index, DiagnosticList diags)
        {
            foreach (string g in q.GiverIds)
                if (catalog.FindGiver(g) == null) diags.Error(q.Pos, q.Id, $"the giver '{g}' is not defined");
            foreach (string g in q.TurnInIds)
                if (catalog.FindGiver(g) == null) diags.Error(q.Pos, q.Id, $"the turn_in giver '{g}' is not defined");

            if (q.NextId != null && catalog.Find(q.NextId) == null) diags.Error(q.Pos, q.Id, $"'next' names the quest '{q.NextId}', which does not exist");
            if (q.NextId == q.Id) diags.Error(q.Pos, q.Id, "'next' names the quest itself");

            if (q.Objectives.Count == 0 && !diags.HasErrorFor(q.Id)) diags.Error(q.Pos, q.Id, "the quest has no objectives");
            if (q.Mode == ObjectiveMode.Any && q.HasCollectObjective()) diags.Error(q.Pos, q.Id, "'objective_mode: any' cannot be used with a collect objective (the items are taken at the turn-in)");
            if (q.AutoComplete && q.HasCollectObjective()) diags.Warn(q.Pos, q.Id, "'auto_complete' is ignored for a quest with a collect objective: it is turned in at the NPC");
            if (q.GiverIds.Count == 0 && q.AutoAccept == AutoAccept.None) CheckOrphan(catalog, q, diags);
            if (string.IsNullOrWhiteSpace(q.Text.Offer) && q.GiverIds.Count > 0) diags.Warn(q.Pos, q.Id, "no text.offer: players are shown the title only");
            if (q.AutoAccept == AutoAccept.EnterArea) diags.Error(q.Pos, q.Id, "'auto_accept: enter_area' comes with the places and areas of phase Q3");
            if (q.Repeat.Never == false && q.Repeat.AfterSeconds < 0) diags.Error(q.Pos, q.Id, "'repeat' cannot be negative");

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (ObjectiveDef o in q.Objectives)
            {
                if (!ids.Add(o.Id)) diags.Error(o.Pos, q.Id, $"two objectives are called '{o.Id}'");
                CheckObjective(catalog, q, o, index, diags);
            }

            if (q.Requires != null) CheckRequirement(catalog, q, q.Requires, index, diags);
            foreach (RewardDef r in q.Rewards) CheckReward(q, r, index, diags);
            CheckActions(catalog, q, q.OnAccept, "on_accept", index, diags);
            CheckActions(catalog, q, q.OnComplete, "on_complete", index, diags);
            CheckActions(catalog, q, q.OnAbandon, "on_abandon", index, diags);
            CheckActions(catalog, q, q.OnFail, "on_fail", index, diags);
            CheckActions(catalog, q, q.OnDeath, "on_death", index, diags);
            if (q.FailOnDeath) diags.Warn(q.Pos, q.Id, "'fail_on_death' is read but not enforced yet (the player's own death is reported in a later phase)");
        }

        // A quest nobody offers is only reachable through another quest's next, chain, give_quest or a flag: say so when none of them names it.
        private static void CheckOrphan(Catalog catalog, QuestDef q, DiagnosticList diags)
        {
            foreach (QuestDef other in catalog.Quests)
            {
                if (other.NextId == q.Id) return;
                if (HasGiveQuest(other.OnAccept, q.Id) || HasGiveQuest(other.OnComplete, q.Id) || HasGiveQuest(other.OnAbandon, q.Id)
                    || HasGiveQuest(other.OnFail, q.Id) || HasGiveQuest(other.OnDeath, q.Id)) return;
            }
            diags.Warn(q.Pos, q.Id, "nobody offers this quest: it has no giver, no auto_accept, and no quest hands over to it");
        }

        private static bool HasGiveQuest(List<ActionDef> actions, string id)
        {
            foreach (ActionDef a in actions)
                if (a.Kind == ActionKind.GiveQuest && a.Text == id) return true;
            return false;
        }

        private static void CheckObjective(Catalog catalog, QuestDef q, ObjectiveDef o, IGameIndex index, DiagnosticList diags)
        {
            if (!index.IsKindActive(o.Kind))
            {
                diags.Error(o.Pos, q.Id, $"the objective '{o.Id}' is a {ObjectiveDef.KindName(o.Kind)} objective, which this version of the mod cannot run yet");
                diags.Items[diags.Items.Count - 1].NotYet = true;
            }

            switch (o.Kind)
            {
                case ObjectiveKind.Talk:
                case ObjectiveKind.Deliver:
                    CheckTarget(catalog, q, o, o.Target, index, diags);
                    break;
            }

            if (o.Kind == ObjectiveKind.Outside && string.IsNullOrWhiteSpace(o.Label))
                diags.Error(o.Pos, q.Id, $"the outside objective '{o.Id}' needs a 'label': nothing else can say what it counts");

            switch (o.Kind)
            {
                case ObjectiveKind.Kill:
                    CheckPrefab(q, o.Pos, o.Prefab, PrefabKind.Character, "creature", index, diags);
                    if (o.Area != null) diags.Warn(o.Pos, q.Id, $"the kill area '{o.Area}' is not enforced yet: kills count everywhere");
                    break;
                case ObjectiveKind.Loot:
                    CheckPrefab(q, o.Pos, o.Prefab, PrefabKind.Character, "creature", index, diags);
                    break;
                case ObjectiveKind.Collect:
                case ObjectiveKind.Craft:
                    CheckPrefab(q, o.Pos, o.Prefab, PrefabKind.ItemDrop, "item", index, diags);
                    break;
                case ObjectiveKind.Deliver:
                    if (o.Prefab != null) CheckPrefab(q, o.Pos, o.Prefab, PrefabKind.ItemDrop, "item", index, diags);
                    break;
                case ObjectiveKind.Harvest:
                    CheckPrefab(q, o.Pos, o.Prefab, PrefabKind.Pickable, "pickable", index, diags);
                    break;
                case ObjectiveKind.Build:
                    CheckPrefab(q, o.Pos, o.Prefab, PrefabKind.Piece, "piece", index, diags);
                    break;
                case ObjectiveKind.Reach:
                    if (o.Place != null && !index.HasPlace(o.Place)) diags.Error(o.Pos, q.Id, $"the place '{o.Place}' is not known");
                    if (o.Area != null && !index.HasArea(o.Area)) diags.Error(o.Pos, q.Id, $"the area '{o.Area}' is not known");
                    break;
                case ObjectiveKind.Skill:
                    CheckSkill(q, o.Pos, o.Skill, index, diags);
                    break;
            }
        }

        private static void CheckTarget(Catalog catalog, QuestDef q, ObjectiveDef o, TargetRef t, IGameIndex index, DiagnosticList diags)
        {
            if (t == null || t.IsEmpty) return;
            if (t.Giver != null)
            {
                if (catalog.FindGiver(t.Giver) == null) diags.Error(o.Pos, q.Id, $"the objective '{o.Id}' names the giver '{t.Giver}', which is not defined");
            }
            else if (t.Npc != null)
            {
                if (!index.HasNpc(t.Npc))
                {
                    string message = $"the NPC '{t.Npc}' is not in the NPC list";
                    if (index.NpcListIsComplete) diags.Error(o.Pos, q.Id, message);
                    else diags.Warn(o.Pos, q.Id, message + " (it may not be placed yet)");
                }
            }
            else if (t.Role != null && !index.HasRole(t.Role.Value.Role, t.Role.Value.Town))
            {
                string message = $"no NPC has the role '{t.Role.Value}'";
                if (index.NpcListIsComplete) diags.Error(o.Pos, q.Id, message);
                else diags.Warn(o.Pos, q.Id, message + " (none may be placed yet)");
            }
        }

        private static void CheckPrefab(QuestDef q, SourcePos pos, string name, PrefabKind kind, string what, IGameIndex index, DiagnosticList diags)
        {
            if (string.IsNullOrEmpty(name) || !index.PrefabsAvailable) return;
            if (index.IsPrefab(name, kind)) return;
            diags.Error(pos, q.Id, $"'{name}' is not a {what}: no prefab of that name has a {kind} in this game");
        }

        private static void CheckSkill(QuestDef q, SourcePos pos, string skill, IGameIndex index, DiagnosticList diags)
        {
            if (string.IsNullOrEmpty(skill) || !index.SkillsAvailable) return;
            if (!index.IsSkill(skill)) diags.Warn(pos, q.Id, $"the skill '{skill}' is not defined here (the mod that adds it may be missing on this server)");
        }

        private static void CheckRequirement(Catalog catalog, QuestDef q, RequirementDef r, IGameIndex index, DiagnosticList diags)
        {
            var refs = new List<KeyValuePair<string, SourcePos>>();
            r.CollectQuestReferences(refs);
            foreach (var kv in refs)
                if (catalog.Find(kv.Key) == null) diags.Error(kv.Value, q.Id, $"'requires' names the quest '{kv.Key}', which does not exist");

            var skills = new List<string>();
            r.CollectSkills(skills);
            foreach (string s in skills) CheckSkill(q, r.Pos, s, index, diags);

            var items = new List<string>();
            r.CollectItems(items);
            foreach (string i in items) CheckPrefab(q, r.Pos, i, PrefabKind.ItemDrop, "item", index, diags);

            if (r.UsesClientFacts()) diags.Info(r.Pos, q.Id, "a requirement uses facts the player's game reports (skills, keys, items): they are self-declared, like titles");
        }

        private static void CheckReward(QuestDef q, RewardDef r, IGameIndex index, DiagnosticList diags)
        {
            switch (r.Kind)
            {
                case RewardKind.Item:
                    CheckPrefab(q, r.Pos, r.Prefab, PrefabKind.ItemDrop, "item", index, diags);
                    break;
                case RewardKind.SkillXp:
                case RewardKind.SkillBoost:
                    CheckSkill(q, r.Pos, r.Skill, index, diags);
                    if (r.Kind == RewardKind.SkillBoost) diags.Warn(r.Pos, q.Id, "'skill_boost' is not given yet: the reward is skipped");
                    break;
                case RewardKind.RandomOne:
                case RewardKind.ChooseOne:
                    foreach (RewardDef o in r.Options) CheckReward(q, o, index, diags);
                    break;
            }
        }

        private static void CheckActions(Catalog catalog, QuestDef q, List<ActionDef> actions, string where, IGameIndex index, DiagnosticList diags)
        {
            foreach (ActionDef a in actions)
            {
                if (!a.IsActive) diags.Warn(a.Pos, q.Id, $"'{ActionDef.KindName(a.Kind)}' in {where} is not run yet: it is skipped");
                switch (a.Kind)
                {
                    case ActionKind.GiveQuest:
                    case ActionKind.CompleteQuest:
                    case ActionKind.AbandonQuest:
                        if (catalog.Find(a.Text) == null) diags.Error(a.Pos, q.Id, $"'{ActionDef.KindName(a.Kind)}' in {where} names the quest '{a.Text}', which does not exist");
                        break;
                    case ActionKind.GiveItem:
                    case ActionKind.TakeItem:
                        CheckPrefab(q, a.Pos, a.Prefab, PrefabKind.ItemDrop, "item", index, diags);
                        break;
                }
            }
        }

        private static void CheckGiver(GiverDef g, IGameIndex index, DiagnosticList diags)
        {
            if (g.Unbound) return;
            foreach (string id in g.Npcs)
            {
                if (index.HasNpc(id)) continue;
                string message = $"the giver '{g.Id}' names the NPC '{id}', which is not in the NPC list";
                if (index.NpcListIsComplete) diags.Error(g.Pos, null, message);
                else diags.Warn(g.Pos, null, message + " (it may not be placed or bound yet)");
            }
            foreach (RoleRef r in g.Roles)
            {
                if (index.HasRole(r.Role, r.Town)) continue;
                string message = $"the giver '{g.Id}' has the role '{r}', and no NPC has it";
                if (index.NpcListIsComplete) diags.Error(g.Pos, null, message);
                else diags.Warn(g.Pos, null, message + " (none may be placed or bound yet)");
            }
        }

        private static void CheckReachability(Catalog catalog, DiagnosticList diags)
        {
            foreach (GiverDef g in catalog.Givers)
            {
                bool any = false;
                foreach (QuestDef q in catalog.Quests)
                    if (q.GiverIds.Contains(g.Id) || q.TurnInIds.Contains(g.Id)) any = true;
                if (!any && g.Offers.Count == 0) diags.Info(g.Pos, null, $"the giver '{g.Id}' offers no quest");
            }
        }

        private static void CheckRenames(Catalog catalog, DiagnosticList diags)
        {
            foreach (QuestDef q in catalog.Quests)
                foreach (string old in q.RenamedFrom)
                    if (catalog.Find(old) != null && old != q.Id)
                        diags.Error(q.Pos, q.Id, $"'renamed_from' names '{old}', which is a quest that exists: one id cannot be both");
        }

        // A quest that can only be offered after itself, directly or through others, can never be offered: every quest on the loop is an error.
        private static void FindCycles(Catalog catalog, DiagnosticList diags)
        {
            var edges = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (QuestDef q in catalog.Quests)
            {
                var deps = new List<string>();
                q.Requires?.CollectQuestDependencies(deps);
                edges[q.Id] = deps;
            }
            var state = new Dictionary<string, int>(StringComparer.Ordinal);   // 1 = in progress, 2 = done
            var onCycle = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in edges.Keys)
                if (!state.ContainsKey(id)) Visit(id, edges, state, new List<string>(), onCycle);
            foreach (string id in onCycle)
            {
                QuestDef q = catalog.Find(id);
                if (q != null) diags.Error(q.Pos, id, "the quest requires itself through a chain of 'requires', so it can never be offered");
            }
        }

        private static void Visit(string id, Dictionary<string, List<string>> edges, Dictionary<string, int> state, List<string> path, HashSet<string> onCycle)
        {
            state[id] = 1;
            path.Add(id);
            if (edges.TryGetValue(id, out List<string> next))
            {
                foreach (string n in next)
                {
                    if (!edges.ContainsKey(n)) continue;
                    if (!state.TryGetValue(n, out int s)) Visit(n, edges, state, path, onCycle);
                    else if (s == 1)
                    {
                        for (int i = path.LastIndexOf(n); i >= 0 && i < path.Count; i++) onCycle.Add(path[i]);
                    }
                }
            }
            path.RemoveAt(path.Count - 1);
            state[id] = 2;
        }
    }
}
