using System;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using QuestMod.Configuration;
using QuestMod.Quests;
using QuestMod.Quests.Server;
using QuestMod.UI;
using UnityEngine;
using UnityEngine.Rendering;

namespace QuestMod
{
    // The plugin. Modelled on AwayFromHome's Plugin.cs: settings first, then the words, then each patch class applied by
    // itself, so one that fails costs its own feature and never the whole mod.
    //
    // One DLL runs in two places and does different work in each:
    //   on a SERVER (a dedicated one, or a player's game hosting the world) it holds the quest book and decides (QuestServer);
    //   on a CLIENT it draws the windows and asks (QuestWindows through a quest source).
    // A player's own game that hosts a world is both at once.
    [BepInPlugin(ModInfo.Guid, ModInfo.Name, ModInfo.Version)]
    public class Plugin : BaseUnityPlugin
    {
        private readonly Harmony _harmony = new Harmony(ModInfo.Guid);

        // A dedicated server has no graphics device, no cursor and no windows: nothing that draws is patched or run there.
        // Asked once, and on first use, not in a static initializer: the offline checks load this assembly with no Unity
        // player behind it, and a native call in the type's initializer would fail every read of Plugin.Log there.
        private static bool? _headless;
        internal static bool Headless
        {
            get
            {
                if (_headless == null) _headless = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
                return _headless.Value;
            }
        }

        private static readonly Type[] PatchTypes =
        {
            typeof(QuestLocalizationPatch),
            typeof(QuestServer.NewConnectionPatch),
            typeof(QuestServer.DisconnectPatch),   // a player who leaves is forgotten (their dialog, a waiting take)
            typeof(KillGame.DeathPatch),  // a creature this machine owns died: tell the server (a server credits it itself)
            typeof(QuestSavePatch),       // the quest file is written with every world save
            typeof(QuestShutdownPatch),   // and once more when the world ends
            typeof(QuestCommands),
            // The treasure maps (milestone 5): the items and chests the game must know on every machine, and the console commands.
            typeof(Quests.Treasure.TreasureItems.AwakePatch),
            typeof(Quests.Treasure.TreasureItems.CopyPatch),
            typeof(Quests.Treasure.TreasureItems.SceneAwakePatch),
            typeof(Quests.Treasure.TreasureCommands),
            // The notice board (milestone 8a): its prefab on every machine, the hammer's table after a new ObjectDB, the admin's console commands.
            typeof(NoticeBoardPrefab.SceneAwakePatch),
            typeof(NoticeBoardMenu.CopyPatch),
            typeof(NoticeBoardNet),
            typeof(NoticeBoardNet.ZdoDataPatch),   // the server notes which connection sent each new object, so a board is judged by its sender
            typeof(NoticeBoardNet.CreatePatch),
        };

        private static readonly Type[] ClientPatchTypes =
        {
            // The cursor and the game's input, for any open window (libs-Tools/SharedUI/UIFocus.cs).
            typeof(SharedUI.UIFocus.UIFocusPatch),
            // Menus schema rules 8 and 8b: the wheel does not zoom the camera, one Esc closes one thing.
            typeof(QuestWindowRegistry.MenuShowPatch),
            typeof(QuestWindowRegistry.WheelPatch),
            // A marked object that has work for the player: the use key opens its dialog, and a line says so (Quests\Client\GiverObjects.cs).
            typeof(QuestMod.Quests.Client.GiverObjects.InteractPatch),
            typeof(QuestMod.Quests.Client.GiverObjects.HoverPatch),
            // The treasure maps' client half (milestone 5): a map is read, the ground is struck, a chest is used, a tooltip.
            typeof(Quests.Treasure.TreasureUsePatch),
            typeof(Quests.Treasure.TreasureTerrainPatch),
            typeof(Quests.Treasure.TreasureInteractPatch),
            typeof(Quests.Treasure.TreasureTooltipPatch),
        };

        public static Plugin Instance;
        public static ManualLogSource Log;

        private bool _hadWorld;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            // Before ZNet.Awake wires up ServerSync's handshake, so the settings are part of the login.
            QuestConfig.Init(Config);

            // 9L: the words first, so the SetupLanguage postfix has them the first time Valheim builds its Localization.
            QuestLocalization.Setup();

            int applied = ApplyPatches(PatchTypes) + (Headless ? 0 : ApplyPatches(ClientPatchTypes));
            int wanted = PatchTypes.Length + (Headless ? 0 : ClientPatchTypes.Length);

            QuestCommands.RegisterNow();
            Quests.Treasure.TreasureCommands.RegisterNow();
            NoticeBoardNet.RegisterNow();

