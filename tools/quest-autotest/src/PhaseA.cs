// Phase A (boot): the mod is loaded at the version under test, and each of its patches is really on its target.
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using QuestMod;
using UnityEngine;

namespace QuestAutoTest
{
    public partial class AutoTest
    {
        static bool Patched(Type type, string method) =>
            Harmony.GetPatchInfo(AccessTools.Method(type, method))?.Owners.Contains(ModInfo.Guid) == true;

        IEnumerator PhaseA()
        {
            Check(BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(ModInfo.Guid, out var info), "A1 the mod is loaded",
                info != null ? $"{info.Metadata.Name} {info.Metadata.Version}" : "not in the chainloader");
            string want = Environment.GetEnvironmentVariable("QUEST_EXPECT_VERSION");
            if (!string.IsNullOrEmpty(want)) Check(ModInfo.Version == want, "A2 the plugin version is the one under test", $"{ModInfo.Version} (want {want})");

            var targets = new[]
            {
                Tuple.Create(typeof(Localization), "SetupLanguage", "9L"),
                Tuple.Create(typeof(ZNet), "OnNewConnection", "the quest channel"),
                Tuple.Create(typeof(ZNet), "Disconnect", "a player who leaves is forgotten"),
                Tuple.Create(typeof(ZNet), "Save", "the quest file with every world save"),
                Tuple.Create(typeof(ZNet), "Shutdown", "the quest file when the world ends"),
                Tuple.Create(typeof(Terminal), "InitTerminal", "the console commands"),
                Tuple.Create(typeof(Chat), "HasFocus", "the input gate"),
                Tuple.Create(typeof(GameCamera), "UpdateMouseCapture", "the cursor"),
                Tuple.Create(typeof(Menu), "Show", "one Esc, one thing"),
                Tuple.Create(typeof(ZInput), "Internal_GetMouseScrollWheel", "the wheel"),
            };
            var missing = targets.Where(t => !Patched(t.Item1, t.Item2)).Select(t => $"{t.Item1.Name}.{t.Item2} ({t.Item3})").ToList();
            Check(missing.Count == 0, "A3 every patch of the mod is on its target", missing.Count == 0 ? $"{targets.Length} of {targets.Length}" : "missing: " + string.Join(", ", missing));
            Check(!Plugin.Headless, "A4 the mod knows it is a client", $"headless {Plugin.Headless}, graphics device {SystemInfo.graphicsDeviceType}");

            // A8 moved to the offline rig (tools\quest-offline\Program.cs, G1) on 2026-12-13: it only reads the built DLL and needs no game.
            yield break;
        }
    }
}
