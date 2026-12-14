using System.Collections.Generic;
using QuestMod.Configuration;
using QuestMod.Quests;
using SharedUI;
using UnityEngine;

namespace QuestMod.UI
{
    // THE PINNED QUESTS ON THE SCREEN: the quests the player ticked in the journal, on a see-through panel.
    //
    // The painting is VikingOS's (UI/HudWidgets.cs lines 679-881 at commit 27dc978, exported as an extract and ported here):
    // what is shown is Quests/QuestTracker's to decide, this only measures and paints it. It measures itself from the text it
    // holds, so no text scale can clip a line, and a long label is cut with dots rather than allowed to widen the box.
    //
    // What did NOT come along is VikingOS's widget machinery (anchors, snapping, the resize grip, the layout editor): that is
    // VikingOS's. This is a plain readout under the Menus schema's two rules for readouts:
    //   rule 3  it remembers where it was put: dragged while the cursor is free, written ONCE when the button is let go,
    //           and only when the value changed (a ConfigEntry setter rewrites the whole .cfg);
    //   rule 4  it is kept on the screen, every draw.
    // Its size is the setting "Pinned Quests Size"; there is no grip.
    //
    // Another mod may host the pinned quests in a widget of its own through QuestingQuestAPI (ClaimPinned, MeasurePinned,
    // DrawPinned): then this mod's own readout stands down and only Measure and Paint below are used.
    //
    // It is drawn only while the quest windows hold the quest UI (QuestWindows.PinnedBlocks is empty otherwise), and never over
    // a quest window, the pause menu or the map.
    internal static class QuestTrackerReadout
    {
        private static GUIStyle _head, _line, _done, _count, _status, _ready, _source;
        private static float _scale = float.NaN;
        private static readonly Color DoneGreen = new Color(0.53f, 0.82f, 0.47f, 1f);
        private static readonly Color PanelColour = new Color(0.075f, 0.065f, 0.051f, 1f);

        private static bool _dragging;
        private static Vector2 _grab;
        private static Rect _dragRect;

        // For the test driver: where it was last drawn (zero when it was not).
        internal static Rect LastRect { get; private set; }

        // ---- the layout: worked out once a frame and kept ------------------------------------------------------------------------
        //
        // A host of the pinned quests (QuestingQuestAPI.MeasurePinned / DrawPinned) asks in EVERY event pass of a frame, and so does
        // this mod's own OnGUI. Measuring text is the cost, so the lines, their fitted words and their places are worked out once
        // per Time.frameCount and scale, and every later pass of that frame only paints what was kept.
        private struct Item
        {
            public Rect At;              // relative to the panel's top-left
            public string Text;
            public GUIStyle Style;
            public bool Dot;
            public Color DotColour;
        }

        private static readonly List<Item> Items = new List<Item>();
        private static Vector2 _size;
        private static int _layoutFrame = -1;
        private static float _layoutScale = float.NaN;
        private static bool _layoutPreview;

        private static List<TrackerBlock> _previewBlocks;
        private static string _previewLanguage;

        // The stand-in a layout editor shows when nothing is pinned: a widget with nothing in it cannot be grabbed.
        private static List<TrackerBlock> PreviewBlocks
        {
            get
            {
                if (_previewBlocks == null || _previewLanguage != QText.Language)
                {
                    var block = new TrackerBlock { Title = QText.L("qst_hud_preview_title") };
                    block.Objectives.Add(new QuestObjective { Id = "tick", Kind = "talk", Label = QText.L("qst_hud_preview_objective"), Have = 0, Need = 1 });
                    _previewBlocks = new List<TrackerBlock> { block };
                    _previewLanguage = QText.Language;
                }
                return _previewBlocks;
            }
        }

