using System;
using System.IO;
using HarmonyLib;
using UnityEngine;

namespace QuestMod.Quests.Server
{
    // THE NOTICE BOARD'S PREFAB, built on every machine (a server that cannot resolve a prefab hash destroys the ZDO for good, GuildyMcWarface Kit.cs:40):
    // QuestMod_NoticeBoard = a ZNetView (persistent), the bundle's art ("model", "colliders", "markers": no game component is in the bundle), a Piece for the
    // hammer's build menu (no cost, no station, cannot be removed with the hammer), and NoticeBoard (the hover name; the use key goes to the giver through
    // Client/GiverObjects.cs, as on a bound sign). There is NO WearNTear: nothing a player does damages it (the hand-over, "Build cost").
    //
    // The art comes from ONE LZ4 bundle EMBEDDED in QuestMod.dll (the studio's rule: files are baked into the DLL), read once from the assembly's resource and
    // opened with AssetBundle.LoadFromMemory; the bundle stays loaded while the prefab lives. Registered WITHOUT Jotunn, the way GuildyMcWarface's Kit.cs does it
    // (its three traps kept: m_namedPrefabs written directly, the clone made inside an inactive holder, a hash collision never overwritten).
    // When the art cannot be had (an old DLL, a broken resource), the board is built from the hand-over's three boxes with no model: it is still solid, still a
    // giver, and no saved board is lost. That is said once, as a warning.
    internal static class NoticeBoardPrefab
    {
        private static GameObject _holder, _prefab;
        private static AssetBundle _bundle;
        private static bool _bundleTried;
        private static Sprite _icon;
        private static ZNetScene _saidFor;

        internal static GameObject Prefab => Alive(_prefab) ? _prefab : null;
        internal static int Hash => NoticeBoardRules.PrefabName.GetStableHashCode();
        /// <summary>"art" when the model came from the embedded bundle, "boxes" when it did not; for the log and the rigs.</summary>
        internal static string Built { get; private set; } = "";
        internal static string Warning { get; private set; } = "";

        private static bool Alive(UnityEngine.Object o) => !ReferenceEquals(o, null) && o != null;

        private static Transform Holder
        {
            get
            {
                if (Alive(_holder)) return _holder.transform;
                _holder = new GameObject("QuestMod_BoardPrefabs");
                _holder.SetActive(false);      // inactive BEFORE anything goes in: no ZNetView wakes as a live object (trap 2)
                UnityEngine.Object.DontDestroyOnLoad(_holder);
                return _holder.transform;
            }
        }

        // ---- the bundle --------------------------------------------------------------------------------------------------------------------
        private static GameObject LoadArt()
        {
            if (!_bundleTried)
            {
                _bundleTried = true;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                byte[] bytes = NoticeBoardRules.ReadBundle(() => typeof(NoticeBoardPrefab).Assembly.GetManifestResourceStream(NoticeBoardRules.BundleResource), out string warning);
                if (bytes == null) Warning = warning;
                else
                {
                    try
                    {
                        _bundle = AssetBundle.LoadFromMemory(bytes);
                        if (!Alive(_bundle)) Warning = $"the notice board's art ({bytes.Length} bytes) did not open as a bundle: the board stands as plain boxes (solid, a giver, no model).";
                        else Plugin.Log?.LogInfo($"notice board: the art bundle embedded in QuestMod.dll opened in {watch.ElapsedMilliseconds} ms ({bytes.Length / 1048576f:0.0} MB, {_bundle.GetAllAssetNames().Length} assets).");
                    }
                    catch (Exception e)
                    {
                        Warning = $"the notice board's art could not be opened ({e.Message}): the board stands as plain boxes (solid, a giver, no model).";
                    }
                }
                if (Warning.Length > 0) Plugin.Log?.LogWarning("notice board: " + Warning);
            }
            if (!Alive(_bundle)) return null;
            try
            {
                if (!Alive(_icon)) _icon = _bundle.LoadAsset<Sprite>(NoticeBoardRules.IconName);
                return _bundle.LoadAsset<GameObject>(NoticeBoardRules.PrefabName);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning($"notice board: the prefab could not be read from its bundle ({e.Message}): plain boxes instead.");
                return null;
            }
        }

