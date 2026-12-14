// Ported from VALtimaOnline: TreasureMaps/TreasureCommands.cs and TreasureServerAdmin.cs (the reference copy, 2026-12-13).
// Changed: this mod's `quest_treasure` family; a map is GIVEN to a player (a numbered grant) instead of laid on the ground; the in-game self-test is not ported (the
// smoke line and the client phase listed in docs/TREASURE-SPOTS.md and the hand-over replace it, and need a game).
using System;
using System.Globalization;
using HarmonyLib;
using QuestMod.Quests.Server;
using UnityEngine;

namespace QuestMod.Quests.Treasure
{
    // THE ADMIN COMMANDS OF THE TREASURE MAPS. A console command runs on the machine it is typed on, never on the server (libs-Tools/CONSOLE-COMMAND-ROUTING-FACTS.md), and a
    // dedicated server has no player to stand anywhere. So the command an admin types reads what only the client knows (its own character's name and place) and hands the
    // work to a server-side command through ZNet.RemoteCommand, which the server accepts only from a name on its adminlist.txt (the same way QuestCommands does it). On a
    // single-player world or a listen host the server-side command just runs here. What the server's half answers goes to the console of the machine it runs on, and a dedicated
    // server has no screen: so each such line is also written to the BepInEx log with a "treasure:" tag. Command names and their words are console text and stay English.
    //
    //   quest_treasure                      the commands, and what the server's settings are
    //   quest_treasure_give <level> [name]  ADMIN: a map of the level (0 to 6) given to the player (you by default) as a numbered grant; the server chooses its spot from the world
    //   quest_treasure_chest <level>        ADMIN: a chest of the level three metres in front of you; anyone may open it (the loot is granted to whoever opens it)
    //   quest_treasure_guards <level>       ADMIN: the level's guardians round you
    //   quest_treasure_clear                ADMIN: removes every chest and guardian
    //   quest_treasure_status               the server's record: maps made and dug, chests, guardians
//   quest_treasure_spots                runs the spot search once for every level on this world and says what it found and how long it took (records nothing)
    //   quest_treasure_unlock               ADMIN: a read-only treasure file (one that could not be read) becomes writable again, empty; the unreadable file stays set aside
    // NOT cheat commands (no isCheat): Terminal.IsCheatsEnabled is ZNet.IsServer (Terminal.cs:2835-2846), so a client on a dedicated server can never turn cheats on, and a
    // cheat-gated command could never be typed by that server's admin: "'quest_treasure_give' is not valid in the current context" (the first client run, T1;
    // libs-Tools CONSOLE-COMMAND-ROUTING-FACTS.md, "Command validity gates"). The admin gate is the server's own: RPC_RemoteCommand refuses a name that is not on its admin list.
    [HarmonyPatch]
    internal static class TreasureCommands
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static bool _registered;

        internal static void RegisterNow() => Register();

        [HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
        [HarmonyPostfix]
        private static void Register()
        {
            if (_registered) return;
            _registered = true;
            try
            {
                new Terminal.ConsoleCommand("quest_treasure", "quest_treasure: the treasure map commands and the server's treasure settings", Run);
                new Terminal.ConsoleCommand("quest_treasure_give", "quest_treasure_give <level 0-6> [player name]: ADMIN, a map given to a player (you by default)", Give);
                new Terminal.ConsoleCommand("quest_treasure_chest", "quest_treasure_chest <level 0-6>: ADMIN, a chest in front of you that anyone may open", Chest);
                new Terminal.ConsoleCommand("quest_treasure_guards", "quest_treasure_guards <level 0-6>: ADMIN, the level's guardians round you", Guards);
                new Terminal.ConsoleCommand("quest_treasure_clear", "quest_treasure_clear: ADMIN, removes every treasure chest and guardian", delegate (Terminal.ConsoleEventArgs a) { ToServer(a, "quest_treasure_at clear"); });
                new Terminal.ConsoleCommand("quest_treasure_status", "quest_treasure_status: the server's treasure record (maps made and dug, chests, guardians)", delegate (Terminal.ConsoleEventArgs a) { ToServer(a, "quest_treasure_at status"); });
                new Terminal.ConsoleCommand("quest_treasure_spots", "quest_treasure_spots: runs the spot search once for every level on this world and says what it found and how long it took (nothing is recorded)", delegate (Terminal.ConsoleEventArgs a) { ToServer(a, "quest_treasure_at spots"); });
                new Terminal.ConsoleCommand("quest_treasure_unlock", "quest_treasure_unlock: ADMIN, make a read-only treasure file writable again (empty)", delegate (Terminal.ConsoleEventArgs a) { ToServer(a, "quest_treasure_at unlock"); });
                new Terminal.ConsoleCommand("quest_treasure_at", "quest_treasure_at <give|chest|guards|clear|status|spots|unlock> ...: the server's half of the commands above (use those instead)", RunAt, onlyServer: true);
                Plugin.Log?.LogInfo("console commands quest_treasure / _give / _chest / _guards / _clear / _status / _unlock registered.");
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"could not register the treasure console commands (non-fatal). Reason: {ex}");
            }
        }

        private static void Say(Terminal.ConsoleEventArgs args, string text) => args.Context.AddString(text);

        // the server's half: the console, and the log (a dedicated server's console is nowhere an admin can read)
        private static void SayServer(Terminal.ConsoleEventArgs args, string text)
        {
            Say(args, text);
            Plugin.Log?.LogInfo("treasure: " + text.Trim());
        }