            // Slice 2: the player's own pack does the work of a hand-in and a reward on THIS machine (inventory is client-owned). A
            // dedicated server keeps NoPack: it has no player's pack, and it never moves an item.
            if (!Headless) QuestMod.Quests.QuestPacks.Current = new QuestMod.Quests.Client.PlayerPack();

            // The marks over givers follow the pack (Quests/Client/MarkRefine.cs): the client reads the server's own journal and the same journal counted from the pack, and lowers a
            // "ready" mark to "in progress" only when the two prove no quest can truly be handed in. Read only; nothing is sent. A dedicated server draws no marks.
            if (!Headless)
            {
                QuestMod.Quests.Client.MarkRefine.RawJournal = () => QuestMod.Quests.QuestSources.Server.RawJournalJson();
                QuestMod.Quests.Client.MarkRefine.CountedJournal = () => QuestMod.Quests.QuestSources.Server.JournalJson();
            }

            // The game may have built its Localization before the patch was applied. m_instance, never the instance getter:
            // the getter BUILDS a Localization where there is none, on a headless server too (9L recipe, Better Continents' note).
            try
            {
                if (!Headless && Localization.m_instance != null) QuestLocalization.Apply(Localization.m_instance, Localization.m_instance.GetSelectedLanguage());
            }
            catch (Exception ex)
            {
                Log.LogWarning($"Localization: could not add the mod's words at start (English stays). Reason: {ex.Message}");
            }

            Log.LogInfo($"{ModInfo.Name} v{ModInfo.Version} loaded: {applied} of {wanted} patch classes applied, running as {(Headless ? "a dedicated server (no windows)" : "a client")}.");
        }

        private int ApplyPatches(Type[] types)
        {
            int applied = 0;
            foreach (Type patchType in types)
            {
                try
                {
                    _harmony.PatchAll(patchType);
                    applied++;
                    Log.LogInfo($"patched {patchType.Name} successfully.");
                }
                catch (Exception ex)
                {
                    Log.LogError($"failed to patch {patchType.Name} - the feature it belongs to is off. Reason: {ex}");
                }
            }
            return applied;
        }

        private void Update()
        {
            bool world = ZNet.instance != null;
            if (_hadWorld && !world) WorldEnded();
            _hadWorld = world;

            // The server's half, wherever the server is.
            try
            {
                QuestServer.Tick();
            }
            catch (Exception ex)
            {
                Log.LogError($"quests: the server's tick failed (non-fatal). Reason: {ex}");
            }

            // The notice board: the server judges every board in the world; a player's game asks whether it may build one.
            try
            {
                NoticeBoardNet.ServerTick();
                if (!Headless) NoticeBoardNet.ClientTick();
            }
            catch (Exception ex)
            {
                Log.LogError($"notice board: the tick failed (non-fatal). Reason: {ex}");
            }

            if (Headless) return;

            // The client's half. The registry first: it closes windows for a vanilla menu and raises the cursor and input claims
            // from Update, never from OnGUI (UIFocus.cs, gotcha 3).
            QuestWindowRegistry.Tick();
            QuestWindows.Tick();

            // What another mod can read through QuestingQuestAPI has changed: tell its listeners, once, from Update.
            QuestingQuestAPI.Tick();
        }

        // The program is quitting (a dedicated server told to stop): a last write of the quest file, in case the world's own shutdown was skipped.
        // Writing twice is harmless: the second finds the session already closed.
        private void OnApplicationQuit()
        {
            try
            {
                QuestServer.OnShutdown();
            }
            catch (Exception ex)
            {
                Log?.LogWarning($"quests: the last save at quit failed (non-fatal). Reason: {ex.Message}");
            }
        }

        private void OnGUI()
        {
            if (Headless) return;

            try
            {
                QuestTrackerReadout.Draw();
            }
            catch (Exception ex)
            {
                if (Event.current != null && Event.current.type == EventType.Repaint) Log.LogWarning($"quests: the pinned quests could not be drawn (non-fatal). Reason: {ex.Message}");
            }

            // After the readout: a window is drawn over it.
            QuestWindows.Draw();
        }

        // Nothing that belonged to the world that just closed may stand: the documents, an open window, the server's book.
        private static void WorldEnded()
        {
            try
            {
                if (!Headless)
                {
                    QuestWindows.ResetSession();
                    QuestWindowRegistry.CloseAll();
                }
                QuestingQuestAPI.WorldEnded();
                Quests.Treasure.TreasureClient.Forget();
                QuestSources.Reset();
                QuestServer.Reset();
                NoticeBoardNet.Reset();
                if (!Headless) NoticeBoardMenu.Forget();
            }
            catch (Exception ex)
            {
                Log.LogWarning($"quests: clearing up after the world failed (non-fatal). Reason: {ex.Message}");
            }
        }
    }
}
