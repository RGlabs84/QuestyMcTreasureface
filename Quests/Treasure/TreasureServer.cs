using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using QuestMod.Configuration;
using QuestMod.Quests.Engine;
using QuestMod.Quests.Server;
using UnityEngine;

namespace QuestMod.Quests.Treasure
{
    // THE TREASURE MAPS ON THE SERVER: the session (a book, its file, the game's world), the requests that arrive on the quest channel, the kills the server credited,
    // and the numbered grants that give a player a map or a chest's loot. Every DECISION is TreasureBook's; this brings the connection's player key, the game's facts and
    // the grant ledger to it.
    //
    // HARD RULE 3. `player` is always the key QuestServer made from the CONNECTION (never a field of a request). A request is a pointer: "read a map of this level",
    // "a blow here", "this chest". Where a player is comes from the server's own table (ServerKillWorld.OnlinePlayers), and what a map or chest is comes from the
    // server's own records. Items reach a player only as numbered grants the player's own pack applies (client-owned inventory): this class never touches an inventory.
    //
    // THE SAVE. <world>.questmod-treasure.json beside <world>.questmod.json, written at the same moments (every world save, about every thirty seconds when something
    // moved, and at the end). See TreasureStore.cs for why it is a file of its own.
    internal static class TreasureServer
    {
        private static TreasureBook _book;
        private static TreasureFile _file;
        private static GameTreasureWorld _world;
        private static string _worldName = "";
        private static long _worldUid;
        private static long _savedRevision;
        private static double _nextSweep, _nextSave;
        private static readonly Dictionary<string, double> LastWarn = new Dictionary<string, double>(StringComparer.Ordinal);
        private static readonly HashSet<string> Logged = new HashSet<string>(StringComparer.Ordinal);

        internal static bool Active => _book != null;
        internal static TreasureBook Book => _book;
        internal static string SavePath { get; private set; } = "";

        internal static string PathFor(string worldsRoot, string worldName) => Path.Combine(worldsRoot, ServeRules.SafeFileName(worldName) + ".questmod-treasure.json");

        // ---------------------------------------------------------------- the settings, read live

        private static readonly TreasureSettings Live = new TreasureSettings();

        internal static TreasureSettings SettingsNow()
        {
            TreasureSettings s = Live;
            s.Enabled = QuestConfig.TreasureOn == null || QuestConfig.TreasureOn.Value;
            s.DropPercent = QuestConfig.TreasureDropPercent != null ? QuestConfig.TreasureDropPercent.Value : 1.0;
            s.BossDropPercent = QuestConfig.TreasureBossDropPercent != null ? QuestConfig.TreasureBossDropPercent.Value : 25.0;
            s.DigDistance = QuestConfig.TreasureDigDistance != null ? QuestConfig.TreasureDigDistance.Value : 6f;
            s.DigBlows = QuestConfig.TreasureDigBlows != null ? QuestConfig.TreasureDigBlows.Value : 6;
            s.ChestMinutes = QuestConfig.TreasureChestMinutes != null ? QuestConfig.TreasureChestMinutes.Value : 180.0;
            s.GuardianScale = QuestConfig.TreasureGuardianScale != null ? QuestConfig.TreasureGuardianScale.Value : 1.0;
            s.LockToLevel = QuestConfig.TreasureLockToLevel != null ? QuestConfig.TreasureLockToLevel.Value : 6;
            s.LootScale = QuestConfig.TreasureLootScale != null ? QuestConfig.TreasureLootScale.Value : 1.0;
            s.LootIdols = QuestConfig.TreasureLootIdols == null || QuestConfig.TreasureLootIdols.Value;
            s.Log = QuestConfig.TreasureLog != null && QuestConfig.TreasureLog.Value;
            s.Spot.StartClear = QuestConfig.TreasureStartClear != null ? QuestConfig.TreasureStartClear.Value : 250f;
            s.Spot.BuildingClear = QuestConfig.TreasureBuildingClear != null ? QuestConfig.TreasureBuildingClear.Value : 150f;
            s.Spot.Tries = QuestConfig.TreasureTries != null ? QuestConfig.TreasureTries.Value : 1500;
            return s;
        }