        private static bool IsServer => ZNet.instance != null && ZNet.instance.IsServer();

        // runs the line here when this machine is the server, else sends it to the server (which checks adminlist.txt)
        private static void ToServer(Terminal.ConsoleEventArgs args, string line)
        {
            if (ZNet.instance == null) { Say(args, "not in a world"); return; }
            if (IsServer) { Console.instance.TryRunCommand(line); return; }
            ZNet.instance.RemoteCommand(line);
            Say(args, "sent to the server; its answer is in the server's log (lines tagged treasure:) and console: " + line);
        }

        private static void Run(Terminal.ConsoleEventArgs args)
        {
            Say(args, "quest_treasure_give <level 0-6> [player] | _chest <level> | _guards <level> | _clear | _status | _spots | _unlock (the server's admin list decides who may)");
            Say(args, "  Read a map by using it; dig with a pickaxe or a hoe at the spot it marks; use the chest that rises.");
            Say(args, $"  server's settings (synced): maps {(QuestMod.Configuration.QuestConfig.TreasureOn != null && QuestMod.Configuration.QuestConfig.TreasureOn.Value ? "on" : "off")}, "
                      + $"{(QuestMod.Configuration.QuestConfig.TreasureDigBlows != null ? QuestMod.Configuration.QuestConfig.TreasureDigBlows.Value : 6)} blows within "
                      + $"{(QuestMod.Configuration.QuestConfig.TreasureDigDistance != null ? QuestMod.Configuration.QuestConfig.TreasureDigDistance.Value : 6f):0.#} m, section {QuestMod.Configuration.QuestConfig.TreasureSection}");
        }

        private static bool Level(Terminal.ConsoleEventArgs args, out int level)
        {
            level = 0;
            if (args.Length < 2 || !int.TryParse(args[1], NumberStyles.Integer, Inv, out level) || level < 0 || level > TreasureRules.MaxLevel)
            {
                Say(args, "give a level from 0 to 6");
                return false;
            }
            return true;
        }

        private static bool Front(Terminal.ConsoleEventArgs args, out Vector3 at)
        {
            at = Vector3.zero;
            Player p = Player.m_localPlayer;
            if (p == null) { Say(args, "no local player: stand in the world first"); return false; }
            at = p.transform.position + p.transform.forward * 3f;
            return true;
        }

        private static void Give(Terminal.ConsoleEventArgs args)
        {
            if (!Level(args, out int level)) return;
            string name = args.Length > 2 ? string.Join(" ", args.Args, 2, args.Args.Length - 2) : (Player.m_localPlayer != null ? Player.m_localPlayer.GetPlayerName() : "");
            if (name.Length == 0) { Say(args, "name the player (a dedicated server's console has nobody to give it to)"); return; }
            ToServer(args, "quest_treasure_at give " + level.ToString(Inv) + " " + name);
        }

        private static void Chest(Terminal.ConsoleEventArgs args)
        {
            if (Level(args, out int level) && Front(args, out Vector3 at)) ToServer(args, string.Format(Inv, "quest_treasure_at chest {0} {1} {2} {3}", level, at.x, at.y, at.z));
        }

        private static void Guards(Terminal.ConsoleEventArgs args)
        {
            if (Level(args, out int level) && Front(args, out Vector3 at)) ToServer(args, string.Format(Inv, "quest_treasure_at guards {0} {1} {2} {3}", level, at.x, at.y, at.z));
        }

        // The server's half. Vanilla checked the admin list for a remote caller (or it is the host itself).
        private static void RunAt(Terminal.ConsoleEventArgs args)
        {
            try
            {
                if (args.Length < 2) { SayServer(args, "quest_treasure_at <give|chest|guards|clear|status|unlock> ..."); return; }
                string what = args[1].ToLowerInvariant();
                switch (what)
                {
                    case "give":
                    {
                        if (args.Length < 4 || !int.TryParse(args[2], NumberStyles.Integer, Inv, out int level)) { SayServer(args, "quest_treasure_at give <level> <player name>"); return; }
                        SayServer(args, TreasureServer.AdminGive(TreasureRules.ClampLevel(level), string.Join(" ", args.Args, 3, args.Args.Length - 3)));
                        break;
                    }
                    case "chest":
                    case "guards":
                    {
                        if (args.Length < 6) { SayServer(args, "quest_treasure_at " + what + " <level> <x> <y> <z>"); return; }
                        int level = TreasureRules.ClampLevel(int.Parse(args[2], Inv));
                        var at = new Vector3(float.Parse(args[3], Inv), float.Parse(args[4], Inv), float.Parse(args[5], Inv));
                        SayServer(args, what == "chest" ? TreasureServer.AdminChest(level, at.x, at.z) : TreasureServer.AdminGuards(level, at));
                        break;
                    }
                    case "clear":
                        SayServer(args, TreasureServer.AdminClear());
                        break;
                    case "spots":
                        foreach (string line in TreasureServer.AdminSpots()) SayServer(args, line);
                        break;
                    case "unlock":
                        SayServer(args, TreasureServer.Unlock() ? "the treasure file is writable again (an empty one; the unreadable file was set aside)" : "the treasure file was not read-only");
                        break;
                    default:
                        foreach (string line in TreasureServer.StatusLines()) SayServer(args, line);
                        break;
                }
            }
            catch (Exception e)
            {
                SayServer(args, "quest_treasure_at: " + e.Message);
            }
        }
    }
}
