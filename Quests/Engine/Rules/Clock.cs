// Came from VALtimaOnline, Quests/Core/Rules/Clock.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // TIME AND CHANCE, as things a test can hold still. Quest timers run on REAL time (the user's answer Q2, 2026-10-06): the world clock stands
    // still on an empty dedicated server and jumps when players sleep, so a repeat or a time limit counted in game time would be wrong either way.
    internal interface IClock
    {
        DateTime UtcNow { get; }
    }

    internal sealed class SystemClock : IClock
    {
        internal static readonly SystemClock Instance = new SystemClock();

        public DateTime UtcNow => DateTime.UtcNow;
    }

    internal interface IRandom
    {
        /// <summary>A number from 0 (included) to 1 (excluded).</summary>
        double NextDouble();

        /// <summary>A whole number from 0 to <paramref name="maxExclusive"/> - 1.</summary>
        int Next(int maxExclusive);
    }

    internal sealed class SystemRandom : IRandom
    {
        private readonly Random _random = new Random(Guid.NewGuid().GetHashCode());

        public double NextDouble() => _random.NextDouble();

        public int Next(int maxExclusive) => maxExclusive <= 1 ? 0 : _random.Next(maxExclusive);
    }

    // What the engine can ask about the player and the world that the store does not hold. The server knows the world's keys; a player's skills,
    // player keys and item counts are facts the player's game reports (self-declared, like titles, and not built in the first slice). A fact that
    // is not known is null, and a requirement that needs it does not pass.
    internal interface IFacts
    {
        bool? WorldKey(string key);

        int? SkillLevel(string skill);

        bool? PlayerKey(string key);

        int? ItemCount(string prefab);

        /// <summary>The current season's name, lower case, or null.</summary>
        string Season { get; }
    }

    internal sealed class NoFacts : IFacts
    {
        internal static readonly NoFacts Instance = new NoFacts();

        public bool? WorldKey(string key) => null;
        public int? SkillLevel(string skill) => null;
        public bool? PlayerKey(string key) => null;
        public int? ItemCount(string prefab) => null;
        public string Season => null;
    }

    // WHEN A FINISHED QUEST CAN BE TAKEN AGAIN. A one-time quest never can. A repeatable one can once its delay has passed since the LAST completion;
    // it is worked out from the quest's current definition, so an author who changes `never` to `{ after: 1h }` reopens the quest for everyone who
    // finished it, and the reverse closes it.
    internal enum RepeatState
    {
        NeverDone,
        Available,
        Waiting,
        Closed
    }

    internal static class Repeats
    {
        internal static RepeatState StateOf(QuestDef quest, DoneRecord done, DateTime now, out int secondsLeft)
        {
            secondsLeft = 0;
            if (done == null || done.Count <= 0) return RepeatState.NeverDone;
            if (quest.Repeat.Never) return RepeatState.Closed;
            DateTime next = done.LastUtc.AddSeconds(quest.Repeat.AfterSeconds);
            if (now >= next) return RepeatState.Available;
            double left = (next - now).TotalSeconds;
            secondsLeft = left > int.MaxValue ? int.MaxValue : (int)Math.Ceiling(left);
            return RepeatState.Waiting;
        }

        // The moment recorded when a quest is completed, for `vq status` (the live definition decides, see above).
        internal static DateTime? NextAvailable(QuestDef quest, DateTime completedUtc) =>
            quest.Repeat.Never ? (DateTime?)null : completedUtc.AddSeconds(quest.Repeat.AfterSeconds);
    }
}