        private static void Info(string text)
        {
            if (Live.Log) Plugin.Log?.LogInfo("treasure: " + text);
        }

        // ---------------------------------------------------------------- the session

        /// <summary>Called when the real quest book has started for a world: opens the treasure file and the book over it. Never throws.</summary>
        internal static void Attach(World world, string worldsRoot, string worldName)
        {
            Detach("restart");
            try
            {
                SettingsNow();
                _worldName = worldName ?? "";
                _worldUid = world != null ? world.m_uid : 0L;
                SavePath = PathFor(worldsRoot, _worldName);
                _file = TreasureFile.Open(SavePath, _worldName, _worldUid);
                foreach (string m in _file.Messages)
                {
                    if (m.StartsWith("READ-ONLY", StringComparison.Ordinal)) Plugin.Log?.LogError("treasure: " + m);
                    else Plugin.Log?.LogInfo("treasure: " + m);
                }

                _world = new GameTreasureWorld(SettingsNow);
                _book = new TreasureBook(_world, () => ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : 0.0, new SystemRandom(), Live, world != null ? world.m_seed : 0);
                _book.Load(_file.Loaded);
                _savedRevision = _book.Revision;
                _world.Scan(_book, out int chests, out int guards, out int orphans);
                Plugin.Log?.LogInfo($"treasure: ready for world \"{_worldName}\": {_book.MapCount} map(s) recorded, {_book.ChestCount} chest record(s) ({chests} chest object(s) and {guards} guardian(s) already in the world, {orphans} chest object(s) with no record removed), saved to {SavePath}"
                                    + (_file.ReadOnly ? " (READ-ONLY: see above)" : "") + (Live.Enabled ? "" : "; Treasure Maps On is off, so nothing of it runs"));
                _nextSweep = Time.realtimeSinceStartup + 10f;
                _nextSave = Time.realtimeSinceStartup + 30f;
            }
            catch (Exception ex)
            {
                _book = null;
                _file = null;
                _world = null;
                Plugin.Log?.LogError($"treasure: treasure maps could not start for this world and are off until the server restarts. Reason: {ex}");
            }
        }

        /// <summary>The quest book closed (the world ended, the book was switched): the last write, and nothing more.</summary>
        internal static void Detach(string why)
        {
            if (_book == null) return;
            try
            {
                Flush(true);
            }
            catch (Exception)
            {
            }
            _book = null;
            _file = null;
            _world = null;
            LastWarn.Clear();
        }

        /// <summary>Every update while the real quest book is on.</summary>
        internal static void Tick()
        {
            TreasureBook book = _book;
            if (book == null) return;
            SettingsNow();
            if (!Live.Enabled) return;
            try
            {
                _world.TickGuardians(book);
                float now = Time.realtimeSinceStartup;
                if (now >= _nextSweep)
                {
                    _nextSweep = now + 10f;
                    int crumbled = book.Sweep();
                    if (crumbled > 0) Plugin.Log?.LogInfo($"treasure: {crumbled} chest(s) crumbled after {Live.ChestMinutes:0} minutes");
                    _world.SweepGuardians(Math.Max(1.0, Live.ChestMinutes) * 60.0);
                }
                if (now >= _nextSave)
                {
                    _nextSave = now + 30f;
                    Flush(false);
                }
            }
            catch (Exception ex)
            {
                if (Logged.Add("tick")) Plugin.Log?.LogWarning($"treasure: the server's tick failed (non-fatal, logged once). Reason: {ex}");
            }
        }

        /// <summary>Writes the file now when something moved (or always, with force: a world save and the end).</summary>
        internal static bool Flush(bool force)
        {
            if (_book == null || _file == null) return true;
            if (!force && _book.Revision == _savedRevision) return true;
            long revision = _book.Revision;
            if (_file.Save(_book.Snapshot(), _worldName, _worldUid, DateTime.UtcNow, out string error))
            {
                _savedRevision = revision;
                return true;
            }
            if (Logged.Add("save:" + (int)(Time.realtimeSinceStartup / 600f))) Plugin.Log?.LogError("treasure: " + error);   // at most once in ten minutes
            return false;
        }

        internal static void Forget(string player) => _book?.Forget(player);

