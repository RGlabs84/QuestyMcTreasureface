// Phase B: THE NOTICE BOARD (ASSET-001, milestone 8a), end to end in ONE hosted session (the host is the server too, so the server's placement, its watch and the giver
// code run here as well). Everything is done through the doors a player or an admin has: the console command typed as the host, the game's own crosshair (the camera
// ray), a REAL use key (RealCursor, with its scan code), the hammer's build menu and the game's own placement call (Player.TryPlacePiece, what the build key runs).
// TEST-ONLY SETUP is named where it is done: the settings (Test Quests off, Quest Book Files, Giver Range 8 m, as R and G set them), the tanner's hides quest put back to
// "never taken" (QsClear), five deer hides added to the pack (R4's way), a hammer given and equipped, the look turned, a forged board ZDO written under a session id no
// player has, and the server's answer for a connection that is not on its admin list handed to this game's own answer handler.
//
// B0   the prefab is registered once, built from the art embedded in the DLL, with its 64 px icon; a Piece with no cost that the hammer cannot remove; no WearNTear
// B1   an admin's quest_board_place puts a board in front of the admin, facing the admin, and the server binds it as the giver named
// B2   its mark: the server's table names the board's ZDO as the tanner, with work (offer)
// B3   its hover: the game's own crosshair line is "Notice board", the use key, "Quests" and "Has work for you"
// B4   a REAL use key on it opens the tanner's dialog (the game's Player.Interact reached it first)
// B5   a quest taken at it and handed in at it: the hides quest, a real use key again for the hand-in dialog, five hides out of the pack, 40 coins in
// B6   no player can take it down or damage it: m_canBeRemoved false, no WearNTear, nothing destructible in it
// B7   the build menu for the admin: the board is in the hammer's available pieces with its icon and its name; the menu opened on it (frame review-board-menu)
// B8   placed from the menu with a REAL build (Player.TryPlacePiece): the server's watch binds it as its default giver noticeboard.<zdo id>
// B9   a board a non-admin's game made (a forged ZDO under a session id the server cannot name) is removed by the server and never bound
// B10  taken off the admin list: the server's answer for a connection not on its list, read by this game's own handler, takes the board out of the menu; asked again, back in
// B11  quest_board_remove takes the board looked at away, and its binding
// B12  what the phase set up is undone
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
using QuestMod.UI;
using UnityEngine;
using QE = QuestMod.Quests.Engine;

namespace QuestAutoTest
{
    public partial class AutoTest
    {
        sealed class BvState
        {
            internal bool WasTest, SettingsSet, HammerAdded, Watching;
            internal QuestBookMode WasBook;
            internal float WasRange;
            internal Vector3 Home, Fwd;
            internal ZDOID Board = ZDOID.None, MenuBoard = ZDOID.None, Forged = ZDOID.None;
            internal Harmony Hv;
        }

        IEnumerator PhaseB()
        {
            var st = new BvState();
            yield return TgGuard(BBody(st), "phase B");
            yield return BUndo(st);
        }

        static GameObject BvFind(ZDOID id) => id.IsNone() || ZNetScene.instance == null ? null : ZNetScene.instance.FindInstance(id);

        static bool BvGone(ZDOID id) => ZDOMan.instance == null || ZDOMan.instance.GetZDO(id) == null || !ZDOMan.instance.GetZDO(id).IsValid();

        static string BvBoundAs(ZDOID id)
        {
            var store = QuestServer.Session?.Disk?.Store;
            if (store == null) return null;
            foreach (var kv in store.BoundGivers) if (kv.Value.ZdoUser == id.UserID && kv.Value.ZdoId == id.ID) return kv.Key;
            return null;
        }

