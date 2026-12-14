using System;
using System.Collections.Generic;
using System.Globalization;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Server
{
    // WHO IS CREDITED FOR A KILL, DECIDED BY THE SERVER, WITH NO GAME IN IT (milestone 3, owner's answer q07 "old-plus-death").
    //
    // THE OLD WAY (VALtimaOnline, SURVEY.md part 2, "How kills were counted"): the machine that owns a creature sees it die
    // (Character.OnDeath runs only there) and reports "this creature died, these players hit it"; the server checks the report
    // against its OWN copy of the creature, and credits every player the server places near the death.
    // PLUS DEATH (the owner's addition, PLAN.md milestone 3): the server counts the kill only once it has SEEN the creature go.
    // The old check accepted a creature whose ZDO still existed, so a modified client that owned a live creature could report it.
    // Here a report for a creature that is still there WAITS (Limits.WaitSeconds) and is then dropped; only a creature the server saw
    // destroyed is counted.
    //
    // WHAT THE REPORT IS WORTH. It is a POINTER, not evidence. The server reads everything that counts from its own copy of the
    // creature (IKillWorld.Look): what it is, where it was, who owned it, and who hit it (vanilla's own per-player flags on the
    // creature's ZDO, which the owner syncs while the fight goes on). From the report it takes only the creature's id (to find its own
    // copy), the prefab name (which must agree with the server's copy), and one thing it cannot see for itself: the REPORTER's own
    // claim "I hit it" (a one-hit kill never syncs its flag before the creature is destroyed). That claim credits the reporter and
    // nobody else. Another player named in a report gets nothing from the report: they are credited only when the SERVER's own copy
    // shows their flag. The reporter's connection is the only identity used (the key QuestServer made from the socket), never a field.
    //
    // Pure on purpose: the game is behind IKillWorld, so the offline rig (tools/quest-offline/KillTests.cs, group X) puts creatures and
    // players on a map and drives every decision.

    internal static class KillRules
    {
        // The reporter must own the creature, or stand within this many metres of where it was (flat distance). The old mod's number.
        // A reporter that does not own the creature must stand within this many metres of it (LordsLadies' report-don't-trust rule:
        // libs-Tools\IMPLEMENTATIONS\LordsLadies.md:74-75, "rejects a reporter more than 400 m away").
        public const float ReporterNearMeters = 400f;

        // A death the server saw stays answerable this long: a report that arrives after the destroy is still counted inside it.
        public const double DeathStaysAnswerableSeconds = 15.0;

        // A case (one creature) is remembered this long, so a second report of it counts once.
        public const double RememberSeconds = 60.0;

        // At most this many creatures wait at once, whoever reports them.
        public const int MaxWaiting = 256;

        // The settings' defaults and bounds (QuestConfig: Kill Credit Range, Kill Wait Seconds; both server-owned).
        // 100 m, as BlightedHeart counts the players at a death (BlightedHeart\BlightedWorldHeartAI.cs:299-305, GetPlayersInRange(..., 100f))
        // and LordsLadies' Kill Credit Radius (libs-Tools\IMPLEMENTATIONS\LordsLadies.md:74-75): the owner's "like BWH", 2026-12-13.
        public const float DefaultRange = 100f;
        public const double DefaultWait = 8.0;
        public const float PartyRangeMeters = 100f;

        public static string KeyOf(long zdoUser, uint zdoId) =>
            zdoUser.ToString(CultureInfo.InvariantCulture) + ":" + zdoId.ToString(CultureInfo.InvariantCulture);
    }

    internal struct KillLimits
    {
        /// <summary>Metres, flat, from where the creature died to an attacker, for that attacker to be credited.</summary>
        public float Range;

        /// <summary>Seconds a report for a creature the server still sees waits to see it go.</summary>
        public double WaitSeconds;

        public static KillLimits Default => new KillLimits { Range = KillRules.DefaultRange, WaitSeconds = KillRules.DefaultWait };
    }

    /// <summary>The server's own copy of a creature: read from its ZDO while it lives, from a snapshot taken at the moment it was destroyed after.</summary>
    internal sealed class CreatureView
    {
        public bool Gone;
        public double GoneAt;               // the server's clock, when it saw the creature go (Gone only)
        public string Prefab = "";
        public int Stars;                   // the creature's level minus one
        public Position Site;
        public long OwnerPeer;              // the connection (peer uid) that owned it, 0 when none
        public List<string> Attackers = new List<string>();   // player keys whose "I hit it" flag the server's copy carries
    }

    /// <summary>A connected player as the server knows them from its own tables.</summary>
    internal sealed class PlayerView
    {
        public string Key = "";
        public string Name = "";
        public long Peer;                   // the connection's uid
        public long CharUser;               // the character's ZDOID, as the server's table says this peer owns it
        public uint CharId;
        public Position? At;                // where the character is (its ZDO, owner-checked); null when not known
    }

    internal interface IKillWorld
    {
        /// <summary>The creature with this id, or null when the server holds none and saw none go in the last DeathStaysAnswerableSeconds.</summary>
        CreatureView Look(long zdoUser, uint zdoId);

        /// <summary>The connected player with this key, or null.</summary>
        PlayerView Player(string key);

        /// <summary>Every connected player, with the place the SERVER has for them.</summary>
        IEnumerable<PlayerView> Online();
    }

    internal enum KillStatus
    {
        Refused,    // counts for nobody; Why says what the server checked and found wrong
        Waiting,    // the creature is still there: the report waits to see it go
        Counted     // the creature was seen gone; Credits (possibly none) are who it counts for
    }

    internal sealed class KillCreditEvent
    {
        public string Player = "";
        public string Prefab = "";
        public int Stars;
        public string Creature = "";
        public Position Site;   // where the creature died (the server's own copy of it): the treasure maps' drop of an unknown creature reads the biome here
    }

    internal sealed class KillVerdict
    {
        public KillStatus Status;
        public string Why = "";
        public readonly List<KillCreditEvent> Credits = new List<KillCreditEvent>();
    }

    internal sealed class KillTick
    {
        public readonly List<KillCreditEvent> Credits = new List<KillCreditEvent>();
        public readonly List<string> Dropped = new List<string>();
    }

    internal sealed class KillRegistry
    {
        private sealed class Case
        {
            public string Id;
            public long User;
            public uint Zdo;
            public double FirstAt;
            public double Deadline;
            public bool Settled;
            public bool Waiting;
            public readonly HashSet<string> Reporters = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> SelfClaims = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> Credited = new HashSet<string>(StringComparer.Ordinal);
        }

        private const string ServerReporter = "\0server";

        private readonly IKillWorld _world;
        private readonly Func<double> _now;
        private readonly Func<KillLimits> _limits;
        private readonly Dictionary<string, Case> _cases = new Dictionary<string, Case>(StringComparer.Ordinal);
        private int _waiting;

        /// <summary>The party hook (the old mod's QuestHooks.PartyOf): the keys of a player's party. Null is the default, "the player alone".</summary>
        public Func<string, IEnumerable<string>> PartyOf;

        /// <summary>How many creatures were counted, how many reports were refused, how many waiting reports were dropped (for the admin's eyes).</summary>
        public int CountedKills, RefusedKills, DroppedKills;

        public KillRegistry(IKillWorld world, Func<double> now, Func<KillLimits> limits = null)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _now = now ?? throw new ArgumentNullException(nameof(now));
            _limits = limits ?? (() => KillLimits.Default);
        }

        public int WaitingCount => _waiting;

        // ---- a report ------------------------------------------------------------------------------------------------------------

        /// <summary>One kill report. `reporter` is the key the CONNECTION made (never a field of the report); null is the server's own
        /// process (its own simulation owned the creature, so its own copy is complete and nothing needs claiming or checking of it).</summary>
        public KillVerdict Report(string reporter, KillReport k)
        {
            KillLimits lim = Sane(_limits());
            double now = _now();
            Prune(now);

            if (k == null || string.IsNullOrEmpty(k.Prefab) || k.Prefab.Length > QuestRules.MaxIdLength) return Refuse("an empty or oversized report");

            PlayerView who = null;
            if (reporter != null)
            {
                who = _world.Player(reporter);
                if (who == null) return Refuse("the reporter is not a connected player");
            }

            CreatureView c = _world.Look(k.ZdoUser, k.ZdoId);
            if (c == null) return Refuse("the server holds no such creature");
            if (!string.Equals(c.Prefab, k.Prefab, StringComparison.Ordinal)) return Refuse("that creature is not what the report says");

            // The reporter owned it, or stood near it.
            if (who != null)
            {
                bool owns = c.OwnerPeer != 0 && c.OwnerPeer == who.Peer;
                bool near = who.At != null && who.At.Value.FlatDistanceTo(c.Site) <= KillRules.ReporterNearMeters;
                if (!owns && !near) return Refuse("the reporter neither owns the creature nor is near it");
            }

            if (c.Gone && now - c.GoneAt > KillRules.DeathStaysAnswerableSeconds) return Refuse("too late: the creature went long before the report");

            string id = KillRules.KeyOf(k.ZdoUser, k.ZdoId);
            if (!_cases.TryGetValue(id, out Case cs))
            {
                if (_waiting >= KillRules.MaxWaiting) return Refuse("too many creatures are waiting to be seen going");
                cs = new Case { Id = id, User = k.ZdoUser, Zdo = k.ZdoId, FirstAt = now };
                _cases[id] = cs;
            }

            string token = reporter ?? ServerReporter;
            if (!cs.Reporters.Add(token)) return Refuse("this creature was already reported by this player");
            if (who != null && ClaimsSelf(who, k)) cs.SelfClaims.Add(reporter);

            if (c.Gone)
            {
                if (cs.Waiting) { cs.Waiting = false; _waiting--; }
                return Done(Settle(cs, c, lim));
            }

            // Still there: wait to see it go. A second report of a creature already waiting adds its claim and keeps the first deadline.
            if (!cs.Waiting)
            {
                cs.Waiting = true;
                cs.Deadline = now + lim.WaitSeconds;
                _waiting++;
            }
            return new KillVerdict { Status = KillStatus.Waiting, Why = "the creature is still there; waiting to see it go" };
        }

        /// <summary>Called often by whoever holds the registry: every waiting creature the server has now seen go is settled; one that is
        /// still there when its wait ends is dropped, and counts for nobody.</summary>
        public KillTick Tick()
        {
            var result = new KillTick();
            if (_waiting == 0) { Prune(_now()); return result; }

            KillLimits lim = Sane(_limits());
            double now = _now();
            foreach (Case cs in new List<Case>(_cases.Values))
            {
                if (!cs.Waiting) continue;
                CreatureView c = _world.Look(cs.User, cs.Zdo);
                if (c != null && c.Gone)
                {
                    cs.Waiting = false;
                    _waiting--;
                    result.Credits.AddRange(Settle(cs, c, lim));
                    CountedKills++;
                }
                else if (c == null)
                {
                    Drop(cs, "the creature vanished and the server never saw it die", result);
                }
                else if (now >= cs.Deadline)
                {
                    Drop(cs, $"the creature was still there {lim.WaitSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s after the report", result);
                }
            }
            Prune(now);
            return result;
        }

        public void Clear()
        {
            _cases.Clear();
            _waiting = 0;
        }

        // ---- the decisions -------------------------------------------------------------------------------------------------------

        // THE OWNER'S RULE (2026-12-13, "radius from death, configable"): a kill is counted for EVERY connected player the server places within
        // Kill Credit Range of where the creature died, hit or no hit (and their party, if a party hook is set), each at most once per creature.
        // Positions and the death are the server's own data, so no report can add or remove anyone: a report only says which creature to look
        // at. The attacker flags and the reporter's own claim are still gathered; with the radius rule they add nobody the radius leaves out.
        private List<KillCreditEvent> Settle(Case cs, CreatureView c, KillLimits lim)
        {
            cs.Settled = true;
            var candidates = new List<string>();
            foreach (PlayerView p in _world.Online())
                if (p != null && !string.IsNullOrEmpty(p.Key) && !cs.Credited.Contains(p.Key) && !candidates.Contains(p.Key)) candidates.Add(p.Key);
            foreach (string a in c.Attackers)
                if (!cs.Credited.Contains(a) && !candidates.Contains(a)) candidates.Add(a);
            foreach (string s in cs.SelfClaims)
                if (!cs.Credited.Contains(s) && !candidates.Contains(s)) candidates.Add(s);

            var events = new List<KillCreditEvent>();
            foreach (string player in Resolve(c, candidates, lim))
            {
                if (!cs.Credited.Add(player)) continue;
                events.Add(new KillCreditEvent { Player = player, Prefab = c.Prefab, Stars = c.Stars, Creature = cs.Id, Site = c.Site });
            }
            return events;
        }

        private List<string> Resolve(CreatureView c, List<string> candidates, KillLimits lim)
        {
            // The engine's own rule (KillCredit.Resolve) works on numbers; keys are mapped to numbers and back.
            var keys = new List<string>();
            var index = new Dictionary<string, long>(StringComparer.Ordinal);
            Func<string, long> idOf = k =>
            {
                if (!index.TryGetValue(k, out long i)) { i = keys.Count; keys.Add(k); index[k] = i; }
                return i;
            };

            var ids = new List<long>();
            foreach (string k in candidates) ids.Add(idOf(k));

            Func<long, IEnumerable<long>> party = null;
            if (PartyOf != null)
                party = id =>
                {
                    var members = new List<long>();
                    IEnumerable<string> found = PartyOf(keys[(int)id]);
                    if (found != null)
                        foreach (string m in found)
                            if (!string.IsNullOrEmpty(m)) members.Add(idOf(m));
                    return members;
                };

            List<long> credited = KillCredit.Resolve(ids, party, id => _world.Player(keys[(int)id])?.At, c.Site, lim.Range, KillRules.PartyRangeMeters);
            var result = new List<string>(credited.Count);
            foreach (long id in credited) result.Add(keys[(int)id]);
            return result;
        }

        // The reporter's claim "I hit it": an entry of the report that is THIS reporter, by the character the server's own table gives their
        // connection, or by their own name. An entry naming somebody else is not a claim of the reporter's, and credits nobody.
        private static bool ClaimsSelf(PlayerView who, KillReport k)
        {
            foreach (KillAttacker a in k.Attackers)
            {
                if (a == null) continue;
                if (who.CharId != 0 && a.CharacterId == who.CharId && a.CharacterUser == who.CharUser) return true;
                if (!string.IsNullOrEmpty(a.Name) && string.Equals(a.Name, who.Name, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private KillVerdict Refuse(string why)
        {
            RefusedKills++;
            return new KillVerdict { Status = KillStatus.Refused, Why = why };
        }

        private KillVerdict Done(List<KillCreditEvent> credits)
        {
            CountedKills++;
            var v = new KillVerdict { Status = KillStatus.Counted, Why = credits.Count == 0 ? "the creature was seen gone; nobody new is credited" : "" };
            v.Credits.AddRange(credits);
            return v;
        }

        private void Drop(Case cs, string why, KillTick into)
        {
            cs.Waiting = false;
            _waiting--;
            _cases.Remove(cs.Id);   // a later honest report of it (there is none: OnDeath runs once) is judged afresh
            DroppedKills++;
            into.Dropped.Add(why);
        }

        private void Prune(double now)
        {
            if (_cases.Count == 0) return;
            List<string> old = null;
            foreach (KeyValuePair<string, Case> kv in _cases)
                if (!kv.Value.Waiting && now - kv.Value.FirstAt > KillRules.RememberSeconds) (old ?? (old = new List<string>())).Add(kv.Key);
            if (old != null) foreach (string id in old) _cases.Remove(id);
        }

        private static KillLimits Sane(KillLimits l)
        {
            if (!(l.Range >= 1f)) l.Range = KillRules.DefaultRange;
            if (!(l.WaitSeconds >= 0.5)) l.WaitSeconds = KillRules.DefaultWait;
            return l;
        }
    }
}
