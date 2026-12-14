// Ported from VALtimaOnline: TreasureMaps/TreasureClient.cs and TreasurePatches.cs (the reference copy, 2026-12-13).
// Changed: it decides nothing and holds no map: a map item is only a picture, the spot comes from the server when the map is used (a Read request), a blow is a
// request the server checks against its own position of the player, and a chest is opened by asking (TreasureServer). The old kill report and the RpcGuard are gone (the kill
// report is milestone 3's, already checked by the server). Every line of text is a 9L token the server names and this draws in the player's language.
using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using QuestMod.Configuration;
using UnityEngine;

namespace QuestMod.Quests.Treasure
{
    // THE TREASURE MAPS ON A CLIENT. It reports what only this client sees (an item was used, the ground was struck, a chest was used) as pointers, and shows what the
    // server answers (a pin, a line of text, a map used up). NOT run offline; shown only by a game.
    //  - Using a treasure map (the inventory's right click, a hotbar key) sends a Read request; the server answers with the spot of this player's own map of that level,
    //    and the client pins it and opens the large map there. The pin is the client's copy of what the server said and is not saved.
    //  - Ground struck by a pickaxe or a hoe near the pinned spot (a terrain operation wakes on the machine that struck) is reported as a Blow: where it landed. The
    //    server counts it only when ITS position of the player is at the spot. The client's own distance test is only so that a blow far from any spot costs no request.
    //  - Using a chest sends an Open request with the chest's id off its object; the loot, if the server allows it, arrives as a numbered grant like any reward.
    internal static class TreasureClient
    {
        private static Minimap.PinData _pin;
        private static bool _have;
        private static float _spotX, _spotZ;
        private static int _spotLevel;
        private static float _lastBlow = -10f, _lastMiss = -10f;
        private static readonly HashSet<string> Logged = new HashSet<string>();

        internal static void LogOnce(string what, Exception e)
        {
            if (Logged.Add(what)) Plugin.Log?.LogWarning($"treasure: {what} (non-fatal, logged once): {e.Message}");
        }

        private static bool Send(TreasureRequest request) => QuestSources.Server != null && QuestSources.Server.SendTreasure(request);

        // ---------------------------------------------------------------- words: tokens in, the player's language out

        private static string Word(string w) => string.IsNullOrEmpty(w) ? "" : w.StartsWith("qst_", StringComparison.Ordinal) ? QText.L(w) : w;

        private static string Say(string key, string a1 = "", string a2 = "") => QText.L(key, Word(a1), Word(a2));

        private static void Message(MessageHud.MessageType where, string text)
        {
            Player me = Player.m_localPlayer;
            if (me != null && !string.IsNullOrEmpty(text)) me.Message(where, text);
        }

        // ---------------------------------------------------------------- reading a map

        /// <summary>The prefix on Humanoid.UseItem: true when the item is a treasure map and was handled here (the game's own handling is skipped).</summary>
        internal static bool OnUse(Humanoid user, ItemDrop.ItemData item)
        {
            int level = TreasureItems.LevelOf(item);
            Player me = Player.m_localPlayer;
            if (level < 0 || me == null || user != me) return false;
            if (InventoryGui.IsVisible()) InventoryGui.instance.Hide();   // the map opens over the world, not over the pack
            if (!Send(new TreasureRequest { Op = TreasureOp.Read, Level = level }))
                Message(MessageHud.MessageType.Center, Say(TreasureRules.KeyOff));
            return true;
        }

        // ---------------------------------------------------------------- what the server shows

        internal static void OnNote(TreasureNote n)
        {
            if (n == null) return;
            switch (n.Show)
            {
                case TreasureShow.Spot:
                    _have = true;
                    _spotX = n.X;
                    _spotZ = n.Z;
                    _spotLevel = n.Level;
                    ShowPin(true);
                    Message(MessageHud.MessageType.TopLeft, Say(n.Key, n.A1, n.A2));
                    break;
                case TreasureShow.Notice:
                    Message(MessageHud.MessageType.TopLeft, Say(n.Key, n.A1, n.A2));
                    break;
                case TreasureShow.Center:
                    Message(MessageHud.MessageType.Center, Say(n.Key, n.A1, n.A2));
                    break;
                case TreasureShow.Spent:
                    Forget();
                    TakeOutOneMap(n.Level);
                    Message(MessageHud.MessageType.Center, Say(n.Key, n.A1, n.A2));
                    break;
            }
        }

