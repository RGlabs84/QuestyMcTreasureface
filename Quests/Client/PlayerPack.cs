// Ported from VALtimaOnline: Quests/Game/QuestInventory.cs (the reference copy, 2026-12-13) and its GameLabeler.SharedName.
// Changed: only the character's own inventory (no backpacks, no PackReach); the room check is always on; the applied ids are kept
// under this mod's own key (PackGrants.DataKey, scoped by world); the reasons are 9L tokens; the take is planned on plain data
// first (PackPlan.cs) and carried out as the plan says; an equipped stack is unequipped before it is removed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using QuestMod.Quests.Engine;
using UnityEngine;

namespace QuestMod.Quests.Client
{
    // THE LOCAL PLAYER'S OWN INVENTORY, as IQuestPack (Quests/IQuestPack.cs). Thin on purpose: it maps the game's Inventory and
    // ItemData to the plain stacks PackPlanning works on, and carries the plan out. It decides nothing about quests: the server's
    // request says what to take and give, and this says no when the pack cannot. Never created on a dedicated server (Plugin sets
    // QuestPacks.Current on a client only).
    //
    // The `reason` of a refusal is the TEXT in the player's own language (QText.L of a qst_pack_ token, with its words filled in),
    // not the token: a reason has words in it (how many, which item) and a token alone cannot carry them. The one exception is
    // NoPack's "qst_pack_none", which is the token; QText.L(token) turns it into text and leaves text as it is, so a caller that
    // wants the player's language can run any reason through QText.L.
    internal sealed class PlayerPack : IQuestPack
    {
        private const string Prefix = "quests: ";

        // ---- counting -------------------------------------------------------------------------------------------------------------------

        public int Count(string prefab, int quality, bool exact)
        {
            Player me = Player.m_localPlayer;
            string shared = SharedName(prefab);
            if (me == null || shared == null) return 0;
            return PackPlanning.Count(Snapshot(me.GetInventory()).Stacks, shared, quality, exact);
        }

        // ---- the hand-in ----------------------------------------------------------------------------------------------------------------

        public bool TryTake(IList<GrantLine> takes, IList<GrantLine> mayGive, out string reason)
        {
            reason = "";
            Player me = Player.m_localPlayer;
            if (me == null)
            {
                reason = QText.L("qst_pack_no_player");
                return false;
            }
            Inventory inv = me.GetInventory();

            var wanted = new List<PackTake>();
            if (takes != null)
            {
                foreach (GrantLine line in takes)
                {
                    if (line == null || line.Kind != GrantKind.Item) continue;
                    string shared = SharedName(line.Name);
                    if (shared == null)
                    {
                        reason = QText.L("qst_pack_unknown_item", line.Name);
                        return false;
                    }
                    wanted.Add(new PackTake { Name = shared, Count = line.Count, Quality = line.Quality, Exact = line.Exact, Keep = line.Keep });
                }
            }

            // The worst case of the reward. An item this game does not have is skipped here, as it is when the grant is applied: it cannot fill the pack.
            var gives = new List<PackGive>();
            if (mayGive != null)
            {
                foreach (GrantLine line in mayGive)
                {
                    if (line == null || line.Kind != GrantKind.Item) continue;
                    ItemDrop drop = ItemOf(line.Name);
                    if (drop == null) continue;
                    gives.Add(new PackGive { Name = drop.m_itemData.m_shared.m_name, Count = line.Count, Quality = line.Quality, MaxStack = drop.m_itemData.m_shared.m_maxStackSize });
                }
            }

            Snap snap = Snapshot(inv);
            PackPlan plan = PackPlanning.Plan(snap.Stacks, inv.GetWidth() * inv.GetHeight(), wanted, gives);
            if (!plan.Ok)
            {
                reason = QText.L(plan.ReasonKey, plan.ReasonWords(Localized));
                return false;
            }

            // Nothing has left the pack yet. Check that every stack the plan names is still where it was and still big enough, so the
            // removals below cannot stop half way (nothing else runs between the plan and here).
            foreach (PackRemoval r in plan.Removals)
            {
                ItemDrop.ItemData item = snap.Items[r.Index];
                if (!inv.ContainsItem(item) || item.m_stack < r.Amount)
                {
                    reason = QText.L("qst_pack_changed");
                    return false;
                }
            }

            foreach (PackRemoval r in plan.Removals)
            {
                ItemDrop.ItemData item = snap.Items[r.Index];
                if (item.m_equipped && r.Amount >= item.m_stack) me.UnequipItem(item, false);   // a worn or held item leaves the pack the way Humanoid.DropItem does it
                inv.RemoveItem(item, r.Amount);
            }
            return true;
        }

        // ---- grants ---------------------------------------------------------------------------------------------------------------------

