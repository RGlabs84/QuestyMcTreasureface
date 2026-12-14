using System;
using System.Collections.Generic;
using HarmonyLib;
using SharedUI;
using UnityEngine;

namespace QuestMod.UI
{
    // COPIED from VikingOS's UI/VosWindows.cs at commit 27dc978 (names changed, nothing else).
    // Menus schema v2.1 (libs-Tools/IMPLEMENTATIONS/MENUS-SCHEMA-V2.md), the rules that are about ALL of this mod's windows at once,
    // kept in one place so no window has to get them right by itself:
    //
    //   8   modal: while a modal window is open the cursor is free, the player does not move, attack or look (SharedUI.UIFocus
    //       claims, made here for every registered window), and the MOUSE WHEEL DOES NOT ZOOM THE CAMERA (the wheel patch below);
    //   8b  one Esc does one thing: it closes the window that was opened last, and the pause menu does not open on that press
    //       (the Menu.Show prefix below, while a window is open and on the frame Esc closed one);
    //   9   never under a vanilla menu: a window closes the moment the pause menu, the map or the inventory comes up (a window
    //       that is meant to be used WITH one of those says so when it registers);
    //   10  one window of the mod at a time: opening one closes the others (a list or picker that belongs to a window registers
    //       that window as its parent and follows it instead).
    //
    // A window registers once (Register), calls Opening(id) when it opens, and answers IsOpen / Close when asked. Tick runs every
    // frame from Plugin.Update on a client.
    internal static class QuestWindowRegistry
    {
        private sealed class Entry
        {
            public string Id, Parent, Group;
            public bool Holds;
            public Func<bool> IsOpen;
            public Action Close;
            public bool Modal, WithInventory, WithMap;
            public int OpenedAt;        // the order windows were opened in: Esc closes the newest
            public bool WasOpen;
        }

        private static readonly List<Entry> _all = new List<Entry>();
        private static int _opened;
        private static int _escFrame = -10;
        private static float _wheel;
        private static int _wheelFrame = -1;

        /// <summary>Tells the registry about a window. Safe to call more than once: the newest registration for an id stands.</summary>
        /// <param name="id">A stable id, also used for the cursor and input claims ("this mod.Trade").</param>
        /// <param name="isOpen">Whether it is on screen right now.</param>
        /// <param name="close">Closes it properly (saves its place, releases what it holds). Must be safe when already closed.</param>
        /// <param name="modal">False for a readout that never takes the cursor (rules 8 and 8b then skip it).</param>
        /// <param name="withInventory">True when the window is meant to be used with the inventory open (rule 9 then lets it stay).</param>
        /// <param name="withMap">True when it is meant to be used with the map open.</param>
        /// <param name="parent">The id of the window this one belongs to (a picker, a side list): the two never close each other.</param>
        /// <param name="group">Rule 10 is kept per group. "window" (the default) is the mod's real windows: one at a time. A side
        /// list that works beside whatever is open (the chat's emoji, GIF and player pickers) names its own group, so opening a
        /// picker closes the other pickers and never a window.</param>
        /// <param name="holds">True for a window that must not be closed by another one opening, because closing it undoes
        /// something (the trade window: closing it cancels the trade and returns goods from escrow). While it is open, another
        /// window of its group that tries to open is closed again at once instead.</param>
        public static void Register(string id, Func<bool> isOpen, Action close, bool modal = true, bool withInventory = false, bool withMap = false, string parent = null,
            string group = "window", bool holds = false)
        {
            if (string.IsNullOrEmpty(id) || isOpen == null || close == null) throw new ArgumentException("A window needs an id, an IsOpen and a Close.");
            _all.RemoveAll(e => e.Id == id);
            _all.Add(new Entry { Id = id, IsOpen = isOpen, Close = close, Modal = modal, WithInventory = withInventory, WithMap = withMap, Parent = parent, Group = group ?? "window", Holds = holds });
        }

        /// <summary>Rule 10: call when a window opens. The other open windows of its group close, except its parent and its own
        /// children. Returns false when the newcomer was closed instead, because a window that holds something (a live trade) is
        /// open: one window at a time still holds, and it is the trade that stays.</summary>
        public static bool Opening(string id)
        {
            Entry me = Find(id);
            if (me == null) return true;

            foreach (Entry e in _all.ToArray())
            {
                if (e.Id == id || e.Group != me.Group || e.Id == me.Parent || e.Parent == id) continue;
                if (e.Holds && Open(e))
                {
                    SafeClose(me);
                    return false;
                }
            }

            me.OpenedAt = ++_opened;
            foreach (Entry e in _all.ToArray())
            {
                // Its parent and its own children stay. Two children of one parent do close each other.
                if (e.Id == id || e.Group != me.Group || e.Id == me.Parent || e.Parent == id) continue;
                if (Open(e)) SafeClose(e);
            }
            return true;
        }

        public static bool IsOpen(string id)
        {
            Entry e = Find(id);
            return e != null && Open(e);
        }

