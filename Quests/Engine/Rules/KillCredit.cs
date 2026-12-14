// Came from VALtimaOnline, Quests/Core/Rules/KillCredit.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    internal struct Position
    {
        internal float X;
        internal float Y;
        internal float Z;

        internal Position(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        internal float DistanceTo(Position other)
        {
            float dx = X - other.X, dy = Y - other.Y, dz = Z - other.Z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        // Valheim's ground plane: height is left out, so a player on a cliff above the creature is still next to it.
        internal float FlatDistanceTo(Position other)
        {
            float dx = X - other.X, dz = Z - other.Z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }
    }

    // WHO GETS THE CREDIT FOR A KILL. Valheim's own rule (the creature's owner keeps a flag per player who damaged it, for its whole life) says who
    // attacked; this decides who is credited: each attacker who is online and within the radius of the death, plus the members of their party within
    // the party radius (Groups: the user's answer, "kill credit goes to every attacker plus their group"). Pure: the server hands over where each
    // peer is, so a test can put two attackers and a party on a map.
    internal static class KillCredit
    {
        // peer ids, in the order they were found, each at most once
        internal static List<long> Resolve(IEnumerable<long> attackers, Func<long, IEnumerable<long>> partyOf, Func<long, Position?> positionOf,
            Position site, float attackerRadius, float partyRadius)
        {
            var credited = new List<long>();
            var seen = new HashSet<long>();
            foreach (long attacker in attackers)
            {
                Position? where = positionOf(attacker);
                if (where == null || where.Value.FlatDistanceTo(site) > attackerRadius) continue;
                if (seen.Add(attacker)) credited.Add(attacker);

                IEnumerable<long> party = null;
                try
                {
                    party = partyOf?.Invoke(attacker);
                }
                catch (Exception)
                {
                    // a broken party provider must not cost the attacker their own credit
                }
                if (party == null) continue;
                foreach (long member in party)
                {
                    if (seen.Contains(member)) continue;
                    Position? at = positionOf(member);
                    if (at == null || at.Value.FlatDistanceTo(site) > partyRadius) continue;
                    seen.Add(member);
                    credited.Add(member);
                }
            }
            return credited;
        }
    }
}
