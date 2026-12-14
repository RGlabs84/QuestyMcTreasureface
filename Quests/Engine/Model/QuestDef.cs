// Came from VALtimaOnline, Quests/Core/Model/QuestDef.cs.
// Changed: namespace only.
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // A quest as an author wrote it, after defaults and chains are applied (Format/CatalogCompiler.cs) and before anything is run. Ids are
    // permanent: they key every player's progress (State/), so a quest is retired, never renamed in place (`renamed_from` moves the records).
    internal enum Visibility
    {
        /// <summary>Not listed until every requirement passes (a quest that cannot be offered is never shown). The default.</summary>
        Hidden,

        /// <summary>Listed greyed out, with the failing requirement named.</summary>
        Locked,

        /// <summary>Listed whatever the requirements say.</summary>
        Always
    }

    internal enum ObjectiveMode
    {
        All,
        Any
    }

    // What happens to the NEXT quest when this one is turned in: the next quest is offered by the NPC who just rewarded you.
    internal enum Handoff
    {
        Offer,
        Auto,
        None
    }

    internal enum AutoAccept
    {
        None,
        FirstSpawn,
        EnterArea
    }

    // What a reload does to players who hold an older version of a quest whose author bumped `version` (design section 6.5).
    internal enum OnChange
    {
        Keep,
        Restart,
        Complete,
        Abandon
    }

    internal sealed class QuestText
    {
        internal string Offer;
        internal string Refuse;
        internal string Progress;
        internal string Complete;
        internal string Notice;
    }

    // How a finished quest comes back. Real time only: the user's answer (Q2, 2026-10-06) is "Real time", and an imported KG day is 30 real minutes.
    internal sealed class RepeatDef
    {
        internal bool Never = true;
        internal int AfterSeconds;

        /// <summary>A KG in-game day, in real seconds (the default in-game day is 30 real minutes).</summary>
        internal const int SecondsPerGameDay = 1800;

        internal static RepeatDef After(int seconds) => new RepeatDef { Never = false, AfterSeconds = seconds < 0 ? 0 : seconds };
    }

    internal sealed class QuestDef
    {
        internal string Id;
        internal int Version = 1;
        internal string Title;
        internal QuestText Text = new QuestText();
        internal SourcePos Pos;
        internal string Layer;

        /// <summary>The givers that offer it. Empty: nobody does (an auto-accepted, chained or given quest).</summary>
        internal List<string> GiverIds = new List<string>();

        /// <summary>Who takes it in. Empty: whoever offered it.</summary>
        internal List<string> TurnInIds = new List<string>();
        internal string TurnInHint;
        internal bool AutoComplete;

        internal List<ObjectiveDef> Objectives = new List<ObjectiveDef>();
        internal ObjectiveMode Mode = ObjectiveMode.All;
        internal RequirementDef Requires;
        internal Visibility Visibility = Visibility.Hidden;
        internal RepeatDef Repeat = new RepeatDef();
        internal int TimeLimitSeconds;
        internal bool FailOnDeath;
        internal List<RewardDef> Rewards = new List<RewardDef>();

        internal List<ActionDef> OnAccept = new List<ActionDef>();
        internal List<ActionDef> OnComplete = new List<ActionDef>();
        internal List<ActionDef> OnAbandon = new List<ActionDef>();
        internal List<ActionDef> OnFail = new List<ActionDef>();
        internal List<ActionDef> OnDeath = new List<ActionDef>();

        internal string NextId;
        internal Handoff Handoff = Handoff.Offer;
        internal AutoAccept AutoAccept = AutoAccept.None;
        internal string AutoAcceptArea;

        internal List<string> Tags = new List<string>();
        internal string Town;

        /// <summary>Who wrote the quest (`credit:`, usually set once in a file's `defaults:`), shown with it in the journal and in the giver's dialog.</summary>
        internal string Credit;

        /// <summary>The name of the mod that registered this quest through QuestingQuestAPI.RegisterQuests; null for a quest from a file. Set by the loader, never read from a file.</summary>
        internal string OutsideOwner;

        /// <summary>The texts are sent to a client only with the offer, not with the catalog (design section 8.1).</summary>
        internal bool Secret;
        internal OnChange OnChange = OnChange.Keep;
        internal List<string> RenamedFrom = new List<string>();

        /// <summary>Where an imported quest came from (a KG import writes from, file and line); `vq why` prints it.</summary>
        internal Dictionary<string, string> Import = new Dictionary<string, string>();

        internal string ChainId;
        internal int ChainIndex;

        // Set by the validator: a quest with an error is off, and so is everything that requires it.
        internal bool Enabled = true;
        internal string DisabledReason;

        internal bool HasCollectObjective()
        {
            foreach (ObjectiveDef o in Objectives)
                if (o.IsSettledAtTurnIn) return true;
            return false;
        }

        internal bool OffersItems()
        {
            foreach (RewardDef r in Rewards)
                if (r.HasItems()) return true;
            return false;
        }

        internal ObjectiveDef FindObjective(string id)
        {
            foreach (ObjectiveDef o in Objectives)
                if (o.Id == id) return o;
            return null;
        }

        /// <summary>The ids that take this quest in: its own, or the givers' when it names none.</summary>
        internal IReadOnlyList<string> EffectiveTurnIn() => TurnInIds.Count > 0 ? TurnInIds : GiverIds;
    }
}