        public bool Apply(Grant grant, out string reason)
        {
            reason = "";
            Player me = Player.m_localPlayer;
            if (me == null)
            {
                reason = QText.L("qst_pack_no_player");
                return false;
            }
            if (grant == null || string.IsNullOrEmpty(grant.Id))
            {
                reason = QText.L("qst_pack_bad_grant");
                return false;
            }

            ClientLedger ledger = ReadLedger(me);
            GrantResult result = PackGrants.Once(ledger, ScopedId(grant.Id), () => ApplyLines(me, grant));
            if (result == GrantResult.NotNow)
            {
                reason = QText.L("qst_pack_none");
                return false;
            }
            if (result == GrantResult.Applied) WriteLedger(me, ledger);
            return true;   // Applied, or Repeat: the reward is in this character's hands either way
        }

        public bool WasApplied(string grantId)
        {
            Player me = Player.m_localPlayer;
            return me != null && !string.IsNullOrEmpty(grantId) && ReadLedger(me).Has(ScopedId(grantId));
        }

        // Lines are independent: one that cannot be applied (an item this game does not have, a skill nothing defines) is logged and
        // skipped, and the grant still counts as applied, because holding it back would keep the server resending it for ever.
        private static bool ApplyLines(Player me, Grant grant)
        {
            if (grant.Lines == null) return true;
            foreach (GrantLine line in grant.Lines)
            {
                if (line == null) continue;
                try
                {
                    ApplyLine(me, line);
                }
                catch (Exception e)
                {
                    Plugin.Log?.LogWarning($"{Prefix}a reward line could not be applied ({line.Kind} {line.Name}), the rest still are (non-fatal). Reason: {e.Message}");
                }
            }
            return true;
        }

        private static void ApplyLine(Player me, GrantLine line)
        {
            switch (line.Kind)
            {
                case GrantKind.Item:
                    AddItem(me, line);
                    break;
                case GrantKind.SkillXp:
                    RaiseSkill(me, line);
                    break;
                case GrantKind.KeyAdd:
                    if (!string.IsNullOrEmpty(line.Name)) me.AddUniqueKey(line.Name);
                    break;
                case GrantKind.KeyRemove:
                    if (!string.IsNullOrEmpty(line.Name)) me.RemoveUniqueKey(line.Name);
                    break;
                case GrantKind.Message:
                    if (MessageHud.instance != null && !string.IsNullOrEmpty(line.Name)) MessageHud.instance.ShowMessage(MessageHud.MessageType.Center, line.Name);
                    break;
            }
        }

        // The pack takes what it can; whatever does not fit is dropped at the player's feet by Valheim's own AddItem (the claim was checked
        // for room first, so this is only for what happened in between). Inventory.AddItem(name, ...) is Inventory.cs:961.
        private static void AddItem(Player me, GrantLine line)
        {
            ItemDrop drop = ItemOf(line.Name);
            if (drop == null)
            {
                Plugin.Log?.LogWarning($"{Prefix}the reward item '{line.Name}' is not in this game, so it is skipped");
                return;
            }
            int count = Math.Max(1, line.Count);
            ItemDrop.ItemData added = me.GetInventory().AddItem(line.Name, count, Math.Max(1, line.Quality), 0, 0L, "", false);
            if (added == null)
            {
                // Inventory.AddItem(name, ...) drops what does not fit at the player's feet, EXCEPT an item that does not stack when the pack has no empty slot at all: it
                // returns null before anything is made (Inventory.cs:975-978). A treasure map (and the odd necklace in a chest) is such an item; it is dropped here the same way,
                // never lost.
                if (DropAtFeet(me, line.Name, drop, count, Math.Max(1, line.Quality))) return;
                Plugin.Log?.LogWarning($"{Prefix}the reward item '{line.Name}' could not be added: the pack has no room for a single one");
                return;
            }
            if (MessageHud.instance != null)
                MessageHud.instance.ShowMessage(MessageHud.MessageType.TopLeft, "$msg_added " + drop.m_itemData.m_shared.m_name, count, drop.m_itemData.GetIcon());
        }

        private static bool DropAtFeet(Player me, string prefabName, ItemDrop drop, int count, int quality)
        {
            try
            {
                GameObject prefab = ObjectDB.instance.GetItemPrefab(prefabName);
                if (prefab == null) return false;
                int max = Math.Max(1, drop.m_itemData.m_shared.m_maxStackSize);
                for (int left = count; left > 0;)
                {
                    int n = Math.Min(left, max);
                    ItemDrop.ItemData extra = drop.m_itemData.Clone();
                    extra.m_dropPrefab = prefab;
                    extra.m_stack = n;
                    extra.m_quality = quality;
                    extra.m_durability = extra.GetMaxDurability();
                    extra.m_worldLevel = (byte)Game.m_worldLevel;
                    ItemDrop.DropItem(extra, n, me.transform.position + me.transform.forward * 0.8f + Vector3.up, Quaternion.identity);
                    left -= n;
                }
                Plugin.Log?.LogInfo($"{Prefix}the pack had no empty slot for '{prefabName}': it was dropped at the player's feet");
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning($"{Prefix}could not drop '{prefabName}' at the player's feet (non-fatal). Reason: {e.Message}");
                return false;
            }
        }

