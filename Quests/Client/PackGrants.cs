using System;
using System.Globalization;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Client
{
    internal enum GrantResult
    {
        /// <summary>It had not been applied: it was applied now and the id is recorded.</summary>
        Applied,

        /// <summary>The id was already recorded: nothing was done.</summary>
        Repeat,

        /// <summary>It could not be applied (no id to record it under, or the game was not ready): nothing recorded, the server sends it again.</summary>
        NotNow
    }

    // THE APPLIED-GRANT LEDGER AS THE PACK USES IT, with no game. The ids live in the character's own save (PlayerPack keeps the
    // text in Player.m_customData under QuestMod key DataKey); ClientLedger (Quests/Engine/State/ClientLedger.cs) is the list
    // itself: ids in the order they were applied, at most MaxIds of them, the oldest dropped first.
    //
    // WHY THE BOUND IS SAFE (500 ids kept, the server drops unacknowledged grants past 200: GrantLedger.MaxUnacked). The server
    // resends a grant only while it still holds it, and it holds at most the 200 newest it made for a character. For the client
    // to have forgotten a grant the server may still resend, 500 other grants must have been applied after it; but the server
    // makes them in order, so those 500 are newer than it, and the server dropped it as soon as 200 newer ones existed. The one
    // case left is a character that applies 500 grants in OTHER worlds (ids of all worlds share the 500) before one lost
    // acknowledgement is resent; that is accepted, it needs a server that was silent through all of it.
    internal static class PackGrants
    {
        // Neutral on purpose, like QuestPins.DataKey: the mod's name is not in it, so a rename loses nobody's ids.
        internal const string DataKey = "questmod.grants.applied";

        // The server numbers a character's grants from 1 in each world ("g-000001"), so the same id comes from two worlds. The id is
        // kept with the world it came in, or a character that came from another world would lose the first rewards of this one.
        // A comma would split one id into two when the text is read back, so it never gets through.
        internal static string ScopedId(long worldUid, string grantId)
        {
            if (string.IsNullOrEmpty(grantId)) return "";
            return worldUid.ToString("x", CultureInfo.InvariantCulture) + ":" + grantId.Replace(',', '_');
        }

        // One grant, once. `apply` does the work (true: it could be done now) and is not called for an id the ledger has.
        // The id is recorded only after `apply` said true, so a grant that could not be applied is applied on the next send.
        internal static GrantResult Once(ClientLedger ledger, string scopedId, Func<bool> apply)
        {
            if (ledger == null || string.IsNullOrEmpty(scopedId)) return GrantResult.NotNow;
            if (ledger.Has(scopedId)) return GrantResult.Repeat;
            bool done;
            try
            {
                done = apply();
            }
            catch (Exception)
            {
                done = false;
            }
            if (!done) return GrantResult.NotNow;
            ledger.MarkApplied(scopedId);
            return GrantResult.Applied;
        }
    }
}
