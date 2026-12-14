using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using SharedUI;
using UnityEngine;

namespace QuestMod.UI
{
    /// <summary>
    /// Menus schema v2.1, framing A (libs-Tools/IMPLEMENTATIONS/MENUS-SCHEMA-V2.md). COPIED from VikingOS's UI/VosWindow.cs at
    /// commit 27dc978, which is itself a port of Njord 2.1.2's HUD/NjordWindow.cs (the schema's reference class; not in
    /// libs-Tools/SharedUI yet, so every mod carries a copy). Changed from VikingOS's copy: the names, the 9L lookup (QText),
    /// and the frame, which is the shared gilt frame's own DrawWindow (VikingOS painted its VALtima trim here).
    /// The one window every window of this mod is drawn in. What it does, by rule:
    ///
    ///   1   a real GUI.Window (GUIContent.none, GUIStyle.none); the gilt frame and title are painted inside the callback;
    ///   2   dragged by ANY empty part: GUI.DragWindow over the whole window is the last call, so every control has already
    ///       taken its own click;
    ///   3   it remembers where it was put: two local config entries, written ONCE when the mouse button is let go and on
    ///       close, and only when the rounded value changed (a ConfigEntry setter rewrites the whole .cfg); -1 means centred;
    ///   4   kept on the screen: clamped every draw to 0 .. Screen - size;
    ///   5   never taller than the screen: the body is a scroll view between a fixed header and a fixed status line;
    ///   6   a Close button at the bottom, and a footer saying Esc closes and how to move it (Esc itself is QuestWindowRegistry');
    ///   7   floating tooltips: controls carry new GUIContent(text, tip) (Tip below), drawn last at the cursor, wrapped; the one
    ///       global GUI.tooltip is cleared first in each window's pass, so no window draws another's tip;
    ///   10b the Close click set in the callback of one pass is read at the start of the next (a window callback runs AFTER
    ///       the OnGUI that called GUI.Window returns);
    ///   11  a change that adds or removes controls is queued (Queue) and run after GUI.Window returns, on any event.
    /// Rules 8, 8b, 9 and 10 are QuestWindowRegistry' (the registry): Open() and Close() tell it.
    /// Rule 12 (closes when its target goes) and rule 13 (every string through QText) are the owner's of each window.
    /// </summary>
    internal sealed class QuestWindow
    {
        private readonly string _id;
        private readonly int _guiId;
        private readonly Func<Vector2> _designSize;
        private readonly Func<ConfigEntry<float>> _x, _y;
        private readonly bool _legacyFractions;
        private readonly List<Action> _queued = new List<Action>();

        private Rect _rect;
        private bool _open, _positionDirty, _closeClicked;
        private Vector2 _bodyScroll;
        private Action _header, _body, _buttons;
        private string _title, _status, _closeKey, _footerKey, _closeTipKey;
        private int _imguiWheelFrame = -1;

        private static GUIStyle _statusStyle, _tooltipStyle;

        /// <param name="id">A stable id ("QuestMod.Journal"): the GUI.Window id and the registry id.</param>
        /// <param name="designSize">Width and height at the current text scale (use GiltFrameTheme.S), asked every draw.</param>
        /// <param name="x">The saved X (pixels, -1 = centred). May return null before the config is bound.</param>
        /// <param name="y">The saved Y.</param>
        /// <param name="legacyFractions">True for a window whose entries used to hold a screen fraction (0..1) for its CENTRE:
        /// such a value is still read as that, and the next save writes pixels.</param>
        public QuestWindow(string id, Func<Vector2> designSize, Func<ConfigEntry<float>> x, Func<ConfigEntry<float>> y, bool legacyFractions = false)
        {
            _id = id;
            _guiId = id.GetHashCode();
            _designSize = designSize;
            _x = x;
            _y = y;
            _legacyFractions = legacyFractions;
        }

        public string Id => _id;
        public Rect Rect => _rect;
        public bool IsOpen => _open;

