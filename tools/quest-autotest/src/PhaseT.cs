// Phase T: THE TREASURE MAPS (milestone 5), in the real client, in a single-player world. The host is its own server, so the real book (Quest Book = Files,
// Test Quests off) serves the maps. The player's part is played through the doors a player has: an admin's console command for the map, the game's own item
// use, a real pickaxe swing, the use call the use key makes on the chest. TEST-ONLY SETUP is named where it is used: the settings (as Phase R sets them),
// the player teleported to the spot the map names, a pickaxe added to the pack and equipped, the stamina topped up before a swing, the guardians struck with
// damage that has no attacker, and the second player's chest (the admin command makes one that anyone may open; the driver writes another player's key on
// its record). The driver changes nothing in the mod.
//
// T1  quest_treasure_give 0: the map arrives in the real pack as a numbered grant (its ids are in the character's ledger), the server holds the map's record
// T2  using the map (the hotbar key's call, or the item use): the server marks it read, the spot is pinned on the minimap where the server's record says, and the
//     "marked on your map" line is the language file's words (picture T-map-pinned)
// T2b the same use in German is drawn in German, the pin carries the German name
// T3  setup: the player stands at the spot (the server's own table says so) with a pickaxe in hand
// T4a a REAL pickaxe swing (Player.cs:1833, the call the attack key makes) reaches the dig hook and the server counts it (NOT ASSESSED when it does not)
// T4  the configured number of blows raises the chest: the server holds the chest record, the map is dug, the map item leaves the pack, the pin goes, the
//     "you dug up a buried chest" line is drawn
// T5  the chest object is there AT ONCE, set into the ground at its buried place, never moving, with the loot-spawn effect played (picture T-chest-dug-up).
//     (Changed 2026-12-14, the owner's "vanilla buried chest": there is no rise any more, so the old T5b, "used while it rises is refused", is gone.)
// T5c the chest stands at the game's buried-chest depth below the live ground (TreasureGround.ChestSunkMetres, within 0.15 m), leaning as its prefab does, with part of it above the ground
// T6  the level's guardians come (3 at level 0) and the chest, used while they live, is refused, in words, and gives nothing
// T7  setup: the guardians are killed; the server no longer has one alive
// T8  using the chest now gives the loot as numbered grants: every line the server rolled is in the pack, the ids are in the ledger, the chest is gone
// T9  a second open request for the same chest gives nothing more and says it is gone
// T10 a chest whose record belongs to someone else is refused in words and gives nothing
// T11 what the phase set up is undone, and what stays
//
// HOW THE STRIKE IS DRIVEN. Player.PlayerAttackInput calls Humanoid.StartAttack(null, false) (Player.cs:1833). The attack's animation event hits the ground and
// calls Attack.SpawnOnHitTerrain (Attack.cs:1453-1460, :1686), which instantiates the pickaxe's terrain operation; its Awake is what the mod hooks
// (TreasureClient.cs, TerrainOp.Awake). When three real swings do not reach the server's dig count, the rig calls Attack.SpawnOnHitTerrain itself with the
// pickaxe's own operation, and T4a says so (NOT ASSESSED) instead of passing.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using QuestMod;
using QuestMod.Configuration;
using QuestMod.Quests;
using QuestMod.Quests.Client;
using QuestMod.Quests.Server;
using QuestMod.Quests.Treasure;
using UnityEngine;
using QE = QuestMod.Quests.Engine;

namespace QuestAutoTest
{
    public partial class AutoTest
    {
        // ---- what was said on the screen: every text the game was asked to show (MessageHud.ShowMessage, MessageHud.cs:156), centre or top left
        static class TsMsg
        {
            internal static readonly List<string> Said = new List<string>();

            internal static void After(MessageHud.MessageType type, string text)
            {
                try { lock (Said) Said.Add(text ?? ""); }
                catch { }
            }

            internal static void Clear() { lock (Said) Said.Clear(); }
            internal static bool Has(string text) { lock (Said) return text != null && Said.Contains(text); }
            // Where a wanted line stands in everything shown since the last Clear, in the order shown (the open's own line comes BEFORE the game's "Added ..." lines for
            // the loot, so a reading of the last few messages misses it).
            internal static string Where(string text)
            {
                lock (Said)
                {
                    int at = text == null ? -1 : Said.IndexOf(text);
                    string all = Said.Count == 0 ? "nothing" : string.Join(" || ", Said.Select((s, i) => (i + 1) + ": '" + s + "'"));
                    return (at >= 0 ? $"shown as message {at + 1} of {Said.Count} since the open" : $"NOT shown among the {Said.Count} message(s) since the open") + " (in order: " + all + ")";
                }
            }

            internal static string Last(int n = 4) { lock (Said) return Said.Count == 0 ? "nothing" : string.Join(" || ", Said.Skip(Math.Max(0, Said.Count - n)).Select(s => "'" + s + "'")); }
        }

        // ---- the chest object, sampled every frame from the moment it exists
        sealed class TsSample { internal float T, Y, Age; internal bool Played; }
        static readonly List<TsSample> tsRise = new List<TsSample>();
        static TreasureChest tsChest;
        static bool tsWatchStop;

