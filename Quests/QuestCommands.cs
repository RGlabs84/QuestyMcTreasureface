using System;
using System.Globalization;
using HarmonyLib;
using QuestMod.Quests.Server;
using UnityEngine;

namespace QuestMod.Quests
{
    // The console commands. A console command runs on the machine it was typed into, never on the server
    // (libs-Tools/CONSOLE-COMMAND-ROUTING-FACTS.md), so none of these decides anything: quest_check only reads, quest_journal
    // opens a window, and quest_test and quest_talk ASK the server over the quest channel like any click in a window does. The
    // server refuses a quest_test request unless the test book is on. The admin commands below are the one exception.
    //
    // THE ADMIN COMMANDS (quest_bind, quest_bindzdo, quest_unbind, quest_reload) change the SERVER's state, so they run on the server. A
    // command typed on a client is handed to vanilla's own pipe, ZNet.RemoteCommand, whose server half (ZNet.RPC_RemoteCommand, ZNet.cs:3107)
    // refuses anyone not on adminlist.txt before it runs anything; the check is made on the server from the connection's own platform id
    // (libs-Tools/CONSOLE-COMMAND-ROUTING-FACTS.md). The one thing the admin's client supplies is WHICH object it looks at (its ZDO id);
    // the server finds that object in its own table and reads the prefab and the place from there. The host of a world is its own admin.
    //
    // Command names and their words are console text and stay English (9L: the console and the log are not translated).
    [HarmonyPatch]
    internal static class QuestCommands
    {
        private static bool _registered;

        // Terminal.InitTerminal builds vanilla's own command list (Terminal.cs:337); the mod's are added after it, once. The plugin also
        // calls this at start (RegisterNow): the commands are only entries in a static dictionary that InitTerminal never clears
        // (Terminal.cs:281, 2878; libs-Tools/CONSOLE-COMMAND-ROUTING-FACTS.md, "Registration"), and a dedicated server's own Console may have
        // woken before this plugin patched anything, in which case the postfix would never run there and an admin's quest_bindzdo, sent
        // to the server, would find no command.
        internal static void RegisterNow() => Register();

        [HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
        [HarmonyPostfix]
        private static void Register()
        {
            if (_registered) return;
            _registered = true;

            try
            {
                new Terminal.ConsoleCommand("quest_check",
                    "says what the quest windows and each quest source are doing, and runs the reader's self-test.",
                    delegate (Terminal.ConsoleEventArgs args) { QuestCheck.Run(line => Say(args, line)); });

                new Terminal.ConsoleCommand("quest_journal",
                    "opens or closes the quest journal (the same as the journal key).",
                    delegate (Terminal.ConsoleEventArgs args)
                    {
                        if (!QuestWindows.ToggleJournalFromOutside()) Say(args, "quest_journal: the quest windows are not drawing (" + QuestWindows.Describe() + ").");
                    });

                new Terminal.ConsoleCommand("quest_test",
                    "talk | advance - FOR TESTING: asks the server to open the test giver's dialog, or to move a test quest on by one. Works only while the server's setting Test Quests is on.",
                    delegate (Terminal.ConsoleEventArgs args) { RunTest(args); });

                new Terminal.ConsoleCommand("quest_bind",
                    "<giver id> [role|-] [town|-] [name...] - ADMIN: make the placed object you are looking at a quest giver (the server keeps the binding). Example: quest_bind meadowstead.herald Herald meadowstead Sigrid the Herald",
                    delegate (Terminal.ConsoleEventArgs args) { RunBind(args); });

                new Terminal.ConsoleCommand("quest_bindzdo",
                    "<zdo user> <zdo id> <giver id> <role|-> <town|-> [name...] - ADMIN, used by quest_bind: binds the object with that id. Use quest_bind instead.",
                    delegate (Terminal.ConsoleEventArgs args) { RunBindZdo(args); });

                new Terminal.ConsoleCommand("quest_unbind",
                    "<giver id> - ADMIN: remove a bound quest giver.",
                    delegate (Terminal.ConsoleEventArgs args) { RunUnbind(args); });

                new Terminal.ConsoleCommand("quest_reload",
                    "ADMIN: read the quest files again now (the server also notices a changed file by itself within a few seconds).",
                    delegate (Terminal.ConsoleEventArgs args) { RunReload(args); });

                new Terminal.ConsoleCommand("quest_sets",
                    "ADMIN: lists the quest sets the quests use, how quest-sets.json maps each to towns and areas, which jobs a set still lacks, and every mistake the file has.",
                    delegate (Terminal.ConsoleEventArgs args) { RunSets(args); });

                new Terminal.ConsoleCommand("quest_talk",
                    "<giver id> - opens a giver's dialog by its id (a stand-in until the giver's own prompt exists). The server decides what it shows.",
                    delegate (Terminal.ConsoleEventArgs args) { RunTalk(args); });

                Plugin.Log?.LogInfo("console commands quest_check / quest_journal / quest_test / quest_bind / quest_bindzdo / quest_unbind / quest_reload / quest_sets / quest_talk registered.");
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"could not register the console commands (non-fatal). Reason: {ex}");
            }
        }

