# QuestingQuestAPI: the one door between the quest mod and every other mod

> **MEMBER LIST FINAL, 2026-12-13** (section 12): the lines of `docs\QUESTINGQUEST-API.contract.txt`, written from the built DLL. **46 lines since 2026-12-14**: the 45 of
> 2026-12-13 are unchanged, and the 46th is `RegisterAreas` (section 14), added for TerritorySmellatory; additions keep `ApiVersion` at 1.
> Both partner workers reviewed it through the lead (sections 11 and 12). The rig checks every build against that file.
> Sections 10 to 12 hold the rules a caller may rely on. Ask `Has`. Milestone 4 (2026-12-13) made the giver, mark, outside-quest and outside-task
> members real: section 13 says, for each, where it runs and who decides, and which open points were closed on the narrowest safe reading.

2026-12-13. The owner, typed in this session: "make to keep vikingos and PP in the loop, maybe it should all be a
QuestingQuestAPI". Asked in the pop-up what that API should be, he chose **"API replaces the hooks"**: everything goes
through QuestingQuestAPI; VikingOS and Peons & Peasants read quests from it and draw the rune, the widget and the marks
themselves; the quest mod calls nobody. He was told the cost: the hook designs made earlier the same day in both mods are
redone, and each of those mods then knows about quests.

**This is a design. Nothing of it is built.** It replaces two designs of the same day, which stay in the repository as
records and are no longer what this mod builds to: `docs\VIKINGOS-SURFACE-REQUEST.md` (this mod calling
`VikingRunes` / `VikingWidgets`) and the "Answered" part of `docs\PEONS-MARKER-NOTE.md` (this mod calling `AddMarkSource`).
What those two mods do with their own hooks is theirs to decide; this mod no longer calls them.

## 1. The shape, in the studio's house style

One public static class in this mod's DLL, in the style of VikingOS's `BarrkUI.VikingSlots`:

- found by reflection through the plugin id **`wubarrk.questymctreasureface`**, then the type **`QuestMod.QuestingQuestAPI`**;
  never compiled against, so each mod installs alone and none can break another's load;
- primitive types, strings, `UnityEngine.Vector2` and `System` delegates only;
- `ApiVersion` is checked before any call; additions keep it at 1, a breaking change bumps it;
- every listener and every delegate another mod hands over runs in its own try/catch on this side; a call into this API
  never throws into the caller;
- **the plugin id and the type name are permanent from the first release.**

The direction is one way: **other mods call this class. This mod looks for no other mod and calls none.** It therefore
works the same with VikingOS and Peons & Peasants absent.

## 2. The members

```csharp
namespace QuestMod
{
    public static class QuestingQuestAPI
    {
        public const int ApiVersion = 1;

        // ---- reading, on a client -------------------------------------------------------------------------------------------
        public static bool Ready { get; }                        // this character's journal has arrived from the server
        public static string GetJournalJson();                   // the journal document (version 1), or null
        public static string GetDialogJson();                    // the open giver's dialog document, or null
        public static event System.Action Changed;               // the journal, the pins or the marks changed
        public static event System.Action<string> DialogChanged; // a giver's id when a dialog opens or updates, null when it closes

        // ---- the journal window, on a client (what a rune's click calls) -----------------------------------------------------------
        public static bool JournalAvailable { get; }             // there are quests in this world and the window can open
        public static bool JournalOpen { get; }
        public static bool ToggleJournal();                      // the journal key's own toggle; false when it cannot open
        public static string JournalLabel { get; }               // "Journal", in the player's language
        public static string JournalTip { get; }

        // ---- the pinned quests, drawn inside another mod's HUD widget -------------------------------------------------------------
        public static bool ClaimPinned(string owner);            // the caller hosts the pinned quests: this mod's own readout stands down
        public static void ReleasePinned(string owner);
        public static string PinnedOwner { get; }                // who holds the claim, or null
        public static string PinnedLabel { get; }                // the widget's name for a layout editor, in the player's language
        public static UnityEngine.Vector2 MeasurePinned(float scale, bool preview);   // zero: nothing to draw; non-zero when preview is true
        public static void DrawPinned(float x, float y, float width, float height, float scale, bool preview);

        // ---- quest givers that another mod owns ---------------------------------------------------------------------------------------
        // On the SERVER: who can give quests, and where each stands. peopleJson answers a JSON array of
        //   { "id": "...", "role": "...", "town": "...", "name": "...", "x": 0, "y": 0, "z": 0 }
        // and positionOf answers a live position for an id, or null. Asked when quests load and when the server measures a reach.
        public static bool RegisterGivers(string owner, System.Func<string> peopleJson, System.Func<string, float[]> positionOf);
        public static bool UnregisterGivers(string owner);
        public static void GiversChanged(string owner);          // "my people changed": the server asks again

        // On a CLIENT: the player used a giver. Sends a request; the server decides. True when this giver has anything for
        // this player and the request was sent (the caller then skips its own stock line or shop).
        public static bool Talk(string giverId);
        public static bool HasWork(string giverId);              // cheap: a table lookup, for a hover text
        public static string HoverLine(string giverId);          // the line under the name, in the player's language, or null
        public static string UseVerb(string giverId);            // the word after the use key, or null

        // ---- marks above givers, for whoever draws them ------------------------------------------------------------------------------------
        public const int MarkNone = 0, MarkOffer = 1, MarkReady = 2, MarkInProgress = 3;
        public static int MarkFor(string giverId);               // for the local player; never throws; anything else is MarkNone
        public static event System.Action MarksChanged;
    }
}
```

