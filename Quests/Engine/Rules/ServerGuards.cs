// Came from VALtimaOnline, Quests/Core/Rules/ServerGuards.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // THE SERVER'S SANITY CHECKS ON WHAT CLIENTS REPORT (design section 7), as pure rules. A modified client could send anything; these bound what a
    // false report can buy: a kill is counted once per creature, at a believable rate, and a player must be close to the NPC they say they are
    // talking to. Nothing here bans anyone: a refused report is counted per character and shown by `vq status <player>`.
    internal sealed class KillRateLimiter
    {
        private readonly int _max;
        private readonly TimeSpan _window;

        internal KillRateLimiter(int maxKills, double windowSeconds)
        {
            _max = maxKills;
            _window = TimeSpan.FromSeconds(windowSeconds);
        }

        // Records one kill for this character and says whether it is within the rate.
        internal bool Allow(CharacterRecord c, DateTime now)
        {
            Queue<DateTime> q = c.RecentKills;
            while (q.Count > 0 && now - q.Peek() > _window) q.Dequeue();
            if (q.Count >= _max) return false;
            q.Enqueue(now);
            return true;
        }
    }

    // A creature dies once: a second report of the same one (a resend, a second client that also thinks it owned it) is not counted again.
    internal sealed class KillDeduper
    {
        private readonly TimeSpan _keep;
        private readonly Dictionary<string, DateTime> _seen = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        private DateTime _lastSweep;

        internal KillDeduper(double keepSeconds)
        {
            _keep = TimeSpan.FromSeconds(keepSeconds);
        }

        // True the first time this creature is reported within the window.
        internal bool First(long zdoUser, uint zdoId, DateTime now)
        {
            if (now - _lastSweep > _keep)
            {
                _lastSweep = now;
                var old = new List<string>();
                foreach (var kv in _seen)
                    if (now - kv.Value > _keep) old.Add(kv.Key);
                foreach (string k in old) _seen.Remove(k);
            }
            string key = zdoUser.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + zdoId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (_seen.TryGetValue(key, out DateTime at) && now - at <= _keep) return false;
            _seen[key] = now;
            return true;
        }

        internal int Count => _seen.Count;
    }

    internal static class Proximity
    {
        // On the ground plane: a player on the first floor of a house is next to the NPC on the ground floor.
        internal static bool Within(Position a, Position b, float meters) => a.FlatDistanceTo(b) <= meters;
    }
}