        /// <summary>The words on a control, with the tooltip that floats at the cursor (rule 7).</summary>
        public static GUIContent Tip(string text, string tip) => new GUIContent(text, tip);

        /// <summary>Where it was left, or centred; then onto the screen. Tells the registry (rule 10).</summary>
        public void Open()
        {
            _bodyScroll = Vector2.zero;
            _positionDirty = false;
            _closeClicked = false;
            _queued.Clear();
            Vector2 size = Size();
            _rect.width = size.x;
            _rect.height = size.y;
            _rect.x = Saved(_x(), Screen.width, size.x);
            _rect.y = Saved(_y(), Screen.height, size.y);
            FitToScreen();
            _open = true;
            QuestWindowRegistry.Opening(_id);
        }

        /// <summary>Closes it: keeps a spot that was dragged but never released over the window.</summary>
        public void Close()
        {
            if (!_open) return;
            _open = false;
            SavePositionIfMoved();
            _queued.Clear();
        }

        /// <summary>Rule 11: a change that adds or removes controls (accept, cancel, buy, switch tab) goes here from inside the
        /// window; it runs after GUI.Window has returned, at the start of the next Draw, on whatever event that is.</summary>
        public void Queue(Action change)
        {
            if (change != null) _queued.Add(change);
        }

        /// <summary>Runs what Queue was given. Draw does this itself; an owner whose title, status or buttons depend on the
        /// queued change calls it FIRST, before it works those out for this pass, so they are never one pass behind the body.</summary>
        public void RunQueued()
        {
            if (_queued.Count == 0) return;
            Action[] run = _queued.ToArray();
            _queued.Clear();
            foreach (Action change in run)
            {
                try { change(); }
                catch (Exception e) { Plugin.Log?.LogError($"window {_id}: a queued change failed (non-fatal). " + e); }
            }
        }

        /// <summary>
        /// Draws the window; call from OnGUI while it is open. <paramref name="header"/> (may be null) stays put at the top;
        /// <paramref name="body"/> lays out the contents (GUILayout, window-local) in a scroll view; <paramref name="status"/>
        /// (may be null) sits under it, word-wrapped; <paramref name="buttons"/> (may be null) lays out the window's own
        /// buttons in the bottom row, left of Close. Returns true when Close was clicked: the caller closes AFTER this returns.
        /// </summary>
        /// <param name="closeKey">The word on the Close button; a window whose closing does something says what ("Cancel trade").</param>
        /// <param name="footerKey">The footer line: a key, or the finished text when it has words put in (text that is not a key
        /// is shown as it is).</param>
        /// <param name="closeTipKey">The Close button's tooltip, for a window whose closing does more than close.</param>
        public bool Draw(string title, Action header, Action body, string status, Action buttons = null, string closeKey = "qst_ui_close", string footerKey = "qst_ui_footer",
            string closeTipKey = "qst_ui_close_tip")
        {
            if (!_open) return false;

            _title = title;
            _header = header;
            _body = body;
            _status = status;
            _buttons = buttons;
            _closeKey = closeKey;
            _footerKey = footerKey;
            _closeTipKey = closeTipKey;

            // Rule 11: what the last pass's clicks asked for, now that its layout is over.
            RunQueued();
            if (!_open) return false;   // one of them closed the window

            // Rule 10b: the Close click of pass N is read here, in pass N+1, and consumed.
            bool closeClicked = _closeClicked;
            _closeClicked = false;

            FitToScreen();
            ScrollBodyByWheel();
            Rect before = _rect;
            _rect = GUI.Window(_guiId, _rect, DrawWindow, GUIContent.none, GUIStyle.none);
            if (_rect.x != before.x || _rect.y != before.y)
            {
                FitToScreen();
                _positionDirty = true;
            }
            if (_positionDirty && !Input.GetMouseButton(0)) SavePositionIfMoved();

            return closeClicked;
        }

