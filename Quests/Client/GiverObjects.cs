using System;
using HarmonyLib;
using QuestMod.Quests.Client;
using UnityEngine;

namespace QuestMod.Quests.Client
{
    // A MARKED OBJECT AS A GIVER IN ITS OWN RIGHT (milestone 4, goal 3: the fallback when no other mod brings people). An admin bound a placed object with quest_bind;
    // the server keeps the binding and, in the table it sends each player (Server/GiverMarks.cs), names the object's own ZDO id beside the giver. These two patches are
    // the player's side of it: the use key on such an object opens the giver's dialog (through QuestingQuestAPI.Talk, so the server decides), and the line under the
    // crosshair says what it has for this player.
    //
    // A client can only ever ask: the table lists only objects that have something for THIS player (the server's word), and the server checks the reach and every rule
    // again when the dialog is requested. A person from another mod (Peons & Peasants) is not an object of this kind: its own mod calls Talk itself.
    //
    // NOT RUN IN A GAME. The two patch targets are private game methods (Player.Interact, Hud.UpdateCrosshair; decompile 1.0.32, Player.cs:4311, Hud.cs:817) and every body is
    // guarded, so a change in either costs this feature and never the game. The client autotest's "marked object gives a quest" phase is the evidence still owed.
    internal static class GiverObjects
    {
        private static string GiverOf(GameObject go)
        {
            if (go == null || GiverClient.Count == 0) return null;
            ZNetView view = go.GetComponentInParent<ZNetView>();
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            return zdo == null ? null : GiverClient.IdOfZdo(zdo.m_uid.UserID, zdo.m_uid.ID);
        }

        // The use key, pressed once (not held, not the alternate key) on a marked object that has something for the player.
        [HarmonyPatch(typeof(Player), "Interact")]
        internal static class InteractPatch
        {
            [HarmonyPrefix]
            private static bool Prefix(Player __instance, GameObject go, bool hold, bool alt)
            {
                try
                {
                    if (hold || alt || __instance == null || __instance != Player.m_localPlayer || __instance.InAttack() || __instance.InDodge()) return true;
                    string giver = GiverOf(go);
                    if (giver != null && QuestingQuestAPI.Talk(giver)) return false;   // opened (the server will answer); the object's own use is skipped
                }
                catch (Exception ex)
                {
                    if (!_warned) { _warned = true; Plugin.Log?.LogWarning($"quests: a marked object's use key failed (non-fatal, logged once). Reason: {ex.Message}"); }
                }
                return true;
            }
        }

        // The line under the crosshair: the mod's own two lines are added to whatever the object already says (a sign keeps its words).
        [HarmonyPatch(typeof(Hud), "UpdateCrosshair")]
        internal static class HoverPatch
        {
            [HarmonyPostfix]
            private static void Postfix(Hud __instance, Player player)
            {
                try
                {
                    if (GiverClient.Count == 0 || player == null || __instance == null || __instance.m_hoverName == null || TextViewerUp()) return;
                    string giver = GiverOf(player.GetHoverObject());
                    string text = Compose(__instance.m_hoverName.text, giver, s => Localization.instance.Localize(s));
                    if (text == null) return;
                    __instance.m_hoverName.text = text;
                    __instance.m_crosshair.color = Color.yellow;
                }
                catch (Exception ex)
                {
                    if (!_warned) { _warned = true; Plugin.Log?.LogWarning($"quests: a marked object's hover line failed (non-fatal, logged once). Reason: {ex.Message}"); }
                }
            }

            private static bool TextViewerUp() => TextViewer.instance != null && TextViewer.instance.IsVisible();
        }

        private static bool _warned;

        /// <summary>The crosshair line of a marked object (a bound sign, a notice board): the object's own words, then the use key with the verb and the work line the
        /// SERVER's table gives for this giver (QuestingQuestAPI.UseVerb, HoverLine). Null when the giver has nothing for this player: the object's own line stands.
        /// Pure but for <paramref name="localize"/> (the game's Localization, which turns $KEY_Use into the key's name), so the offline rig runs it.</summary>
        internal static string Compose(string existing, string giver, Func<string, string> localize)
        {
            if (giver == null) return null;
            string verb = QuestingQuestAPI.UseVerb(giver);
            if (verb == null) return null;
            string line = QuestingQuestAPI.HoverLine(giver);
            string ours = "[<color=yellow><b>$KEY_Use</b></color>] " + verb + (string.IsNullOrEmpty(line) ? "" : "\n" + line);
            return (string.IsNullOrEmpty(existing) ? "" : existing + "\n") + (localize != null ? localize(ours) : ours);
        }
    }
}