        // A REAL use key (E) on the object under the crosshair; true when the given giver's dialog opened. bvReached: Player.Interact was called on that object.
        static bool bvReached;
        static string placeNoteMove = "";
        IEnumerator BvRealUse(GameObject go, ZDOID id, string giver)
        {
            ServerQuestSource server = QuestSources.Server;
            bvReached = false;
            if (QuestWindows.DialogWindow.IsOpen) { server.CloseDialog(); yield return WaitFor(() => !QuestWindows.DialogWindow.IsOpen, 5f); }
            yield return TgAimOn(go, id);
            GvInteractWatch.Calls = 0;
            GvInteractWatch.Last = null;
            RealCursor.Front();
            RealCursor.KeyDown(0x45);   // VK_E: the game's "Use"
            yield return null; yield return null; yield return null;
            RealCursor.KeyUp(0x45);
            yield return WaitFor(() => QuestWindows.DialogWindow.IsOpen && RbDialog(server.DialogJson())?.NpcId == giver, 8f);
            ZNetView v = GvInteractWatch.Last != null ? GvInteractWatch.Last.GetComponentInParent<ZNetView>() : null;
            bvReached = GvInteractWatch.Calls >= 1 && v != null && v.IsValid() && v.GetZDO().m_uid == id;
        }

        IEnumerator BBody(BvState st)
        {
            Player p = Player.m_localPlayer;
            ServerQuestSource server = QuestSources.Server;
            st.Home = p.transform.position;
            Vector3 fwd = p.transform.forward; fwd.y = 0f; fwd = fwd.sqrMagnitude < 1e-4f ? Vector3.forward : fwd.normalized;
            st.Fwd = fwd;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);

            // ---- B0: the prefab
            GameObject prefab = NoticeBoardPrefab.Prefab;
            Piece piece = prefab != null ? prefab.GetComponent<Piece>() : null;
            int inList = ZNetScene.instance.m_prefabs.Count(g => g != null && g.name == NoticeBoardRules.PrefabName);
            bool byHash = prefab != null && ZNetScene.instance.GetPrefab(NoticeBoardPrefab.Hash) == prefab;
            Sprite icon = piece != null ? piece.m_icon : null;
            bool iconOk = icon != null && icon.texture != null && icon.texture.width == NoticeBoardRules.IconPx && icon.texture.height == NoticeBoardRules.IconPx && icon.name.IndexOf("NoticeBoard", StringComparison.OrdinalIgnoreCase) >= 0;
            int renderers = prefab != null ? prefab.GetComponentsInChildren<Renderer>(true).Length : 0;
            Check(prefab != null && inList == 1 && byHash && NoticeBoardPrefab.Built == "art" && renderers == 6 && iconOk && piece.m_resources.Length == 0 && !piece.m_canBeRemoved && prefab.GetComponent<WearNTear>() == null && prefab.GetComponent<ZNetView>().m_persistent,
                "B0 the notice board's prefab is registered once, built from the art embedded in QuestMod.dll (six renderers) with its own 64 px icon: a persistent object, a Piece with no cost that the hammer cannot remove, and no WearNTear",
                $"in ZNetScene's list {inList} time(s), by hash {byHash}; built from {NoticeBoardPrefab.Built} ({(NoticeBoardPrefab.Warning.Length > 0 ? NoticeBoardPrefab.Warning : "no warning")}); {renderers} renderers; icon {(icon == null ? "none" : $"{icon.name} {icon.texture.width} x {icon.texture.height}")}; "
                + $"cost {piece?.m_resources.Length} item(s), removable {piece?.m_canBeRemoved}, WearNTear {prefab?.GetComponent<WearNTear>() != null}");
            if (prefab == null || piece == null) yield break;

            // ---- TEST-ONLY SETUP: the settings, the quest, the watch on Player.Interact
            st.WasTest = QuestConfig.TestQuests.Value; st.WasBook = QuestConfig.QuestBook.Value; st.WasRange = QuestConfig.GiverRange.Value;
            st.SettingsSet = true;
            QuestConfig.TestQuests.Value = false;
            QuestConfig.QuestBook.Value = QuestBookMode.Files;
            QuestConfig.GiverRange.Value = 8f;
            yield return WaitFor(() => QuestServer.Session != null && QuestServer.Book is EngineQuestBook && server.Ready && QuestWindows.Active && RbKey() != null, 45f);
            if (!waitOk) { Result("FAIL", "B1 the real book is serving for the board phase", QuestServer.Describe()); yield break; }
            var store = QuestServer.Session.Disk.Store;
            yield return QsClear(new[] { RbHidesQuest });
            if (!qsClean) { Result("FAIL", "B1 the tanner's hides quest starts untouched", qsNote); yield break; }
            string watchProblem = "";
            try
            {
                st.Hv = new Harmony("wubarrk.questautotest.phase-b");
                st.Hv.Patch(AccessTools.Method(typeof(Player), "Interact"), prefix: new HarmonyMethod(typeof(GvInteractWatch).GetMethod("Before", BindingFlags.Static | BindingFlags.NonPublic)) { priority = Priority.First });
            }
            catch (Exception e) { watchProblem = e.Message; }