        IEnumerator TsWatchChest(string id)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!tsWatchStop && Time.realtimeSinceStartup - t0 < 400f)
            {
                try
                {
                    if (tsChest == null && TreasureServer._world != null && ZNetScene.instance != null && TreasureServer._world._chestZdo.TryGetValue(id, out ZDOID uid))
                    {
                        GameObject go = ZNetScene.instance.FindInstance(uid);
                        if (go != null) tsChest = go.GetComponent<TreasureChest>();
                    }
                    if (tsChest != null) lock (tsRise) tsRise.Add(new TsSample { T = Time.realtimeSinceStartup, Y = tsChest.transform.position.y, Age = tsChest.Age(), Played = tsChest.Played });
                }
                catch { }
                yield return null;
            }
        }

        // ---- small readers
        static Dictionary<string, int> TgPack(Inventory inv)
        {
            var d = new Dictionary<string, int>();
            foreach (ItemDrop.ItemData it in inv.GetAllItems())
            {
                string n = it.m_shared.m_name ?? "";
                d.TryGetValue(n, out int c);
                d[n] = c + it.m_stack;
            }
            return d;
        }

        static int TgCount(Dictionary<string, int> d, string shared) => shared != null && d.TryGetValue(shared, out int c) ? c : 0;
        static bool TgSamePack(Dictionary<string, int> a, Dictionary<string, int> b) => a.Count == b.Count && a.All(kv => TgCount(b, kv.Key) == kv.Value);

        static string TgShared(string prefab)
        {
            GameObject go = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefab) : null;
            ItemDrop drop = go != null ? go.GetComponent<ItemDrop>() : null;
            return drop != null ? drop.m_itemData.m_shared.m_name : null;
        }

        static int TgMaps(Inventory inv, int level) => inv.GetAllItems().Count(i => TreasureItems.LevelOf(i) == level);

        // the blows the server has counted for a map's dig in progress (TreasureBook._digs, private: read by name, its nested class is private too)
        static int TgDigCount(TreasureBook book, string mapId)
        {
            try
            {
                FieldInfo f = typeof(TreasureBook).GetField("_digs", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                var d = f != null ? f.GetValue(book) as IDictionary : null;
                if (d == null || !d.Contains(mapId)) return 0;
                object dig = d[mapId];
                FieldInfo cf = dig.GetType().GetField("Count", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                return cf != null ? (int)cf.GetValue(dig) : 0;
            }
            catch { return 0; }
        }

        sealed class TsState
        {
            internal bool SettingsSet, WasTest, WasLog, Moved;
            internal QuestBookMode WasBook;
            internal string OriginalLanguage;
            internal Vector3 Home;
            internal Quaternion HomeRot;
            internal Dictionary<string, int> PackBase;
            internal Harmony Hv;
            internal ItemDrop.ItemData Pick;
            internal string Key;
        }

        IEnumerator PhaseT()
        {
            var st = new TsState();
            tsWatchStop = false;
            tsChest = null;
            lock (tsRise) tsRise.Clear();
            yield return TgGuard(TBody(st), "phase T");
            yield return TUndo(st);
        }

        IEnumerator TBody(TsState st)
        {
            Player p = Player.m_localPlayer;
            Inventory inv = p.GetInventory();
            ServerQuestSource server = QuestSources.Server;
            Localization loc = Localization.instance;
            st.Home = p.transform.position;
            st.HomeRot = p.transform.rotation;
            st.OriginalLanguage = loc.GetSelectedLanguage();
            st.WasTest = QuestConfig.TestQuests.Value;
            st.WasBook = QuestConfig.QuestBook.Value;
            st.WasLog = QuestConfig.TreasureLog != null && QuestConfig.TreasureLog.Value;
            st.PackBase = TgPack(inv);

            // ================================================================================================================ T0 (setup, and the doors)
            // TEST-ONLY SETUP: the settings as Phase R sets them, and the mod's own treasure log on (it names every request the server decides).
            st.SettingsSet = true;
            QuestConfig.TestQuests.Value = false;
            QuestConfig.QuestBook.Value = QuestBookMode.Files;
            if (QuestConfig.TreasureLog != null) QuestConfig.TreasureLog.Value = true;
            yield return WaitFor(() => QuestServer.Session != null && QuestServer.Book is EngineQuestBook && server.Ready && QuestWindows.Active && RbKey() != null && TreasureServer.Active
                                       && ObjectDB.instance != null && ObjectDB.instance.GetItemPrefab(TreasureRules.MapPrefab(0)) != null && TreasureItems.ChestPrefab(0) != null, 45f);
            if (!waitOk)
            {
                Result("FAIL", "T1 the real book and the treasure maps are serving for the treasure phase",
                    $"{QuestServer.Describe()}; treasure on the server {TreasureServer.Active}; map item in the game {ObjectDB.instance?.GetItemPrefab(TreasureRules.MapPrefab(0)) != null}; chest prefab built {TreasureItems.ChestPrefab(0) != null}");
                yield break;
            }
            if (QuestConfig.TreasureOn != null && !QuestConfig.TreasureOn.Value) { Result("FAIL", "T1 Treasure Maps On", "the setting is off in this client's config; nothing of the treasure maps runs"); yield break; }
            string key = RbKey();
            st.Key = key;
            TreasureBook book = TreasureServer.Book;
            string lang = QText.Language;
            Dictionary<string, string> words = RbFileWords(lang);
            Func<string, string> W = token => words != null && words.ContainsKey(token) ? words[token] : QText.L(token);

            string watchProblem = "";
            try
            {
                st.Hv = new Harmony("wubarrk.questautotest.phase-t");
                MethodInfo show = AccessTools.Method(typeof(MessageHud), "ShowMessage");
                st.Hv.Patch(show, postfix: new HarmonyMethod(typeof(TsMsg).GetMethod("After", BindingFlags.Static | BindingFlags.NonPublic)));
            }
            catch (Exception e) { watchProblem = e.Message; }
            if (watchProblem.Length > 0) { Result("FAIL", "T1 the driver's look at the game's messages", "could not be installed: " + watchProblem); yield break; }

            // ================================================================================================================ T1
            int seq0 = RbRec()?.GrantSeq ?? 0;
            int maps0 = TgMaps(inv, 0);
            string said1 = TgRun("quest_treasure_give 0");
            yield return WaitFor(() => TgMaps(inv, 0) == maps0 + 1, 30f);
            bool arrived = waitOk;
            yield return WaitFor(() => { QE.CharacterRecord r = RbRec(); return r != null && r.Grants.Count == 0 && r.GrantSeq > seq0; }, 20f);
            QE.CharacterRecord rec1 = RbRec();
            List<string> ids1 = TgGrantIds(seq0);
            bool inLedger1 = TgInLedger(ids1, out int ledgerTotal1);
            MapRecord map = book.Maps.Where(m => m.Holder == key && m.Level == 0 && !m.Dug).OrderByDescending(m => m.Serial).FirstOrDefault();
            ItemDrop.ItemData mapItem = inv.GetAllItems().FirstOrDefault(i => TreasureItems.LevelOf(i) == 0);
            string mapName = mapItem != null ? loc.Localize(mapItem.m_shared.m_name) : "";
            Check(arrived && map != null && mapItem != null && ids1.Count >= 1 && inLedger1 && rec1 != null && rec1.Grants.Count == 0 && mapName == W("qst_tr_map_0"),
                "T1 quest_treasure_give 0 puts a Meadows treasure map in the real pack as a numbered grant, and the server holds its record",
                $"the console said: {said1}; level 0 maps in the pack {maps0} -> {TgMaps(inv, 0)}; the item reads '{mapName}' (the {lang} file: '{W("qst_tr_map_0")}'); grant ids {string.Join(",", ids1)} in the character's ledger: {inLedger1} ({ledgerTotal1} ids now); "
                + $"no grant still owed: {rec1?.Grants.Count == 0}; server record: {(map != null ? $"map {map.Id} level {map.Level} spot {map.X:0},{map.Z:0} held by {map.Holder}" : "none")}");
            if (map == null || mapItem == null) yield break;
            Vector3 spot = new Vector3(map.X, 0f, map.Z);

            // ================================================================================================================ T2, T2b
            TsMsg.Clear();
            string wantShown = W("qst_tr_read_shown");
            bool viaHotbar = mapItem.m_gridPos.y == 0;
            if (viaHotbar) p.UseHotbarItem(mapItem.m_gridPos.x + 1);   // the number key's own call (Player.UseHotbarItem, Player.cs:2688)
            else p.UseItem(null, mapItem, false);
            yield return WaitFor(() => TsMsg.Has(wantShown), 10f);
            bool shown = waitOk;
            Minimap mm = Minimap.instance;
            yield return WaitFor(() => TreasureClient._pin != null && mm.m_pins.Contains(TreasureClient._pin), 6f);
            bool pinned = waitOk;
            Minimap.PinData pin = TreasureClient._pin;
            bool pinAtSpot = pinned && Mathf.Abs(pin.m_pos.x - map.X) < 1f && Mathf.Abs(pin.m_pos.z - map.Z) < 1f;
            bool pinNamed = pinned && pin.m_name == W("qst_tr_map_0");
            MapRecord mapNow = book.FindMap(map.Id);
            bool mapOpen = Minimap.IsOpen();
            yield return Sec(0.6f);
            yield return Shot("T-map-pinned");
            Check(shown && pinned && pinAtSpot && pinNamed && mapNow != null && mapNow.Read,
                "T2 using the map (the game's own item use) pins its spot on the minimap where the server's record says, and says 'marked on your map' in the player's language",
                $"used through {(viaHotbar ? "the hotbar key's call" : "Humanoid.UseItem")}; the screen ({lang}) wanted '{wantShown}', it showed {TsMsg.Last()}; pin on the minimap {pinned} at {(pinned ? $"{pin.m_pos.x:0},{pin.m_pos.z:0}" : "-")} (the server's spot {map.X:0},{map.Z:0}) named '{pin?.m_name}' (wanted '{W("qst_tr_map_0")}'); "
                + $"the server marked the map read {mapNow?.Read}; the large map opened over the spot {mapOpen} (Open Map When Read)");

            // the same, in German
            loc.SetLanguage("German");
            yield return null;
            yield return Sec(0.5f);
            Dictionary<string, string> de = RbFileWords("German");
            if (de == null || QText.Language != "German") Result("SKIP", "T2b the same use in German", de == null ? "QUEST_AUTOTEST_TRANSLATIONS is not set: the language file's words are not known to the driver" : $"the language is {QText.Language}, not German");
            else
            {
                TsMsg.Clear();
                if (viaHotbar) p.UseHotbarItem(mapItem.m_gridPos.x + 1); else p.UseItem(null, mapItem, false);
                string wantDe = de["qst_tr_read_shown"];
                yield return WaitFor(() => TsMsg.Has(wantDe), 10f);
                bool shownDe = waitOk;
                yield return Sec(0.3f);
                Minimap.PinData pinDe = TreasureClient._pin;
                Check(shownDe && wantDe != wantShown && pinDe != null && mm.m_pins.Contains(pinDe) && pinDe.m_name == de["qst_tr_map_0"] && (pin == null || pinDe.m_name != pin.m_name),
                    "T2b the same use with the game in German draws the line and names the pin in German",
                    $"the screen wanted '{wantDe}', it showed {TsMsg.Last()}; the pin is named '{pinDe?.m_name}' (the German file: '{de["qst_tr_map_0"]}')");
            }
            loc.SetLanguage(st.OriginalLanguage);
            yield return null;
            yield return Sec(0.4f);
            if (Minimap.IsOpen()) { mm.SetMapMode(Minimap.MapMode.Small); yield return Sec(0.5f); }

            // ================================================================================================================ T3 (setup: the spot, a pickaxe)
            float water = ZoneSystem.instance.m_waterLevel;
            float hSpot = WorldGenerator.instance.GetHeight(map.X, map.Z);
            var stand = new Vector3(map.X, hSpot, map.Z - 3f);
            float bestDiff = float.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f * Mathf.Deg2Rad;
                float sx = map.X + Mathf.Sin(a) * 3f, sz = map.Z + Mathf.Cos(a) * 3f;
                float h = WorldGenerator.instance.GetHeight(sx, sz);
                if (h < water + 0.5f) continue;
                float diff = Mathf.Abs(h - hSpot);
                if (diff < bestDiff) { bestDiff = diff; stand = new Vector3(sx, h, sz); }
            }
            st.Moved = true;
            yield return TgMoveTo(new Vector3(stand.x, stand.y + 1f, stand.z), spot, true);
            bool arrivedAtSpot = tgMoveOk;
            string seen = "";
            yield return WaitFor(() => TgServerSees(key, stand, 3.5f, out seen), 20f);
            bool serverAgrees = waitOk;
            Face(spot - p.transform.position);
            yield return Sec(0.5f);

            string pickPrefab = null;
            foreach (string candidate in new[] { "PickaxeAntler", "PickaxeBronze", "PickaxeIron", "PickaxeBlackMetal" })
            {
                GameObject g = ObjectDB.instance.GetItemPrefab(candidate);
                ItemDrop d = g != null ? g.GetComponent<ItemDrop>() : null;
                if (d != null && d.m_itemData.m_shared.m_spawnOnHitTerrain != null && d.m_itemData.m_shared.m_skillType == Skills.SkillType.Pickaxes) { pickPrefab = candidate; break; }
            }
            if (pickPrefab != null)
            {
                st.Pick = inv.AddItem(pickPrefab, 1, 1, 0, 0L, "", false);
                if (st.Pick != null) p.EquipItem(st.Pick, false);
                yield return WaitFor(() => st.Pick != null && p.RightItem == st.Pick, 6f);
            }
            bool picked = st.Pick != null && p.RightItem == st.Pick;
            Check(arrivedAtSpot && serverAgrees && picked,
                "T3 (setup) the player stands at the treasure's spot, where the server's own table puts them, with a pickaxe in hand",
                $"teleported {arrivedAtSpot} to {stand.x:0},{stand.z:0} (3 m from the spot {map.X:0},{map.Z:0}); the server's table says {seen}; pickaxe {pickPrefab ?? "none found"} in hand {picked}");
            if (!arrivedAtSpot || !serverAgrees || !picked) yield break;

            // ================================================================================================================ T4a, T4
            int need = Math.Max(1, QuestConfig.TreasureDigBlows.Value);
            Minimap.PinData pinBeforeDig = TreasureClient._pin;
            StartCoroutine(TsWatchChest(map.Id));
            TsMsg.Clear();
            int swings = 0, started = 0, realCounted = 0, fallbacks = 0;
            bool useFallback = false;
            var trace = new List<string>();
            Vector3 digStart = p.transform.position;
            while (swings < need + 16 && book.FindChest(map.Id) == null)
            {
                swings++;
                int c0 = TgDigCount(book, map.Id);
                if (!useFallback)
                {
                    p.m_stamina = p.GetMaxStamina();   // TEST-ONLY SETUP: a swing costs stamina (Attack.Start, Attack.cs:391)
                    Face(spot - p.transform.position);
                    p.m_lookPitch = 25f;               // a little down, as a player looks at the ground
                    p.SetMouseLook(Vector2.zero);
                    bool ok = p.StartAttack(null, false);
                    if (ok) started++;
                    yield return WaitFor(() => p.InAttack(), 1.5f);
                    yield return WaitFor(() => !p.InAttack(), 5f);
                    yield return Sec(0.4f);
                }
                else
                {
                    Vector3 hit = p.transform.position + p.transform.forward * 2.4f;
                    hit.y = Ground(hit);
                    Attack.SpawnOnHitTerrain(hit, st.Pick.m_shared.m_spawnOnHitTerrain, p, 0f, st.Pick, null);
                    fallbacks++;
                    yield return Sec(0.8f);
                }
                int c1 = TgDigCount(book, map.Id);
                bool counted = c1 > c0 || book.FindChest(map.Id) != null;
                trace.Add($"{(useFallback ? "op" : "swing")} {swings}: counted {c0}->{(book.FindChest(map.Id) != null ? "chest" : c1.ToString(CultureInfo.InvariantCulture))}");
                if (!useFallback)
                {
                    if (counted) realCounted++;
                    else if (swings >= 3 && realCounted == 0) useFallback = true;
                }
            }
            yield return Sec(0.6f);
            ChestRecord chest = book.FindChest(map.Id);
            float drift = TgFlat(p.transform.position, digStart);
            if (realCounted >= 1)
                Check(true, "T4a a real pickaxe swing (the attack key's call) reaches the dig hook and the server counts the blow",
                    $"{realCounted} of the {swings - fallbacks} real swing(s) were counted by the server ({started} started); the player moved {drift:0.0} m while digging; {string.Join("; ", trace.Take(8))}");
            else
                Result("SKIP", "T4a a real pickaxe swing (the attack key's call) reaches the dig hook and the server counts the blow",
                    $"NOT ASSESSED: {started} real swing(s) started of {swings - fallbacks} asked and the server counted none; the rig struck the ground with the pickaxe's own terrain operation instead (Attack.SpawnOnHitTerrain, {fallbacks} time(s)); {string.Join("; ", trace.Take(8))}");

            yield return WaitFor(() => TgMaps(inv, 0) == maps0 && TreasureClient._pin == null, 8f);
            bool spent = waitOk;
            string wantUp = W("qst_tr_chest_up"), wantBegin = W("qst_tr_dig_begin");
            yield return WaitFor(() => TsMsg.Has(wantUp), 6f);
            bool upSaid = waitOk;
            MapRecord dug = book.FindMap(map.Id);
            Check(chest != null && dug != null && dug.Dug && dug.DugBy == key && chest.Level == 0 && chest.Digger == key && spent && pinBeforeDig != null && !mm.m_pins.Contains(pinBeforeDig) && upSaid && TsMsg.Has(wantBegin),
                $"T4 {need} blows at the spot raise the chest: the server holds the chest, the map is dug, the map leaves the pack, the pin goes, and the screen says the chest was dug up",
                $"{swings} strikes ({realCounted} real swing(s) counted, {fallbacks} by the pickaxe's own operation); server: chest {(chest != null ? $"{chest.Id} level {chest.Level} at {chest.X:0},{chest.Z:0} dug by {chest.Digger}" : "none")}, map dug {dug?.Dug}; level 0 maps in the pack {TgMaps(inv, 0)} (was {maps0 + 1} with it); "
                + $"the pin is gone {pinBeforeDig != null && !mm.m_pins.Contains(pinBeforeDig)}; the screen showed {TsMsg.Last(6)} (wanted '{wantBegin}' and '{wantUp}')");
            if (chest == null) yield break;

            // ================================================================================================================ T5, T5c
            // The chest is in the world at once (the server wrote it into the ground in the call of the last blow): the first sample of its object is young, it never moves,
            // and the loot-spawn effect was played for it.
            yield return WaitFor(() => tsChest != null, 12f);
            bool objectSeen = waitOk;
            yield return Sec(1.5f);
            List<TsSample> samples;
            lock (tsRise) samples = new List<TsSample>(tsRise);
            TsSample first = samples.FirstOrDefault(), last = samples.LastOrDefault();
            float lo = samples.Count > 0 ? samples.Min(x => x.Y) : 0f, hi = samples.Count > 0 ? samples.Max(x => x.Y) : 0f;
            bool atOnce = objectSeen && first != null && first.Age < 3f && samples.Count >= 10 && hi - lo <= 0.05f && samples.Any(x => x.Played);
            if (tsChest != null) yield return TgAim(TgCenter(tsChest.gameObject), 6);
            yield return Sec(0.5f);
            yield return Shot("T-chest-dug-up");
            Check(atOnce,
                "T5 the chest object is there at once, set into the ground where it stays, with the loot-spawn effect played",
                first == null ? "no chest object was ever sampled" : $"{samples.Count} samples; the first at {first.Age:0.0} s old, {first.Y:0.00} m; the height varied {hi - lo:0.000} m over {samples.Count} frames to {last.Age:0.0} s old (a rise would be over a metre); the effect was played {samples.Any(x => x.Played)}");

            // T5c: where it stands. The first run found the chest 1.68 m over its own hole: it was placed on the GENERATED ground height (WorldGenerator.GetHeight) and the dig
            // had lowered the terrain at this very spot. The server now places it on the LIVE ground (TreasureGame.RaiseChest: the generated mesh with the zone's stored terrain
            // work applied, TreasureGround.cs; a dedicated server has no terrain loaded to raycast), the generated height only where that cannot be read. Since 2026-12-14 its
            // foot is TreasureGround.ChestSunkMetres below that ground, leaning ChestLeanDegrees (the game's buried chest: TreasureChest_meadows_buried, read from its bundle).
            // The 0.15 m is the spread of the client's ground (a terrain raycast) against the server's mesh read: the 2026-12-14 first run had them within 0.10 m of the 0.1 m
            // the chest was then set above the ground.
            if (tsChest != null)
            {
                Vector3 hm = tsChest.transform.position;
                float groundNow = Ground(hm);
                float generated = WorldGenerator.instance.GetHeight(hm.x, hm.z);
                float below = groundNow - hm.y;
                float lean = Vector3.Angle(tsChest.transform.up, Vector3.up);
                float top = float.MinValue, bottom = float.MaxValue;
                foreach (Renderer r in tsChest.GetComponentsInChildren<Renderer>())
                {
                    if (r.GetType().Name == "ParticleSystemRenderer") continue;
                    top = Mathf.Max(top, r.bounds.max.y);
                    bottom = Mathf.Min(bottom, r.bounds.min.y);
                }
                float shows = top - groundNow;
                Check(Mathf.Abs(below - TreasureGround.ChestSunkMetres) <= 0.15f && Mathf.Abs(lean - TreasureGround.ChestLeanDegrees) <= 1.0f && shows >= 0.15f && bottom < groundNow,
                    "T5c the chest stands at the buried chest's depth under the live ground, leaning as the game's does, part of it above the ground and part below",
                    $"the chest's foot is at {hm.y:0.00} m; the terrain under it is {groundNow:0.00} m now, {generated:0.00} m as generated (the height the server placed it by); it stands {below:0.00} m below the ground (wanted {TreasureGround.ChestSunkMetres:0.00} m, within 0.15 m); leaning {lean:0.0} degrees (wanted {TreasureGround.ChestLeanDegrees:0.0}); its model spans {bottom - groundNow:0.00} to {shows:0.00} m against the ground");
            }
            else Result("SKIP", "T5c the chest stands at the buried chest's depth under the live ground", "the chest object was not in the world to measure");

            // ================================================================================================================ T6, T7
            int expectGuards = TreasureRules.GuardiansFor(0, QuestConfig.TreasureGuardianScale != null ? QuestConfig.TreasureGuardianScale.Value : 1f);
            yield return WaitFor(() => TreasureServer._world._guards.TryGetValue(map.Id, out List<ZDOID> gl) && gl.Count >= expectGuards, 40f);
            List<ZDOID> guardIds = TreasureServer._world._guards.TryGetValue(map.Id, out List<ZDOID> gl0) ? new List<ZDOID>(gl0) : new List<ZDOID>();
            var guardNames = new List<string>();
            foreach (ZDOID gid in guardIds)
            {
                ZDO gz = ZDOMan.instance.GetZDO(gid);
                GameObject gp = gz != null && ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(gz.GetPrefab()) : null;
                guardNames.Add(gp != null ? gp.name : "?");
            }
            bool poolOk = guardNames.All(n => TreasureRules.GuardianPool(0).Contains(n));
            bool aliveNow = TreasureServer._world.GuardiansAlive(map.Id);
            // T6b: used while they live
            TsMsg.Clear();
            int seqG = RbRec()?.GrantSeq ?? 0;
            var packG = TgPack(inv);
            if (tsChest != null) p.Interact(tsChest.gameObject, false, false);
            string wantGuarded = W("qst_tr_guarded");
            yield return WaitFor(() => TsMsg.Has(wantGuarded), 8f);
            bool saidGuarded = waitOk;
            Check(guardIds.Count == expectGuards && expectGuards >= 1 && poolOk && aliveNow && saidGuarded && (RbRec()?.GrantSeq ?? 0) == seqG && TgSamePack(packG, TgPack(inv)) && book.FindChest(map.Id) != null && !book.FindChest(map.Id).Opened,
                $"T6 the level's guardians come ({expectGuards} at level 0) and the chest, used while they live, is refused in words and gives nothing",
                $"{guardIds.Count} guardian(s) standing ({string.Join(", ", guardNames)}), wanted {expectGuards} from the Meadows pool; the server counts them alive {aliveNow}; the screen wanted '{wantGuarded}', it showed {TsMsg.Last()}; grants made {(RbRec()?.GrantSeq ?? 0) - seqG}; pack unchanged {TgSamePack(packG, TgPack(inv))}");

            // T7 (setup): the guardians are struck with damage that has no attacker (a player's own blow in god mode is marked cheated and the rig's player is in god mode)
            int struck = 0, removed = 0;
            foreach (ZDOID gid in guardIds)
            {
                GameObject go = ZNetScene.instance.FindInstance(gid);
                Character c = go != null ? go.GetComponent<Character>() : null;
                if (c != null)
                {
                    var hit = new HitData();
                    hit.m_damage.m_damage = 99999f;
                    hit.m_point = go.transform.position + Vector3.up;
                    hit.m_dir = Vector3.up;
                    c.Damage(hit);
                    struck++;
                }
                else
                {
                    ZDO z = ZDOMan.instance.GetZDO(gid);   // not in the world as an object: the ZDO goes (named in the line)
                    if (z != null && z.IsValid()) { z.SetOwner(ZDOMan.GetSessionID()); ZDOMan.instance.DestroyZDO(z); removed++; }
                }
            }
            yield return WaitFor(() => !TreasureServer._world.GuardiansAlive(map.Id), 25f);
            bool allGone = waitOk;
            Check(guardIds.Count >= 1 && allGone,
                "T7 (setup) with the guardians killed the server no longer counts one alive",
                $"{struck} struck with damage that has no attacker, {removed} had no object in the world and their ZDOs were removed; alive afterwards {TreasureServer._world.GuardiansAlive(map.Id)}");

            // ================================================================================================================ T8
            ChestRecord rolled = book.FindChest(map.Id);
            TreasureSettings ts = TreasureServer.SettingsNow();
            List<LootLine> expected = TreasureRules.RollLoot(rolled.Level, new SeededRandom(rolled.Seed), ts.LootScale, ts.LootIdols, TreasureServer._world.ItemExists);
            var packBefore = TgPack(inv);
            int seqO = RbRec()?.GrantSeq ?? 0;
            int mapsBeforeOpen = TgMaps(inv, 0);
            TsMsg.Clear();
            GameObject chestGo = tsChest != null ? tsChest.gameObject : null;
            bool hadChest = chestGo != null;   // read NOW: once the chest is used its object is destroyed, and a destroyed object compares equal to null (the first run asked for "had a chest" and "is gone" of the same object after the use: never both true)
            if (hadChest)
            {
                yield return WaitFor(() => !p.InAttack(), 4f);
                p.Interact(chestGo, false, false);
            }
            string wantOpened = W("qst_tr_opened");
            yield return WaitFor(() => TsMsg.Has(wantOpened), 10f);
            bool saidOpened = waitOk;
            yield return WaitFor(() =>
            {
                QE.CharacterRecord r = RbRec();
                if (r == null || r.Grants.Count != 0 || r.GrantSeq <= seqO) return false;
                var now = TgPack(inv);
                return expected.All(l => TgCount(now, TgShared(l.Item)) - TgCount(packBefore, TgShared(l.Item)) >= l.Amount);
            }, 30f);
            bool delivered = waitOk;
            yield return Sec(1.0f);
            var packAfter = TgPack(inv);
            List<string> idsO = TgGrantIds(seqO);
            bool inLedgerO = TgInLedger(idsO, out int ledgerTotalO);
            ChestRecord opened = book.FindChest(map.Id);
            bool chestGone = chestGo == null || !chestGo;
            var lines = new List<string>();
            foreach (LootLine l in expected) lines.Add($"{l.Item} x{l.Amount} (+{TgCount(packAfter, TgShared(l.Item)) - TgCount(packBefore, TgShared(l.Item))})");
            Check(hadChest && saidOpened && delivered && idsO.Count >= 1 && inLedgerO && opened != null && opened.Opened && chestGone,
                "T8 with the guardians dead, using the chest gives its loot as numbered grants: every line the server rolled is in the pack, the grant ids are in the ledger, the chest is gone",
                $"the chest was in the world before the use {hadChest}; the screen wanted '{wantOpened}': {TsMsg.Where(wantOpened)}; the loot arrived in the pack {delivered}; the server rolled {expected.Count} line(s): {string.Join(", ", lines)}; grant ids {string.Join(",", idsO)} in the ledger {inLedgerO} ({ledgerTotalO} ids now); no grant still owed {RbRec()?.Grants.Count == 0}; "
                + $"server: chest opened {opened?.Opened}; the chest object is gone {chestGone}; level 0 maps in the pack {mapsBeforeOpen} -> {TgMaps(inv, 0)} (a new level 0 map is one of the chest's own lines three times in four)");

            // ================================================================================================================ T9
            // The object is gone, so a second use cannot be made; the request a stale chest would send is sent again (the same Open request, by the same door).
            TsMsg.Clear();
            int seqS = RbRec()?.GrantSeq ?? 0;
            var packS = TgPack(inv);
            bool sentAgain = server.SendTreasure(new TreasureRequest { Op = TreasureOp.Open, ChestId = map.Id });
            string wantGone = W("qst_tr_gone");
            yield return WaitFor(() => TsMsg.Has(wantGone), 8f);
            bool saidGone = waitOk;
            yield return Sec(1.0f);
            Check(sentAgain && saidGone && (RbRec()?.GrantSeq ?? 0) == seqS && TgSamePack(packS, TgPack(inv)),
                "T9 a second open request for the same chest gives nothing more and says the chest is gone",
                $"sent {sentAgain}; the screen wanted '{wantGone}', it showed {TsMsg.Last()}; grants made {(RbRec()?.GrantSeq ?? 0) - seqS}; the pack is unchanged {TgSamePack(packS, TgPack(inv))}. The chest object was already gone, so the second use is the same request replayed, not a key press");

            // ================================================================================================================ T10
            // The admin command makes a chest that ANYONE may open. TEST-ONLY SETUP: the driver writes another player's key on its record, which is what a dig by
            // someone else writes (TreasureBook.Blow), so the server's own rule (MayOpen) is what answers.
            string saidChest = TgRun("quest_treasure_chest 0");
            ChestRecord other = book.Chests.Where(c => c.Id.StartsWith("t", StringComparison.Ordinal) && !c.Opened).OrderByDescending(c => c.RaisedAt).FirstOrDefault();
            if (other == null)
                Result("SKIP", "T10 a chest that belongs to someone else is refused", "the admin chest command made no chest: " + saidChest);
            else
            {
                other.Digger = "p:otherplayer:777";
                other.DiggerName = "Someone else";
                TreasureChest otherObj = null;
                yield return WaitFor(() =>
                {
                    if (otherObj == null && TreasureServer._world._chestZdo.TryGetValue(other.Id, out ZDOID u)) { GameObject g = ZNetScene.instance.FindInstance(u); if (g != null) otherObj = g.GetComponent<TreasureChest>(); }
                    return otherObj != null && otherObj.Age() >= 9f;
                }, 25f);
                bool otherReady = waitOk;
                TsMsg.Clear();
                int seqN = RbRec()?.GrantSeq ?? 0;
                var packN = TgPack(inv);
                if (otherReady) p.Interact(otherObj.gameObject, false, false);
                string wantNot = W("qst_tr_not_yours");
                yield return WaitFor(() => TsMsg.Has(wantNot), 8f);
                bool saidNot = waitOk;
                yield return Sec(0.8f);
                Check(otherReady && saidNot && !other.Opened && (RbRec()?.GrantSeq ?? 0) == seqN && TgSamePack(packN, TgPack(inv)),
                    "T10 a chest that belongs to someone else is refused in words and gives nothing",
                    $"the admin command said: {saidChest}; chest {other.Id} with another player's key on its record, {(otherReady ? $"{otherObj.Age():0.0} s old" : "not in the world")}; the screen wanted '{wantNot}', it showed {TsMsg.Last()}; opened {other.Opened}; grants made {(RbRec()?.GrantSeq ?? 0) - seqN}; pack unchanged {TgSamePack(packN, TgPack(inv))}");
            }
        }

        IEnumerator TUndo(TsState st)
        {
            tsWatchStop = true;
            Player p = Player.m_localPlayer;
            Inventory inv = p != null ? p.GetInventory() : null;
            Localization loc = Localization.instance;
            TreasureBook book = TreasureServer.Book;
            try { st.Hv?.UnpatchSelf(); } catch { }
            try { if (book != null) TgRun("quest_treasure_clear"); } catch { }
            // the maps made for this player that nobody read or dug (the chest's own new map) are taken back from the server's record
            int revoked = 0;
            try
            {
                if (book != null && st.Key != null)
                    foreach (MapRecord m in book.Maps.Where(m => m.Holder == st.Key && !m.Dug && !m.Read).ToList())
                        if (book.Revoke(m.Id)) revoked++;
            }
            catch { }
            try { if (p != null && st.Pick != null && p.RightItem == st.Pick) p.UnequipItem(st.Pick, false); } catch { }
            yield return Sec(0.4f);
            try { loc.SetLanguage(st.OriginalLanguage); } catch { }
            try { if (Minimap.instance != null && Minimap.IsOpen()) Minimap.instance.SetMapMode(Minimap.MapMode.Small); } catch { }
            try { TreasureClient.Forget(); } catch { }
            // the pack goes back to what it held: anything above the baseline leaves
            int removedKinds = 0;
            try
            {
                if (inv != null && st.PackBase != null)
                    foreach (KeyValuePair<string, int> kv in TgPack(inv).ToList())
                    {
                        int extra = kv.Value - TgCount(st.PackBase, kv.Key);
                        if (extra > 0) { inv.RemoveItem(kv.Key, extra); removedKinds++; }
                    }
            }
            catch { }
            if (p != null && st.Moved && TgFlat(p.transform.position, st.Home) > 2f)
            {
                var back = new Vector3(st.Home.x, st.Home.y + 0.3f, st.Home.z);
                yield return TgMoveTo(back, back + st.HomeRot * Vector3.forward, true);
            }
            yield return Sec(1.0f);
            if (st.SettingsSet)
            {
                QuestConfig.TestQuests.Value = st.WasTest;
                QuestConfig.QuestBook.Value = st.WasBook;
                if (QuestConfig.TreasureLog != null) QuestConfig.TreasureLog.Value = st.WasLog;
            }
            bool packSame = inv != null && st.PackBase != null && TgSamePack(TgPack(inv), st.PackBase);
            bool home = p != null && TgFlat(p.transform.position, st.Home) <= 3f;
            int chestObjects = TreasureServer._world != null ? TreasureServer._world.ChestObjects : -1;
            int guardians = TreasureServer._world != null ? TreasureServer._world.GuardianCount : -1;
            bool english = loc != null && loc.GetSelectedLanguage() == st.OriginalLanguage && QText.Language == st.OriginalLanguage;
            Check(st.SettingsSet && QuestConfig.TestQuests.Value == st.WasTest && QuestConfig.QuestBook.Value == st.WasBook && packSame && home && english && !Minimap.IsOpen() && (chestObjects <= 0) && (guardians <= 0) && !QuestWindows.WindowOpen,
                "T11 what the phase set up is undone: settings, language, the pack, the pickaxe, the chests and guardians, the map screen, the player's place",
                $"Test Quests {QuestConfig.TestQuests.Value} (was {st.WasTest}), Quest Book {QuestConfig.QuestBook.Value} (was {st.WasBook}); language {loc?.GetSelectedLanguage()} (was {st.OriginalLanguage}); the pack is as before {packSame} ({removedKinds} kind(s) of item taken out); "
                + $"chest objects left {chestObjects}, guardians left {guardians}; the large map open {Minimap.IsOpen()}; the player is back at its place {home}; {revoked} unread map(s) taken back from the server's record. "
                + $"STAYS: the dug map and the opened chest's record in the world's treasure file ({TreasureServer.SavePath}) and the character's quest record, all inside this run's own saves folder, which goes with the run unless it was kept (-Keep)");
        }
    }
}