        /// <summary>The panel's size at this scale, zero when there is nothing to draw. Cheap after the first call of a frame.</summary>
        internal static Vector2 Measure(float scale, bool preview)
        {
            scale = Mathf.Clamp(scale, 0.5f, 3f);
            if (_layoutFrame == Time.frameCount && Mathf.Approximately(_layoutScale, scale) && _layoutPreview == preview) return _size;
            _layoutFrame = Time.frameCount;
            _layoutScale = scale;
            _layoutPreview = preview;
            Items.Clear();
            _size = Vector2.zero;

            List<TrackerBlock> blocks = QuestWindows.PinnedBlocks;
            int overflow = QuestWindows.PinnedOverflow;
            if (blocks.Count == 0)
            {
                if (!preview) return _size;
                blocks = PreviewBlocks;
                overflow = 0;
            }

            QuestConfig.ApplyTheme();
            EnsureStyles(scale);
            string overflowText = overflow > 0 ? QText.L("qst_hud_more_pinned", overflow) : "";

            float pad = Px(7f, scale);
            float gutter = Px(10f, scale);
            float dot = Px(8f, scale);
            float dotGap = Px(6f, scale);
            float minContent = Px(150f, scale);
            float maxContent = Px(320f, scale);
            float blockGap = Px(8f, scale);
            float rowH = TextHeight(_line) + Px(2f, scale);
            float headH = TextHeight(_head) + Px(3f, scale);

            // Pass one: how wide is the widest line.
            float natural = minContent;
            foreach (TrackerBlock block in blocks)
            {
                natural = Mathf.Max(natural, TextWidth(_head, block.Title));
                foreach (QuestObjective o in block.Objectives)
                    natural = Mathf.Max(natural, dot + dotGap + TextWidth(_line, Label(o)) + gutter + TextWidth(_count, QuestText.Count(o)));
                if (block.Status.Length > 0) natural = Mathf.Max(natural, TextWidth(_status, block.Status));
            }
            if (overflowText.Length > 0) natural = Mathf.Max(natural, TextWidth(_status, overflowText));
            float contentW = Mathf.Min(natural, maxContent);

            // Pass two: every line's place and its words, kept.
            float x = pad, y = pad;
            for (int b = 0; b < blocks.Count; b++)
            {
                TrackerBlock block = blocks[b];
                Items.Add(new Item { At = new Rect(x, y, contentW, headH), Text = Fit(block.Title, _head, contentW), Style = _head });
                y += headH;

                foreach (QuestObjective o in block.Objectives)
                {
                    string count = QuestText.Count(o);
                    float countW = TextWidth(_count, count);
                    float labelW = Mathf.Max(Px(20f, scale), contentW - (dot + dotGap) - gutter - countW);
                    Items.Add(new Item { At = new Rect(x + 1f, y + (rowH - dot) * 0.5f, dot, dot), Dot = true, DotColour = o.Done ? DoneGreen : GiltFrameTheme.Metal(0.55f) });
                    Items.Add(new Item { At = new Rect(x + dot + dotGap, y, labelW, rowH), Text = Fit(Label(o), _line, labelW), Style = o.Done ? _done : _line });
                    Items.Add(new Item { At = new Rect(x + contentW - countW, y, countW, rowH), Text = count, Style = _count });
                    y += rowH;
                }

                if (block.More > 0)
                {
                    Items.Add(new Item { At = new Rect(x + dot + dotGap, y, contentW, rowH), Text = QText.L("qst_hud_more", block.More), Style = _status });
                    y += rowH;
                }

                if (block.Status.Length > 0)
                {
                    GUIStyle style = block.Ready ? _ready : _status;
                    Items.Add(new Item { At = new Rect(x, y, contentW, rowH), Text = Fit(block.Status, style, contentW), Style = style });
                    y += rowH;
                }

                if (b < blocks.Count - 1) y += blockGap;
            }

            if (overflowText.Length > 0)
            {
                y += blockGap;
                Items.Add(new Item { At = new Rect(x, y, contentW, rowH), Text = overflowText, Style = _status });
                y += rowH;
            }

            _size = new Vector2(pad * 2f + contentW, y + pad);
            return _size;
        }

