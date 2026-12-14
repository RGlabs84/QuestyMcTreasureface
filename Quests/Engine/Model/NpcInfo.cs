// Came from VALtimaOnline, Quests/Core/Model/NpcInfo.cs.
// Changed: namespace, and a comment that said YAML.
using System;

namespace QuestMod.Quests.Engine
{
    // ONE NPC AS THE QUEST ENGINE SEES IT: a stable id, what it is (its role and town) and where it stands. The NPC module (another agent's
    // work) hands these over through QuestNpcLink; the stand-in "bound givers" make them from a placed object. Plain floats, not Vector3,
    // because Quests/Core has no Unity types and is compiled into the offline harness as well.
    public sealed class NpcInfo
    {
        /// <summary>The stable id (for example "meadowstead.herald"): permanent, unique per world, never a display name.</summary>
        public string Id;

        /// <summary>The role ("Herald", "Huntmaster", ...). Empty for an NPC with no role.</summary>
        public string Role = "";

        /// <summary>The town, lower case ("meadowstead"). Empty for an NPC outside any town.</summary>
        public string Town = "";

        /// <summary>The name shown to players.</summary>
        public string Name = "";

        public float X;
        public float Y;
        public float Z;

        /// <summary>False when the position is not known (a bound giver whose object has not been found yet).</summary>
        public bool HasPosition = true;

        /// <summary>The quest sets that no mapping narrows (set by the server's directory of givers, never read from a packet): a quest that names one of them
        /// (`Baker@set01`) is offered by any NPC of that job, wherever it stands, whatever town or set the NPC is in. Null: none (the engine's own tests).
        /// Matched without regard to case. Changed from VALtimaOnline (2026-12-14, "unmapped means everywhere").</summary>
        internal System.Collections.Generic.HashSet<string> OpenSets;

        public NpcInfo Clone() => (NpcInfo)MemberwiseClone();

        public override string ToString() => $"{Id} ({Role}@{Town})";
    }

    // One document of quest definitions that does not come from a file under the quest folders. The reload asks QuestHooks.ExtraDocuments
    // for these: the lead plugs the KG live folder in there. Layer decides who wins a duplicate id: a higher layer replaces a lower one.
    public sealed class QuestSource
    {
        /// <summary>What diagnostics call this document (a path, or "kg/Quests/x.cfg").</summary>
        public string Name;

        /// <summary>The JSON text.</summary>
        public string Text;

        /// <summary>0 = shipped with the mod, 1 = the server's own files (the default for anything extra).</summary>
        public int Layer = 1;

        public QuestSource()
        {
        }

        public QuestSource(string name, string text, int layer = 1)
        {
            Name = name;
            Text = text;
            Layer = layer;
        }
    }
}
