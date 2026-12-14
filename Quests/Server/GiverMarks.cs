using System;
using System.Collections.Generic;
using System.Text;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Server
{
    // WHAT A GIVER HAS FOR ONE PLAYER, as the server works it out and tells that player's game (QuestingQuestAPI.MarkFor, HasWork, HoverLine, UseVerb).
    //
    // WHERE IT RUNS, WHO DECIDES. The SERVER works it out from the player's own record and the givers it knows; the client only keeps the last table it was
    // sent and answers lookups from it. A client can therefore never say "this giver has work for me": the table is the server's word, and the server
    // checks every request again (the book's reach and eligibility rules) whatever the table said.
    internal static class GiverKind
    {
        internal const byte None = 0;
        internal const byte Offer = 1;       // something this player may take here now
        internal const byte Ready = 2;       // a quest this player can hand in here
        internal const byte Progress = 3;    // a quest taken from or to be handed in here, not yet done
        internal const byte Talk = 4;        // a quest of this player's asks them to speak with this person

        /// <summary>The API's mark number (QuestingQuestAPI.MarkNone .. MarkInProgress): 0 none, 1 offer, 2 ready, 3 in progress. A person a quest sent the player to
        /// speak with shows as "ready": there is something to finish there, and the drawer's three shapes have no fourth.</summary>
        internal static int Mark(byte kind)
        {
            switch (kind)
            {
                case Offer: return 1;
                case Ready:
                case Talk: return 2;
                case Progress: return 3;
                default: return 0;
            }
        }

        /// <summary>Whether a giver of this kind has anything for the player at all: the use key should open its dialog.</summary>
        internal static bool HasWork(byte kind) => kind >= Offer && kind <= Talk;
    }

    internal sealed class MarkEntry
    {
        internal string Id = "";
        internal byte Kind;

        /// <summary>A marked object's own ZDO id, so the client can tell which placed object is this giver (a registered person needs none: its own mod names it).</summary>
        internal bool HasZdo;
        internal long ZdoUser;
        internal uint ZdoId;
    }

    internal sealed class MarkTable
    {
        internal static readonly MarkTable Empty = new MarkTable(new List<MarkEntry>());

        internal readonly List<MarkEntry> Entries;
        internal readonly string Signature;

        internal MarkTable(List<MarkEntry> entries)
        {
            Entries = entries ?? new List<MarkEntry>();
            Signature = SignatureOf(Entries);
        }

        /// <summary>The signature of a table nobody was ever sent: an empty one. A table equal to it is not worth a frame.</summary>
        internal static readonly string EmptySignature = SignatureOf(new List<MarkEntry>());

        internal static string SignatureOf(List<MarkEntry> entries)
        {
            var sb = new StringBuilder(entries.Count * 24);
            foreach (MarkEntry e in entries)
            {
                sb.Append(e.Id).Append('|').Append(e.Kind);
                if (e.HasZdo) sb.Append('|').Append(e.ZdoUser).Append('/').Append(e.ZdoId);
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }

    // What a book that can say what its givers have for a player offers the channel (a book that cannot, the test book, offers nothing and no frame is sent).
    internal interface IGiverMarkSource
    {
        /// <summary>This player's table, or null when the player is unknown. Cheap to call often: the book keeps the last answer until something that could change it moved.</summary>
        MarkTable MarksFor(string player);
    }

    internal static class GiverMarks
    {
        /// <summary>The most entries one frame carries (a frame is one reliable message; a thousand givers with work for one player is far past any real world).</summary>
        internal const int MaxEntries = 1024;

        /// <summary>The server's table for one character: for every person who gives or takes in a quest, what that person has for this character. People with
        /// nothing are left out. In the order Ready, Talk, Offer, Progress, the first that fits (the mark that is drawn is the one that matters most).</summary>
        internal static List<MarkEntry> Compute(Catalog catalog, CharacterRecord c, IEnumerable<NpcInfo> npcs, IFacts facts, DateTime now, QuestStore store)
        {
            var list = new List<MarkEntry>();
            if (catalog == null || c == null || npcs == null) return list;

            // what this character has in hand, worked out once and not per person
            var ready = new List<QuestDef>();
            var inProgress = new List<QuestDef>();
            var talks = new List<ObjectiveDef>();
            foreach (ActiveQuest a in c.Active.Values)
            {
                QuestDef q = catalog.Find(a.Id);
                if (q == null || !q.Enabled) continue;
                if (a.Ready) ready.Add(q);
                else inProgress.Add(q);
                foreach (ObjectiveDef o in q.Objectives)
                    if (o.Kind == ObjectiveKind.Talk && !Progress.IsMet(o, a)) talks.Add(o);
            }

            var offers = new List<QuestDef>();
            foreach (QuestDef q in catalog.Quests)
                if (q.Enabled && catalog.Find(q.Id) == q && Eligibility.Check(catalog, q, c, facts, now).State == OfferState.Offer) offers.Add(q);

            var chain = new List<ChainOffer>();
            foreach (ChainOffer co in c.ChainOffers)
            {
                QuestDef q = catalog.Find(co.QuestId);
                if (q != null && q.Enabled && !string.IsNullOrEmpty(co.AtGiver) && Eligibility.Check(catalog, q, c, facts, now).State == OfferState.Offer) chain.Add(co);
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (NpcInfo npc in npcs)
            {
                if (npc == null || string.IsNullOrEmpty(npc.Id) || npc.Id.Length > QuestRules.MaxIdLength || !seen.Add(npc.Id)) continue;
                byte kind = GiverKind.None;

                foreach (QuestDef q in ready)
                    if (catalog.TakesInAt(q, npc)) { kind = GiverKind.Ready; break; }
                if (kind == GiverKind.None)
                    foreach (ObjectiveDef o in talks)
                        if (catalog.TargetMatches(o.Target, npc)) { kind = GiverKind.Talk; break; }
                if (kind == GiverKind.None)
                    foreach (QuestDef q in offers)
                        if (catalog.OffersFrom(q, npc)) { kind = GiverKind.Offer; break; }
                if (kind == GiverKind.None)
                    foreach (ChainOffer co in chain)
                        if (catalog.NpcMatchesAny(npc, new[] { co.AtGiver })) { kind = GiverKind.Offer; break; }
                if (kind == GiverKind.None)
                    foreach (QuestDef q in inProgress)
                        if (catalog.OffersFrom(q, npc) || catalog.TakesInAt(q, npc)) { kind = GiverKind.Progress; break; }
                if (kind == GiverKind.None) continue;

                var e = new MarkEntry { Id = npc.Id, Kind = kind };
                if (store != null && store.BoundGivers.TryGetValue(npc.Id, out BoundGiver b) && (b.ZdoUser != 0 || b.ZdoId != 0))
                {
                    e.HasZdo = true;
                    e.ZdoUser = b.ZdoUser;
                    e.ZdoId = b.ZdoId;
                }
                list.Add(e);
            }
            list.Sort((x, y) => string.CompareOrdinal(x.Id, y.Id));
            return list;
        }

        /// <summary>Keeps the MaxEntries nearest to the player when there are more (the ones far away cannot be drawn anyway), or the first by id when the place is not known.</summary>
        internal static List<MarkEntry> Cap(List<MarkEntry> list, Func<string, Position?> placeOf, Position? player)
        {
            if (list.Count <= MaxEntries) return list;
            var scored = new List<KeyValuePair<float, MarkEntry>>(list.Count);
            foreach (MarkEntry e in list)
            {
                float d = float.MaxValue;
                Position? at = player != null ? placeOf?.Invoke(e.Id) : null;
                if (at != null)
                {
                    float dx = at.Value.X - player.Value.X, dz = at.Value.Z - player.Value.Z;
                    d = dx * dx + dz * dz;
                }
                scored.Add(new KeyValuePair<float, MarkEntry>(d, e));
            }
            scored.Sort((a, b) => a.Key != b.Key ? a.Key.CompareTo(b.Key) : string.CompareOrdinal(a.Value.Id, b.Value.Id));
            var kept = new List<MarkEntry>(MaxEntries);
            for (int i = 0; i < MaxEntries; i++) kept.Add(scored[i].Value);
            kept.Sort((x, y) => string.CompareOrdinal(x.Id, y.Id));
            return kept;
        }
    }

    // THE RANGE CHECK (the owner's hard rule 3, and the last open item in EngineQuestBook's old header): a player may open a giver's dialog, accept at it
    // and hand in at it only when the SERVER places the player near the giver, both places as the server's own tables know them. No number a client sends
    // is used (the request carries a giver id and nothing else).
    internal enum ReachVerdict
    {
        Ok,
        PlayerPlaceUnknown,
        GiverPlaceUnknown,
        TooFar
    }

    internal static class GiverReach
    {
        /// <summary>Default: how close, in metres on the ground, a player must be. The game lets a player interact with something up to 5 m from the eyes
        /// (Player.m_maxInteractDistance, assembly_valheim Player.cs:173, 4292: the check is the hover ray's hit point from the eye); 3 m more are slack
        /// for lag, as the Peons &amp; Peasants worker asked (docs\QUESTINGQUEST-API.md section 12, point B). A giver's own body adds half a metre. 8 m.</summary>
        internal const float DefaultRange = 8f;
        internal const float MinRange = 3f;
        internal const float MaxRange = 30f;

        /// <summary>The distance is measured on the ground (x and z): a giver's post may sit at a height its mod only estimated, and a player on a roof of a house is
        /// still near the person below. The game's own 5 m ray does the height.</summary>
        internal static ReachVerdict Check(Position? player, Position? giver, float range)
        {
            if (player == null) return ReachVerdict.PlayerPlaceUnknown;
            if (giver == null) return ReachVerdict.GiverPlaceUnknown;
            float dx = player.Value.X - giver.Value.X, dz = player.Value.Z - giver.Value.Z;
            return dx * dx + dz * dz <= range * range ? ReachVerdict.Ok : ReachVerdict.TooFar;
        }

        internal static string Why(ReachVerdict v)
        {
            switch (v)
            {
                case ReachVerdict.PlayerPlaceUnknown: return "the server cannot place this player";
                case ReachVerdict.GiverPlaceUnknown: return "the server does not know where this giver stands";
                case ReachVerdict.TooFar: return "too far from the giver";
                default: return "";
            }
        }
    }
}