            // ---- B1: an admin's quest_board_place (the host is its own admin)
            string said = TgRun($"quest_board_place {RbTanner} Tanner meadowstead Tilda the Tanner");
            yield return WaitFor(() => store.BoundGivers.TryGetValue(RbTanner, out QE.BoundGiver bb) && bb.Prefab == NoticeBoardRules.PrefabName, 8f);
            QE.BoundGiver b = store.BoundGivers.TryGetValue(RbTanner, out QE.BoundGiver b0) ? b0 : null;
            if (b != null) st.Board = new ZDOID(b.ZdoUser, b.ZdoId);
            yield return WaitFor(() => BvFind(st.Board) != null, 10f);
            GameObject board = BvFind(st.Board);
            ZDO bz = ZDOMan.instance.GetZDO(st.Board);
            float ahead = board != null ? Vector3.Dot(board.transform.position - p.transform.position, fwd) : 0f;
            Vector3 toBoard = board != null ? board.transform.position - p.transform.position : Vector3.zero; toBoard.y = 0f;
            float facing = board != null ? Vector3.Dot(board.transform.forward, toBoard.normalized) : -1f;   // +z away from the admin = the face (-z) toward the admin
            Check(b != null && board != null && bz != null && bz.Persistent && b.Role == "Tanner" && b.Town == "meadowstead" && b.Name == "Tilda the Tanner" && ahead > 2f && ahead < 3f && facing > 0.95f && board.GetComponent<NoticeBoard>() != null,
                "B1 an admin's quest_board_place puts a notice board in front of the admin, its face toward the admin, as a persistent object, and the server binds it as the giver named",
                $"the console said: {said}; the server's answer: {NoticeBoardNet.LastAnswer}; binding {(b == null ? "none" : $"{b.Prefab} {b.ZdoUser}:{b.ZdoId} {b.Role}@{b.Town} '{b.Name}'")}; the object {(board != null ? "stands" : "missing")}, persistent {bz?.Persistent}; "
                + $"{ahead:0.00} m ahead of the admin (want 2 to 3), its +z . (board - admin) = {facing:0.00} (1 = the face looks straight at the admin)");
            if (board == null) yield break;

            // ---- B2: the mark
            yield return WaitFor(() => GiverClient.IdOfZdo(st.Board.UserID, st.Board.ID) == RbTanner && QuestingQuestAPI.MarkFor(RbTanner) == QuestingQuestAPI.MarkOffer, 20f);
            Check(waitOk, "B2 the server's table names the board's own ZDO as the tanner, with a quest on offer (mark 1)",
                $"the board's ZDO gives '{GiverClient.IdOfZdo(st.Board.UserID, st.Board.ID)}', mark {QuestingQuestAPI.MarkFor(RbTanner)} (1 offer), kind {GiverClient.KindOf(RbTanner)}");

            // ---- B3: the hover
            yield return TgAimOn(board, st.Board);
            string aimNote = tgAimNote;
            string name = QText.L(NoticeBoardRules.NameKey), verb = QuestingQuestAPI.UseVerb(RbTanner) ?? "", line = QuestingQuestAPI.HoverLine(RbTanner) ?? "";
            yield return WaitFor(() => verb.Length > 0 && TgPlain(Hud.instance.m_hoverName.text).Contains(verb) && TgPlain(Hud.instance.m_hoverName.text).Contains(line), 6f);
            string hover = TgPlain(Hud.instance.m_hoverName.text);
            Check(TgHoverIs(st.Board) && hover.StartsWith(name, StringComparison.Ordinal) && hover.Contains(verb) && hover.Contains(line) && verb == QText.L("qst_giver_verb_quests") && line == QText.L("qst_giver_hover_offer"),
                "B3 looking at the board, the game's own crosshair line is its name, then the use key, 'Quests' and 'Has work for you' (in the player's language)",
                $"{aimNote}; the line reads '{hover.Replace("\n", " | ")}' (name '{name}', verb '{verb}', line '{line}')");
            yield return Shot("B-hover");

