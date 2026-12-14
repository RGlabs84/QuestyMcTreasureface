// Came from VALtimaOnline, Quests/Core/Model/GiverDef.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // How a giver answers a talk: a list of everything it can offer (the default), or a single offer, one random eligible quest per talk.
    // The user's answer on the sheet (Q1, 2026-10-06): a list, with the single offer where it fits, so any giver can be switched.
    internal enum OfferMode
    {
        List,
        Random
    }

    // A named binding between quests and NPCs. A quest says `giver: meadowstead_herald`; the giver says which NPCs that is: one NPC by id, or every NPC
    // of a role ("Herald@meadowstead": so every Herald in Meadowstead offers the quest). A giver can also list the quests it
    // offers (`offers:`), which is how a KG profile arrives.
    internal sealed class GiverDef
    {
        internal string Id;
        internal SourcePos Pos;
        internal string Name;
        internal string NothingText;
        internal OfferMode Offer = OfferMode.List;
        internal List<string> Npcs = new List<string>();
        internal List<RoleRef> Roles = new List<RoleRef>();
        internal List<string> Offers = new List<string>();

        /// <summary>The giver has no NPC yet (a KG import writes `npc: TODO`): it offers nothing anywhere until it is bound.</summary>
        internal bool Unbound;

        internal bool IsBound => !Unbound && (Npcs.Count > 0 || Roles.Count > 0);

        internal bool Matches(NpcInfo npc)
        {
            if (npc == null || !IsBound) return false;
            foreach (string id in Npcs)
                if (string.Equals(id, npc.Id, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (RoleRef r in Roles)
                if (r.Matches(npc)) return true;
            return false;
        }

        // The name shown for "who gave this quest" when no NPC name is at hand.
        internal string DisplayName()
        {
            if (!string.IsNullOrEmpty(Name)) return Name;
            if (Roles.Count > 0) return Roles[0].ToString();
            if (Npcs.Count > 0) return Npcs[0];
            return Id;
        }
    }
}