        /// <summary>True while any modal this mod window is on screen.</summary>
        public static bool AnyModalOpen
        {
            get
            {
                foreach (Entry e in _all) if (e.Modal && Open(e)) return true;
                return false;
            }
        }

        /// <summary>Rule 8b: the pause menu must not open on this press.</summary>
        public static bool SwallowsMenu => AnyModalOpen || Time.frameCount - _escFrame <= 1;

        /// <summary>A window that closes on Esc by itself says so, so the same press does not also open the pause menu.</summary>
        public static void ClosedByEsc() => _escFrame = Time.frameCount;

        /// <summary>The real mouse wheel this frame, for a window's own list. The game itself is told 0 while a modal window is
        /// open, so a window that scrolls by the wheel reads it here, never from ZInput.</summary>
        public static float Wheel
        {
            get
            {
                if (_wheelFrame != Time.frameCount) ZInput.GetMouseScrollWheel();   // makes the patch below take this frame's reading
                return _wheelFrame == Time.frameCount ? _wheel : 0f;
            }
        }

        /// <summary>From Plugin.Update, on a client, every frame.</summary>
        public static void Tick()
        {
            try
            {
                bool menu = false, map = false, inventory = false;
                try
                {
                    // The live state, not IsVisible(): that one stays true for a couple of frames after a menu closes (rule 9's note).
                    menu = Menu.instance != null && Menu.IsActive();
                    map = Minimap.instance != null && Minimap.instance.m_mode == Minimap.MapMode.Large;
                    inventory = InventoryGui.IsVisible();
                }
                catch (Exception) { }

                Entry newest = null;
                foreach (Entry e in _all.ToArray())
                {
                    bool open = Open(e);
                    if (open && !e.WasOpen && e.OpenedAt == 0) e.OpenedAt = ++_opened;   // opened without telling us
                    if (open && (menu || (map && !e.WithMap) || (inventory && !e.WithInventory)))
                    {
                        SafeClose(e);
                        open = Open(e);
                    }
                    if (!open) e.OpenedAt = 0;
                    e.WasOpen = open;

                    if (e.Modal)
                    {
                        UIFocus.SetWantsCursor(e.Id, open);
                        UIFocus.SetBlocksGameInput(e.Id, open);
                        if (open && (newest == null || e.OpenedAt > newest.OpenedAt)) newest = e;
                    }
                }

                // One Esc, one window: the newest. Its own children go with it (their parent's Close sees to that).
                if (newest != null && (ZInput.GetKeyDown(KeyCode.Escape) || ZInput.GetButtonDown("JoyMenu")))
                {
                    _escFrame = Time.frameCount;
                    SafeClose(newest);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError("windows: the per-frame rules failed (non-fatal). " + ex);
            }
        }

        /// <summary>For the test driver: every registered id and whether it is open.</summary>
        internal static IEnumerable<KeyValuePair<string, bool>> State()
        {
            foreach (Entry e in _all) yield return new KeyValuePair<string, bool>(e.Id, Open(e));
        }

        /// <summary>Closes every this mod window (a world is being left, the player died).</summary>
        public static void CloseAll()
        {
            foreach (Entry e in _all.ToArray()) if (Open(e)) SafeClose(e);
        }

        private static Entry Find(string id)
        {
            foreach (Entry e in _all) if (e.Id == id) return e;
            return null;
        }

        private static bool Open(Entry e)
        {
            try { return e.IsOpen(); }
            catch (Exception) { return false; }
        }

        private static void SafeClose(Entry e)
        {
            try { e.Close(); }
            catch (Exception ex) { Plugin.Log?.LogError($"windows: closing {e.Id} failed (non-fatal). " + ex); }
        }

        // Rule 8b. Vanilla's Menu.Update reads the same Esc that closed our window and would open the pause menu on top of it.
        [HarmonyPatch(typeof(Menu), nameof(Menu.Show))]
        internal static class MenuShowPatch
        {
            [HarmonyPrefix]
            private static bool Prefix()
            {
                try { return !SwallowsMenu; }
                catch (Exception) { return true; }
            }
        }

        // Rule 8, the wheel. GameCamera.UpdateCamera reads the wheel for zoom without asking Player.TakeInput: its gate lists
        // vanilla's own menus, never ours, so scrolling a list in a this mod window also zoomed the camera. The game is told 0
        // while a modal window is open, and the real value is kept for the window (Wheel). Patched on the private Internal_
        // method, not the public one-line wrapper, which the JIT can inline past a patch (Let It Grow 0.4.1 found that).
        [HarmonyPatch(typeof(ZInput), "Internal_GetMouseScrollWheel")]
        internal static class WheelPatch
        {
            [HarmonyPostfix]
            private static void Postfix(ref float __result)
            {
                try
                {
                    if (_wheelFrame != Time.frameCount || Mathf.Abs(__result) > Mathf.Abs(_wheel))
                    {
                        _wheel = __result;
                        _wheelFrame = Time.frameCount;
                    }
                    if (AnyModalOpen) __result = 0f;
                }
                catch (Exception) { }
            }
        }
    }
}