            // ---- B4: a REAL use key opens the tanner's dialog
            bool front = RealCursor.Front();
            yield return Sec(0.3f);
            bool keyOk = front && watchProblem.Length == 0;
            if (!keyOk)
            {
                string why = !front ? "the game window could not be brought to the front, so a real key would go elsewhere" : "the driver's look at Player.Interact could not be installed: " + watchProblem;
                Result("SKIP", "B4 a real use key on the board opens the tanner's dialog", why);
                Result("SKIP", "B5 a quest taken and handed in at the board", why);
            }
            else
            {
                yield return BvRealUse(board, st.Board, RbTanner);
                QuestDialog d = RbDialog(server.DialogJson());
                bool offerShown = d != null && d.Entries.Any(e => e.QuestId == RbHidesQuest && e.State == "offer");
                Check(bvReached && d != null && d.NpcId == RbTanner && d.NpcName == "Tilda the Tanner" && offerShown && QuestWindows.DialogWindow.IsOpen,
                    "B4 a real use key (E) on the board reaches the game's Player.Interact with the board and opens the tanner's dialog, the hides quest on offer",
                    $"Player.Interact reached the board {bvReached} ({GvInteractWatch.Calls} call(s), last on '{(GvInteractWatch.Last != null ? GvInteractWatch.Last.name : "nothing")}'); dialog open {QuestWindows.DialogWindow.IsOpen} for '{d?.NpcId}' named '{d?.NpcName}'; entries {RbEntries(d)}");
                yield return Shot("B-dialog");

                // ---- B5: take it here, hand it in here
                server.Accept(RbHidesQuest);   // what the dialog's Accept button sends
                yield return WaitFor(() => RbRec()?.Active.ContainsKey(RbHidesQuest) == true, 6f);
                bool took = waitOk;
                Inventory inv = p.GetInventory();
                inv.AddItem("DeerHide", 5, 1, 0, 0L, "", false);   // TEST-ONLY SETUP: the five hides, as R4
                server.CloseDialog();
                yield return WaitFor(() => !QuestWindows.DialogWindow.IsOpen, 5f);
                yield return WaitFor(() => GiverClient.KindOf(RbTanner) == GiverKind.Ready, 20f);
                bool ready = waitOk;
                yield return BvRealUse(board, st.Board, RbTanner);
                bool reached2 = bvReached;
                QuestDialog d2 = RbDialog(server.DialogJson());
                bool report = d2 != null && d2.Entries.Any(e => e.QuestId == RbHidesQuest && e.State == "report");
                int hides0 = RbHave(RbHide), coins0 = RbHave(RbCoins);
                server.TurnIn(RbHidesQuest, 0);   // what the window's Complete button sends
                yield return WaitFor(() => RbHave(RbCoins) == coins0 + 40 && RbRec() != null && RbRec().Done.ContainsKey(RbHidesQuest) && !RbRec().Active.ContainsKey(RbHidesQuest), 15f);
                bool paid = waitOk;
                Check(took && ready && reached2 && report && paid && hides0 - RbHave(RbHide) == 5,
                    "B5 a quest taken at the board is handed in at the board: accepted in its dialog, the board's mark turns to 'ready', a real use key opens the hand-in, five hides leave the pack and 40 Coins arrive",
                    $"accepted {took}; mark ready {ready}; the second real key reached the board {reached2} and the dialog shows 'report' {report} ({RbEntries(d2)}); hides {hides0} -> {RbHave(RbHide)}; Coins {coins0} -> {RbHave(RbCoins)} (want +40); done {RbRec()?.Done.ContainsKey(RbHidesQuest)}");
                server.CloseDialog();
                yield return WaitFor(() => !QuestWindows.DialogWindow.IsOpen, 5f);
            }