        // ---- the prefab --------------------------------------------------------------------------------------------------------------------
        private static void Build(ZNetScene zs)
        {
            if (Alive(_prefab)) return;
            GameObject art = LoadArt();
            int pieceLayer = LayerMask.NameToLayer("piece");

            var root = new GameObject(NoticeBoardRules.PrefabName);
            root.transform.SetParent(Holder, false);                 // inactive from here on: nothing added below wakes
            root.layer = pieceLayer;
            ZNetView view = root.AddComponent<ZNetView>();
            view.m_persistent = true;                                 // a placed object, kept in the world's save
            view.m_type = ZDO.ObjectType.Default;
            view.m_syncInitialScale = false;

            if (art != null)
            {
                GameObject a = UnityEngine.Object.Instantiate(art, root.transform, false);
                a.name = "NB";
                a.transform.localPosition = Vector3.zero;
                a.transform.localRotation = Quaternion.identity;
                foreach (Transform t in a.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = pieceLayer;
                Built = "art";
            }
            else
            {
                var cols = new GameObject("colliders");
                cols.transform.SetParent(root.transform, false);
                cols.layer = pieceLayer;
                foreach (float[] b in NoticeBoardRules.Boxes)
                {
                    var go = new GameObject("box");
                    go.transform.SetParent(cols.transform, false);
                    go.layer = pieceLayer;
                    go.transform.localPosition = new Vector3(b[0], b[1], b[2]);
                    go.AddComponent<BoxCollider>().size = new Vector3(b[3], b[4], b[5]);
                }
                Built = "boxes";
            }

            // The build menu's piece: no cost, no station (the owner: "The cost: none"), Misc, vanilla's ghost and placement. The hammer cannot take it
            // down (m_canBeRemoved, Player.CheckCanRemovePiece, Player.cs:2972); there is no WearNTear, so nothing damages it. Shown only to an admin
            // (NoticeBoardMenu: m_enabled and the table follow the server's word).
            Piece piece = root.AddComponent<Piece>();
            piece.m_name = "$" + NoticeBoardRules.NameKey;
            piece.m_description = "$" + NoticeBoardRules.DescKey;
            piece.m_category = Piece.PieceCategory.Misc;
            piece.m_resources = new Piece.Requirement[0];
            piece.m_craftingStation = null;
            piece.m_canBeRemoved = false;
            piece.m_enabled = false;
            piece.m_clipGround = true;
            piece.m_noInWater = true;
            piece.m_groundPiece = false;
            piece.m_allowedInDungeons = false;
            piece.m_comfort = 0;
            piece.m_dlc = "";
            GameObject sign = zs != null ? zs.GetPrefab("sign") : null;
            Piece signPiece = sign != null ? sign.GetComponent<Piece>() : null;
            if (signPiece != null) piece.m_placeEffect = signPiece.m_placeEffect;     // vanilla's own sound and dust for a wooden piece set down
            piece.m_icon = Alive(_icon) ? _icon : signPiece != null ? signPiece.m_icon : null;

            root.AddComponent<NoticeBoard>();
            _prefab = root;
            Plugin.Log?.LogInfo($"notice board: prefab {NoticeBoardRules.PrefabName} built from {(Built == "art" ? "the embedded bundle" : "the hand-over's boxes (no art)")}, icon {(Alive(_icon) ? $"{_icon.texture.width} x {_icon.texture.height} from the bundle" : "the sign's")}.");
        }

        /// <summary>From ZNetScene.Awake on every machine: the prefab in the world's tables, once.</summary>
        internal static void Register(ZNetScene zs)
        {
            try
            {
                if (zs == null || zs.m_namedPrefabs == null || zs.m_prefabs == null) return;
                Build(zs);
                if (!Alive(_prefab)) return;
                PrefabAdd r = NoticeBoardRules.AddOnce(zs.m_namedPrefabs, zs.m_prefabs, Hash, _prefab);
                if (_saidFor != zs)
                {
                    _saidFor = zs;
                    if (r == PrefabAdd.Collision) Plugin.Log?.LogError($"notice board: another object already holds the name {NoticeBoardRules.PrefabName}'s hash: the board is NOT registered (nothing was overwritten).");
                    else Plugin.Log?.LogInfo($"notice board: {NoticeBoardRules.PrefabName} registered with the world's objects ({r}).");
                }
            }
            catch (Exception e)
            {
                Plugin.Log?.LogError($"notice board: could not register the board (non-fatal: no board can stand in this world). Reason: {e}");
            }
        }

        [HarmonyPatch(typeof(ZNetScene), "Awake")]
        internal static class SceneAwakePatch
        {
            [HarmonyPostfix]
            private static void Postfix(ZNetScene __instance) => Register(__instance);
        }
    }