        internal static void Forget()
        {
            _have = false;
            RemovePin();
        }

        private static bool Alive(Minimap mm, Minimap.PinData pin) => pin != null && mm.m_pins.Contains(pin);

        private static void RemovePin()
        {
            Minimap mm = Minimap.instance;
            if (mm != null && Alive(mm, _pin)) mm.RemovePin(_pin);
            _pin = null;
        }

        private static Minimap.PinType PinType()
        {
            string name = QuestConfig.TreasurePinIcon != null ? QuestConfig.TreasurePinIcon.Value : "Hildir1";
            if (Enum.TryParse(name ?? "", true, out Minimap.PinType t) && t != Minimap.PinType.None) return t;
            return Minimap.PinType.Icon3;
        }

        private static void ShowPin(bool openMap)
        {
            Minimap mm = Minimap.instance;
            if (mm == null || !_have) return;
            RemovePin();
            var at = new Vector3(_spotX, 0f, _spotZ);
            // not saved with the character: the pin is the server's last answer, and a map is read again to see it again
            _pin = mm.AddPin(at, PinType(), QText.L(TreasureRules.NameKey(_spotLevel)), false, false);
            if (openMap && (QuestConfig.TreasureOpenMap == null || QuestConfig.TreasureOpenMap.Value)) mm.ShowPointOnMap(at);
        }

        // The map is used up (the server has marked it dead already): one map of that level out of this player's own pack. Housekeeping, never a decision.
        private static void TakeOutOneMap(int level)
        {
            Player me = Player.m_localPlayer;
            if (me == null) return;
            Inventory inv = me.GetInventory();
            foreach (ItemDrop.ItemData item in new List<ItemDrop.ItemData>(inv.GetAllItems()))
            {
                if (TreasureItems.LevelOf(item) != level) continue;
                if (item.m_equipped) me.UnequipItem(item, false);
                inv.RemoveItem(item, 1);
                return;
            }
        }

        // ---------------------------------------------------------------- the ground was struck

        private static float Flat(Vector3 a, float x, float z)
        {
            float dx = a.x - x, dz = a.z - z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        // A digging tool in the hand: a pickaxe, a hoe or a cultivator.
        private static bool DiggingTool(Player me)
        {
            ItemDrop.ItemData w = me.RightItem;
            if (w == null || w.m_shared == null) return false;
            if (w.m_shared.m_skillType == Skills.SkillType.Pickaxes) return true;
            string n = w.m_shared.m_name;
            return n == "$item_hoe" || n == "$item_cultivator";
        }

        /// <summary>A pickaxe or a hoe worked the ground at <paramref name="point"/> (a terrain operation woke on this machine). Reported when it lands near the pinned spot.</summary>
        internal static void OnDigPoint(Vector3 point)
        {
            if (!_have) return;
            Player me = Player.m_localPlayer;
            if (me == null || !DiggingTool(me)) return;
            if (Flat(point, me.transform.position.x, me.transform.position.z) > TreasureBook.PlayerReach) return;   // a blow lands within the player's reach: an operation farther off is the world's
            float now = Time.unscaledTime;
            if (now - _lastBlow < 0.35f) return;   // a blow can wake more than one operation
            float radius = QuestConfig.TreasureDigDistance != null ? QuestConfig.TreasureDigDistance.Value : 6f;   // the server's own value, synced
            float d = Flat(point, _spotX, _spotZ);
            if (d <= radius + 2f)
            {
                _lastBlow = now;
                Send(new TreasureRequest { Op = TreasureOp.Blow, X = point.x, Z = point.z });
                return;
            }
            if (d <= radius * 3f && now - _lastMiss > 4f)
            {
                _lastMiss = now;
                Message(MessageHud.MessageType.Center, Say(TreasureRules.KeyCloseMiss));
            }
        }

        // ---------------------------------------------------------------- a chest was used

        /// <summary>The prefix on Container.Interact: true when the container is a treasure chest and was handled here (the game opens no window).</summary>
        internal static bool OnInteract(Container container, Humanoid character, bool hold)
        {
            TreasureChest chest = TreasureChest.Of(container);
            if (chest == null) return false;
            if (hold) return true;
            Player me = Player.m_localPlayer;
            if (me == null || character != me) return true;
            string id = chest.ChestId;
            if (id.Length == 0) return true;
            if (!Send(new TreasureRequest { Op = TreasureOp.Open, ChestId = id }))
                Message(MessageHud.MessageType.Center, Say(TreasureRules.KeyOff));
            return true;
        }

        // ---------------------------------------------------------------- for the tooltip

        internal static string TooltipLine(int level) =>
            QText.L("qst_tr_tip", QText.L(TreasureRules.BiomeKey(level)), level.ToString(CultureInfo.InvariantCulture));
    }

