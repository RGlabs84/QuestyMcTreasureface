# Where the quest system was wired into VikingOS (commit 27dc978)

These are the places outside `Quests/` that called into it. They stay in VikingOS's history; they were removed from VikingOS in 0.13.0.
A standalone mod will need its own version of each.

| VikingOS file (at 27dc978) | What it did for the quests |
|:--|:--|
| `Plugin.cs:89` | patch type `Quests.QuestWindows.MenuShowPatch`: holds the pause menu off for the frame a quest window closes on Esc |
| `Plugin.cs:227` | `Quests.QuestWindows.Tick()` each frame from `Update`: settles the claim on the quest UI and handles the journal key |
| `Plugin.cs:319` | `Quests.QuestWindows.Draw()` from `OnGUI`: draws the dialog and the journal (modal, after the other windows) |
| `SessionState.cs:172` | `Quests.QuestWindows.ResetSession()` when a world is left |
| `Diagnostics.cs:166, 312` | the `quests` line of the status command, and the `vikingos_questcheck` console command (`Quests.QuestCheck.Run`) |
| `HallOfArms/UI/RuneActions.cs:68` | the Hall of Arms' journal rune: `Quests.QuestWindows.ToggleJournalFromHall()` |
| `Chat/ChatOverhaulWindow.cs:610` | keeps the chat window clear of `Quests.QuestWindows.PanelRect` |
| `UI/HudWidgets.cs` | widget id 4 (`QuestTrackerId`), drawn when `hudQuestTracker` is on: see `UI/QuestTrackerWidget.extract.cs` |
| `Localization/English/English.cs:19` | adds `VosEnglish.Quests` to the compiled English |
| `tools/vos-autotest/src/PhasesUL.cs:107` | the client rig expected the window ids `VikingOS.QuestDialog` and `VikingOS.QuestJournal` in the window registry |

## What the code leans on in VikingOS

- `UI.VosWindow` / `UI.VosWindows` (VikingOS's window class and its registry: menus schema v2.1), `SharedUI.GiltFrameTheme` (libs-Tools),
  `Skin.ValtimaTrim` / `ValtimaMode` (the VALtima look, NOT exported: removed on the owner's verdict q02), `VosText` (9L lookups).
- `Quests/ValtimaQuestBridge.cs` reads VALtimaOnline's quest state by reflection. VALtimaOnline is dead: a quest mod needs its own
  quest source in its place. **Removed 2026-12-13 (owner's answer q11): the bridge files are deleted; the mod's own channel is the only source.**