        // ---------------------------------------------------------------- what a client asks

        /// <summary>A treasure request from a connection. `player` is the key the server made from that connection; the request is only pointers.</summary>
        internal static void OnRequest(string player, TreasureRequest r)
        {
            try
            {
                TreasureBook book = _book;
                if (book == null || !Live.Enabled)
                {
                    Send(player, new TreasureNote { Show = TreasureShow.Center, Key = TreasureRules.KeyOff });
                    return;
                }
                switch (r.Op)
                {
                    case TreasureOp.Read:
                    {
                        ReadResult read = book.Read(player, r.Level);
                        if (read.Ok) Send(player, new TreasureNote { Show = TreasureShow.Spot, Level = read.Map.Level, X = read.Map.X, Z = read.Map.Z, Key = read.Key });
                        else Send(player, new TreasureNote { Show = TreasureShow.Center, Level = r.Level, Key = read.Key });
                        Info($"{player} read a level {r.Level} map: {(read.Ok ? "its spot " + read.Map.X.ToString("0", CultureInfo.InvariantCulture) + " " + read.Map.Z.ToString("0", CultureInfo.InvariantCulture) : read.Key)}");
                        break;
                    }
                    case TreasureOp.Blow:
                        OnBlow(book, player, r);
                        break;
                    case TreasureOp.Open:
                        OnOpen(book, player, r);
                        break;
                }
            }
            catch (Exception ex)
            {
                if (Logged.Add("request")) Plugin.Log?.LogWarning($"treasure: a request could not be handled (non-fatal, logged once). Reason: {ex}");
            }
        }

        private static void OnBlow(TreasureBook book, string player, TreasureRequest r)
        {
            PlayerView who = GameTreasureWorld.PlayerOf(player);
            BlowResult b = book.Blow(player, who?.Name, r.X, r.Z);
            switch (b.Status)
            {
                case BlowStatus.Begun:
                    Send(player, new TreasureNote { Show = TreasureShow.Notice, Key = b.Key });
                    break;
                case BlowStatus.Reset:
                    Send(player, new TreasureNote { Show = TreasureShow.Notice, Key = b.Key });
                    break;
                case BlowStatus.Refused:
                    // "too far" and "read a map first" can come with every blow: one line in four seconds is enough
                    if (b.Key == TreasureRules.KeyTooFar || b.Key == TreasureRules.KeyNoActive)
                    {
                        double now = Time.realtimeSinceStartup;
                        if (LastWarn.TryGetValue(player, out double last) && now - last < 4.0) break;
                        LastWarn[player] = now;
                    }
                    Send(player, new TreasureNote { Show = TreasureShow.Center, Key = b.Key });
                    break;
                case BlowStatus.Done:
                    // the map is dead on the server; the client takes the item out of its own pack
                    Send(player, new TreasureNote { Show = TreasureShow.Spent, Level = b.Map != null ? b.Map.Level : 0, Key = b.Key });
                    Plugin.Log?.LogInfo($"treasure: {who?.Name ?? player} dug up the level {b.Chest.Level} treasure of map {b.Chest.Id} at {b.Chest.X:0} {b.Chest.Z:0}");
                    break;
            }
            if (b.Status != BlowStatus.Ignored) Info($"{player} struck for map {(b.Map != null ? b.Map.Id : "-")}: {b.Status} {b.Count} of {b.Need} {b.Key}");
        }

        private static void OnOpen(TreasureBook book, string player, TreasureRequest r)
        {
            OpenResult o = book.Open(player, r.ChestId, loot => GrantLoot(player, r.ChestId, loot));
            if (o.Status == OpenStatus.Ok)
            {
                Send(player, new TreasureNote { Show = TreasureShow.Notice, Key = o.Key });
                if (o.Chain != null) Send(player, new TreasureNote { Show = TreasureShow.Notice, Level = 0, Key = TreasureRules.KeyGotMap, A1 = TreasureRules.NameKey(0) });
                Plugin.Log?.LogInfo($"treasure: {player} opened the level {o.Chest.Level} chest {o.Chest.Id}: {o.Loot.Count} loot line(s){(o.Chain != null ? " and a new level 0 map" : "")}");
            }
            else
            {
                Send(player, new TreasureNote { Show = TreasureShow.Center, Key = o.Key });
                Info($"{player} could not open chest {r.ChestId}: {o.Key}");
            }
        }

