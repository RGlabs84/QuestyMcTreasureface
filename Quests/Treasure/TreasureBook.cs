using System;
using System.Collections.Generic;
using System.Globalization;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Treasure
{
    // THE TREASURE MAPS' STATE AND DECISIONS, WITH NO GAME IN IT (milestone 5). Everything that must not be a client's word is decided here, from the player key
    // the CONNECTION made (QuestServer) and from the server's own facts (ITreasureWorld); the offline rig (tools/quest-offline/TreasureTests.cs, group Z) drives
    // this class with a made-up island and a fake clock. TreasureGame.cs is the thin layer that brings the game's facts and carries out what is decided.
    //
    // WHAT A MAP IS. A record on the server: its level, its spot (chosen by the server from the world: TreasureSpots.cs) and the player it was given to. The ITEM in
    // the player's pack is only the map's picture (a clone of the game's deer hide, one prefab per level) and carries nothing: the spot is never in a client's
    // item. A map reaches a player the way every item does here, as a numbered grant the player's own pack applies (client-owned inventory); the book never
    // touches an inventory.
    //
    // THE PLAYER FLOW, each step a request the server checks against its own records:
    //   Read  ("I used a map of this level"): the server finds that player's own undug map of the level and answers with its spot. Another player's map is not found.
    //   Blow  ("I struck the ground here"): counted only when the SERVER places the player at the spot (its own position of them, not the report's), the map is
    //         theirs and undug, no chest stands there, and the blows come in the right rhythm. The last blow raises the chest and kills the map: one dig per map.
    //   Open  ("I use this chest"): the digger and their party only (the party hook: the player alone by default), not while a guardian lives,
    //         and within reach by the server's position. It is counted once; the loot is a numbered grant to the opener.
    internal enum IssueStatus { Ok, Off, NoHolder, Capped, NoSpot }

    internal enum BlowStatus { Ignored, Refused, Begun, Counted, Reset, Done }

    internal enum OpenStatus { Ok, Refused, NotDelivered }

    /// <summary>The settings, as plain data (QuestConfig fills one in each tick; the offline rig fills its own).</summary>
    internal sealed class TreasureSettings
    {
        internal bool Enabled = true;
        internal double DropPercent = 1.0;
        internal double BossDropPercent = 25.0;
        internal float DigDistance = 6f;
        internal int DigBlows = 6;
        internal double ChestMinutes = 180.0;
        internal double GuardianScale = 1.0;
        internal int LockToLevel = 6;
        internal double LootScale = 1.0;
        internal bool LootIdols = true;
        internal bool Log;
        internal readonly SpotLimits Spot = new SpotLimits();
    }

    /// <summary>A map the server made. Every fact about it is here and nowhere on a client.</summary>
    internal sealed class MapRecord
    {
        internal string Id = "";
        internal int Level;
        internal float X, Z;
        internal string Holder = "";      // the player key it was given to (made by the server from a connection)
        internal int Serial;
        internal bool Read;
        internal bool Dug;
        internal string DugBy = "";
        internal double IssuedAt;         // the world's clock, seconds
    }

    /// <summary>A chest the server raised (or an admin's test chest). The loot is not stored: it is rolled from Seed when the chest is opened.</summary>
    internal sealed class ChestRecord
    {
        internal string Id = "";
        internal int Level;
        internal float X, Y, Z;
        internal string Digger = "";      // the player key who dug it; empty: an admin's chest, anyone may open it
        internal string DiggerName = "";
        internal double RaisedAt;         // the world's clock, seconds
        internal bool Opened;
        internal double OpenedAt;
        internal ulong Seed;
    }

    /// <summary>The server's own facts, as the book needs them. The game layer implements it; the offline rig makes up an island.</summary>
    internal interface ITreasureWorld
    {
        /// <summary>Where the SERVER places this connected player, or null when it does not know (never the player's own report).</summary>
        Position? PlayerAt(string key);

        /// <summary>The spot chooser, with the world's terrain, start, buildings and places behind it.</summary>
        SpotResult FindSpot(int level, ulong seed, IList<SpotPoint> inUse);

        /// <summary>Makes the chest's object (and brings its guardians when it is up). False: nothing was made. May set chest.Y.</summary>
        bool RaiseChest(ChestRecord chest, int guardians);

        /// <summary>Removes a chest's object (a crumbled, opened or cleared chest).</summary>
        void RemoveChest(ChestRecord chest);

        /// <summary>True while one of the chest's guardians lives.</summary>
        bool GuardiansAlive(string chestId);

        /// <summary>Whether the game has this item (a loot line it lacks is passed over).</summary>
        bool ItemExists(string prefab);

        /// <summary>The map tier (1 to 7) of a creature the rules table does not know, and whether it is a boss; 0 when it drops nothing. Called only for such a creature.</summary>
        int TierOfUnknown(string prefab, Position site, out bool boss);
    }

    internal sealed class IssueResult
    {
        internal IssueStatus Status;
        internal int Level;
        internal MapRecord Map;
        internal SpotResult Search;
    }

    internal sealed class ReadResult
    {
        internal bool Ok;
        internal string Key = "";
        internal MapRecord Map;
    }

    internal sealed class BlowResult
    {
        internal BlowStatus Status;
        internal string Key = "";
        internal MapRecord Map;
        internal ChestRecord Chest;
        internal int Count, Need;
    }

    internal sealed class OpenResult
    {
        internal OpenStatus Status;
        internal string Key = "";
        internal ChestRecord Chest;
        internal List<LootLine> Loot;
        internal MapRecord Chain;
    }

    internal sealed class DropResult
    {
        internal bool Rolled;            // the creature could drop a map and the chance was rolled
        internal MapRecord Map;          // the map made, or null
        internal string Winner = "";     // who it was given to
        internal IssueResult Issue;
    }

    internal sealed class TreasureBook
    {
        // ---- the numbers that are not settings -------------------------------------------------------------------------------------------------
        internal const float PlayerReach = 10f;         // metres a blow may land beyond the digger's own place
        internal const float DigPause = 6f;             // seconds between two blows of one dig, at the most
        internal const float MinBlowGap = 0.5f;         // seconds between two counted blows of one dig, at the least
        internal const float DigStay = 3f;              // metres the digger may move during a dig
        internal const float OnTop = 1.5f;              // UO: the chest cannot be dug up from under the digger
        internal const float ChestClear = 3f;           // metres between two chests
        internal const float OpenReach = 8f;            // metres from the chest the opener may stand (the server's own position of them)
        // The chest is there at once (the owner's decision of 2026-12-14: the game's own buried-chest look, no rise); the guardians' delay is TreasureRules.GuardianDelaySeconds.
        internal const int MaxUndugPerHolder = 20;      // undug maps recorded for one player
        internal const int MapsPerWindow = 10;          // the most maps made for one player ...
        internal const double MapWindowSeconds = 600.0; // ... in this long (legitimate play makes one in a hundred kills)
        internal const int MaxRecords = 5000;           // maps kept; the oldest dug ones go first
        internal const double OpenedKeepSeconds = 600.0;
        internal const int MaxIdLength = 64;

        private sealed class Dig
        {
            internal int Count;
            internal double Last;
            internal float FromX, FromZ;
        }

        private readonly ITreasureWorld _world;
        private readonly Func<double> _now;
        private readonly IRandom _random;
        private readonly Dictionary<string, MapRecord> _maps = new Dictionary<string, MapRecord>(StringComparer.Ordinal);
        private readonly Dictionary<string, ChestRecord> _chests = new Dictionary<string, ChestRecord>(StringComparer.Ordinal);
        private readonly Dictionary<string, Dig> _digs = new Dictionary<string, Dig>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _active = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, Queue<double>> _issued = new Dictionary<string, Queue<double>>(StringComparer.Ordinal);
        private readonly Dictionary<string, double> _lastBlow = new Dictionary<string, double>(StringComparer.Ordinal);

        internal readonly TreasureSettings Settings;
        internal long WorldSeed;
        internal int Serial;

        /// <summary>The party hook: the keys of a player's party. Null is the default, "the player alone" (as the kill credit's).</summary>
        internal Func<string, IEnumerable<string>> PartyOf;

        /// <summary>Goes up whenever something the file keeps has changed; the session saves when it moved.</summary>
        internal long Revision { get; private set; }

        internal int MapCount => _maps.Count;
        internal int ChestCount => _chests.Count;
        internal IEnumerable<MapRecord> Maps => _maps.Values;
        internal IEnumerable<ChestRecord> Chests => _chests.Values;

        internal TreasureBook(ITreasureWorld world, Func<double> now, IRandom random, TreasureSettings settings, long worldSeed)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _now = now ?? throw new ArgumentNullException(nameof(now));
            _random = random ?? new SystemRandom();
            Settings = settings ?? new TreasureSettings();
            WorldSeed = worldSeed;
        }

        internal MapRecord FindMap(string id) => id != null && _maps.TryGetValue(id, out MapRecord m) ? m : null;
        internal ChestRecord FindChest(string id) => id != null && _chests.TryGetValue(id, out ChestRecord c) ? c : null;

        internal void Touch() => Revision++;

        private static float Flat(float ax, float az, float bx, float bz)
        {
            float dx = ax - bx, dz = az - bz;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        // ---- making a map ----------------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// A new map of a level for a player: the server chooses the spot from the world and records it. <paramref name="admin"/> skips the per-player caps
        /// (an admin's command). Nothing is granted here: the caller gives the item and calls <see cref="Revoke"/> if it could not.
        /// </summary>
        internal IssueResult IssueMap(string holder, int level, bool admin = false)
        {
            var result = new IssueResult();
            if (!Settings.Enabled) { result.Status = IssueStatus.Off; return result; }
            if (string.IsNullOrEmpty(holder)) { result.Status = IssueStatus.NoHolder; return result; }
            level = TreasureRules.ClampLevel(level);
            result.Level = level;

            double now = _now();
            if (!admin)
            {
                int undug = 0;
                foreach (MapRecord m in _maps.Values)
                    if (!m.Dug && string.Equals(m.Holder, holder, StringComparison.Ordinal)) undug++;
                if (undug >= MaxUndugPerHolder) { result.Status = IssueStatus.Capped; return result; }
                if (!_issued.TryGetValue(holder, out Queue<double> q)) _issued[holder] = q = new Queue<double>();
                while (q.Count > 0 && now - q.Peek() > MapWindowSeconds) q.Dequeue();
                if (q.Count >= MapsPerWindow) { result.Status = IssueStatus.Capped; return result; }
            }

            // the serial moves on even when no spot is found, so the next try draws other points
            int serial = ++Serial;
            Revision++;
            ulong seed = SeededRandom.Seed(WorldSeed, serial, level);
            var inUse = new List<SpotPoint>();
            foreach (MapRecord m in _maps.Values)
                if (!m.Dug) inUse.Add(new SpotPoint(m.X, m.Z));

            SpotResult found = _world.FindSpot(level, seed, inUse);
            result.Search = found;
            if (found == null || !found.Found) { result.Status = IssueStatus.NoSpot; return result; }

            var map = new MapRecord
            {
                Id = seed.ToString("x16", CultureInfo.InvariantCulture),
                Level = level,
                X = found.X,
                Z = found.Z,
                Holder = holder,
                Serial = serial,
                IssuedAt = now
            };
            if (_maps.ContainsKey(map.Id)) { result.Status = IssueStatus.NoSpot; return result; }   // a seed seen before: cannot be, but a record is never overwritten
            _maps[map.Id] = map;
            if (!admin)
            {
                if (!_issued.TryGetValue(holder, out Queue<double> q2)) _issued[holder] = q2 = new Queue<double>();
                q2.Enqueue(now);
            }
            Prune();
            result.Status = IssueStatus.Ok;
            result.Map = map;
            return result;
        }

        /// <summary>Takes a map back that was made and could not be given (an unread, undug record only). True when it was removed.</summary>
        internal bool Revoke(string mapId)
        {
            MapRecord m = FindMap(mapId);
            if (m == null || m.Dug || m.Read) return false;
            _maps.Remove(mapId);
            Revision++;
            return true;
        }

        private void Prune()
        {
            if (_maps.Count <= MaxRecords) return;
            var dug = new List<MapRecord>();
            foreach (MapRecord m in _maps.Values)
                if (m.Dug) dug.Add(m);
            dug.Sort((a, b) => a.IssuedAt.CompareTo(b.IssuedAt));
            for (int i = 0; i < dug.Count && _maps.Count > MaxRecords; i++) _maps.Remove(dug[i].Id);
        }

        // ---- a creature died: may it drop a map? -------------------------------------------------------------------------------------------

        /// <summary>
        /// A creature the server saw die and credited players for (milestone 3). One roll for the creature, not one per player: the old mod dropped one map
        /// on the ground at the corpse, and a group of five must not have five chances. The map goes to ONE of the credited players, chosen at random.
        /// <paramref name="level"/> is Valheim's Character.GetLevel (1 for a creature with no star). The caller grants the item and Revokes on a failure.
        /// </summary>
        internal DropResult OnKill(string prefab, int level, Position site, IList<string> credited)
        {
            var result = new DropResult();
            if (!Settings.Enabled || credited == null || credited.Count == 0) return result;

            int tier = TreasureRules.CreatureTier(prefab);
            bool boss = TreasureRules.IsBossPrefab(prefab);
            if (tier == 0) return result;
            if (tier < 0)
            {
                tier = _world.TierOfUnknown(prefab, site, out boss);   // a creature the table does not know: a monster takes the tier of the biome it died in
                if (tier <= 0) return result;
            }

            double chance = TreasureRules.DropChance(Settings.DropPercent, Settings.BossDropPercent, boss, level);
            if (chance <= 0) return result;
            result.Rolled = true;
            if (_random.NextDouble() >= chance) return result;

            string winner = credited[_random.Next(credited.Count)];
            result.Winner = winner;
            result.Issue = IssueMap(winner, TreasureRules.LevelForKill(tier, boss));
            result.Map = result.Issue.Map;
            return result;
        }

        // ---- reading a map ----------------------------------------------------------------------------------------------------------------------

        /// <summary>"I used a map of this level": answers with the player's own undug map of it. Another player's map is never found.</summary>
        internal ReadResult Read(string player, int level)
        {
            var result = new ReadResult();
            if (!Settings.Enabled) { result.Key = TreasureRules.KeyOff; return result; }
            if (string.IsNullOrEmpty(player) || level < 0 || level > TreasureRules.MaxLevel) { result.Key = TreasureRules.KeyBlank; return result; }

            MapRecord pick = null;
            bool anyDug = false;
            _active.TryGetValue(player, out string activeId);
            foreach (MapRecord m in _maps.Values)
            {
                if (m.Level != level || !string.Equals(m.Holder, player, StringComparison.Ordinal)) continue;
                if (m.Dug) { anyDug = true; continue; }
                if (string.Equals(m.Id, activeId, StringComparison.Ordinal)) { pick = m; break; }   // the one already read stays the one
                if (pick == null || m.Serial < pick.Serial) pick = m;
            }
            if (pick == null)
            {
                result.Key = anyDug ? TreasureRules.KeyFound : TreasureRules.KeyBlank;
                return result;
            }
            if (!pick.Read) { pick.Read = true; Revision++; }
            _active[player] = pick.Id;
            result.Ok = true;
            result.Map = pick;
            result.Key = TreasureRules.KeyReadShown;
            return result;
        }

        // ---- a blow of the pick ------------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// "I struck the ground at (hitX, hitZ)". Counted only for the player's own active map, when the SERVER places the player at the spot. The report's
        /// point is a pointer that must agree with that place; it decides nothing alone.
        /// </summary>
        internal BlowResult Blow(string player, string playerName, float hitX, float hitZ)
        {
            var result = new BlowResult { Status = BlowStatus.Refused, Need = Math.Max(1, Settings.DigBlows) };
            if (!Settings.Enabled) { result.Key = TreasureRules.KeyOff; return result; }
            if (string.IsNullOrEmpty(player) || !IsFinite(hitX) || !IsFinite(hitZ)) { result.Status = BlowStatus.Ignored; return result; }

            double now = _now();
            if (_lastBlow.TryGetValue(player, out double lastAt) && now - lastAt < 0.2) { result.Status = BlowStatus.Ignored; return result; }   // a pickaxe cannot swing five times a second
            _lastBlow[player] = now;

            if (!_active.TryGetValue(player, out string id) || !_maps.TryGetValue(id, out MapRecord map) || !string.Equals(map.Holder, player, StringComparison.Ordinal))
            {
                result.Key = TreasureRules.KeyNoActive;   // no map read, or one that is not this player's
                return result;
            }
            result.Map = map;
            if (map.Dug) { result.Key = TreasureRules.KeyFound; return result; }

            Position? at = _world.PlayerAt(player);
            if (at == null) { result.Status = BlowStatus.Ignored; return result; }   // the server does not know where they stand: nothing is counted
            Position here = at.Value;

            float limit = Settings.DigDistance;
            if (Flat(here.X, here.Z, map.X, map.Z) > limit || Flat(hitX, hitZ, map.X, map.Z) > limit + 2f || Flat(hitX, hitZ, here.X, here.Z) > PlayerReach)
            {
                result.Key = TreasureRules.KeyTooFar;
                return result;
            }
            if (Flat(here.X, here.Z, map.X, map.Z) < OnTop)
            {
                _digs.Remove(map.Id);
                result.Key = TreasureRules.KeyOnTop;
                return result;
            }
            foreach (ChestRecord c in _chests.Values)
                if (!c.Opened && Flat(c.X, c.Z, map.X, map.Z) < ChestClear) { result.Key = TreasureRules.KeyBlocked; return result; }

            // the dig: every blow within a pause of the last, the digger staying where they began (UO: moving cancels it). A pick cannot swing twice in half a
            // second, so a blow that close to the last counted one is not counted (and does not end the dig)
            if (!_digs.TryGetValue(map.Id, out Dig dig) || now - dig.Last > DigPause)
            {
                dig = new Dig { Count = 0, FromX = here.X, FromZ = here.Z };
                _digs[map.Id] = dig;
            }
            else if (now - dig.Last < MinBlowGap)
            {
                result.Status = BlowStatus.Ignored;
                return result;
            }
            else if (Flat(dig.FromX, dig.FromZ, here.X, here.Z) > DigStay)
            {
                dig.Count = 0;
                dig.FromX = here.X;
                dig.FromZ = here.Z;
                result.Status = BlowStatus.Reset;
                result.Key = TreasureRules.KeyMoved;
            }
            dig.Count++;
            dig.Last = now;
            result.Count = dig.Count;
            if (dig.Count < result.Need)
            {
                if (result.Status != BlowStatus.Reset)
                {
                    result.Status = dig.Count == 1 ? BlowStatus.Begun : BlowStatus.Counted;
                    result.Key = dig.Count == 1 ? TreasureRules.KeyDigBegin : "";
                }
                return result;
            }

            // the last blow: raise the chest. A chest that cannot be made burns no map.
            _digs.Remove(map.Id);
            var chest = new ChestRecord
            {
                Id = map.Id,
                Level = map.Level,
                X = map.X,
                Z = map.Z,
                Digger = player,
                DiggerName = playerName ?? "",
                RaisedAt = now,
                Seed = SeededRandom.Seed(WorldSeed, map.Serial, 100 + map.Level)
            };
            bool made;
            try
            {
                made = _world.RaiseChest(chest, TreasureRules.GuardiansFor(map.Level, Settings.GuardianScale));
            }
            catch (Exception)
            {
                made = false;
            }
            if (!made)
            {
                result.Status = BlowStatus.Refused;
                result.Key = TreasureRules.KeyBlocked;
                return result;
            }
            map.Dug = true;
            map.DugBy = player;
            _chests[chest.Id] = chest;
            _active.Remove(player);
            Revision++;
            result.Status = BlowStatus.Done;
            result.Key = TreasureRules.KeyChestUp;
            result.Chest = chest;
            return result;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v) && Math.Abs(v) < 100000f;

        // ---- opening a chest ---------------------------------------------------------------------------------------------------------------------

        /// <summary>The digger's party, by the hook; the digger themselves always. Evaluated when the chest is opened, not when it was raised.</summary>
        internal bool MayOpen(ChestRecord chest, string player)
        {
            if (chest == null || string.IsNullOrEmpty(player)) return false;
            if (string.IsNullOrEmpty(chest.Digger)) return true;   // an admin's chest
            if (string.Equals(chest.Digger, player, StringComparison.Ordinal)) return true;
            if (PartyOf == null) return false;
            IEnumerable<string> party = null;
            try
            {
                party = PartyOf(chest.Digger);
            }
            catch (Exception)
            {
            }
            if (party == null) return false;
            foreach (string member in party)
                if (string.Equals(member, player, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>
        /// "I use this chest" (the id is a pointer the client read off the chest; the server looks it up in its own records). On success the loot is handed to
        /// <paramref name="deliver"/> (the game layer makes a numbered grant of it); only when that says yes is the chest opened, once.
        /// </summary>
        internal OpenResult Open(string player, string chestId, Func<List<LootLine>, bool> deliver)
        {
            var result = new OpenResult { Status = OpenStatus.Refused };
            if (!Settings.Enabled) { result.Key = TreasureRules.KeyOff; return result; }
            if (string.IsNullOrEmpty(player) || string.IsNullOrEmpty(chestId) || chestId.Length > MaxIdLength || deliver == null) { result.Key = TreasureRules.KeyGone; return result; }

            ChestRecord chest = FindChest(chestId);
            if (chest == null || chest.Opened) { result.Key = TreasureRules.KeyGone; return result; }
            result.Chest = chest;

            double now = _now();

            Position? at = _world.PlayerAt(player);
            if (at == null || Flat(at.Value.X, at.Value.Z, chest.X, chest.Z) > OpenReach) { result.Key = TreasureRules.KeyChestFar; return result; }
            if (!MayOpen(chest, player)) { result.Key = TreasureRules.KeyNotYours; return result; }
            if (TreasureRules.GuardiansLock(chest.Level, Settings.LockToLevel) && _world.GuardiansAlive(chest.Id)) { result.Key = TreasureRules.KeyGuarded; return result; }

            // the loot is rolled from the chest's own seed: the same chest always holds the same things, and a retry after a failed hand-over rolls the same
            var rng = new SeededRandom(chest.Seed);
            List<LootLine> loot = TreasureRules.RollLoot(chest.Level, rng, Settings.LootScale, Settings.LootIdols, _world.ItemExists);
            MapRecord chain = null;
            double chainChance = TreasureRules.ChainChance(chest.Level);
            if (chainChance > 0 && rng.NextDouble() < chainChance)
            {
                IssueResult issued = IssueMap(player, 0);
                chain = issued.Map;
                if (chain != null && _world.ItemExists(TreasureRules.MapPrefab(0)))
                    loot.Add(new LootLine { Item = TreasureRules.MapPrefab(0), Amount = 1 });
                else if (chain != null) { Revoke(chain.Id); chain = null; }
            }

            bool delivered;
            try
            {
                delivered = deliver(loot);
            }
            catch (Exception)
            {
                delivered = false;
            }
            if (!delivered)
            {
                if (chain != null) Revoke(chain.Id);
                result.Status = OpenStatus.NotDelivered;
                result.Key = TreasureRules.KeyBusy;
                return result;
            }

            chest.Opened = true;
            chest.OpenedAt = now;
            Revision++;
            try
            {
                _world.RemoveChest(chest);
            }
            catch (Exception)
            {
            }
            result.Status = OpenStatus.Ok;
            result.Key = TreasureRules.KeyOpened;
            result.Loot = loot;
            result.Chain = chain;
            return result;
        }

        // ---- time ---------------------------------------------------------------------------------------------------------------------------------

        /// <summary>Every ten seconds or so: chests past their lifetime crumble, opened chests are forgotten after a while, idle digs are dropped. Returns how many chests crumbled.</summary>
        internal int Sweep()
        {
            double now = _now();
            double lifetime = Math.Max(1.0, Settings.ChestMinutes) * 60.0;
            int crumbled = 0;
            foreach (ChestRecord c in new List<ChestRecord>(_chests.Values))
            {
                if (c.Opened)
                {
                    if (now - c.OpenedAt > OpenedKeepSeconds) { _chests.Remove(c.Id); Revision++; }
                    continue;
                }
                if (now - c.RaisedAt < lifetime) continue;
                try
                {
                    _world.RemoveChest(c);
                }
                catch (Exception)
                {
                }
                _chests.Remove(c.Id);
                Revision++;
                crumbled++;
            }
            foreach (string id in new List<string>(_digs.Keys))
                if (now - _digs[id].Last > 120.0) _digs.Remove(id);
            return crumbled;
        }

        /// <summary>A player left: what was held only while they are connected goes. Their maps stay (they are in the save).</summary>
        internal void Forget(string player)
        {
            if (player == null) return;
            _active.Remove(player);
            _lastBlow.Remove(player);
        }

        // ---- the admin's ----------------------------------------------------------------------------------------------------------------------------

        /// <summary>A chest of a level at a place, with no map and no digger: anyone may open it. For testing. Null when the object could not be made.</summary>
        internal ChestRecord TestChest(int level, float x, float z, int guardians)
        {
            level = TreasureRules.ClampLevel(level);
            ulong seed = SeededRandom.Seed(WorldSeed, ++Serial, 200 + level);
            var chest = new ChestRecord { Id = "t" + seed.ToString("x15", CultureInfo.InvariantCulture), Level = level, X = x, Z = z, RaisedAt = _now(), Seed = seed };
            if (!_world.RaiseChest(chest, guardians)) return null;
            _chests[chest.Id] = chest;
            Revision++;
            return chest;
        }

        /// <summary>Removes every chest (crumbles the objects). Returns how many.</summary>
        internal int ClearChests()
        {
            int n = 0;
            foreach (ChestRecord c in new List<ChestRecord>(_chests.Values))
            {
                if (!c.Opened)
                {
                    try { _world.RemoveChest(c); } catch (Exception) { }
                    n++;
                }
            }
            _chests.Clear();
            _digs.Clear();
            if (n > 0) Revision++;
            return n;
        }

        // ---- the save ---------------------------------------------------------------------------------------------------------------------------------

        /// <summary>Puts back what a file held: replaces every record. Runtime-only things (digs, who read what) start empty.</summary>
        internal void Load(TreasureSnapshot snapshot)
        {
            _maps.Clear();
            _chests.Clear();
            _digs.Clear();
            _active.Clear();
            Serial = snapshot.Serial;
            foreach (MapRecord m in snapshot.Maps) if (!string.IsNullOrEmpty(m.Id)) _maps[m.Id] = m;
            foreach (ChestRecord c in snapshot.Chests) if (!string.IsNullOrEmpty(c.Id)) _chests[c.Id] = c;
        }

        internal TreasureSnapshot Snapshot()
        {
            var s = new TreasureSnapshot { Serial = Serial };
            s.Maps.AddRange(_maps.Values);
            s.Chests.AddRange(_chests.Values);
            return s;
        }

        /// <summary>One English line per fact, for an admin.</summary>
        internal IEnumerable<string> StatusLines()
        {
            int dug = 0, unread = 0;
            foreach (MapRecord m in _maps.Values)
            {
                if (m.Dug) dug++;
                else if (!m.Read) unread++;
            }
            yield return $"{_maps.Count} map(s) recorded, {dug} dug, {_maps.Count - dug} still to dig ({unread} never read); {_chests.Count} chest record(s); serial {Serial}";
            for (int l = 0; l < TreasureRules.Levels; l++)
            {
                int made = 0, done = 0;
                foreach (MapRecord m in _maps.Values)
                    if (m.Level == l) { made++; if (m.Dug) done++; }
                yield return $"  level {l}: {made} made, {done} dug";
            }
            foreach (ChestRecord c in _chests.Values)
                yield return $"  chest {c.Id} level {c.Level} at {c.X:0} {c.Z:0}{(c.Opened ? " (opened)" : "")}{(string.IsNullOrEmpty(c.Digger) ? " (anyone may open)" : "")}";
        }
    }

    /// <summary>What the file holds: plain data in, plain data out.</summary>
    internal sealed class TreasureSnapshot
    {
        internal int Serial;
        internal readonly List<MapRecord> Maps = new List<MapRecord>();
        internal readonly List<ChestRecord> Chests = new List<ChestRecord>();
    }
}