        // The mouse wheel scrolls the body. Valheim drives its input through its own layer, and IMGUI's ScrollWheel event does not
        // arrive reliably under it (Layout/LayoutEditor.cs's header: 0.0.1's scroll-to-resize never fired; the quest windows read
        // ZInput for the same reason). So the body is scrolled from the wheel the registry kept for us (the game itself is told 0
        // while a window is open), once a frame, while the pointer is over the window - unless IMGUI DID deliver a wheel event
        // this frame, in which case its scroll view has already moved and a second push would double the step.
        private void ScrollBodyByWheel()
        {
            Event e = Event.current;
            if (e == null || e.type != EventType.Repaint || _imguiWheelFrame == Time.frameCount) return;
            float wheel = QuestWindowRegistry.Wheel;
            if (Mathf.Abs(wheel) < 0.0001f || !_rect.Contains(e.mousePosition)) return;
            _bodyScroll.y = Mathf.Max(0f, _bodyScroll.y - wheel * 400f);   // about three lines a notch; the scroll view clamps the far end
        }

        private void DrawWindow(int id)
        {
            // Rule 7, as amended 2026-12-13: GUI.tooltip is IMGUI's ONE global string, not this window's. Cleared first in every
            // window's own pass, so a tip is drawn only when a control of THIS window set it in this pass, and a window that has
            // shut can never leave its tip to the next one while the pointer stays put (found in Away from Home, commit f164d54).
            GUI.tooltip = string.Empty;

            var win = new Rect(0f, 0f, _rect.width, _rect.height);
            if (Event.current != null && Event.current.type == EventType.ScrollWheel) _imguiWheelFrame = Time.frameCount;

            // Rule 1, framing A: the shared gilt frame paints the fill, the rails and the title, exactly once.
            GiltFrameTheme.DrawWindow(win, _title ?? "");

            GUILayout.BeginArea(GiltFrameTheme.Body(win));
            GUILayout.BeginVertical();

            // A fixed header, the body in a scroll view that takes the room that is left, then a fixed status line and the
            // button row. At the design height everything fits and no bar shows; on a short screen only the body scrolls.
            Safe(_header);
            _bodyScroll = GUILayout.BeginScrollView(_bodyScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none, GUILayout.ExpandHeight(true));
            Safe(_body);
            GUILayout.EndScrollView();

            if (!string.IsNullOrEmpty(_status))
            {
                GUILayout.Space(4f);
                GUILayout.Label(_status, StatusStyle);
            }

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            Safe(_buttons);
            GUILayout.FlexibleSpace();
            if (!string.IsNullOrEmpty(_closeKey))
            {
                var close = new GUIContent(QText.L(_closeKey), QText.L(string.IsNullOrEmpty(_closeTipKey) ? "qst_ui_close_tip" : _closeTipKey));
                float width = Mathf.Max(GiltFrameTheme.S(140f), GiltFrameTheme.Button.CalcSize(close).x + 16f);   // fits the longest language
                if (GUILayout.Button(close, GiltFrameTheme.Button, GUILayout.Width(width))) _closeClicked = true;
            }
            GUILayout.EndHorizontal();

            GUILayout.EndVertical();
            GUILayout.EndArea();

            if (!string.IsNullOrEmpty(_footerKey)) GUI.Label(GiltFrameTheme.FooterLine(win), QText.L(_footerKey), GiltFrameTheme.Footer);

            DrawFloatingTooltip(win);

            // LAST, over the whole window: only a press on empty panel (title, frame, labels, gaps) starts a drag.
            GUI.DragWindow(new Rect(0f, 0f, win.width, win.height));
        }

        private void Safe(Action draw)
        {
            if (draw == null) return;
            try { draw(); }
            catch (ExitGUIException) { throw; }
            catch (Exception e) { Plugin.Log?.LogWarning($"window {_id}: {e.Message}"); }
        }

        private Vector2 Size()
        {
            Vector2 design = _designSize != null ? _designSize() : new Vector2(480f, 420f);
            return new Vector2(Mathf.Min(design.x, Mathf.Max(200f, Screen.width)), Mathf.Min(design.y, Mathf.Max(200f, Screen.height)));
        }

