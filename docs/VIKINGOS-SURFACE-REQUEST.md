# What QuestyMcTreasureface asks of VikingOS 0.13 (a request to the VikingOS worker, through the lead)

> **SUPERSEDED 2026-12-13 by the owner's choice "API replaces the hooks":** this mod no longer calls VikingOS. VikingOS reads
> `QuestMod.QuestingQuestAPI` instead (`docs\QUESTINGQUEST-API.md`). Kept as the record of what was asked and answered that day.

2026-12-13. The owner's answer to q10: "Stand alone, and join VikingOS when it is there", note "target 0.13 confer". This mod
never edits VikingOS. It asks for two small public classes in the style of `BarrkUI.VikingSlots`
(`BarrkUI\HallOfArms\VikingSlots.cs`): found by reflection through the plugin id `wubarrk.VikingOS`, primitive types and
`System` delegates only, an `ApiVersion` constant, every call guarded, additive changes keep the version.

## 1. A rune in the Hall of Arms

```csharp
namespace BarrkUI
{
    public static class VikingRunes
    {
        public const int ApiVersion = 1;

        // Adds a rune that calls back when the player clicks it. key: the caller's own, kept for ever ("questmod.journal").
        // label and tip are shown as given: the caller passes them already in the player's language and registers again when
        // the language changes (registering the same key again replaces the rune). rune: one glyph, as RegisterSlot takes.
        // onClick runs on the main thread, outside any GUI layout pass, in its own try/catch.
        // False (with a log line) when the arguments are not usable.
        public static bool RegisterRune(string owner, string key, string label, string tip, string rune, System.Action onClick);

        // Shown or hidden (a world with no quests hides it). False when the key is not registered.
        public static bool SetRuneVisible(string key, bool visible);

        public static bool UnregisterRune(string key);
    }
}
```

What this mod does with it: registers `questmod.journal` once VikingOS is found, with the journal's name and "open the
journal" as the tip; the callback is the journal key's own toggle. In VikingOS 0.12 this was `RuneActions.cs:68` calling
`Quests.QuestWindows.ToggleJournalFromHall()`.

## 2. A HUD widget that VikingOS places and the player can move

```csharp
namespace BarrkUI
{
    public static class VikingWidgets
    {
        public const int ApiVersion = 1;

        // Adds a widget to VikingOS's own HUD widgets: VikingOS gives it a place, lets the player move and size it in the
        // layout editor, remembers that per key, and hides it with the HUD.
        //   key      the caller's own, kept for ever ("questmod.pinned"): VikingOS saves the place under it
        //   label    the name the layout editor shows, already in the player's language
        //   anchor   "left", "right" or "center": which edge the saved x is (a right-anchored widget grows leftwards)
        //   defaultX, defaultY   fractions of the screen, used until the player moves it
        //   measure  (scale, preview) -> { width, height } in pixels, or null when there is nothing to draw this frame.
        //            preview is true while the layout editor is open: the caller then returns a stand-in size so an empty
        //            widget can still be grabbed.
        //   draw     (x, y, width, height, scale, preview): called inside OnGUI, after measure, same frame
        // VikingOS calls both in its own try/catch. False (with a log line) when the arguments are not usable.
        public static bool RegisterWidget(string owner, string key, string label, string anchor, float defaultX, float defaultY,
            System.Func<float, bool, float[]> measure, System.Action<float, float, float, float, float, bool> draw);

        public static bool UnregisterWidget(string key);
    }
}
```

What this mod does with it: registers `questmod.pinned`, right-anchored at 0.985 / 0.30 (where VikingOS 0.12's quest
tracker sat, widget id 4), and stops drawing its own pinned-quests readout while the registration stands. In VikingOS 0.12
this was `HudWidgets.DrawQuestTracker` (lines 679 to 881).

## 3. What this mod promises in return

- It works exactly the same with VikingOS absent, older than 0.13, or with either class missing or at another `ApiVersion`:
  it then keeps its own journal key and its own readout. It never requires VikingOS.
- It calls only these members, by reflection, and logs once when it joins and once when it cannot.
- Its callbacks never throw into VikingOS: each is wrapped on this side as well.

## 4. Open points for the VikingOS worker to answer