    // ---------------------------------------------------------------- the game hooks, one patch class each (Plugin applies them one at a time, so a game update that breaks one costs that feature)

    // A player uses an item (the inventory's right click, a hotbar key): a treasure map is read here instead of the game's "use it on what?". Any other item costs one lookup.
    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.UseItem))]
    internal static class TreasureUsePatch
    {
        private static bool Prefix(Humanoid __instance, ItemDrop.ItemData item)
        {
            try
            {
                if (item == null || __instance != Player.m_localPlayer) return true;
                return !TreasureClient.OnUse(__instance, item);
            }
            catch (Exception e)
            {
                TreasureClient.LogOnce("use hook", e);
                return true;
            }
        }
    }

    // The ground was worked by a pickaxe or a hoe: a terrain operation wakes on the machine that struck (the pickaxe's digg_v3, the hoe's paths and raises), and the blow is
    // the player's. Gated first on a field that is false unless this player has read a map.
    [HarmonyPatch(typeof(TerrainOp), "Awake")]
    internal static class TreasureTerrainPatch
    {
        private static void Postfix(TerrainOp __instance)
        {
            // the cheap tests first; and not the ghost of a piece being chosen (Player makes it with the operations switched off)
            if (TerrainOp.m_forceDisableTerrainOps) return;
            try
            {
                TreasureClient.OnDigPoint(__instance.transform.position);
            }
            catch (Exception e)
            {
                TreasureClient.LogOnce("dig hook", e);
            }
        }
    }

    // A treasure chest is used: the game opens no window; an Open request goes to the server. Every other container costs one GetComponent.
    [HarmonyPatch(typeof(Container), nameof(Container.Interact))]
    internal static class TreasureInteractPatch
    {
        private static bool Prefix(Container __instance, Humanoid character, bool hold, ref bool __result)
        {
            try
            {
                if (!TreasureClient.OnInteract(__instance, character, hold)) return true;
                __result = true;
                return false;
            }
            catch (Exception e)
            {
                TreasureClient.LogOnce("chest hook", e);
                return true;
            }
        }
    }

    // What a map says about itself in its tooltip: its level's biome.
    [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetTooltip), typeof(ItemDrop.ItemData), typeof(int), typeof(bool), typeof(float), typeof(int), typeof(bool))]
    internal static class TreasureTooltipPatch
    {
        private static void Postfix(ItemDrop.ItemData item, bool appending, ref string __result)
        {
            if (appending || item == null) return;
            try
            {
                int level = TreasureItems.LevelOf(item);
                if (level < 0) return;
                __result += "\n" + TreasureClient.TooltipLine(level);
            }
            catch (Exception)
            {
                // a tooltip never breaks
            }
        }
    }
}