        private static void RunTest(Terminal.ConsoleEventArgs args)
        {
            string what = args.Length > 1 ? args[1].ToLowerInvariant() : "";
            ServerQuestSource server = QuestSources.Server;

            if (!server.Available)
            {
                Say(args, "quest_test: the server is not serving quests (" + server.Problem + ").");
                return;
            }

            bool sent = what == "talk" ? server.OpenDialog(TestQuestBook.GiverId)
                : what == "advance" ? server.TestAdvance()
                : false;

            Say(args, what != "talk" && what != "advance" ? "quest_test: say quest_test talk, or quest_test advance."
                : sent ? "quest_test: asked the server (" + what + ")."
                : "quest_test: the request could not be sent.");
        }

        // ---- the admin's commands --------------------------------------------------------------------------------------------------------

        // True when the line was handed to the server (typed on a client) or there is nothing to run it in; false when this program IS the server and
        // the caller should run it. The answer of a routed command prints in the server's console and log.
        private static bool RouteToServer(Terminal.ConsoleEventArgs args, string line)
        {
            ZNet net = ZNet.instance;
            if (net == null)
            {
                Say(args, "Join a world first.");
                return true;
            }
            if (net.IsServer()) return false;
            net.RemoteCommand(line);
            Say(args, "Sent to the server. Only an admin's command runs there; its answer prints in the server's console and log.");
            return true;
        }

        private static string Token(string s) => string.IsNullOrWhiteSpace(s) ? "-" : s.Trim();
        private static string Untoken(string s) => s == null || s == "-" ? "" : s;

        // The object under the crosshair, found on THIS machine (the server cannot look through an admin's eyes): only its ZDO id leaves it.
        private static void RunBind(Terminal.ConsoleEventArgs args)
        {
            if (args.Length < 2)
            {
                Say(args, "quest_bind <giver id> [role|-] [town|-] [name...]: look at a placed object (a sign, a statue, a chair) within reach, then type it.");
                return;
            }
            Player me = Player.m_localPlayer;
            if (me == null)
            {
                Say(args, "quest_bind: join a world first, and look at the object (a dedicated server's console has nobody to look).");
                return;
            }
            ZNetView view = me.GetHoverObject() != null ? me.GetHoverObject().GetComponentInParent<ZNetView>() : null;
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            if (zdo == null)
            {
                Say(args, "quest_bind: look at a placed object within reach first.");
                return;
            }

            string name = args.Length > 4 ? string.Join(" ", args.Args, 4, args.Args.Length - 4) : "";
            string line = "quest_bindzdo " + zdo.m_uid.UserID.ToString(CultureInfo.InvariantCulture) + " " + zdo.m_uid.ID.ToString(CultureInfo.InvariantCulture) + " "
                          + args[1] + " " + Token(args.Length > 2 ? args[2] : "") + " " + Token(args.Length > 3 ? args[3] : "") + (name.Length > 0 ? " " + name : "");
            if (RouteToServer(args, line)) return;
            RunBindZdo(args, line);
        }