            // ---- B6: nothing a player does takes it down or damages it
            Piece placedPiece = board.GetComponent<Piece>();
            Check(placedPiece != null && !placedPiece.m_canBeRemoved && board.GetComponentInChildren<WearNTear>(true) == null && board.GetComponentsInChildren<MonoBehaviour>(true).OfType<IDestructible>().Count() == 0,
                "B6 no player can take the board down with the hammer or damage it: the Piece says it cannot be removed, and there is no WearNTear or anything else that takes damage",
                $"removable {placedPiece?.m_canBeRemoved}; WearNTear {board.GetComponentInChildren<WearNTear>(true) != null}; things that take damage {board.GetComponentsInChildren<MonoBehaviour>(true).OfType<IDestructible>().Count()}");

            // ---- B7: the build menu, for the admin (TEST-ONLY SETUP: a hammer given and equipped)
            Inventory pack = p.GetInventory();
            ItemDrop.ItemData hammer = pack.GetAllItems().FirstOrDefault(i => i.m_dropPrefab != null && i.m_dropPrefab.name == "Hammer");
            if (hammer == null) { pack.AddItem("Hammer", 1, 1, 0, 0L, "", false); st.HammerAdded = true; hammer = pack.GetAllItems().FirstOrDefault(i => i.m_dropPrefab != null && i.m_dropPrefab.name == "Hammer"); }
            if (hammer != null && !p.IsItemEquiped(hammer)) p.EquipItem(hammer);
            yield return WaitFor(() => NoticeBoardMenu.ServerSaysAdmin == true && p.m_buildPieces != null, 20f);
            p.UpdateKnownRecipesList();
            p.UpdateAvailablePiecesList();
            yield return null;
            PieceTable table = p.m_buildPieces;
            bool inMenu = table != null && table.m_pieces.Count(g => g == prefab) == 1 && table.m_availablePieces.Contains(piece) && piece.m_enabled;
            p.SetSelectedPiece(piece);
            yield return Sec(0.3f);
            bool opened = false;
            try { if (!Hud.IsPieceSelectionVisible()) Hud.instance.TogglePieceSelection(); } catch { }
            yield return Sec(1.0f);
            opened = Hud.IsPieceSelectionVisible();
            string selName = TgPlain(Hud.instance.m_buildSelection != null ? Hud.instance.m_buildSelection.text : "");
            string selDesc = TgPlain(Hud.instance.m_pieceDescription != null ? Hud.instance.m_pieceDescription.text : "");
            yield return Shot("review-board-menu");
            Check(inMenu && p.GetSelectedPiece() == piece && opened && selName.Contains(name),
                "B7 the admin's hammer menu holds the notice board, with its icon and its name: the build menu opened on it (frame review-board-menu)",
                $"the server says admin {NoticeBoardMenu.ServerSaysAdmin}; the hammer's table holds it {table?.m_pieces.Count(g => g == prefab)} time(s), available {table?.m_availablePieces.Contains(piece)}, enabled {piece.m_enabled}; selected {p.GetSelectedPiece()?.name}; "
                + $"the menu open {opened}; the selection reads '{selName}' ('{selDesc}'); icon {piece.m_icon?.name}");
            try { if (Hud.IsPieceSelectionVisible()) Hud.instance.TogglePieceSelection(); } catch { }
            yield return Sec(0.5f);