        /// <summary>Paints what Measure kept, with its top-left at (x, y). Only draws: no control, no event is used, and
        /// GUI.color is left as it was found.</summary>
        internal static void Paint(float x, float y, float width, float height, float scale, bool preview, bool outline)
        {
            Vector2 size = Measure(scale, preview);
            if (size.x <= 0f || size.y <= 0f) return;

            Color was = GUI.color;
            var r = new Rect(x, y, size.x, size.y);
            float opacity = QuestConfig.TrackerOpacity != null ? Mathf.Clamp01(QuestConfig.TrackerOpacity.Value) : 0.45f;
            if (opacity > 0.01f)
            {
                GiltFrameTheme.DrawFill(r, new Color(PanelColour.r, PanelColour.g, PanelColour.b, opacity));
                GiltFrameTheme.DrawOutline(r, GiltFrameTheme.Metal(0.20f * opacity + 0.05f), 1f);
            }
            if (outline) GiltFrameTheme.DrawOutline(r, GiltFrameTheme.Metal(_dragging ? 0.8f : 0.35f), 1f);

            for (int i = 0; i < Items.Count; i++)
            {
                Item it = Items[i];
                var at = new Rect(x + it.At.x, y + it.At.y, it.At.width, it.At.height);
                if (it.Dot) GiltFrameTheme.DrawDot(at, it.DotColour);
                else GiltFrameTheme.DrawShadowed(at, it.Text, it.Style);
            }
            GUI.color = was;
        }

        // ---- this mod's own readout ------------------------------------------------------------------------------------------

        public static void Draw()
        {
            LastRect = default;
            if (QuestingQuestAPI.PinnedHeldByAHost) { _dragging = false; return; }     // a host draws them in its own widget
            if (QuestConfig.Tracker == null || !QuestConfig.Tracker.Value) return;
            if (Hud.IsUserHidden() || Menu.IsVisible() || Minimap.IsOpen()) { _dragging = false; return; }

            float scale = Mathf.Clamp(QuestConfig.TrackerScale.Value, 0.5f, 3f);
            Vector2 size = Measure(scale, false);
            if (size.x <= 0f) { _dragging = false; return; }

            Rect r = Place(size.x, size.y);
            HandleDrag(ref r);
            LastRect = r;
            Paint(r.x, r.y, r.width, r.height, scale, false, Cursor.visible);
        }

        // ---- place (rules 3 and 4) -------------------------------------------------------------------------------------------

        // The saved spot is the RIGHT edge and the top, as fractions of the screen: the readout hangs from a fixed right edge, so
        // it grows leftwards as its text does instead of walking off the screen. Clamped onto the screen every draw.
        private static Rect Place(float w, float h)
        {
            if (_dragging) return Clamp(new Rect(_dragRect.x, _dragRect.y, w, h));

            float x = Mathf.Clamp01(QuestConfig.TrackerX.Value) * Screen.width - w;
            float y = Mathf.Clamp01(QuestConfig.TrackerY.Value) * Screen.height;
            return Clamp(new Rect(x, y, w, h));
        }

        private static Rect Clamp(Rect r)
        {
            r.x = Mathf.Clamp(r.x, 0f, Mathf.Max(0f, Screen.width - r.width));
            r.y = Mathf.Clamp(r.y, 0f, Mathf.Max(0f, Screen.height - r.height));
            return r;
        }

