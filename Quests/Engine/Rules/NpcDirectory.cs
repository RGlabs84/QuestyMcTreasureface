// Came from VALtimaOnline, Quests/Core/Rules/NpcDirectory.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // WHO THE NPCS ARE, for the quest rules: the compiled NPC list the NPC module hands over (every NPC of the world with its id, role, town, name
    // and place, known even where its zone was never generated), plus the givers an admin bound to placed objects (QuestStore.BoundGivers). The
    // server looks an NPC up here by the id a client names, and asks where it stands to decide whether the player is close enough.
    internal sealed class NpcDirectory
    {
        private readonly QuestStore _store;

        /// <summary>The compiled list (QuestNpcLink.CompiledNpcs). Empty until an NPC module is wired in.</summary>
        internal Func<IEnumerable<NpcInfo>> Compiled = () => new NpcInfo[0];

        /// <summary>Where an NPC stands now, when it exists in the world (it may wander a little). Null: not known, use the compiled place.</summary>
        internal Func<string, Position?> LivePosition = id => null;

        /// <summary>Where a bound object stands now (its ZDO), or null when it is not loaded: the place it was bound at is used.</summary>
        internal Func<BoundGiver, Position?> BoundPosition = b => null;

        /// <summary>The quest sets nothing maps (GiverDirectory.OpenSets): a marked object counts as standing in each of them, as a registered person does (NpcInfo.OpenSets).
        /// Null: none (the engine's own tests).</summary>
        internal Func<HashSet<string>> OpenSets = () => null;

        /// <summary>The quest set the set map gives a place on the ground (GiverDirectory.SetAt: a town-less person standing there), or null for none. Null always: none (the engine's own tests).</summary>
        internal Func<float, float, string> SetAt = (x, z) => null;

        private NpcInfo Bound(BoundGiver b)
        {
            NpcInfo n = b.ToNpc();
            n.OpenSets = OpenSets();
            // A marked object bound with NO town counts as standing in the area its place falls in, as a registered person placed by hand does: its set is the one the set map
            // gives that place (a registered area or a quest-sets.json area, the smallest circle that holds it), "" when none does. Where it stands now is its ZDO's place when
            // that is loaded and believable (BoundPosition), else where it was bound. A giver bound to an EXPLICIT town keeps that town: the admin's binding wins, wherever it stands.
            if (string.IsNullOrEmpty(b.Town) || b.Town == "-")
            {
                float x = b.X, z = b.Z;
                try
                {
                    Position? live = BoundPosition(b);
                    if (live != null) { x = live.Value.X; z = live.Value.Z; }
                    n.Town = SetAt(x, z) ?? "";
                }
                catch (Exception)
                {
                    n.Town = "";   // a lookup that fails must not stop a quest: the giver has no set, as before
                }
            }
            return n;
        }

        internal NpcDirectory(QuestStore store)
        {
            _store = store;
        }

        internal NpcInfo Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (NpcInfo n in Compiled())
                if (string.Equals(n.Id, id, StringComparison.OrdinalIgnoreCase)) return n;
            if (_store != null && _store.BoundGivers.TryGetValue(id, out BoundGiver b)) return Bound(b);
            return null;
        }

        internal IEnumerable<NpcInfo> All()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (NpcInfo n in Compiled())
                if (n != null && !string.IsNullOrEmpty(n.Id) && seen.Add(n.Id)) yield return n;
            if (_store == null) yield break;
            foreach (BoundGiver b in _store.BoundGivers.Values)
                if (seen.Add(b.NpcId)) yield return Bound(b);
        }

        internal string NameOf(string id)
        {
            NpcInfo n = Find(id);
            return n == null || string.IsNullOrEmpty(n.Name) ? id ?? "" : n.Name;
        }

        // Where the NPC stands: its live place, else the compiled one. Null when neither is known.
        internal Position? PositionOf(NpcInfo npc)
        {
            if (npc == null) return null;
            Position? live = null;
            try
            {
                if (_store != null && _store.BoundGivers.TryGetValue(npc.Id, out BoundGiver b)) live = BoundPosition(b);
                else live = LivePosition(npc.Id);
            }
            catch (Exception)
            {
                // a lookup that fails must not stop a quest: the compiled place is the fallback
            }
            if (live != null) return live;
            return npc.HasPosition ? new Position(npc.X, npc.Y, npc.Z) : (Position?)null;
        }

        // The NPC module's list is the whole truth only when it says so (QuestNpcLink.NpcListIsComplete).
        internal bool HasCompiled
        {
            get
            {
                foreach (NpcInfo n in Compiled())
                    if (n != null) return true;
                return false;
            }
        }
    }
}