            // ---- B8: a REAL build from the menu (the game's own placement call; the ghost is where the look puts it)
            var before = new HashSet<ZDOID>(UnityEngine.Object.FindObjectsOfType<NoticeBoard>().Select(nb => nb.GetComponent<ZNetView>()?.GetZDO()?.m_uid ?? ZDOID.None));
            // Inside the game's reach: a piece is placed only where the camera's ray lands within m_maxPlaceDistance (5 m) of the eye (Player.cs:171, 4245).
            // Run 20261214-091312 aimed 4 m ahead and 3.5 m aside (about 5.5 m from the eye) and the build did nothing. 2.5 m and 2.5 m is 3.5 m on the flat,
            // clear of the B1 board 2.5 m ahead (1.4 m wide).
            // Outside every no-build location: run 20261214-093332 stood inside the start's (the game's own rule, Location.IsInsideNoBuildLocation, Location.cs:167;
            // the placement status read NoBuildZone), where no player can build anything. TEST-ONLY SETUP: the player is taken along the look, 40 m at a time, to the
            // first open ground, builds there, and is brought back for B9-B12 (B11 removes the B1 board by looking at it).
            Vector3 home = p.transform.position, homeLook = home + fwd * 5f, moved = home;
            string moveNote = "already outside any no-build location";
            if (Location.IsInsideNoBuildLocation(OnGround(home + fwd * 2.5f + right * 2.5f)))
            {
                moveNote = "inside a no-build location: no open ground within 400 m";
                for (float d = 40f; d <= 400f; d += 40f)
                {
                    Vector3 cand = OnGround(home + fwd * d);
                    if (Location.IsInsideNoBuildLocation(cand) || Location.IsInsideNoBuildLocation(OnGround(cand + fwd * 2.5f + right * 2.5f))) continue;
                    yield return TgMoveTo(cand + Vector3.up * 0.2f, cand + fwd * 5f, d > 80f);
                    p = Player.m_localPlayer;
                    moved = p.transform.position;
                    moveNote = $"moved {d:0} m along the look out of the start's no-build location (arrived {tgMoveOk})";
                    break;
                }
            }
            Vector3 spot = OnGround(p.transform.position + fwd * 2.5f + right * 2.5f);
            placeNoteMove = moveNote;
            p.SetSelectedPiece(piece);
            yield return TgAim(spot, 8);
            yield return Sec(0.5f);
            bool placedOk = false;
            string placeNote = "";
            try { placedOk = p.TryPlacePiece(piece); } catch (Exception e) { placeNote = e.Message; }
            try
            {
                // the game's own placement verdict and the ray's distance, so a refusal says why (Player.m_placementStatus is private)
                object status = HarmonyLib.AccessTools.Field(typeof(Player), "m_placementStatus")?.GetValue(p);
                float eyeDist = Vector3.Distance(p.m_eye != null ? p.m_eye.position : p.transform.position, spot);
                placeNote += (placeNote.Length > 0 ? "; " : "") + $"the game's placement status {status}, the aimed spot {eyeDist:0.0} m from the eye (reach {p.m_maxPlaceDistance:0.0} m); {placeNoteMove}";
            }
            catch { }
            yield return WaitFor(() => UnityEngine.Object.FindObjectsOfType<NoticeBoard>().Any(nb => !before.Contains(nb.GetComponent<ZNetView>()?.GetZDO()?.m_uid ?? ZDOID.None)), 6f);
            NoticeBoard built = UnityEngine.Object.FindObjectsOfType<NoticeBoard>().FirstOrDefault(nb => !before.Contains(nb.GetComponent<ZNetView>()?.GetZDO()?.m_uid ?? ZDOID.None));
            if (built != null) st.MenuBoard = built.GetComponent<ZNetView>().GetZDO().m_uid;
            yield return WaitFor(() => !st.MenuBoard.IsNone() && BvBoundAs(st.MenuBoard) != null, 10f);
            string menuGiver = BvBoundAs(st.MenuBoard);
            QE.BoundGiver mb = menuGiver != null && store.BoundGivers.TryGetValue(menuGiver, out QE.BoundGiver mb0) ? mb0 : null;
            Check(placedOk && built != null && menuGiver == NoticeBoardRules.DefaultGiverId(st.MenuBoard.ID) && mb != null && mb.Role == NoticeBoardRules.DefaultRole && mb.Prefab == NoticeBoardRules.PrefabName,
                "B8 a board placed from the build menu with a real build (Player.TryPlacePiece, what the build key runs) is registered by the server as a giver: its own default giver noticeboard.<zdo id>, role Board",
                $"TryPlacePiece {placedOk}{(placeNote.Length > 0 ? " (" + placeNote + ")" : "")}; a new board {(built != null ? $"{st.MenuBoard.UserID}:{st.MenuBoard.ID}" : "none")}; bound as '{menuGiver}' (role {mb?.Role}); the watch admitted {NoticeBoardNet.Admitted} board(s) in this world");

            if ((moved - home).sqrMagnitude > 1f)
            {
                // back to the B1 board for the steps that look at it (TEST-ONLY SETUP, as above)
                yield return TgMoveTo(home + Vector3.up * 0.2f, homeLook, (moved - home).magnitude > 80f);
                p = Player.m_localPlayer;
            }