        // Dragged only while the cursor is free (a quest window, the inventory). The spot is written once, on release.
        private static void HandleDrag(ref Rect r)
        {
            Event e = Event.current;
            if (e == null) return;

            if (!Cursor.visible || QuestWindows.WindowOpen && QuestWindows.PanelRect.Contains(e.mousePosition) && !_dragging)
            {
                if (_dragging && !Cursor.visible) EndDrag(r);
                return;
            }

            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                _dragging = true;
                _grab = e.mousePosition - new Vector2(r.x, r.y);
                _dragRect = r;
                e.Use();
            }
            else if (_dragging && e.type == EventType.MouseDrag)
            {
                r.x = e.mousePosition.x - _grab.x;
                r.y = e.mousePosition.y - _grab.y;
                r = Clamp(r);
                _dragRect = r;
                e.Use();
            }
            else if (_dragging && (e.rawType == EventType.MouseUp || !Input.GetMouseButton(0)))
            {
                EndDrag(r);
            }
        }

        private static void EndDrag(Rect r)
        {
            _dragging = false;
            if (Screen.width < 1 || Screen.height < 1) return;

            float fx = Mathf.Round(Mathf.Clamp01(r.xMax / Screen.width) * 1000f) / 1000f;
            float fy = Mathf.Round(Mathf.Clamp01(r.y / Screen.height) * 1000f) / 1000f;
            if (!Mathf.Approximately(QuestConfig.TrackerX.Value, fx)) QuestConfig.TrackerX.Value = fx;
            if (!Mathf.Approximately(QuestConfig.TrackerY.Value, fy)) QuestConfig.TrackerY.Value = fy;
        }

        // ---- styles and measuring ----------------------------------------------------------------------------------------------

        private static void EnsureStyles(float scale)
        {
            if (_head != null && ReferenceEquals(_source, GiltFrameTheme.Header) && Mathf.Approximately(_scale, scale)) return;

            _source = GiltFrameTheme.Header;
            _scale = scale;

            // A quest's words are somebody else's text, and the theme's styles obey rich-text markup: every one of these turns it off.
            _head = Scaled(GiltFrameTheme.Header, scale);
            _line = Scaled(GiltFrameTheme.Key, scale);
            _done = Scaled(GiltFrameTheme.Key, scale);
            _count = Scaled(GiltFrameTheme.Key, scale);
            _status = Scaled(GiltFrameTheme.Key, scale);
            _ready = Scaled(GiltFrameTheme.Key, scale);

            foreach (GUIStyle s in new[] { _head, _line, _done, _count, _status, _ready }) s.richText = false;

            _line.normal.textColor = GiltFrameTheme.Parchment;
            _done.normal.textColor = DoneGreen;
            _count.alignment = TextAnchor.MiddleRight;
            _status.fontStyle = FontStyle.Italic;
            _ready.normal.textColor = GiltFrameTheme.GoldBright;
            _ready.fontStyle = FontStyle.Bold;
        }

        private static GUIStyle Scaled(GUIStyle source, float scale)
        {
            return new GUIStyle(source)
            {
                fontSize = Mathf.Max(8, Mathf.RoundToInt(source.fontSize * scale)),
                wordWrap = false,
                clipping = TextClipping.Overflow
            };
        }

        private static float Px(float v, float scale) => Mathf.Round(GiltFrameTheme.S(v) * scale);
        private static float TextHeight(GUIStyle style) => Mathf.Ceil(style.CalcSize(new GUIContent("Ag")).y);
        private static float TextWidth(GUIStyle style, string text) => Mathf.Ceil(style.CalcSize(new GUIContent(text)).x);
        private static string Label(QuestObjective o) => o.Label.Length > 0 ? o.Label : o.Id;

        // The longest start of `text` that, with dots after it, fits `maxWidth`.
        private static string Fit(string text, GUIStyle style, float maxWidth)
        {
            if (string.IsNullOrEmpty(text) || TextWidth(style, text) <= maxWidth) return text ?? "";

            int lo = 0, hi = text.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (TextWidth(style, text.Substring(0, mid) + "...") <= maxWidth) lo = mid;
                else hi = mid - 1;
            }
            return lo <= 0 ? "..." : text.Substring(0, lo).TrimEnd() + "...";
        }
    }
}