        // ---------------------------------------------------------------- the numbered grants (TreasureGrants.cs)

        /// <summary>A map as a numbered grant: the player's own pack applies it once and says so (Quests/Client/PlayerPack.cs).</summary>
        private static bool GrantMap(string player, MapRecord map) => TreasureGrants.GiveMap(QuestServer.Book as EngineQuestBook, player, map);

        // A chest's loot: one line per stack the game's own pack can hold (a count over the item's stack size would need the pack to split it), in grants that stay inside the
        // wire's limit.
        private static bool GrantLoot(string player, string chestId, List<LootLine> loot) =>
            TreasureGrants.GiveLoot(QuestServer.Book as EngineQuestBook, player, chestId, loot, MaxStack);

        private static int MaxStack(string prefab)
        {
            GameObject go = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefab) : null;
            ItemDrop drop = go != null ? go.GetComponent<ItemDrop>() : null;
            return drop != null ? Math.Max(1, drop.m_itemData.m_shared.m_maxStackSize) : 1;
        }

        // ---------------------------------------------------------------- a creature the server saw die and credited players for

        private static readonly Dictionary<int, double> NoSpotLogged = new Dictionary<int, double>();

        /// <summary>Called by QuestServer.ApplyKills with every credit of one pass: one roll per creature, and the map to one of the players it was credited to.</summary>
        internal static void OnKills(List<KillCreditEvent> credits)
        {
            TreasureBook book = _book;
            if (book == null || !Live.Enabled || credits == null || credits.Count == 0) return;
            try
            {
                var byCreature = new Dictionary<string, List<KillCreditEvent>>(StringComparer.Ordinal);
                foreach (KillCreditEvent c in credits)
                {
                    string id = string.IsNullOrEmpty(c.Creature) ? c.Player + "/" + c.Prefab : c.Creature;
                    if (!byCreature.TryGetValue(id, out List<KillCreditEvent> list)) byCreature[id] = list = new List<KillCreditEvent>();
                    list.Add(c);
                }
                foreach (List<KillCreditEvent> group in byCreature.Values)
                {
                    var players = new List<string>();
                    foreach (KillCreditEvent c in group) if (!players.Contains(c.Player)) players.Add(c.Player);
                    KillCreditEvent first = group[0];
                    DropResult drop = book.OnKill(first.Prefab, first.Stars + 1, first.Site, players);
                    if (!drop.Rolled || drop.Issue == null) continue;
                    if (drop.Issue.Status == IssueStatus.NoSpot)
                    {
                        int level = drop.Issue.Level;
                        double now = Time.realtimeSinceStartup;
                        if (!NoSpotLogged.TryGetValue(level, out double last) || now - last > 600.0)
                        {
                            NoSpotLogged[level] = now;
                            Plugin.Log?.LogWarning("treasure: " + (drop.Issue.Search != null ? drop.Issue.Search.Describe(level) : "no spot for a level " + level + " map") + " (logged once in ten minutes per level)");
                        }
                        continue;
                    }
                    if (drop.Map == null) continue;
                    if (!GrantMap(drop.Winner, drop.Map))
                    {
                        book.Revoke(drop.Map.Id);
                        continue;
                    }
                    Send(drop.Winner, new TreasureNote { Show = TreasureShow.Notice, Level = drop.Map.Level, Key = TreasureRules.KeyGotMap, A1 = TreasureRules.NameKey(drop.Map.Level) });
                    Plugin.Log?.LogInfo($"treasure: a {first.Prefab} (star {first.Stars}) died near {first.Site.X:0} {first.Site.Z:0}: a level {drop.Map.Level} map for {drop.Winner} (spot {drop.Map.X:0} {drop.Map.Z:0}, map {drop.Map.Id})");
                }
            }
            catch (Exception ex)
            {
                if (Logged.Add("kills")) Plugin.Log?.LogWarning($"treasure: a drop could not be decided (non-fatal, logged once). Reason: {ex}");
            }
        }