        private float Saved(ConfigEntry<float> entry, float screen, float size)
        {
            float v = entry != null ? entry.Value : -1f;
            if (v < 0f) return (screen - size) * 0.5f;
            if (_legacyFractions && v <= 1f) return v * screen - size * 0.5f;   // an old save: the centre as a fraction of the screen
            return v;
        }

        private void FitToScreen()
        {
            // A minimised game reports a 0 x 0 screen, and a clamp whose min is above its max alternates instead of settling:
            // the place would then be "moved" and written to the .cfg on every pass (CHECK-ON-THIS.md 3, 2026-08-14).
            if (Screen.width < 1 || Screen.height < 1) return;
            Vector2 size = Size();
            _rect.width = size.x;
            _rect.height = size.y;
            _rect.x = Mathf.Clamp(_rect.x, 0f, Mathf.Max(0f, Screen.width - _rect.width));
            _rect.y = Mathf.Clamp(_rect.y, 0f, Mathf.Max(0f, Screen.height - _rect.height));
        }

        private void SavePositionIfMoved()
        {
            if (!_positionDirty) return;
            _positionDirty = false;

            ConfigEntry<float> x = _x(), y = _y();
            if (x == null || y == null) return;

            // Pixels, rounded. Where an entry used to hold a fraction, a pixel value of 0 or 1 would be read back as one: 2 is
            // the least a legacy entry is given.
            float nx = Mathf.Round(_rect.x), ny = Mathf.Round(_rect.y);
            if (_legacyFractions) { nx = Mathf.Max(2f, nx); ny = Mathf.Max(2f, ny); }
            if (x.Value != nx) x.Value = nx;
            if (y.Value != ny) y.Value = ny;
        }

        private static GUIStyle StatusStyle
        {
            get
            {
                if (_statusStyle == null || _statusStyle.font != GiltFrameTheme.Key.font || _statusStyle.fontSize != GiltFrameTheme.Key.fontSize)
                    _statusStyle = new GUIStyle(GiltFrameTheme.Key) { wordWrap = true };
                return _statusStyle;
            }
        }

        // GUI.tooltip is only filled in the repaint pass AFTER the hovered control drew, so this runs last in the window.
        // Window-local coordinates, clamped inside the window, flipped above the cursor when there is no room below.
        // For the test driver: the last tip a window really drew, and the frame it drew it in.
        internal static string LastTipDrawn;
        internal static int LastTipFrame = -1;

        private static void DrawFloatingTooltip(Rect win)
        {
            if (string.IsNullOrEmpty(GUI.tooltip)) return;
            if (Event.current.type == EventType.Repaint) { LastTipDrawn = GUI.tooltip; LastTipFrame = Time.frameCount; }

            if (_tooltipStyle == null || _tooltipStyle.normal.background == null)
            {
                var bg = new Texture2D(1, 1);
                bg.SetPixel(0, 0, new Color(0.10f, 0.08f, 0.05f, 0.97f));
                bg.Apply();
                _tooltipStyle = new GUIStyle(GiltFrameTheme.Note)
                {
                    wordWrap = true,
                    padding = new RectOffset(9, 9, 7, 7),
                    normal = { background = bg, textColor = new Color(0.92f, 0.87f, 0.74f, 1f) },
                };
            }

            var content = new GUIContent(GUI.tooltip);
            float width = Mathf.Min(GiltFrameTheme.S(300f), win.width - 24f);
            float height = _tooltipStyle.CalcHeight(content, width);
            Vector2 mouse = Event.current.mousePosition;

            var box = new Rect(mouse.x + 16f, mouse.y + 24f, width, height);
            if (box.xMax > win.width - 8f) box.x = Mathf.Max(8f, win.width - 8f - width);
            if (box.yMax > win.height - 8f) box.y = mouse.y - height - 10f;

            GUI.Label(box, content, _tooltipStyle);
        }
    }
}
