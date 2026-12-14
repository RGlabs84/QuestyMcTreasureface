using System.Collections.Generic;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests
{
    // THE PLAYER'S OWN PACK, as the quest system touches it (milestone 2, slice 2). The shared contract between the channel's
    // client half (ServerQuestSource, which receives a take request or a grant from the server) and the pack code (which does
    // the work on the local player's inventory). Fixed here first so the two halves can be written apart.
    //
    // WHY ON THE CLIENT. In Valheim a player's inventory lives on that player's machine and is saved with the character there
    // (libs-Tools facts and SURVEY.md part 2): a server can neither read nor move it. So the server DECIDES (which items a
    // hand-in takes, which reward is owed) and the client only DOES the work on its own pack, and says no when it cannot.
    // Everything the server decides is final; nothing here decides anything.
    internal interface IQuestPack
    {
        // How many of an item prefab the local player carries, counting stacks of at least `quality` (exactly `quality`
        // when `exact`). 0 with no player or an unknown prefab.
        int Count(string prefab, int quality, bool exact);

        // Step two of the two-step hand-in. Every line is checked first; then all are taken, or none. A line with Keep is
        // only checked, never taken. When `mayGive` is not null, the worst case of the reward must also fit, or nothing is
        // taken. False with a reason in the player's own language (a 9L token's text) when it cannot be done.
        bool TryTake(IList<GrantLine> takes, IList<GrantLine> mayGive, out string reason);

        // Applies one grant ONCE: the ids applied are kept with the character, so a grant sent again (the server resends
        // until it hears an acknowledgement) does nothing the second time and still answers true. False only when it could
        // not be applied at all (no character yet): the server then sends it again later.
        bool Apply(Grant grant, out string reason);

        bool WasApplied(string grantId);
    }

    internal static class QuestPacks
    {
        // Set by Plugin on a client once the pack code exists; a dedicated server keeps NoPack (it has no player's pack).
        internal static IQuestPack Current = NoPack.Instance;
    }

    internal sealed class NoPack : IQuestPack
    {
        internal static readonly NoPack Instance = new NoPack();

        public int Count(string prefab, int quality, bool exact) => 0;

        public bool TryTake(IList<GrantLine> takes, IList<GrantLine> mayGive, out string reason)
        {
            reason = "qst_pack_none";
            return false;
        }

        public bool Apply(Grant grant, out string reason)
        {
            reason = "qst_pack_none";
            return false;
        }

        public bool WasApplied(string grantId) => false;
    }
}