## 3. What each side does with it

### VikingOS (its worker owns that repository)

- **The journal rune:** VikingOS looks for the API; when `JournalAvailable`, it shows its own rune in the Hall of Arms with
  `JournalLabel` and `JournalTip`, and the click calls `ToggleJournal()`. It hears `Changed` to show or hide it.
- **The pinned quests as a VikingOS widget:** VikingOS calls `ClaimPinned("VikingOS")`, hosts one widget in its own widget
  machinery (place, drag, resize, presets, hiding with the HUD) and calls `MeasurePinned` and `DrawPinned` inside it. It
  never needs to know what a quest looks like. `ReleasePinned` gives the readout back to this mod.
- This mod's rules there: `MeasurePinned` is cheap (worked out once a frame and kept) and returns a non-zero size when
  `preview` is true; `DrawPinned` only draws, at the scale passed in, and never handles the mouse.

### Peons & Peasants (its worker owns that repository)

- **On the server:** `RegisterGivers("Peons & Peasants", ...)` with its own table of people (what `PeonsNpcs.All()` and
  `TryGetPosition` already hold), and `GiversChanged` when a person is placed, changed or removed.
- **On a client:** in its own interaction, `if (Talk(id)) return;` before its stock line (its shop stays on the alternate
  use key, as it arranges today); `HoverLine` and `UseVerb` in its hover text; `MarkFor` and `MarksChanged` for the marks
  it draws in 0.1.2.
- The three mark states and who may see them are as `docs\PEONS-MARKER-NOTE.md` describes; only the direction of the call
  is reversed.

### Any other mod

The same members: a bank's clerk, a guild's quartermaster or a skin can give quests, read the journal or draw the pins
without this mod knowing they exist.

## 4. What stays true (the hard rules)

- **The server decides.** `Talk` only sends a request, and the server measures the reach from the position the giver's
  own mod reported ON THE SERVER. A client's word about where anyone stands is never used. `RegisterGivers` on a client
  does nothing.
- **A giver source is server code another mod runs in the same process:** it is trusted as far as that mod is. A source
  that throws or returns something unreadable is logged once and left out; the admin-marked object still serves.
- **Words** the API hands out (`JournalLabel`, `HoverLine`, `UseVerb`, `PinnedLabel`) are already in the player's
  language (9L); a caller shows them as given.
- **Nothing here changes who a player is:** the channel stays per connection, keyed to the connection.

## 5. What this changes in the plan

- **Milestone 7** is no longer "this mod joins VikingOS". It is "the API's client half": reading, the journal toggle and
  the pinned quests for a host. It needs only what exists today (the windows and the readout), so it can be built first
  and gives the VikingOS worker a real DLL to test against.
- **Milestone 4** no longer reaches into Peons & Peasants by reflection. It builds the giver half of the API (givers, talk,
  hover, marks); Peons & Peasants plugs itself in. The marked object and the quest-set mapping are unchanged.
- **Tests:** offline, against stand-in callers written in the rig (a stand-in "VikingOS" that claims and draws the pins, a
  stand-in "Peons & Peasants" that registers two people): the claim stands the readout down and gives it back; a source
  that throws is left out; `Talk` for an unknown giver is false; marks follow the server's answer. The joint checks with
  the real VikingOS 0.13 and the real Peons & Peasants 0.1.2 are NOT ASSESSED until those builds exist.