        // ---------------------------------------------------------------- sending

        private static void Send(string player, TreasureNote note)
        {
            if (string.IsNullOrEmpty(player)) return;
            QuestServer.SendFrameTo(player, w => TreasureFrames.WriteNote(w, note));
        }

        // ---------------------------------------------------------------- the admin's (TreasureCommands)

        internal static IEnumerable<string> StatusLines()
        {
            if (_book == null) { yield return "treasure maps are not running on this server (the quest book must be Files, and the world loaded)"; yield break; }
            yield return $"treasure maps {(Live.Enabled ? "on" : "OFF (Treasure Maps On)")}; world \"{_worldName}\"{(_file != null && _file.ReadOnly ? "; FILE READ-ONLY: " + _file.ReadOnlyReason : "")}; saved to {SavePath}";
            foreach (string l in _book.StatusLines()) yield return l;
            yield return $"{_world.ChestObjects} chest object(s), {_world.GuardianCount} guardian(s) standing, {_world.ComingCount} on their way";
        }

        internal static bool Unlock()
        {
            if (_file == null || !_file.ReadOnly) return false;
            _file.AcceptEmpty();
            _book?.Touch();
            Flush(true);
            return true;
        }

        internal static string AdminGive(int level, string name)
        {
            if (_book == null) return "treasure maps are not running on this server";
            PlayerView target = null;
            foreach (PlayerView p in ServerKillWorld.OnlinePlayers())
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) { target = p; break; }
            if (target == null) return "no connected player is called '" + name + "'";
            IssueResult r = _book.IssueMap(target.Key, level, true);
            if (r.Status != IssueStatus.Ok) return "no map made: " + r.Status + (r.Search != null ? " (" + r.Search.Describe(level) + ")" : "");
            if (!GrantMap(target.Key, r.Map)) { _book.Revoke(r.Map.Id); return "the map could not be granted (the real quest book is not on)"; }
            Send(target.Key, new TreasureNote { Show = TreasureShow.Notice, Level = r.Map.Level, Key = TreasureRules.KeyGotMap, A1 = TreasureRules.NameKey(r.Map.Level) });
            return $"gave {target.Name} a level {r.Map.Level} map {r.Map.Id}: spot {r.Map.X:0} {r.Map.Z:0} ({r.Search.Describe(level)})";
        }

        internal static string AdminChest(int level, float x, float z)
        {
            if (_book == null) return "treasure maps are not running on this server";
            ChestRecord c = _book.TestChest(level, x, z, 0);
            return c == null ? "no chest made (the chest prefab is not in this game)" : $"made a level {c.Level} chest {c.Id} at {c.X:0} {c.Y:0} {c.Z:0}: anyone may open it";
        }

        internal static string AdminGuards(int level, Vector3 at)
        {
            if (_book == null) return "treasure maps are not running on this server";
            level = TreasureRules.ClampLevel(level);
            int n = TreasureRules.GuardiansFor(level, Live.GuardianScale);
            if (n == 0) n = 3;
            int made = _world.SpawnGuardians("test" + Guid.NewGuid().ToString("N").Substring(0, 8), level, at, ZNet.instance.IsDedicated() ? 0L : ZNet.GetUID(), n);
            return $"brought {made} guardian(s) of level {level}";
        }

        /// <summary>Runs the spot chooser once for every level on the server's real world (nothing is recorded) and says how long each took: the first thing to run in a game.</summary>
        internal static IEnumerable<string> AdminSpots()
        {
            if (_book == null) { yield return "treasure maps are not running on this server"; yield break; }
            for (int level = 0; level < TreasureRules.Levels; level++)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                SpotResult r = _world.FindSpot(level, SeededRandom.Seed(_book.WorldSeed, 0, level), new List<SpotPoint>());
                watch.Stop();
                yield return $"level {level}: {r.Describe(level)}, {watch.ElapsedMilliseconds} ms";
            }
        }

        internal static string AdminClear()
        {
            if (_book == null) return "treasure maps are not running on this server";
            int chests = _book.ClearChests();
            int guards = _world.ClearGuardians();
            return $"removed {chests} chest(s) and {guards} guardian(s)";
        }
    }
}
