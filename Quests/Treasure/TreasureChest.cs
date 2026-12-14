// Ported from VALtimaOnline: TreasureMaps/TreasureChest.cs (the reference copy, 2026-12-13).
// Changed: the access rules (who may open, the guardians) are the SERVER's now (TreasureBook.Open), so this component keeps only the discovery effect and the facts the
// client reads off the chest's object to say which chest it used; the keys are this mod's own. Changed 2026-12-14 (owner's decision, "vanilla buried chest"): there is no
// rise any more. The server writes the chest into the ground at once, at its buried height and lean; this component only plays the loot-spawn effect the game's own
// LootSpawner plays when its loot appears.
using System;
using UnityEngine;

namespace QuestMod.Quests.Treasure
{
    // THE TREASURE CHEST ITSELF, on every client that has it near. The server authors the chest's ZDO (position, turn, level, id, when it appeared); this component plays the
    // loot-spawn effect when a chest that has only just appeared comes into being near a player, and nothing else: the chest stands where the ZDO puts it (set into the
    // ground, TreasureGround.ChestSunkMetres), from the first frame, and the game's own Container opens and draws it.
    // What a player may do with the chest is not decided here: using it sends an Open request (TreasureClient) and the server answers.
    // The keys are permanent once a world has been saved with them.
    internal sealed class TreasureChest : MonoBehaviour
    {
        internal const string KeyId = "QuestMod_TcId";            // the chest's id (the map's id): what the client names in an Open request
        internal const string KeyLevel = "QuestMod_TcLevel";
        internal const string KeyRaised = "QuestMod_TcRaised";    // ZNet.GetTime().Ticks when the chest appeared (the key keeps its old name: saved worlds hold it)
        internal const string KeyGuardian = "QuestMod_TgChest";   // on a guardian: the id of the chest it guards

        /// <summary>A chest this young (seconds) is one the player has just dug up: the effect plays for it; an older one was already there.</summary>
        internal const float JustAppearedSeconds = 3f;

        private ZNetView _nview;
        internal bool Played;   // the effect has been played for this chest (the client rig reads it)

        internal static TreasureChest Of(Container c) => c != null ? c.GetComponent<TreasureChest>() : null;

        private void Awake()
        {
            _nview = GetComponent<ZNetView>();
            if (!_nview || !_nview.IsValid()) return;
            if (Age() < JustAppearedSeconds)
            {
                Played = true;
                PlayEffects();
            }
        }

        /// <summary>Seconds since the chest appeared (large when the ZDO has no time).</summary>
        internal float Age()
        {
            if (_nview == null || !_nview.IsValid() || ZNet.instance == null) return 9999f;
            long ticks = _nview.GetZDO().GetLong(KeyRaised, 0L);
            if (ticks == 0L) return 9999f;
            return (float)(ZNet.instance.GetTime() - new DateTime(ticks)).TotalSeconds;
        }

        // LootSpawner_pineforest's m_spawnEffect (the game's bundle c4210710, 1.0.32): vfx_lootspawn, sfx_lootspawn and sfx_secretfound, made where the loot appears
        private static readonly string[] LootSpawnEffects = { "vfx_lootspawn", "sfx_lootspawn", "sfx_secretfound" };

        private void PlayEffects()
        {
            ZNetScene zns = ZNetScene.instance;
            if (zns == null) return;
            // the ground point above the chest's foot (the chest is set ChestSunkMetres below it)
            Vector3 at = transform.position + Vector3.up * TreasureGround.ChestSunkMetres;
            foreach (string name in LootSpawnEffects)
            {
                GameObject prefab = zns.GetPrefab(name);
                if (prefab != null) Instantiate(prefab, at, Quaternion.identity);
            }
        }

        /// <summary>The chest's id off its object, or "" (the server looks it up in its own records; the id is only a pointer).</summary>
        internal string ChestId => _nview != null && _nview.IsValid() ? _nview.GetZDO().GetString(KeyId, "") : "";
    }
}