        // Runs on the server, after vanilla checked the admin list for a remote caller (or for the host itself).
        private static void RunBindZdo(Terminal.ConsoleEventArgs args, string line = null)
        {
            if (line == null && RouteToServer(args, args.FullLine)) return;
            string[] t = (line ?? args.FullLine).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);   // quest_bindzdo user id giver role town name...
            if (t.Length < 6 || !long.TryParse(t[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long user) || !uint.TryParse(t[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint id))
            {
                Say(args, "quest_bindzdo <zdo user> <zdo id> <giver id> <role|-> <town|-> [name...]: use quest_bind instead.");
                return;
            }

            QuestSession session = QuestServer.Session;
            if (session == null)
            {
                Say(args, "quest_bind: the real quest book is not running on this server (setting Quest Book is not Files, or the world is still loading).");
                return;
            }
            if (!ServerGame.TryDescribeObject(user, id, out string prefab, out Vector3 at))
            {
                Say(args, "quest_bind: the server does not know that object (look at a placed object, then try again).");
                return;
            }

            string name = t.Length > 6 ? string.Join(" ", t, 6, t.Length - 6) : "";
            bool ok = BoundGiverRules.Bind(session.Disk.Store, t[3], Untoken(t[4]), Untoken(t[5]), name, prefab, user, id, at.x, at.y, at.z, out string message);
            if (ok) session.MarkChanged();
            Say(args, "quest_bind: " + message);
        }

        private static void RunUnbind(Terminal.ConsoleEventArgs args)
        {
            if (args.Length < 2)
            {
                Say(args, "quest_unbind <giver id>");
                return;
            }
            if (RouteToServer(args, args.FullLine)) return;
            QuestSession session = QuestServer.Session;
            if (session == null)
            {
                Say(args, "quest_unbind: the real quest book is not running on this server.");
                return;
            }
            bool ok = BoundGiverRules.Unbind(session.Disk.Store, args[1], out string message);
            if (ok) session.MarkChanged();
            Say(args, "quest_unbind: " + message);
        }

        // Run on the server (a client's line goes to vanilla's admin-checked pipe, like quest_reload): what is mapped, what is lacking, what the file got wrong.
        private static void RunSets(Terminal.ConsoleEventArgs args)
        {
            if (RouteToServer(args, args.FullLine)) return;
            QuestSession session = QuestServer.Session;
            if (session == null)
            {
                Say(args, "quest_sets: the real quest book is not running on this server.");
                return;
            }
            foreach (string line in session.Givers.Report(session.Disk.Store)) Say(args, line);
        }

        private static void RunReload(Terminal.ConsoleEventArgs args)
        {
            if (RouteToServer(args, args.FullLine)) return;
            Say(args, "quest_reload: " + QuestServer.ReloadFiles("quest_reload"));
        }

        // Asks the server to open a giver's dialog, as a window click would. The server answers with what that giver shows THIS character.
        private static void RunTalk(Terminal.ConsoleEventArgs args)
        {
            ServerQuestSource server = QuestSources.Server;
            if (args.Length < 2)
            {
                Say(args, "quest_talk <giver id>");
                return;
            }
            if (!server.Available)
            {
                Say(args, "quest_talk: the server is not serving quests (" + server.Problem + ").");
                return;
            }
            Say(args, server.OpenDialog(args[1]) ? "quest_talk: asked the server." : "quest_talk: the request could not be sent.");
        }

        private static void Say(Terminal.ConsoleEventArgs args, string line)
        {
            try
            {
                args.Context?.AddString(line);
            }
            catch (Exception)
            {
                // a headless console has nothing to print to
            }
            Plugin.Log?.LogInfo(line);
        }
    }
}