    // THE BOARD IN THE WORLD: its name under the crosshair. Everything a giver does is the bound-object path's (Client/GiverObjects.cs): the hover adds the use
    // key, the verb and the work line when the server's table names this object's ZDO, and the use key opens that giver's dialog. With nothing for this player
    // the use key does nothing here: a board is not a sign, it has no text to edit.
    internal sealed class NoticeBoard : MonoBehaviour, Hoverable, Interactable
    {
        public string GetHoverText() => Localization.instance != null ? Localization.instance.Localize("$" + NoticeBoardRules.NameKey) : "";
        public string GetHoverName() => GetHoverText();
        public float GetHoverOffset() => 0f;
        public bool Interact(Humanoid user, bool hold, bool alt) => false;
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }

    // THE HAMMER'S BUILD MENU, on a player's own game: the board is in it exactly while the SERVER says this player is an admin (NoticeBoardNet asks on joining
    // and every 15 s, and the answer to every board request carries it). Copied in shape from GuildyMcWarface's Kit.AddToHammer and HammerTable (Kit.cs:583-596)
    // and its admin-gated m_enabled (Kit.cs:626); the decision is NoticeBoardRules.MenuFor, which the offline rig runs.
    internal static class NoticeBoardMenu
    {
        /// <summary>The server's last word on whether this player is an admin; null until it has spoken in this world.</summary>
        internal static bool? ServerSaysAdmin { get; set; }

        internal static PieceTable HammerTable()
        {
            GameObject hammer = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab("Hammer") : null;
            return hammer != null ? hammer.GetComponent<ItemDrop>()?.m_itemData?.m_shared?.m_buildPieces : null;
        }

        internal static void Apply()
        {
            try
            {
                GameObject prefab = NoticeBoardPrefab.Prefab;
                PieceTable table = HammerTable();
                if (prefab == null || table == null) return;
                Piece piece = prefab.GetComponent<Piece>();
                bool want = ServerSaysAdmin == true;
                bool changed = NoticeBoardRules.MenuFor(table.m_pieces, prefab, ServerSaysAdmin) || (piece != null && piece.m_enabled != want);
                if (piece != null) piece.m_enabled = want;
                if (!changed) return;
                Player p = Player.m_localPlayer;
                if (p != null)
                {
                    p.UpdateKnownRecipesList();
                    p.UpdateAvailablePiecesList();
                }
                Plugin.Log?.LogInfo($"notice board: {(want ? "in" : "out of")} the hammer's build menu (the server says this player is {(ServerSaysAdmin == null ? "not known yet" : want ? "an admin" : "not an admin")}).");
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning($"notice board: the build menu could not be updated (non-fatal). Reason: {e.Message}");
            }
        }

        internal static void Forget()
        {
            ServerSaysAdmin = null;
            Apply();
        }

        // A new ObjectDB (a new world, a joining client's copy) has a fresh Hammer: put the board back where the server's word says.
        [HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.CopyOtherDB))]
        internal static class CopyPatch
        {
            [HarmonyPostfix]
            private static void Postfix() => Apply();
        }
    }
}