## 6. Open points for the two workers

1. VikingOS: is hosting a widget whose size and drawing come from two calls into another mod buildable on 0.13's widget
   host? (It is the same two delegates as the hook designed today, called the other way round.)
2. Peons & Peasants: is its people table ready on the server before quests load, or must this mod ask again when
   `GiversChanged` first fires?
3. Both: the generic hooks designed earlier today (`VikingRunes`, `VikingWidgets`, `AddMarkSource`) are theirs to keep or
   drop; this mod will not call them.

---

# Added 2026-12-13, on the owner's next words

"make sure th api works we public mods or outside quests etc etc, thats the whole point, but we need to also make sure our
depndants and vice versa are proper". So the API is for ANY mod, the studio's or a stranger's, it lets a mod bring its own
quests, and what depends on what is written down and checked. Three sections follow. Still a design; nothing is built.

## 7. Quests from outside: another mod brings its own

All on the SERVER, where quests are decided.

```csharp
        // ---- quests another mod supplies (server) ---------------------------------------------------------------------------
        // questsJson answers one quest document in this mod's own quest-file format (the same JSON an admin writes). It is read
        // when quests load and after QuestsChanged. It goes through the SAME validator as a file: a quest with a mistake is
        // switched off and the reason is logged with the owner's name. Its quest ids must start with the owner's own prefix.
        public static bool RegisterQuests(string owner, string idPrefix, System.Func<string> questsJson);
        public static bool UnregisterQuests(string owner);
        public static void QuestsChanged(string owner);

        // ---- a task only the other mod can count (server) -----------------------------------------------------------------------
        // A quest from RegisterQuests may hold a task of kind "outside": this mod cannot see it happen, the owner reports it.
        // peerUid is the server's own id for a connected player (ZNetPeer.m_uid): a session key, used only inside the server's
        // process and never taken from a packet. False when that player has no such quest and task, or it is not the owner's.
        public static bool ReportProgress(string owner, long peerUid, string questId, string taskId, int amount);

        // ---- what happened, for a mod that wants to react (server) -------------------------------------------------------------------
        public static event System.Action<long, string> QuestAccepted;    // peerUid, questId
        public static event System.Action<long, string> QuestCompleted;   // after the server accepted the hand-in
        public static event System.Action<long, string> QuestAbandoned;

        // ---- telling what this build can do ---------------------------------------------------------------------------------------------
        public static bool Has(string feature);   // "journal", "pinned", "givers", "marks", "quests", "outside-tasks", "areas" (2026-12-14): false for a word it does not know
```

- **An outside quest is an ordinary quest:** it sits in the journal and at a giver like any other, with its owner's name
  as its credit. It may be given by the owner's own givers (`RegisterGivers`) or by anyone's.
- **An "outside" task is one new kind** beside talk, kill and bring items. It is the smallest possible: a count that only
  its owner moves, through `ReportProgress`. The server still decides everything else (taking, the hand-in, the pay), and
  a client can never report it. **This is one step past the owner's answer to q05** ("what the old engine ran"), taken
  because he said outside quests are the whole point; it is flagged in the report, and it is built last in milestone 2.
- **What an outside mod cannot do through the API:** give or take items itself, change another mod's quests, read another
  player's journal on a client, or skip the validator.
- **Prefixes keep mods apart:** two mods cannot register the same prefix, and a file quest cannot take a registered one.

## 8. Fit for a public mod, written by someone we never meet

- **Nothing to reference, nothing to ship.** A public mod needs no DLL of ours at build time: it finds the type by name.
  A single small source file, `QuestingQuestClient.cs`, is published with the mod's source for anyone to copy into their
  project: it finds the class, checks `ApiVersion`, and wraps every member so a caller writes plain C#. It is the only
  thing a stranger has to read.
- **Safe at any moment.** Every member answers false, null, zero or nothing when there is no world, no quests, or the
  caller arrives too early. Nothing throws. Everything is called on the main thread.
- **Feature words, not version guessing:** `Has("marks")` says whether this build does it. `ApiVersion` changes only when
  something breaks; nothing in version 1 is ever removed or changed in meaning.
- **A broken guest costs only itself:** a delegate that throws is logged once with its owner's name and, after five
  throws, left out for the session. The other guests and the mod's own quests carry on.
- **On the store page:** a "For mod makers" chapter with the member table and a ten-line example, as Peons & Peasants'
  page has for its own hooks (README schema v4.1).