            // ---- B9: a forged board (TEST-ONLY SETUP: a ZDO of the board under a session id no player has: what a game the server cannot name, or a non-admin's, would make)
            int removed0 = NoticeBoardNet.Removed;
            long fakeSession = 7_000_000_000_001L;
            st.Forged = new ZDOID(fakeSession, 4242u);
            Vector3 forgedAt = OnGround(p.transform.position + fwd * 6f - right * 4f);
            ZDO forged = ZDOMan.instance.CreateNewZDO(st.Forged, forgedAt, NoticeBoardPrefab.Hash);
            forged.SetPrefab(NoticeBoardPrefab.Hash);
            forged.SetPosition(forgedAt);
            forged.Persistent = true;
            yield return WaitFor(() => BvGone(st.Forged), 10f);
            bool forgedGone = waitOk;
            yield return Sec(0.5f);
            Check(forgedGone && BvBoundAs(st.Forged) == null && NoticeBoardNet.Removed > removed0,
                "B9 a board a game the server cannot name as an admin made (a forged placement) is removed by the server within a sweep and never registered as a giver",
                $"the forged ZDO {fakeSession}:4242 gone {forgedGone}; bound as '{BvBoundAs(st.Forged) ?? "nothing"}'; the watch removed {NoticeBoardNet.Removed - removed0} (last {NoticeBoardNet.LastRemoved})");

            // ---- B10: taken off the admin list. In a hosted session the host is always its own admin, so the server's answer for a connection that is NOT on its admin
            // list (ZNet.IsAdmin on a platform id the list does not hold, the server's own test) is handed to this game's own answer handler, as it arrives on the wire.
            bool listedStranger = ZNet.instance.IsAdmin("Steam_0");
            bool answerAdmin = NoticeBoardRules.IsAdmin(BoardCaller.Peer, listedStranger);
            var pkg = new ZPackage();
            pkg.Write(NoticeBoardRules.WireVersion); pkg.Write(NoticeBoardRules.OpStatus); pkg.Write(true); pkg.Write(answerAdmin); pkg.Write(""); pkg.Write(0);
            pkg.SetPos(0);
            string handlerNote = "";
            try { typeof(NoticeBoardNet).GetMethod("OnAnswer", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { null, pkg }); }
            catch (Exception e) { handlerNote = e.InnerException?.Message ?? e.Message; }
            yield return null;
            p.UpdateAvailablePiecesList();
            bool outOfMenu = table != null && !table.m_pieces.Contains(prefab) && !table.m_availablePieces.Contains(piece) && !piece.m_enabled;
            NoticeBoardNet.Ask(NoticeBoardRules.OpStatus);   // asked again as the host: the host is an admin
            yield return null;
            p.UpdateAvailablePiecesList();
            bool backIn = table != null && table.m_pieces.Count(g => g == prefab) == 1 && table.m_availablePieces.Contains(piece) && piece.m_enabled;
            Check(!answerAdmin && outOfMenu && backIn && handlerNote.Length == 0,
                "B10 taken off the admin list, the board leaves the build menu: the server's answer for a connection not on its list (not an admin), read by this game's own answer handler, takes it out of the hammer's table; the host asked again is an admin and it is back",
                $"the list holds Steam_0: {listedStranger}, so the answer says admin {answerAdmin}{(handlerNote.Length > 0 ? "; the handler threw " + handlerNote : "")}; out of the menu {outOfMenu}; asked again as the host: back in {backIn}. "
                + "The same answer from a real second player's connection is the two-player rig's (run-mp.ps1); NB1 and NB4 show the server's half offline");