        // The amount is a raise factor, the number Player.RaiseSkill takes (one swing of a sword is 1): Skills.Skill.Raise adds
        // m_increseStep * factor * the world's gain rate. Experience goes to a skill this game defines, and to no other: raising a
        // skill nothing defines makes an entry with no definition, and the skill save then throws on it.
        private static void RaiseSkill(Player me, GrantLine line)
        {
            Skills skills = me.GetSkills();
            if (skills == null || !TryResolveSkill(skills, line.Name, out Skills.SkillType type))
            {
                Plugin.Log?.LogWarning($"{Prefix}the skill '{line.Name}' is not defined in this game, so its experience reward is skipped");
                return;
            }
            if (!(line.Amount > 0)) return;
            me.RaiseSkill(type, (float)line.Amount);
        }

        // A vanilla skill by its name ("Swords"), else a mod's skill, whose type is the stable hash of its name (what Jotunn's SkillManager uses).
        internal static bool TryResolveSkill(Skills skills, string name, out Skills.SkillType type)
        {
            type = Skills.SkillType.None;
            if (string.IsNullOrEmpty(name)) return false;
            Skills.SkillType found;
            if (Enum.TryParse(name, true, out Skills.SkillType vanilla) && vanilla != Skills.SkillType.None && Enum.IsDefined(typeof(Skills.SkillType), vanilla)) found = vanilla;
            else found = (Skills.SkillType)Math.Abs(name.GetStableHashCode());
            type = found;
            return found != Skills.SkillType.None && skills.m_skills.Exists(d => d.m_skill == found);
        }

        // ---- the applied ids, in the character's own save -----------------------------------------------------------------------------------

        private static string ScopedId(string grantId)
        {
            long uid = ZNet.World != null ? ZNet.World.m_uid : 0L;
            return PackGrants.ScopedId(uid, grantId);
        }

        private static ClientLedger ReadLedger(Player me)
        {
            me.m_customData.TryGetValue(PackGrants.DataKey, out string saved);
            return ClientLedger.Parse(saved);
        }

        // A dictionary write: the file is saved when the game saves the character (QuestPins does the same).
        private static void WriteLedger(Player me, ClientLedger ledger)
        {
            try
            {
                me.m_customData[PackGrants.DataKey] = ledger.Serialize();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"{Prefix}could not record an applied reward in the character (non-fatal, it may be given again). Reason: {ex.Message}");
            }
        }

        // ---- the game's items as plain stacks -----------------------------------------------------------------------------------------------

        private sealed class Snap
        {
            internal readonly List<PackStack> Stacks = new List<PackStack>();
            internal readonly List<ItemDrop.ItemData> Items = new List<ItemDrop.ItemData>();
        }

        // The pack in the order a hand-in takes from it: what is not worn or held first, then the lowest quality that still
        // qualifies, then the smallest stack (it frees a slot soonest). OrderBy keeps the pack's own order between equals.
        // A stack of another world level cannot be joined by a new item (FindFreeStackItem, Inventory.cs:543), so it is given as full.
        private static Snap Snapshot(Inventory inv)
        {
            var snap = new Snap();
            foreach (ItemDrop.ItemData item in inv.GetAllItems().OrderBy(i => i.m_equipped).ThenBy(i => i.m_quality).ThenBy(i => i.m_stack))
            {
                int max = item.m_shared.m_maxStackSize;
                snap.Items.Add(item);
                snap.Stacks.Add(new PackStack
                {
                    Name = item.m_shared.m_name,
                    Quality = item.m_quality,
                    Stack = item.m_stack,
                    MaxStack = item.m_worldLevel == Game.m_worldLevel ? max : Math.Min(max, item.m_stack)
                });
            }
            return snap;
        }

        // ---- names ----------------------------------------------------------------------------------------------------------------------

        private static ItemDrop ItemOf(string prefab)
        {
            if (string.IsNullOrEmpty(prefab) || ObjectDB.instance == null) return null;
            GameObject go = ObjectDB.instance.GetItemPrefab(prefab);
            ItemDrop item = go != null ? go.GetComponent<ItemDrop>() : null;
            return item != null && item.m_itemData != null && item.m_itemData.m_shared != null ? item : null;
        }

        // The item's shared name ("$item_deerhide") for a prefab name, or null when this game has no such item.
        private static string SharedName(string prefab)
        {
            ItemDrop item = ItemOf(prefab);
            return item != null ? item.m_itemData.m_shared.m_name : null;
        }

        // A shared name in the player's game language. Never throws.
        private static string Localized(string sharedName)
        {
            try
            {
                return Localization.instance != null ? Localization.instance.Localize(sharedName) : sharedName;
            }
            catch (Exception)
            {
                return sharedName;
            }
        }
    }
}