- **A frozen contract, checked by the rig:** the list of the API's public members with their exact signatures is written
  from the built DLL into `docs\QUESTINGQUEST-API.contract.txt` and committed. An offline check fails the chain when a
  member of a released version is missing or has changed. A mod that depends on us can check the same file in its own rig.

## 9. Who depends on whom, both ways

**The rule: every arrow is optional and points at this mod.** Nobody is required by the API; each mod installs alone.

| Mod | Needs this mod? | This mod needs it? | How the link is declared |
|:--|:--|:--|:--|
| QuestyMcTreasureface | | nothing but BepInEx (no YamlDotNet: the owner's answer to q03) | package manifest: BepInExPack only. No `BepInDependency` on any mod |
| VikingOS 0.13 | no: it finds the API when present | no | `[BepInDependency("wubarrk.questymctreasureface", SoftDependency)]` in VikingOS, so the quest mod loads first when both are there; no manifest dependency |
| Peons & Peasants 0.1.2 | no: it finds the API when present | no | the same soft dependency in Peons & Peasants; no manifest dependency |
| A public mod | its author's choice | no | the same; or a hard dependency if it is nothing without quests |

- **Look the API up late, not in `Awake`:** at first use, and again when a world starts. Then load order cannot matter
  even where a soft dependency was forgotten.
- **Client and server:** this mod is required on both (q09). A partner's code that calls the API runs wherever that
  partner runs; the server half (`RegisterGivers`, `RegisterQuests`, `ReportProgress`) does nothing on a client, and the
  client half does nothing on a dedicated server.

**What this means for the owner's own answers, said plainly:**

- **Townsfolk give quests only once Peons & Peasants ships the calls.** With 0.1.1 installed, nothing calls the API, so
  only marked objects give quests. His answer to q06 becomes true in a release when Peons & Peasants 0.1.2 is out. (Before
  the API replaced the hooks, 0.1.1 was enough; this is the cost he was told of, in its concrete form.)
- **The rune and the VikingOS widget exist only once VikingOS 0.13 ships the reading.** Until then the journal key and
  this mod's own readout serve.
- **Release order:** the two partners can release first or last; they find nothing and do nothing when this mod is
  absent. What must come first is the CONTRACT: the member list above is frozen before either partner writes code to it.

**The matrix every release is tested against** (each row a rig run; a row not run is NOT ASSESSED, by name):

| Installed | Expect | Rig |
|:--|:--|:--|
| this mod alone | marked objects give quests; own journal key and readout | server smoke, client autotest |
| + VikingOS 0.12 (no API reading) | exactly as alone; nothing of VikingOS breaks | joint client run |
| + VikingOS 0.13 | its rune toggles the journal; the pins draw in its widget; own readout stands down | joint client run, from VikingOS's packed zip |
| + Peons & Peasants 0.1.1 (no API calls) | exactly as alone; townsfolk keep their own lines and shops | joint server test, from its packed zip |
| + Peons & Peasants 0.1.2 | a townsperson gives a quest; hover line; marks | joint server test and client run, from its packed zip |
| + all three | all of the above at once | joint client run |
| + a stand-in public mod (in the rig) | its own quest is offered; its outside task moves only by its report; its throwing delegate costs only itself | offline, and the server smoke |

Each partner's own rig runs the mirror rows with THIS mod's packed zip, as Order of Ops step 7 asks ("the second mod from
its packed zip as shipped").


---

## 10. What a caller may rely on (added 2026-12-13, before the freeze)

**Threads and frames**

- Everything is on Unity's main thread. No member may be called from another thread, and no event fires on one.
- `Changed`, `DialogChanged` and `MarksChanged` fire on a client, from this mod's `Update`, at most once a frame each,
  never inside a GUI pass and never while a caller's own call into the API is still running.
- `QuestAccepted`, `QuestCompleted` and `QuestAbandoned` fire on the server, from the server's update, after the decision
  is made and recorded, never before.
- **A subscriber's or a delegate's exception is caught here.** It is logged once with the owner's name where one is
  known, it never reaches the quest engine, and the other subscribers are still called. After five throws a registered
  delegate is left out for the session.

**Before `Ready`, and after a world is left**

| Member | Answers |
|:--|:--|
| `Ready`, `JournalAvailable`, `JournalOpen`, `HasWork`, `Has` of an unknown word | false |
| `GetJournalJson`, `GetDialogJson`, `HoverLine`, `UseVerb`, `PinnedOwner` | null |
| `ToggleJournal`, `Talk`, `ReportProgress` | false, and nothing is sent |
| `MarkFor` | `MarkNone` |
| `MeasurePinned` | zero (a stand-in size when `preview` is true, in a world) |
| `DrawPinned` | draws nothing |
| `JournalLabel`, `JournalTip`, `PinnedLabel` | the words, always (they do not need a world) |

**The documents' collect steps (2026-12-14).** A collect step is settled at the hand-in, so the server cannot count it: the player's pack is on the
player's machine. `GetJournalJson` and `GetDialogJson` therefore carry, for each step of kind `collect`, the client's own count in `have` and `done` (the
mod's windows and your skin draw the same number), and three additive fields saying what was counted: `item` (the prefab), `quality` (1 or more) and
`exact` (true only when the quest asks for exactly that quality; otherwise `quality` is a minimum). The count is for display; the hand-in is decided by
the server. The contract's member list is unchanged; unknown fields are ignored, as before.

**Ready follows the count (2026-12-14).** The server calls a collect-only quest ready the moment it is taken (it settles the step at the hand-in). So, in the same two
documents, a quest the server calls ready (journal `state` "ready", dialog entry `state` "report") whose collect step the client counted as short is written as `"active"`
(journal) or `"progress"` (dialog), and goes back to "ready" / "report" as the pack fills; nothing else about a state is changed here (a quest is never made ready by the
client, and a step with no `item` to count is not judged). `MarkFor` (and so `HoverLine` and `UseVerb`) is the server's table, with one refinement the client makes: it lowers a ready mark to in progress (`MarkInProgress`) from the counted journal,
and only when that journal proves no quest the player holds can make any giver truly ready (every quest the server called ready is a collect quest the count lowered, and no quest has an undone talk step); it never raises a mark, sends nothing, and the mark reads `MarkReady` again as the pack fills. The server decides at the hand-in. **The journal's `giver.name`** is the name the dialog shows for that
person (kept when the quest was taken), else the role, else empty; it is never the giver's id any more (`giver.npc` is still the id). No field was added or removed.

Leaving a world clears every claim, every document and every mark, and fires `Changed` and `MarksChanged` once.
Registrations (`RegisterGivers`, `RegisterQuests`) last for the process: a mod registers once and is asked again in each
world.

**The pinned quests' claim**

- One owner at a time. `ClaimPinned` answers true to the first owner, true again to the same owner, and **false to any
  other owner while the claim stands**; `PinnedOwner` names who has it.
- It is released by `ReleasePinned` from that owner, by leaving the world, and **by silence:** an owner that has not
  called `MeasurePinned` for two seconds while the HUD is shown has lost the claim, and this mod's own readout draws
  again. A host that crashed or was switched off therefore never leaves the player without pinned quests.

**Quests an outside mod registers**

- They go through the same validator as a file, and under the same caps: the reader's caps on text and list sizes, the
  cap on active quests, and the server's own rate limits.
- **They cannot pay without limit.** A registered quest's rewards are sized against the same server-owned reward table as
  any quest, and the same per-player daily limits apply; a reward above the table's ceiling for its tier switches that
  quest off at validation with the reason logged. An admin can switch off all registered quests, or one owner's, with a
  server-owned setting.
- A registered quest's ids must carry its owner's prefix; it cannot replace a file quest or another mod's.

**`ReportProgress`**

- It moves only tasks of kind "outside", only in quests registered by that same `owner`, only for a player who has that
  quest active, and never past what the task asks. Anything else answers false and changes nothing.
- It exists only on the server. On a client it answers false.

**What a client-side caller learns about another player: nothing.** Every client member answers for the local player
alone. The documents hold the local character's journal only. The server members name a connected player by the
server's own peer id and give no character data back.

**The "outside" task kind** was added on the owner's words of 2026-12-13 ("make sure th api works we public mods or
outside quests etc etc, thats the whole point"), not on his answer to q05; the lead accepted it without a page.

**Beside this API:** the owner answered the lead that VikingOS 0.13.0 ships its generic `VikingRunes` and `VikingWidgets`
hooks anyway. This mod still calls neither.

---

## 11. Taken from the VikingOS worker's review (2026-12-13, through the lead): all seven points

Its answer to open point 1: buildable on 0.13's rune row and widget host. None of the seven breaks the engine; all are
part of the contract. Still a DRAFT: the Peons & Peasants worker's review is to come.

1. **`Changed`** fires on the main thread, never inside OnGUI, and never every frame. Beside the journal, the pins and the
   marks it fires when `JournalAvailable`, `JournalLabel` or `JournalTip` change, a language change included.
2. **`MeasurePinned` and `DrawPinned` may be called in every event pass of a frame.** The layout is worked out once per
   `Time.frameCount` and kept; neither allocates per call after the first of a frame. `DrawPinned` only draws (labels and
   textures) and leaves `GUI.color`, `GUI.contentColor`, `GUI.matrix` and `GUI.skin` as it found them: no window, no
   controls, no `Event.Use()`. The host owns the mouse on the widget.
3. **A claim never outlives a world.** This mod drops every claim at logout, so a stale claim cannot silence its own
   readout in the next world. A host claims again at each world start, and hosts nothing when `ClaimPinned` answers false.
4. **Faults are each side's own.** A host wraps its calls and may stand down and call `ReleasePinned`; this mod's
   five-throw rule for delegates handed to it is separate. Either way the mod's own readout returns.
5. **The mod switched off by its own setting in mid-session:** `JournalAvailable` false, `ToggleJournal` false,
   `MeasurePinned` zero, and `Changed` raised once.
6. **Words:** `JournalLabel`, `JournalTip` and `PinnedLabel` are in the player's language. The API supplies no rune glyph;
   a host keeps its own.
7. **The contract file lists the exact member names as the built DLL has them:** the property getters
   (`get_JournalAvailable` and the rest), each event's `add_` and `remove_`, every method with its parameter and return
   types, and the constants with their values. A partner's rig reads that file and fails if the shape differs.

One line of section 10 is tightened by point 3: the claim's release "by silence" (two seconds without `MeasurePinned`
while the HUD is shown) stays as the safety net for a host that died; a living host releases at logout itself.

---

## 12. Taken from the Peons & Peasants worker's review (2026-12-13, through the lead), and the member list

It can live with all of the draft. Its five points are part of the contract:

- **A.** `peopleJson` is asked when quests load and after `GiversChanged` only, never per reach check. Unknown fields are
  ignored, so a source may add fields later without a version bump. An empty first answer means "not yet": this mod asks
  again on `GiversChanged` and never keeps people across worlds.
- **B. Position, and hard rule 3.** x, y, z in `peopleJson` are the person's POST. `positionOf` is a live position, and a
  walking person's live position is written by the client that owns it. The source already answers the post when a
  person is outside their own roam radius. **This mod closes the rest on its own side, for every source:** the server
  takes a live position only when it lies within 50 m of that person's post; farther than that, it measures from the
  post. So no client can carry a giver more than 50 m, whatever the source trusts, and **a road walker gives quests only
  near its post.** Reach is measured with 3 m of slack over the interaction range, for lag.
- **C.** `Talk` answers false WITHOUT sending anything when the giver has nothing for the local player. `HasWork`,
  `HoverLine`, `UseVerb` and `MarkFor` are table lookups that allocate nothing (a ready mark also reads the cached counted journal, parsed again only when it changes). All of them answer for the local player
  only, and say nothing of any other player.
- **D.** `RegisterGivers` may be called before a world exists and lasts for the process; the server calls `peopleJson` and
  `positionOf` on the main thread only. (Written beside the member in the code.)
- **E.** "Marks on givers", not above them: where a mark is drawn is its drawer's.

Recorded from its answers: ids are stable for the life of a world and never reused; a few thousand people is possible, so
the people document is read once per change and never per frame; Shift + use always opens a shopkeeper's shop and plain
use asks `Talk` first; with a wrong `ApiVersion` it treats this mod as absent; it keeps its own generic mark surface for
other mods.

### The member list

**The member list is FINAL as of 2026-12-13:** the 45 lines of `docs\QUESTINGQUEST-API.contract.txt`, written from the built
DLL (the constants with their values; every public method, property getter and event accessor with its types). The rig's
offline checks compare every build with that file: a line missing or changed fails the chain, and a member added without
being written into the file fails it too.

**What this build does:** `Has("journal")` and `Has("pinned")`. The giver, mark, outside-quest and outside-task members
are present with their final signatures and answer false, null and `MarkNone` until milestones 2 and 4 build them.

**The pinned claim, settled with the VikingOS worker (2026-12-13):**

- `ReleasePinned(owner)` may be called by the holder at any time and is safe when the caller does not hold the claim.
- `ClaimPinned` by the current holder changes nothing and answers true.
- `PinnedOwner` may be read every frame and allocates nothing.
- **The silence rule counts frames as well as time:** a claim is dropped only after two seconds AND at least ten frames
  without `MeasurePinned` while the HUD is shown. One long frame (a save, a zone load) therefore never drops a living
  host's claim. VikingOS releases the claim itself in every case it found (the local player missing, its widget or its
  HUD widgets off, no UI, three faults) and keeps measuring with the inventory, the map, the pause menu or its layout
  editor up; the silence rule is only the net under a host that died.

Nothing is open in the contract.

---

## 13. What milestone 4 built (2026-12-13, written, not run in a game)

The 45 lines of the contract were unchanged by milestone 4 (the offline checks said so: 45 of 45; since 2026-12-14 they read 46 of 46, section 14). `Has` answers true for "journal", "pinned", "givers", "marks",
"quests" and "outside-tasks". **Where each member runs and who decides:**

| Member | Runs | Who decides |
|:--|:--|:--|
| `RegisterGivers`, `UnregisterGivers`, `GiversChanged` | on the server (called at any time; on a client process the registration is kept and never read) | the server: nothing in a packet registers anybody; `peopleJson` is asked when quests load and after `GiversChanged` only; a person's `positionOf` is believed only within 50 m of its post |
| `Talk`, `HasWork`, `HoverLine`, `UseVerb`, `MarkFor`, `MarksChanged` | on a client, from the table the server last sent (one `Marks` frame, server frame kind 20, protocol stays 2) | the server: the table is its word about THIS player; `Talk` sends the existing OpenDialog request only when the table says there is work, and the server then checks the reach and what the giver may show |
| `QuestAccepted`, `QuestCompleted`, `QuestAbandoned` | on the server, from its update, after the decision is made and recorded | the server; subscribers cannot change anything |
| `RegisterQuests`, `UnregisterQuests`, `QuestsChanged` | on the server | the server: the document goes through the same reader and validator as a file, plus the rules listed below |
| `ReportProgress` | on the server (false anywhere else) | the server: the player is the server's own peer id, the quest must be that owner's, the player must have it, the task must be an outside one |

**The reach (hard rule 3).** A dialog, an accept and a hand-in need the player within `Giver Range` (default 8 m, 3 to 30, server-owned) of the giver, both places as
the SERVER knows them (the character ZDO the server's own table says the peer owns; the giver's post, or its live place within 50 m of the post). 8 m is the game's
own 5 m interaction reach (Player.m_maxInteractDistance, measured from the eye to the hit point) plus the 3 m of slack the Peons & Peasants worker asked for. The
distance is on the ground (x and z).

**Closed on the narrowest safe reading (the owner may change any of them; they are listed for him in the milestone's report):**

1. A giver with ANY state for the player (offer, ready, in progress, or "a quest of yours sends you to speak with this person") has work: `Talk` is true for it, so a
   quest with a talk objective can be finished. A person a quest sends the player to shows `MarkReady`.
2. A registered quest may pay **coins only**, up to a server-owned ceiling (`Outside Quest Coin Ceiling`, default 1000 per quest); its actions are messages and notices only;
   its givers carry its prefix. Anything else its mod gives itself when it hears `QuestCompleted`. (The "reward table" and "daily limits" of section 10 do not exist in the
   engine: nothing of that kind was invented.)
3. `ReportProgress` answers true only when the count moved; a finished task, an amount of nothing, or anything unknown answers false.
4. A prefix is 3 to 32 characters of lower case letters, digits, underscore, dot and minus; two owners cannot hold prefixes where one starts with the other.
5. An admin switches off all registered quests (`Outside Quests`) or one owner's (`Outside Quest Owners Off`, comma separated).

---

## 14. `RegisterAreas`: another mod says where a quest set's people stand (added 2026-12-14, written, not run in a game)

The owner (2026-12-14, through the lead): quests must work **out of the box** on an existing world with no `quest-sets.json`, and a territory mod (TerritorySmellatory)
should be able to say which quest set belongs to which part of the world. Two things follow, and this section is the second.

**The rule this plugs into.** A quest set (the `set01` of a giver `Baker@set01`) that no `quest-sets.json` entry and no registered area maps is **open**: every giver
whose job a quest of that set names offers it, wherever they stand and whatever town or set they are in. `quest-sets.json` is optional and only narrows: once a set IS
mapped (by the file or by a registered area), only the givers inside its towns and areas offer it. The starter quests need no file: a Herald, Huntmaster or Tanner of
ANY town (a Peons & Peasants townsperson of that job, or an object an admin bound with `quest_bind <id> <job>`) offers the Meadowstead set.
A marked object bound with no town (`quest_bind <id> <job> -`) counts as standing in the area its place falls in, so once a set is mapped it offers it inside that set's
circles and not outside them; an object bound to an explicit town keeps that town, wherever it stands.

```csharp
// RUNS ON THE SERVER ONLY. THE SERVER DECIDES. Contract line (the 46th):  method Boolean RegisterAreas(System.String, System.String)
public static bool RegisterAreas(string owner, string areasJson);
```

**The document** (`areasJson`):

```json
{ "format": 1, "areas": [ { "set": "<slug>", "name": "<display>", "x": 1200.0, "z": -340.0, "radius": 250.0 } ] }
```

- `set`: the quest set's name, as text: no `@`, no spaces, at most 60 characters. `name`: what an admin sees in `quest_sets`; optional (the set's name when absent), at most 60
  characters. `x`, `z`: world metres on the ground. `radius`: metres, above 0, at most 40000. Unknown fields are ignored, so a source may add some later. A bare list
  (`[ {...} ]`) is read as well. `format`, when given, must be 1.
- A set may have several circles (several entries with the same `set`); the smallest circle a person's post lies in decides, as for a file's areas.

**What a call does.**

| Call | Answer | Effect |
|:--|:--|:--|
| a good document, from a server | `true` | the owner's areas are now exactly this list: a second call with the same owner **replaces** the first (the same list again changes nothing) |
| `"[]"` or `{"format":1,"areas":[]}` | `true` | **clears** that owner's areas (true too when it had none) |
| the same call from a client, or from a game with no world yet that is not a dedicated server | `false` | nothing: no table, no log line that changes anything |
| no owner, an owner over 64 characters (after trimming), or a 33rd owner | `false` | nothing |
| a document with ANY mistake (not JSON, a wrong `format`, no `areas` list, a set with an `@` or a space, a number that is not a number, a radius of nothing or over 40000, a name that is not plain text, more than 2000 areas, more than 1 million characters) | `false` | **nothing is half taken: the owner's old areas stand**, and the server logs the reason once, in plain words, with the owner's name |

- **The owner's name is trimmed** (`" Terr "` is `"Terr"`) and limited to 64 characters, like a person's owner in `RegisterGivers`; two calls under one name are one owner.
- **Who is the server.** A dedicated server (no graphics device) at any time, even before a world exists: a registration lasts for the process. A host's game (a client process that
  is running a world as its server) once the world is up (`ZNet` exists and is the server); before that it answers `false`, so call again when the world has loaded.
  Check `Has("areas")` first; it is true for every build that has the member.