1. Are these two shapes buildable on 0.13's rune row and widget host as they are, or is another shape cheaper?
2. Does the layout editor need more than a label and a stand-in size to show a foreign widget?
3. The plugin id to look for: `wubarrk.VikingOS` (as `VikingSlots.cs` says), any casing.

---

# Answered 2026-12-13: the design the VikingOS worker fixed for 0.13.0

Relayed by the lead. **This is a design, not yet code:** the hooks exist only when VikingOS's commit lands. Milestone 7 is
written against these exact signatures and tested against a stub until the real DLL is available; the joint check with the
real VikingOS is NOT ASSESSED until then. Where this section and the request above differ, this section wins.

```csharp
namespace BarrkUI   // public static classes in VikingOS.dll; additive changes keep ApiVersion at 1
{
    public static class VikingRunes
    {
        public const int ApiVersion = 1;
        public static int Capacity { get; }
        public static bool RegisterRune(string owner, string key, string label, string tip, string rune, System.Action onClick);
        public static bool SetRuneVisible(string key, bool visible);
        public static bool UnregisterRune(string key);
    }

    public static class VikingWidgets
    {
        public const int ApiVersion = 1;
        public static int Capacity { get; }
        public static bool RegisterWidget(string owner, string key, string label, string anchor, float defaultX, float defaultY,
            System.Func<float, bool, UnityEngine.Vector2> measure, System.Action<float, float, float, float, float, bool> draw);
        public static bool UnregisterWidget(string key);
    }
}
```

**The one change from the request:** `measure` returns a `Vector2`, not a `float[]` (it is called every frame for every
widget, and an array would be garbage each time). `Vector2.zero` means nothing to draw this frame.

## The rules this mod writes to

1. **Finding it:** the plugin id is exactly `wubarrk.VikingOS`, case-sensitive. Then the two types by name in that
   plugin's assembly, then `ApiVersion == 1` before any call.
2. **Keys:** 1 to 48 characters, no `;` or `=`, kept for ever: `questmod.journal`, `questmod.pinned`. The same key and
   owner registered again replaces the entry, which is how a language change is handled; the same key under another owner
   is refused.
3. **Capacity:** the Hall's rune row has ONE free place in 0.13.0, and a second rune from any mod is refused; widgets, up
   to 8. This mod reads `Capacity` and handles a false return: **the journal still opens by its key when the rune is
   refused, and the mod's own readout draws when the widget is refused.**
4. **The rune's glyph** must start with an Elder Futhark rune (U+16A0 to U+16F8).
5. **Faults:** callbacks run inside VikingOS's try/catch and an entry is switched off after 3 throws in a session. This
   mod's callbacks are wrapped on its own side as well and must not throw.
6. **When things run:** `onClick` on the main thread outside any GUI pass. `measure` and `draw` in VikingOS's OnGUI, in
   every event pass, so `measure` must be cheap: the readout's size is worked out once a frame and kept.
7. **`draw` only draws.** VikingOS owns the mouse on a widget (drag, resize, snapping) and buttons inside a widget are not
   supported in ApiVersion 1. The pinned quests are display only, so nothing is lost. The mod's own drag code stands down
   while the registration holds.
8. **Preview:** `measure` returns a non-zero size when `preview` is true, so an empty widget can be grabbed in the layout
   editor; and `draw` draws at the scale passed in, because the player's resize changes it.
9. **Places and presets:** VikingOS binds its own local settings for the widget (`<key> X`, `<key> Y`, `<key> Size`,
   `<key> Shown`) and saves them in layout presets; it hides the widget with the HUD. While joined, VikingOS's "Shown" is
   the switch and this mod's own "Pinned Quests On Screen" and its place and size settings are not read.
10. **9L:** `label` and `tip` are passed already in the player's language, and registered again when the language changes.

## How milestone 7 is built and tested

- Behind this mod's own small interface, with a no-VikingOS path that is exactly today's behaviour.
- Offline, against a stub assembly with these exact signatures: found and joined; `ApiVersion` 2 is left alone; a refused
  rune leaves the journal key working; a refused widget leaves the mod's own readout drawing; a language change registers
  again; a callback that throws does not reach the stub.
- **NOT ASSESSED until the real VikingOS 0.13 DLL exists:** the rune in the Hall of Arms, the widget in the layout editor,
  a preset carrying the widget's place.

No signature here is one this mod cannot live with.
