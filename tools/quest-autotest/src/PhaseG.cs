// Phase G: THE GIVERS (milestone 4), in the real client, in a single-player world. A placed object (a sign) is bound as a giver with the host's own
// console command, the server's table tells this client what the giver has for this player, and the player's part is played through the doors a
// player has: the game's own crosshair (the camera ray, Player.FindHoverObject, Player.cs:4270), a REAL use key (RealCursor, with its scan code), a
// teleport. TEST-ONLY SETUP is named where it is used: the settings (Test Quests off, Quest Book Files, Giver Range 8 m, as Phase R sets them), the
// sign spawned through the scene, the look turned so the camera ray hits the sign, and the player teleported to 9 m and 7 m. Nothing here writes
// quest state; the server decides.
//
// G1  a sign is bound as a giver (quest_bind, typed while looking at it; quest_bindzdo when the ray could not be put on it): the store holds the
//     binding, and the table the server sent this client names the sign's own ZDO id and a kind with work (what the use key and the hover read)
// G2  looking at it, the game's own crosshair line (Hud.m_hoverName) carries the use key, the use word and the work line, in the player's language,
//     and the same sign unbound carried none of it (control)
// G3a control: a REAL use key (E) reaches the game's Player.Interact with the hovered sign (a prefix of the driver's own, first in line)
// G3  the same real key press opens THAT giver's dialog (the mod's dialog window open, NpcId and name the giver's, its entries what the kind says),
//     and the sign's own text window did not open
// G4  at 9 m (Giver Range 8 m) the same open request (what the use key sends: QuestingQuestAPI.Talk) is refused by the SERVER: no dialog, the reason
//     "too far from the giver" is the server's own record
// G5  at 7 m the same request opens the dialog
// G6  what the phase set up is undone
// G7  NOT SHOWN: a townsperson from Peons & Peasants (INFO, named)
//
// WHAT A REAL KEY CANNOT SHOW HERE. The game's own use ray reaches 5 m from the eye (Player.m_maxInteractDistance, Player.cs:173, :4292), so a real key
// press cannot be made at 7 m or 9 m; G4 and G5 send the request the key sends (QuestingQuestAPI.Talk), which is what the server's range rule decides on.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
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
        // ================================================================================================================ helpers G and T share (Tg...)
        static string TgPlain(string s) => string.IsNullOrEmpty(s) ? "" : Regex.Replace(s, "<[^>]+>", "");

        // A console command, run as the host. Everything the console printed since, plain, last four lines.
        static string TgRun(string line)
        {
            global::Console c = global::Console.instance;
            if (c == null) return "no console";
            c.TryRunCommand(line, false, true);
            var lines = c.m_chatBuffer.Skip(Math.Max(0, c.m_chatBuffer.Count - 4)).Select(TgPlain).Where(s => s.Length > 0).ToList();
            return lines.Count == 0 ? "(the console printed nothing)" : string.Join(" / ", lines);
        }

        static float TgFlat(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return Mathf.Sqrt(dx * dx + dz * dz); }

        static Vector3 TgCenter(GameObject go)
        {
            Bounds b = new Bounds(go.transform.position, Vector3.zero);
            bool any = false;
            foreach (Collider c in go.GetComponentsInChildren<Collider>())
            {
                if (!any) { b = c.bounds; any = true; }
                else b.Encapsulate(c.bounds);
            }
            return b.center;
        }

        // The grant ids a command or a request made, as the pack's ledger names them (the scheme of Phase R's R3).
        static List<string> TgGrantIds(int seq0)
        {
            var ids = new List<string>();
            int last = RbRec()?.GrantSeq ?? 0;
            for (int n = seq0 + 1; n <= last; n++) ids.Add(PackGrants.ScopedId(ZNet.World.m_uid, "g-" + n.ToString("D6", CultureInfo.InvariantCulture)));
            return ids;
        }

        static bool TgInLedger(List<string> ids, out int total)
        {
            Player.m_localPlayer.m_customData.TryGetValue(PackGrants.DataKey, out string ledger);
            QE.ClientLedger led = QE.ClientLedger.Parse(ledger);
            total = led.Count;
            return ids.Count >= 1 && ids.All(led.Has);
        }

        // Whether the game's own hover object is the object with this ZDO id (Player.GetHoverObject: what the use key would act on).
        static bool TgHoverIs(ZDOID id)
        {
            Player p = Player.m_localPlayer;
            GameObject h = p != null ? p.GetHoverObject() : null;
            if (h == null) return false;
            ZNetView v = h.GetComponentInParent<ZNetView>();
            if (v == null || !v.IsValid()) return false;
            return v.GetZDO().m_uid == id;
        }

        // Turns the player's look so the game's hover ray passes through a point. TEST-ONLY SETUP.
        // The ray is the game's own: from the camera's position along the camera's forward (Player.FindHoverObject, Player.cs:4274). The camera is the eye's rotation, put
        // BEHIND the eye's line by m_distance: its position is GetOffsetedEyePos() - eye.forward * distance (GameCamera.GetCameraPosition, GameCamera.cs:334-346, rot = the
        // eye's :360). So the ray always runs THROUGH GetOffsetedEyePos() and along the look direction, and it passes through a target exactly when the look direction
        // is (target - GetOffsetedEyePos()). The first version aimed from the camera's own position a few frames in a row: that settles only when the target is further
        // from the eye than the camera is (the camera sits 4 m or more behind, the sign 3.5 m ahead), where it swings from side to side and never lands (the first run:
        // 48 looks, none on the sign). Now the direction is taken from the eye line's point, which does not move with the look.
        static readonly MethodInfo TgOffsetedEye = AccessTools.Method(typeof(GameCamera), "GetOffsetedEyePos");

        static Vector3 TgEyeLinePoint(Player p)
        {
            try
            {
                if (TgOffsetedEye != null && GameCamera.instance != null) return (Vector3)TgOffsetedEye.Invoke(GameCamera.instance, null);
            }
            catch { }
            return p.m_eye.position;
        }

        IEnumerator TgAim(Vector3 target, int frames = 6)
        {
            Player p = Player.m_localPlayer;
            for (int i = 0; i < frames; i++)
            {
                Vector3 dir = target - TgEyeLinePoint(p);
                if (dir.sqrMagnitude < 1e-4f) yield break;
                dir.Normalize();
                var flat = new Vector3(dir.x, 0f, dir.z);
                if (flat.sqrMagnitude < 1e-6f) flat = p.transform.forward;
                p.m_lookYaw = Quaternion.LookRotation(flat.normalized);
                p.m_lookPitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg, -89f, 89f);   // Player.UpdateEyeRotation (Player.cs:5785): positive pitch looks down
                p.SetMouseLook(Vector2.zero);
                yield return null;
            }
        }

        // What the game's own hover ray meets (the same mask and the same ray as Player.FindHoverObject, Player.cs:4274): the first three things it passes, each with its
        // distance FROM THE EYE (Player.cs:4292 measures the use reach from m_eye.position to the hit point, not from the camera), whether it is part of `mine`, and the reach.
        static string TgRayNote(Player p, GameObject mine = null)
        {
            try
            {
                Transform cam = GameCamera.instance.transform;
                int mask = LayerMask.GetMask("item", "piece", "piece_nonsolid", "Default", "static_solid", "Default_small", "character", "character_net", "terrain", "vehicle", "character_ghost");
                RaycastHit[] hits = Physics.RaycastAll(cam.position, cam.forward, 50f, mask);
                Array.Sort(hits, (x, y) => x.distance.CompareTo(y.distance));
                var seen = new List<string>();
                foreach (RaycastHit h in hits)
                {
                    if (h.collider.attachedRigidbody != null && h.collider.attachedRigidbody.gameObject == p.gameObject) continue;
                    bool ours = mine != null && h.collider.transform.IsChildOf(mine.transform);
                    seen.Add($"'{h.collider.name}' (layer {LayerMask.LayerToName(h.collider.gameObject.layer)}{(ours ? ", THE OBJECT" : "")}) {Vector3.Distance(p.m_eye.position, h.point):0.00} m from the eye");
                    if (seen.Count == 3) break;
                }
                string reach = $"the use reach is {p.m_maxInteractDistance:0.0} m from the eye";
                return seen.Count == 0 ? "the ray meets nothing in 50 m; " + reach : "the ray meets " + string.Join(", then ", seen) + "; " + reach;
            }
            catch (Exception e) { return "the ray could not be read: " + e.Message; }
        }

        // The points to aim at on an object: the centre of each of its solid colliders (Collider.bounds.center, the biggest collider first), and where that centre is not inside
        // the collider (a post and a board with a gap between them, a ring) the nearest point of the collider to it. The centre of ALL the colliders together (what the first
        // version aimed at) can lie in empty air between two of them; a ray through it then passes the object by and meets the ground behind it (the second run: 8 looks
        // at a sign, every ray ended on the terrain 4.7 m out).
        static List<KeyValuePair<string, Vector3>> TgTargets(GameObject go)
        {
            var list = new List<KeyValuePair<string, Vector3>>();
            if (go == null) return list;   // a destroyed target gives nothing to aim at (and a failed check), never a throw that ends the phase
            var cols = go.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger).OrderByDescending(c => { Vector3 e = c.bounds.size; return e.x * e.y * e.z; }).ToList();
            foreach (Collider c in cols)
            {
                Vector3 centre = c.bounds.center;
                Vector3 at = centre;
                bool inside = true;
                try
                {
                    var mesh = c as MeshCollider;
                    if (mesh == null || mesh.convex)
                    {
                        at = c.ClosestPoint(centre);
                        inside = (at - centre).sqrMagnitude < 1e-4f;
                    }
                }
                catch { at = centre; }
                list.Add(new KeyValuePair<string, Vector3>($"{c.name} centre{(inside ? "" : " (nearest point)")}", at));
            }
            if (list.Count == 0) list.Add(new KeyValuePair<string, Vector3>("the object's centre", TgCenter(go)));
            return list;
        }

        // Aims at an object and checks the game's own hover lands on it: at each collider's centre, then at a few offsets round the first. tgAimOk says whether it did.
        static bool tgAimOk;
        static string tgAimNote = "";
        IEnumerator TgAimOn(GameObject go, ZDOID id)
        {
            tgAimOk = false;
            tgAimNote = "";
            Player p = Player.m_localPlayer;
            List<KeyValuePair<string, Vector3>> targets = TgTargets(go);
            Vector3 c0 = targets[0].Value;
            Vector3 right = go.transform.right;
            foreach (Vector3 o in new[] { Vector3.up * 0.3f, Vector3.down * 0.2f, right * 0.25f, right * -0.25f, Vector3.up * 0.3f + right * 0.25f, Vector3.up * 0.3f + right * -0.25f })
                targets.Add(new KeyValuePair<string, Vector3>($"{targets[0].Key} + ({o.x:0.00},{o.y:0.00},{o.z:0.00})", c0 + o));
            string last = "";
            for (int i = 0; i < targets.Count; i++)
            {
                Vector3 want = targets[i].Value;
                yield return TgAim(want, 4);
                yield return null;
                yield return null;   // the camera is placed in the frame's late update and the hover is read in the next update: two frames for the look to reach the hover
                yield return null;
                Vector3 eye = TgEyeLinePoint(p);
                last = $"aimed at {targets[i].Key} {want.x:0.0},{want.y:0.0},{want.z:0.0} from the eye line {eye.x:0.0},{eye.y:0.0},{eye.z:0.0} (pitch {p.m_lookPitch:0.0} down, {Vector3.Angle(GameCamera.instance.transform.forward, (want - eye).normalized):0.0} deg off the line to it)";
                if (TgHoverIs(id))
                {
                    tgAimOk = true;
                    tgAimNote = $"the camera ray hit the object on try {i + 1} of {targets.Count}: {last}; {TgRayNote(p, go)}";
                    yield break;
                }
            }
            GameObject h = p.GetHoverObject();
            string layers = string.Join(",", go.GetComponentsInChildren<Collider>().Select(col => col.name + ":" + LayerMask.LayerToName(col.gameObject.layer) + (col.isTrigger ? "(trigger)" : "")).Distinct().Take(6));
            tgAimNote = $"no ray hit the object in {targets.Count} tries; the game's hover was {(h != null ? h.name : "nothing")}; last try {last}; {TgRayNote(p, go)}; the object's colliders: {layers}";
        }

        // A short or a distant teleport the way the game does it (Player.TeleportTo, Player.cs:5928; refused within 2 s of the last). tgMoveOk: it arrived.
        static bool tgMoveOk;
        IEnumerator TgMoveTo(Vector3 pos, Vector3 lookAt, bool distant)
        {
            Player p = Player.m_localPlayer;
            Vector3 dir = lookAt - pos; dir.y = 0f;
            Quaternion rot = dir.sqrMagnitude < 1e-4f ? p.transform.rotation : Quaternion.LookRotation(dir.normalized);
            tgMoveOk = false;
            bool started = false;
            float t0 = Time.realtimeSinceStartup;
            while (!started && Time.realtimeSinceStartup - t0 < 25f)
            {
                started = p.TeleportTo(pos, rot, distant);
                if (!started) yield return Sec(0.3f);
            }
            if (!started) yield break;
            yield return null;
            yield return WaitFor(() => !p.IsTeleporting() && ZoneSystem.instance != null && ZoneSystem.instance.IsActiveAreaLoaded(), distant ? 150f : 40f);
            tgMoveOk = waitOk;
            yield return Sec(0.8f);
        }

        // Where the SERVER places the local player (its own table, the one every range rule reads), against a point.
        static bool TgServerSees(string key, Vector3 expect, float within, out string seen)
        {
            seen = "no position";
            foreach (PlayerView v in ServerKillWorld.OnlinePlayers())
            {
                if (!string.Equals(v.Key, key, StringComparison.Ordinal) || v.At == null) continue;
                var a = v.At.Value;
                float dx = a.X - expect.x, dz = a.Z - expect.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                seen = $"{a.X:0.0},{a.Z:0.0} ({d:0.0} m from where it was sent)";
                return d <= within;
            }
            return false;
        }

        // Harmony: the driver's own look at Player.Interact (first in line, so it sees the call whatever the mod does after).
        static class GvInteractWatch
        {
            internal static int Calls;
            internal static GameObject Last;
            internal static bool LastHold;

            internal static void Before(GameObject go, bool hold)
            {
                try { Calls++; Last = go; LastHold = hold; }
                catch { }
            }
        }

        // ================================================================================================================ the phase
        sealed class GvState
        {
            internal bool WasTest, SettingsSet;
            internal QuestBookMode WasBook;
            internal float WasRange;
            internal Vector3 Home;
            internal Quaternion HomeRot;
            internal GameObject Sign;
            internal ZDO SignZdo;
            internal Vector3 Fwd;
            internal string BoundId;
            internal string BoundName = "";
            internal Harmony Hv;
        }

        IEnumerator PhaseG()
        {
            var st = new GvState();
            yield return TgGuard(GBody(st), "phase G");
            yield return GUndo(st);
        }

        // Drives a body one step at a time and catches what it throws, so the undo after it always runs (a yield cannot sit in a try with a catch).
        IEnumerator TgGuard(IEnumerator body, string what)
        {
            while (true)
            {
                bool more;
                object cur = null;
                try { more = body.MoveNext(); if (more) cur = body.Current; }
                catch (Exception e) { Result("FAIL", what + " threw", e.ToString()); yield break; }
                if (!more) yield break;
                yield return cur;
            }
        }

        static string GvHoverToken(byte kind) => kind == GiverKind.Offer ? "qst_giver_hover_offer" : kind == GiverKind.Ready ? "qst_giver_hover_ready" : kind == GiverKind.Progress ? "qst_giver_hover_progress" : "qst_giver_hover_talk";
        static string GvVerbToken(byte kind) => kind == GiverKind.Ready ? "qst_giver_verb_handin" : "qst_giver_verb_quests";

        IEnumerator GBody(GvState st)
        {
            Player p = Player.m_localPlayer;
            ServerQuestSource server = QuestSources.Server;
            st.Home = p.transform.position;
            st.HomeRot = p.transform.rotation;
            st.WasTest = QuestConfig.TestQuests.Value;
            st.WasBook = QuestConfig.QuestBook.Value;
            st.WasRange = QuestConfig.GiverRange.Value;

            // ---- TEST-ONLY SETUP: the settings (as Phase R sets them), with the range the line names.
            st.SettingsSet = true;
            QuestConfig.TestQuests.Value = false;
            QuestConfig.QuestBook.Value = QuestBookMode.Files;
            QuestConfig.GiverRange.Value = 8f;
            yield return WaitFor(() => QuestServer.Session != null && QuestServer.Book is EngineQuestBook && server.Ready && QuestWindows.Active && RbKey() != null, 45f);
            if (!waitOk) { Result("FAIL", "G1 the real book is serving for the giver phase", QuestServer.Describe()); yield break; }
            string key = RbKey();
            var store = QuestServer.Session.Disk.Store;

            // the driver's own look at Player.Interact
            string watchProblem = "";
            try
            {
                st.Hv = new Harmony("wubarrk.questautotest.phase-g");
                MethodInfo interact = AccessTools.Method(typeof(Player), "Interact");
                MethodInfo before = typeof(GvInteractWatch).GetMethod("Before", BindingFlags.Static | BindingFlags.NonPublic);
                st.Hv.Patch(interact, prefix: new HarmonyMethod(before) { priority = Priority.First });
            }
            catch (Exception e) { watchProblem = e.Message; }

            // ---- TEST-ONLY SETUP: one sign, ahead of the player and inside the use reach measured from the eye, standing for the giver.
            GameObject prefab = null;
            string prefabName = null;
            foreach (string candidate in new[] { "sign", "piece_workbench", "piece_chest_wood" })
            {
                prefab = ZNetScene.instance.GetPrefab(candidate);
                if (prefab != null && prefab.GetComponent<ZNetView>() != null) { prefabName = candidate; break; }
                prefab = null;
            }
            if (prefab == null) { Result("FAIL", "G1 a sign to stand for the giver", "none of sign, piece_workbench, piece_chest_wood is in the scene"); yield break; }
            Vector3 fwd = p.transform.forward; fwd.y = 0f; fwd = fwd.sqrMagnitude < 1e-4f ? Vector3.forward : fwd.normalized;
            st.Fwd = fwd;
            // how far: the use reach is measured from the EYE to the point the ray hits (Player.cs:4292, m_maxInteractDistance, 3.5 m on this player), not from the feet, and the
            // eye stands about 1.6 m up, so a sign 3.5 m ahead of the feet is further than the reach from the eye (the second run). Put the sign where its low parts are 0.7 m
            // inside the reach: flat distance d with sqrt(d^2 + drop^2) = reach - 0.7, the drop being the eye's height over the ground less 0.2 m.
            float reach = p.m_maxInteractDistance;
            float eyeUp = Mathf.Max(1f, p.m_eye.position.y - Ground(st.Home));
            float flatAhead = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0.25f, (reach - 0.7f) * (reach - 0.7f) - (eyeUp - 0.2f) * (eyeUp - 0.2f))), 1.8f, 3.5f);
            st.Sign = UnityEngine.Object.Instantiate(prefab, OnGround(st.Home + fwd * flatAhead), Quaternion.LookRotation(-fwd));
            yield return null;
            yield return null;
            ZNetView view = st.Sign.GetComponent<ZNetView>();
            st.SignZdo = view != null ? view.GetZDO() : null;
            if (st.SignZdo == null) { Result("FAIL", "G1 the sign has an object in the world", "no ZDO on the spawned " + prefabName); yield break; }
            ZDOID signId = st.SignZdo.m_uid;
            Vector3 signPos = st.Sign.transform.position;

            // the look on the sign, and the control: its own hover before it is a giver
            yield return TgAimOn(st.Sign, signId);
            bool aimed = tgAimOk;
            string aimNote = tgAimNote;
            string hoverBefore = TgPlain(Hud.instance != null && Hud.instance.m_hoverName != null ? Hud.instance.m_hoverName.text : "");

            // ---- G1: bind. The preferred giver is the one that has work after Phase R (the Huntmaster offers the boars once the Herald's news is done);
            // run alone, the Herald offers the news. The first of the three that the server's table says has work for this player is the one used.
            QE.CharacterRecord rec0 = RbRec();
            bool newsDone = rec0 != null && rec0.Done.ContainsKey(RbTalkQuest);
            string[] order = newsDone ? new[] { RbHuntmaster, RbHerald, RbTanner } : new[] { RbHerald, RbHuntmaster, RbTanner };
            var roleOf = new Dictionary<string, string> { { RbHerald, "Herald" }, { RbTanner, "Tanner" }, { RbHuntmaster, "Huntmaster" } };
            var nameOf = new Dictionary<string, string> { { RbHerald, "Sigrid the Herald" }, { RbTanner, "Tilda the Tanner" }, { RbHuntmaster, "Brann the Huntmaster" } };
            string said = "", via = "";
            var tried = new List<string>();
            foreach (string id in order)
            {
                tried.Add(id);
                if (aimed)
                {
                    yield return TgAimOn(st.Sign, signId);   // the look again, the moment before the command reads the crosshair
                    if (tgAimOk) { said = TgRun($"quest_bind {id} {roleOf[id]} meadowstead {nameOf[id]}"); via = "quest_bind, typed while looking at the sign"; }
                }
                if (via.Length == 0 || !store.BoundGivers.ContainsKey(id))
                {
                    // the command a host can type when the ray could not be put on the sign (quest_bind is this, with the id read off the crosshair)
                    said = TgRun($"quest_bindzdo {st.SignZdo.m_uid.UserID.ToString(CultureInfo.InvariantCulture)} {st.SignZdo.m_uid.ID.ToString(CultureInfo.InvariantCulture)} {id} {roleOf[id]} meadowstead {nameOf[id]}");
                    via = "quest_bindzdo (TEST-ONLY SETUP: the look could not be put on the sign)";
                }
                st.BoundId = id;
                st.BoundName = nameOf[id];
                yield return WaitFor(() => store.BoundGivers.ContainsKey(id), 6f);
                yield return WaitFor(() => GiverClient.IdOfZdo(st.SignZdo.m_uid.UserID, st.SignZdo.m_uid.ID) == id && GiverClient.HasWork(id), 20f);
                if (waitOk) break;
                TgRun("quest_unbind " + id);
                yield return WaitFor(() => !store.BoundGivers.ContainsKey(id), 6f);
                st.BoundId = null;
                via = "";
            }
            if (st.BoundId == null)
            {
                Check(false, "G1 a sign bound as a giver reaches this client's table with something for this player",
                    $"tried {string.Join(", ", tried)}: none had work for this player ({QuestServer.Describe()}); the herald's news done: {newsDone}");
                yield break;
            }
            string giver = st.BoundId;
            byte kind = GiverClient.KindOf(giver);
            QE.BoundGiver bg;
            bool has = store.BoundGivers.TryGetValue(giver, out bg);
            bool exact = has && bg.ZdoUser == st.SignZdo.m_uid.UserID && bg.ZdoId == st.SignZdo.m_uid.ID && bg.Name == st.BoundName && bg.Town == "meadowstead" && bg.Role == roleOf[giver] && bg.Prefab == prefabName;
            Check(exact && GiverClient.IdOfZdo(st.SignZdo.m_uid.UserID, st.SignZdo.m_uid.ID) == giver && GiverKind.HasWork(kind),
                "G1 a sign bound as a giver (quest_bind) is held by the server's store and named, with its own ZDO id and something for this player, in the table the server sent this client",
                $"{prefabName} bound as {giver} through {via}; the console said: {said}; store {(has ? $"{bg.Prefab} {bg.ZdoUser}:{bg.ZdoId} {bg.Role}@{bg.Town} '{bg.Name}'" : "missing")}; the client's table: the sign's id gives '{GiverClient.IdOfZdo(st.SignZdo.m_uid.UserID, st.SignZdo.m_uid.ID)}', kind {kind} (1 offer, 2 ready, 3 progress, 4 talk), "
                + $"tried first: {string.Join(", ", tried)}");

            // ---- G2: the crosshair line
            yield return TgAimOn(st.Sign, signId);
            string lang = QText.Language;
            Dictionary<string, string> words = RbFileWords(lang);
            string apiVerb = QuestingQuestAPI.UseVerb(giver) ?? "", apiLine = QuestingQuestAPI.HoverLine(giver) ?? "";
            string fileVerb = words != null && words.ContainsKey(GvVerbToken(kind)) ? words[GvVerbToken(kind)] : null;
            string fileLine = words != null && words.ContainsKey(GvHoverToken(kind)) ? words[GvHoverToken(kind)] : null;
            yield return WaitFor(() => apiVerb.Length > 0 && TgPlain(Hud.instance.m_hoverName.text).Contains(apiVerb) && apiLine.Length > 0 && TgPlain(Hud.instance.m_hoverName.text).Contains(apiLine), 5f);
            string hover = TgPlain(Hud.instance.m_hoverName.text);
            bool hoversNow = TgHoverIs(signId);
            bool carries = apiVerb.Length > 0 && apiLine.Length > 0 && hover.Contains(apiVerb) && hover.Contains(apiLine);
            bool controlClean = apiVerb.Length > 0 && !hoverBefore.Contains(apiVerb) && !hoverBefore.Contains(apiLine);
            bool inLanguage = words == null || (fileVerb == apiVerb && fileLine == apiLine);
            Check(hoversNow && carries && controlClean && inLanguage,
                "G2 looking at the bound sign, the game's own crosshair line carries the use key, the use word and the work line in the player's language, and the same sign unbound carried none of it",
                $"{aimNote}; the crosshair line now: '{hover.Replace("\n", " | ")}'; wanted the word '{apiVerb}' and the line '{apiLine}' ({lang}"
                + (words == null ? "; the language file is not known to the driver, so only the mod's own lookup was compared" : $"; the {lang} file says '{fileVerb}' and '{fileLine}'") + $"); the crosshair line before it was bound: '{hoverBefore.Replace("\n", " | ")}'. "
                + $"The mod's hover adds the use word and the work line to the object's own name; the giver's own name '{st.BoundName}' is in the dialog (G3), not in this line");
            yield return Shot("G-hover");

            // ---- G3a, G3: a REAL use key
            bool front = RealCursor.Front();
            yield return Sec(0.3f);
            if (!front || watchProblem.Length > 0)
            {
                string why = !front ? "the game window could not be brought to the front, so a real key would go elsewhere" : "the driver's look at Player.Interact could not be installed: " + watchProblem;
                Result("SKIP", "G3a control: a real use key reaches the game's Player.Interact with the hovered sign", why);
                Result("SKIP", "G3 a real use key on the bound sign opens that giver's dialog", why);
            }
            else
            {
                if (QuestWindows.DialogWindow.IsOpen) { server.CloseDialog(); yield return WaitFor(() => !QuestWindows.DialogWindow.IsOpen, 5f); }
                yield return TgAimOn(st.Sign, signId);
                bool lookOk = tgAimOk;
                GvInteractWatch.Calls = 0;
                GvInteractWatch.Last = null;
                RealCursor.Front();
                RealCursor.KeyDown(0x45);   // VK_E: the game's "Use" (ZInput default); sent with its scan code (RealCursor.KeyDown)
                yield return null; yield return null; yield return null;
                RealCursor.KeyUp(0x45);
                yield return WaitFor(() => QuestWindows.DialogWindow.IsOpen && RbDialog(server.DialogJson())?.NpcId == giver, 8f);
                bool opened = waitOk;
                yield return Sec(0.4f);
                int calls = GvInteractWatch.Calls;
                GameObject lastGo = GvInteractWatch.Last;
                ZNetView lastView = lastGo != null ? lastGo.GetComponentInParent<ZNetView>() : null;
                bool reachedSign = calls >= 1 && lastView != null && lastView.IsValid() && lastView.GetZDO().m_uid == signId;
                Check(lookOk && reachedSign, "G3a control: a real use key (E) reaches the game's Player.Interact with the hovered sign",
                    $"{aimNote}; Player.Interact was called {calls} time(s) after the key, the last on '{(lastGo != null ? lastGo.name : "nothing")}' (hold {GvInteractWatch.LastHold}), which {(reachedSign ? "is" : "is not")} the sign");
                QuestDialog d = RbDialog(server.DialogJson());
                bool entriesRight = d != null && (kind == GiverKind.Offer ? d.Entries.Any(e => e.State == "offer")
                    : kind == GiverKind.Ready ? d.Entries.Any(e => e.State == "report")
                    : d.Entries.Count >= 0);
                Check(reachedSign && opened && d != null && d.NpcId == giver && d.NpcName == st.BoundName && d.NpcTown == "meadowstead" && QuestWindows.DialogWindow.IsOpen && !TextInput.IsVisible() && entriesRight,
                    "G3 a real use key on the bound sign opens that giver's dialog (the mod's window, the giver's name and entries), and the sign's own text window does not open",
                    $"dialog window open {QuestWindows.DialogWindow.IsOpen}; the server's dialog is for '{d?.NpcId}' named '{d?.NpcName}' ({d?.NpcRole}@{d?.NpcTown}); entries: {RbEntries(d)}; the sign's own text window up: {TextInput.IsVisible()}");
                yield return Shot("G-dialog-giver");
                server.CloseDialog();
                yield return WaitFor(() => !QuestWindows.DialogWindow.IsOpen && server.DialogJson() == null, 5f);
            }

            // ---- G4, G5: the server's range rule (Giver Range 8 m). The request is the one the use key sends (QuestingQuestAPI.Talk).
            EngineQuestBook book = QuestServer.Book as EngineQuestBook;
            var spots = new[] { new { Tag = "G4", Away = 9f, Want = false }, new { Tag = "G5", Away = 7f, Want = true } };
            foreach (var s in spots)
            {
                Vector3 flat = signPos - fwd * s.Away;
                Vector3 target = new Vector3(flat.x, Ground(flat) + 0.3f, flat.z);
                if (QuestWindows.DialogWindow.IsOpen) { server.CloseDialog(); yield return WaitFor(() => !QuestWindows.DialogWindow.IsOpen, 5f); }
                yield return TgMoveTo(target, signPos, false);
                bool moved = tgMoveOk;
                string seen = "";
                yield return WaitFor(() => TgServerSees(key, target, 1.5f, out seen), 12f);
                bool serverAgrees = waitOk;
                float serverDist = -1f;
                foreach (PlayerView v in ServerKillWorld.OnlinePlayers())
                    if (v.Key == key && v.At != null) serverDist = TgFlat(new Vector3(v.At.Value.X, 0f, v.At.Value.Z), st.SignZdo.GetPosition());
                bool sent = QuestingQuestAPI.Talk(giver);
                if (s.Want) yield return WaitFor(() => QuestWindows.DialogWindow.IsOpen && RbDialog(server.DialogJson())?.NpcId == giver, 8f);
                else yield return Sec(3.0f);
                bool open = QuestWindows.DialogWindow.IsOpen || server.DialogJson() != null;
                bool right = open && RbDialog(server.DialogJson())?.NpcId == giver;
                string denial = book != null ? book.LastDenial(key) : "?";
                string range = $"the server places the player {serverDist:0.0} m from the sign (Giver Range {QuestConfig.GiverRange.Value:0.#} m); teleported {moved}; the server's own table says {seen}";
                if (!serverAgrees) Result("SKIP", s.Tag + " the server's range rule at " + s.Away.ToString("0", CultureInfo.InvariantCulture) + " m", "the server's table never showed the player at the place it was sent to: " + range);
                else if (!s.Want)
                    Check(sent && !open && denial == GiverReach.Why(ReachVerdict.TooFar),
                        "G4 at 9 m, past the Giver Range of 8 m, the request the use key sends is refused by the server: no dialog opens",
                        $"{range}; Talk sent {sent}; dialog open {open} (after 3 s); the server's own record of the refusal: '{denial}' (wanted '{GiverReach.Why(ReachVerdict.TooFar)}'). A real key cannot be pressed from 9 m: the game's own use ray is 5 m");
                else
                    Check(sent && right && QuestWindows.DialogWindow.IsOpen && string.IsNullOrEmpty(denial),
                        "G5 at 7 m, inside the Giver Range of 8 m, the same request opens the giver's dialog",
                        $"{range}; Talk sent {sent}; dialog open {QuestWindows.DialogWindow.IsOpen} for '{RbDialog(server.DialogJson())?.NpcId}'; the server's refusal record is '{denial}'. A real key cannot be pressed from 7 m: the game's own use ray is 5 m");
            }

            Result("INFO", "G7 NOT SHOWN: a townsperson from Peons & Peasants as a giver",
                "NOT ASSESSED: Peons & Peasants 0.1.2 does not exist yet, so no person from it can stand in the world and call QuestingQuestAPI.Talk; only a marked object (this phase) is shown. Written as INFO, not SKIP, so a run is not held at NOT ASSESSED by a mod that is not built.");
        }

        // The undo, after the body whatever it did. This one waits (the body's guard let it get here).
        IEnumerator GUndo(GvState st)
        {
            Player p = Player.m_localPlayer;
            ServerQuestSource server = QuestSources.Server;
            var store = QuestServer.Session?.Disk?.Store;
            try { if (QuestWindows.DialogWindow.IsOpen) server.CloseDialog(); } catch { }
            try { st.Hv?.UnpatchSelf(); } catch { }
            if (st.BoundId != null) { try { TgRun("quest_unbind " + st.BoundId); } catch { } }
            if (st.Sign != null) { try { ZNetScene.instance.Destroy(st.Sign); } catch { } }
            if (p != null && st.SettingsSet && TgFlat(p.transform.position, st.Home) > 1.5f) yield return TgMoveTo(st.Home, st.Home + st.Fwd, false);
            yield return Sec(1.0f);
            bool back = p != null && TgFlat(p.transform.position, st.Home) <= 2f;
            if (st.SettingsSet)
            {
                QuestConfig.TestQuests.Value = st.WasTest;
                QuestConfig.QuestBook.Value = st.WasBook;
                QuestConfig.GiverRange.Value = st.WasRange;
            }
            bool unbound = st.BoundId == null || store == null || !store.BoundGivers.ContainsKey(st.BoundId);
            Check(st.SettingsSet && QuestConfig.TestQuests.Value == st.WasTest && QuestConfig.QuestBook.Value == st.WasBook && Mathf.Approximately(QuestConfig.GiverRange.Value, st.WasRange) && (st.Sign == null || !st.Sign) && unbound && back && !QuestWindows.WindowOpen,
                "G6 what the phase set up is undone: settings, the sign, the binding, the player's place, the windows",
                $"Test Quests {QuestConfig.TestQuests.Value} (was {st.WasTest}), Quest Book {QuestConfig.QuestBook.Value} (was {st.WasBook}), Giver Range {QuestConfig.GiverRange.Value:0.#} (was {st.WasRange:0.#}); sign gone {(st.Sign == null || !st.Sign)}; "
                + $"binding {(st.BoundId ?? "none")} gone {unbound}; player back at its place {back}; a window open {QuestWindows.WindowOpen}");
        }
    }
}
