using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using QuestMod.Configuration;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Server
{
    // THE DECISIONS OF SERVING THE REAL BOOK THAT NEED NO GAME (milestone 2, slice 3): which book, where the quests and the save
    // live, what is written on the first run, how a change in the quest folder is noticed, what the engine can run today, and how
    // an admin binds a placed object as a giver. QuestServer and ServerGame bring the game's facts (the config folder, the world's
    // name, the objects) to it; tools/quest-offline/ServeTests.cs drives it as it is.
    internal static class ServeRules
    {
        // THE DEFAULT BOOK IS FILES. A server that installs the mod and changes nothing serves the starter set (written into the
        // quest folder on its first start) and saves each character's progress beside the world. Off is for a server that carries the
        // mod only because the handshake demands it of every client; Test is a fixture.
        internal const QuestBookMode DefaultBook = QuestBookMode.Files;

        // THE SETTINGS, ONE BOOK. "Test Quests" (the bool the rigs flip, and which has always meant "serve the three test quests")
        // keeps its meaning: on, it wins. Off, Quest Book decides.
        internal static QuestBookMode Choose(bool testQuests, QuestBookMode setting) => testQuests ? QuestBookMode.Test : setting;

        // ---- where things live ---------------------------------------------------------------------------------------------------

        // BepInEx/config/<ModInfo.ConfigFolder>/quests. Every *.json under it is a quest file (QuestLoader.ReadFolder). Anything that
        // is not a quest file (a later milestone's quest-sets.json) lives in the folder ABOVE it, never in here.
        internal const string QuestFolderName = "quests";

        internal static string QuestFolderOf(string bepInExConfigPath) => Path.Combine(Path.Combine(bepInExConfigPath, ModInfo.ConfigFolder), QuestFolderName);

        // The save file: beside the world's save, in the same root folder as the world's own folder (worlds_local/<world>/ and
        // worlds_local/<world>.questmod.json), with the engine's safe writing (StoreFile). The name has the extension ".json", which
        // the game's save scanner does not take for a world save (libs-Tools/VALHEIM-1.0-SAVE-SYSTEM-FACTS.md; SaveSystem.IsWorldSaveExtension,
        // SaveSystem.cs:149). It is NOT inside the world's folder: a world renamed, copied or backed up there loses what the game does not
        // know about (the same facts sheet), and a file at the root is left alone by all of those.
        internal const string SaveSuffix = ".questmod.json";

        internal static string SavePath(string worldsRoot, string worldName) => Path.Combine(worldsRoot, SafeFileName(worldName) + SaveSuffix);

        internal static string SafeFileName(string name)
        {
            var sb = new StringBuilder();
            foreach (char c in name ?? "")
                sb.Append(Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? '_' : c);
            string s = sb.ToString().Trim();
            return s.Length == 0 ? "world" : s;
        }

        // quest-sets.json (sets to towns and areas; Server/QuestSets.cs) is the SERVER'S file in the folder ABOVE the quest folder, and its example beside it.
        internal const string SetsFileName = "quest-sets.json";
        internal const string SetsExampleName = "quest-sets.example.json";
        internal const string SetsExampleResource = "QuestMod.Quests.quest-sets.example.json";

        internal static string SetsPathOf(string questFolder) => Path.Combine(ParentOf(questFolder), SetsFileName);
        internal static string SetsExamplePathOf(string questFolder) => Path.Combine(ParentOf(questFolder), SetsExampleName);

        private static string ParentOf(string questFolder)
        {
            string full = Path.GetFullPath(questFolder ?? "").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return Path.GetDirectoryName(full) ?? full;
        }

        // "length|last write" of a file, or "" when it is not there: a cheap way to notice that quest-sets.json changed.
        internal static string StampOf(string path)
        {
            try
            {
                var info = new FileInfo(path);
                return info.Exists ? info.Length + "|" + info.LastWriteTimeUtc.Ticks : "";
            }
            catch (Exception)
            {
                return "";
            }
        }

        internal static string SetsExampleText()
        {
            using (Stream s = typeof(ServeRules).Assembly.GetManifestResourceStream(SetsExampleResource))
            {
                if (s == null) return null;
                using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
            }
        }

        // Writes the example once, beside the quest folder, when the quest folder was just made (the same moment as the starter set). An admin who deletes it
        // keeps it deleted. True when it wrote; never throws.
        internal static bool EnsureSetsExample(string questFolder, string text, out string problem)
        {
            problem = null;
            if (string.IsNullOrEmpty(questFolder) || text == null) return false;
            string target = SetsExamplePathOf(questFolder);
            try
            {
                if (File.Exists(target)) return false;
                string tmp = target + ".tmp";
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                File.Move(tmp, target);
                return true;
            }
            catch (Exception ex)
            {
                problem = "the example of quest-sets.json could not be written to " + target + ": " + ex.Message;
                return false;
            }
        }

        // ---- the starter set -------------------------------------------------------------------------------------------------------

        // The starter set is Meadowstead's three first quests (our own words and names, the owner's decision of 2026-12-13), embedded from Server/StarterQuests/. The engine tests run
        // the same quests from their own fixture; ServeTests V13 fails if the two differ anywhere below the header comment.
        internal const string StarterResource = "QuestMod.Quests.first-steps.json";
        internal const string StarterFileName = "first-steps.json";

        internal static string StarterText()
        {
            using (Stream s = typeof(ServeRules).Assembly.GetManifestResourceStream(StarterResource))
            {
                if (s == null) return null;
                using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
            }
        }

        // Writes the starter set when the quest folder does NOT exist, and only then: an admin who deletes a quest keeps it deleted, and
        // one who empties the folder gets an empty folder. True when it wrote. Never throws; `problem` says why it did not.
        internal static bool EnsureStarter(string folder, string text, out string problem)
        {
            problem = null;
            if (string.IsNullOrEmpty(folder) || text == null) return false;
            try
            {
                if (Directory.Exists(folder)) return false;
                Directory.CreateDirectory(folder);
                string target = Path.Combine(folder, StarterFileName);
                string tmp = target + ".tmp";
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                File.Move(tmp, target);
                return true;
            }
            catch (Exception ex)
            {
                problem = "the starter quests could not be written to " + folder + ": " + ex.Message;
                try
                {
                    // leave no half-made folder behind: the next start tries again
                    if (Directory.Exists(folder) && Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder);
                }
                catch (Exception)
                {
                }
                return false;
            }
        }

        // ---- noticing a change -------------------------------------------------------------------------------------------------------

        // One string that changes when a quest file is added, removed, resized or saved (the same files QuestLoader.ReadFolder reads). The
        // server compares it every few seconds instead of running a file watcher: nothing runs on another thread.
        internal static string Fingerprint(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return "";
            var parts = new List<string>();
            foreach (string found in Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories))
            {
                if (!found.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                var info = new FileInfo(found);
                parts.Add(found + "|" + info.Length + "|" + info.LastWriteTimeUtc.Ticks);
            }
            parts.Sort(StringComparer.Ordinal);
            return string.Join("\n", parts);
        }

        // ---- what the engine can run today -----------------------------------------------------------------------------------------------

        // Kills are credited since milestone 3 (owner's answer q07, "old-plus-death"): a creature's owner reports its death, and the server
        // credits the attackers its OWN copy of the creature shows, once it has seen the creature go (Server/KillRules.cs, KillGame.cs).
        // While this was false a kill objective could never be finished, and the loader's own rule switched such a quest off with a plain
        // message ("which this version of the mod cannot run yet"): the starter set's boars quest was off. It is on now.
        internal const bool KillsAreCredited = true;

        internal static bool IsKindActive(ObjectiveKind kind) =>
            kind == ObjectiveKind.Talk || kind == ObjectiveKind.Collect || (kind == ObjectiveKind.Kill && KillsAreCredited) || kind == ObjectiveKind.Outside;   // outside: another mod's own count (milestone 4)
    }

    // AN ADMIN BINDS A PLACED OBJECT AS A GIVER (the old `vq bind`). The server keeps the binding in the store (QuestStore.BoundGivers):
    // a client can write any ZDO, so what is a giver is the server's own table. The caller (the admin console command, run on the server
    // after vanilla's own admin check) has already looked the object up in the SERVER's ZDO table and brings its prefab name and place
    // from there, never from what the admin's client said.
    internal static class BoundGiverRules
    {
        internal const int MaxText = 60;

        internal static bool Bind(QuestStore store, string npcId, string role, string town, string name, string prefab, long zdoUser, uint zdoId,
            float x, float y, float z, out string message)
        {
            npcId = (npcId ?? "").Trim();
            if (store == null) { message = "the quest server is not running"; return false; }
            if (npcId.Length == 0 || npcId.Length > MaxText || !JsonText.IsValidId(npcId))
            {
                message = $"'{npcId}' is not a usable giver id: lower case letters, digits, underscore, dot and minus.";
                return false;
            }

            // one object, one id
            foreach (var kv in new List<KeyValuePair<string, BoundGiver>>(store.BoundGivers))
                if (kv.Value.ZdoUser == zdoUser && kv.Value.ZdoId == zdoId && !string.Equals(kv.Key, npcId, StringComparison.OrdinalIgnoreCase)) store.BoundGivers.Remove(kv.Key);

            var giver = new BoundGiver
            {
                NpcId = npcId,
                Role = Cut(role),
                Town = Cut(town).ToLowerInvariant(),
                Name = Cut(name),
                Prefab = Cut(prefab),
                ZdoUser = zdoUser,
                ZdoId = zdoId,
                X = x,
                Y = y,
                Z = z
            };
            store.BoundGivers[npcId] = giver;
            message = $"Bound {(giver.Prefab.Length > 0 ? giver.Prefab : "the object")} as '{npcId}'" + (giver.Role.Length > 0 ? $" ({giver.Role}@{(giver.Town.Length > 0 ? giver.Town : "any town")})" : "") + ".";
            return true;
        }

        internal static bool Unbind(QuestStore store, string npcId, out string message)
        {
            npcId = (npcId ?? "").Trim();
            if (store == null) { message = "the quest server is not running"; return false; }
            if (npcId.Length == 0 || !store.BoundGivers.Remove(npcId))
            {
                message = $"No giver is bound as '{npcId}'.";
                return false;
            }
            message = $"Unbound '{npcId}'.";
            return true;
        }

        private static string Cut(string s)
        {
            s = (s ?? "").Trim();
            return s.Length <= MaxText ? s : s.Substring(0, MaxText);
        }
    }
}
