// Came from VALtimaOnline, Quests/Core/Model/RequirementDef.cs.
// Changed: namespace only.
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // A gate on offering a quest. A `requires:` block is a tree: every entry of a mapping must pass (All), and an `any:` list passes when one
    // entry does (Any). The leaf kinds are the ones of the design's section 3.3, with the negative forms spelled out so a KG import has an
    // opposite for each of its conditions. Completed, active, cooldown and flags are read from the server's store, so a client cannot fake them;
    // skills, player keys and item counts are client facts (self-declared, like titles), and a world key is read from the world.
    internal enum RequirementKind
    {
        All,
        Any,
        Completed,
        NotCompleted,
        Active,
        NotActive,
        OnCooldown,
        NotOnCooldown,
        ObjectivesDone,
        NotObjectivesDone,
        Flag,
        NoFlag,
        WorldKey,
        NoWorldKey,
        PlayerKey,
        NoPlayerKey,
        Skill,
        SkillBelow,
        Title,
        HasItem,
        NoItem,
        Season
    }

    internal sealed class RequirementDef
    {
        internal RequirementKind Kind;
        internal SourcePos Pos;

        /// <summary>Quest ids, flag names or keys, for the list kinds.</summary>
        internal List<string> Names = new List<string>();

        /// <summary>Skill name to level, or item prefab to count (Skill, SkillBelow, HasItem, NoItem, Title: skill to tier level).</summary>
        internal List<KeyValuePair<string, int>> Levels = new List<KeyValuePair<string, int>>();

        /// <summary>The entries of All and Any.</summary>
        internal List<RequirementDef> Children = new List<RequirementDef>();

        /// <summary>The season name (Season).</summary>
        internal string Text;

        // The quest ids this requirement can only be met by completing, accepting or finishing: the validator follows them to switch off
        // everything that depends on a quest that is off, and to find a chain that requires itself.
        internal void CollectQuestDependencies(List<string> into)
        {
            switch (Kind)
            {
                case RequirementKind.Completed:
                case RequirementKind.Active:
                case RequirementKind.OnCooldown:
                case RequirementKind.ObjectivesDone:
                    into.AddRange(Names);
                    break;
                case RequirementKind.All:
                    foreach (RequirementDef c in Children) c.CollectQuestDependencies(into);
                    break;
                // Any: one passing entry is enough, so no single quest is required
            }
        }

        // Every quest id this requirement names, in any form: the validator checks that each exists (an unknown id is an error, not a silent pass).
        internal void CollectQuestReferences(List<KeyValuePair<string, SourcePos>> into)
        {
            switch (Kind)
            {
                case RequirementKind.Completed:
                case RequirementKind.NotCompleted:
                case RequirementKind.Active:
                case RequirementKind.NotActive:
                case RequirementKind.OnCooldown:
                case RequirementKind.NotOnCooldown:
                case RequirementKind.ObjectivesDone:
                case RequirementKind.NotObjectivesDone:
                    foreach (string n in Names) into.Add(new KeyValuePair<string, SourcePos>(n, Pos));
                    break;
                case RequirementKind.All:
                case RequirementKind.Any:
                    foreach (RequirementDef c in Children) c.CollectQuestReferences(into);
                    break;
            }
        }

        // Every skill name this requirement names (the validator warns about one no installed mod defines).
        internal void CollectSkills(List<string> into)
        {
            switch (Kind)
            {
                case RequirementKind.Skill:
                case RequirementKind.SkillBelow:
                case RequirementKind.Title:
                    foreach (var kv in Levels) into.Add(kv.Key);
                    break;
                case RequirementKind.All:
                case RequirementKind.Any:
                    foreach (RequirementDef c in Children) c.CollectSkills(into);
                    break;
            }
        }

        // The item prefabs it names.
        internal void CollectItems(List<string> into)
        {
            switch (Kind)
            {
                case RequirementKind.HasItem:
                case RequirementKind.NoItem:
                    foreach (var kv in Levels) into.Add(kv.Key);
                    break;
                case RequirementKind.All:
                case RequirementKind.Any:
                    foreach (RequirementDef c in Children) c.CollectItems(into);
                    break;
            }
        }

        internal bool UsesClientFacts()
        {
            switch (Kind)
            {
                case RequirementKind.PlayerKey:
                case RequirementKind.NoPlayerKey:
                case RequirementKind.Skill:
                case RequirementKind.SkillBelow:
                case RequirementKind.Title:
                case RequirementKind.HasItem:
                case RequirementKind.NoItem:
                    return true;
                case RequirementKind.All:
                case RequirementKind.Any:
                    foreach (RequirementDef c in Children)
                        if (c.UsesClientFacts()) return true;
                    return false;
                default:
                    return false;
            }
        }
    }
}