- **The file wins a clash.** Where `quest-sets.json` maps the same set (an entry that was read without a mistake, or `elsewhere`), the file's entries stand and the registered circles
  of that set are left out. A circle for a set no quest uses is left out without a word (a mod may register every set it has). With the file missing or broken the registered areas still map their sets.
- **It takes effect at once** (the next time the server works out a player's marks, within a second): a registration, a replacement and a clear each move the server's directory.
- **`quest_sets`** (the admin's console command, answered by the server) now also says which sets are open, and lists every registered area with its owner, its set, its name and its
  circle, and whether it is in use, was left out because the file maps the set, or is for a set no quest uses.
- **What a client can do about it:** nothing. The quest channel has no request that registers an area (the offline check N19 sends all 253 other request kinds and shows the table does not move).

**Checked offline (no game):** N3, N6, N28 to N35 and the contract lines A5/A6 and N26 (46 of 46); each rule has a mutation that must be killed (`tools\mutations\mutations.py`:
`unmapped-set-offered`, `mapped-set-not-narrowed`, `open-set-ignores-the-job`, `marked-object-not-open`, `registered-area-beats-file`, `areas-from-a-client`, `bad-areas-clear-the-old`,
`areas-add-instead-of-replace`, `areas-feature-word-missing`). **NOT ASSESSED until a game run:** the real process answer (a dedicated server accepts, a client refuses), TerritorySmellatory calling it by
reflection, the open set on a real world with Peons & Peasants people (the client rig's J2b, and the server smoke's S33, were changed for it and have not run since).