            // ---- B11: quest_board_remove on the board looked at
            if (hammer != null && p.IsItemEquiped(hammer)) p.UnequipItem(hammer);
            yield return Sec(0.3f);
            board = BvFind(st.Board);
            yield return TgAimOn(board, st.Board);
            bool lookOk = tgAimOk;
            string saidRm = TgRun("quest_board_remove");
            yield return WaitFor(() => BvGone(st.Board) && !store.BoundGivers.ContainsKey(RbTanner), 8f);
            bool removedOk = waitOk;
            Check(lookOk && removedOk, "B11 quest_board_remove, typed while looking at the board, takes it away and drops its binding",
                $"looking at it {lookOk}; the console said: {saidRm}; the server's answer: {NoticeBoardNet.LastAnswer}; the object gone {BvGone(st.Board)}; the tanner still bound {store.BoundGivers.ContainsKey(RbTanner)}");
            if (!st.MenuBoard.IsNone() && !BvGone(st.MenuBoard))
            {
                GameObject mbGo = BvFind(st.MenuBoard);
                if (mbGo != null) { yield return TgAimOn(mbGo, st.MenuBoard); if (tgAimOk) TgRun("quest_board_remove"); }
                yield return WaitFor(() => BvGone(st.MenuBoard), 6f);
            }
        }

        IEnumerator BUndo(BvState st)
        {
            Player p = Player.m_localPlayer;
            ServerQuestSource server = QuestSources.Server;
            var store = QuestServer.Session?.Disk?.Store;
            try { if (QuestWindows.DialogWindow.IsOpen) server.CloseDialog(); } catch { }
            try { if (Hud.IsPieceSelectionVisible()) Hud.instance.TogglePieceSelection(); } catch { }
            try { st.Hv?.UnpatchSelf(); } catch { }
            // any board this phase left: its binding dropped and the object destroyed as the server does it (taken over first)
            foreach (ZDOID id in new[] { st.Board, st.MenuBoard, st.Forged })
            {
                if (id.IsNone()) continue;
                try
                {
                    if (store != null) foreach (var k in store.BoundGivers.Where(kv => kv.Value.ZdoUser == id.UserID && kv.Value.ZdoId == id.ID).Select(kv => kv.Key).ToList()) store.BoundGivers.Remove(k);
                    ZDO z = ZDOMan.instance?.GetZDO(id);
                    if (z != null && z.IsValid()) { z.SetOwner(ZDOMan.GetSessionID()); ZDOMan.instance.DestroyZDO(z); }
                }
                catch { }
            }
            if (p != null)
            {
                try
                {
                    ItemDrop.ItemData hammer = p.GetInventory().GetAllItems().FirstOrDefault(i => i.m_dropPrefab != null && i.m_dropPrefab.name == "Hammer");
                    if (hammer != null && p.IsItemEquiped(hammer)) p.UnequipItem(hammer);
                    if (st.HammerAdded && hammer != null) p.GetInventory().RemoveItem(hammer);
                }
                catch { }
                int hides = RbHave(RbHide);
                if (hides > 0) try { p.GetInventory().RemoveItem(RbHide, hides); } catch { }
            }
            yield return QsClear(new[] { RbHidesQuest });
            if (p != null && st.SettingsSet && TgFlat(p.transform.position, st.Home) > 1.5f) yield return TgMoveTo(st.Home, st.Home + st.Fwd, false);
            yield return Sec(1.0f);
            if (st.SettingsSet)
            {
                QuestConfig.TestQuests.Value = st.WasTest;
                QuestConfig.QuestBook.Value = st.WasBook;
                QuestConfig.GiverRange.Value = st.WasRange;
            }
            bool boardsGone = new[] { st.Board, st.MenuBoard, st.Forged }.All(id => id.IsNone() || BvGone(id));
            bool unbound = store == null || !store.BoundGivers.Values.Any(v => v.Prefab == NoticeBoardRules.PrefabName && (new[] { st.Board, st.MenuBoard, st.Forged }).Any(id => v.ZdoUser == id.UserID && v.ZdoId == id.ID));
            Check(!st.SettingsSet || (QuestConfig.TestQuests.Value == st.WasTest && QuestConfig.QuestBook.Value == st.WasBook && boardsGone && unbound && qsClean && !QuestWindows.WindowOpen),
                "B12 what the phase set up is undone: settings, the boards and their bindings, the hammer, the hides, the quest, the windows",
                $"Test Quests {QuestConfig.TestQuests.Value} (was {st.WasTest}), Quest Book {QuestConfig.QuestBook.Value} (was {st.WasBook}); boards gone {boardsGone}; bindings gone {unbound}; the hides quest untouched again {qsClean} ({qsNote}); a window open {QuestWindows.WindowOpen}");
        }
    }
}
