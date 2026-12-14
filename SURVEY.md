# The survey: what was exported, and what a quest mod still needs

Written 2026-12-13 by the worker session (W6), before any code. Sources are named per fact: a file in this folder, a
libs-Tools file, VikingOS (`..\BarrkUI`) at commit `27dc978`, or the 1.0.32 decompile (`libs-Tools\Decompiled_1.0.32\assembly_valheim\<Type>.cs:<line>`).
**Stale when:** the files under `Quests\` change, or the owner answers the decisions page.
**Part 2** (the server half that was not exported, read later the same day) is at the end. It corrects one statement of part 1
and of the first decisions page: a server cannot check items handed in (section 9, "The player's pack is the player's").

## 1. In one paragraph

What was exported is the **client half of a quest system, and only the drawing part of it**: two windows (a quest giver's
dialog, the journal), a pinned-quest readout for the HUD, a reader for two JSON documents, and a bridge that fetched those
documents from VALtimaOnline. It never decided anything. Every quest, every rule and every reward lived in VALtimaOnline's
server code, which was not exported and is not on this machine. So the mod has a finished front and no back: no quests, no
server, no rewards, no saving.

The 7 files under `Quests\` are byte-for-byte VikingOS `27dc978` (sha256 compared file by file on 2026-12-13: 7 same of 7).

## 2. The seven files

| File | Lines | What it does | Needs the game? |
|:--|--:|:--|:--|
| `QuestModel.cs` | 621 | The view model (`QuestJournal`, `JournalQuest`, `QuestObjective`, `QuestReward`, `QuestDialog`, `DialogEntry`), the tolerant reader `QuestJson` for the two documents (version 1, every list and text capped, never throws), and `QuestText`, the lines the windows print (durations, a reward as a phrase, an objective's count) | No Unity, no BepInEx. Needs Newtonsoft.Json and the 9L lookup |
| `QuestTracker.cs` | 134 | `QuestTracker.Build`: which pinned quests the HUD readout shows (at most 8 quests, 4 objectives each, a status line), and `PinSet`: the set of pinned quest ids and its text form (at most 64) | No Unity |
| `QuestPins.cs` | 81 | Keeps the pinned ids with the CHARACTER, in `Player.m_customData` under `vikingos.quest.pins`. Local to the player's own save; never sent anywhere | Yes |
| `QuestWindows.cs` | 1,466 | The two windows and everything around them: the claim on VALtima's quest UI, the 0.4 s read of the two documents, the journal key, a watchdog that closes a window nobody draws, the styles, the layout of a dialog entry (offer, in progress, report, locked, cooldown), the reward choice, the journal's list and detail pane, Pin and Abandon | Yes |
| `ValtimaQuestBridge.cs` | 477 | Finds `VALtimaOnline.ValtimaQuests` by reflection through the plugin GUID `wubarrk.valtimaonline`, binds every member or none, re-raises its events safely, reads VALtima's journal key from its config | Yes (BepInEx) |
| `QuestCheck.cs` | 87 | The console check `vikingos_questcheck`: what the bridge and the windows are doing, the live documents, then the self-test | Yes |
| `QuestSelfTest.cs` | 392 | 91 offline checks of the reader and the text, against documents pinned from VALtimaOnline's own tests and documents that are wrong on purpose | No Unity |

Beside them: `UI\QuestTrackerWidget.extract.cs` (206 lines cut from VikingOS's `HudWidgets.cs`: the readout's painting, not a
whole file), `Configuration\QuestSettings.extract.cs` (11 settings, all LOCAL), `Localization\English\English.Quests.cs` (67
English words) and `Translations\<10 languages>\quests.json` (72 words each: the 67 quest words plus 5 that belong to other
VikingOS areas: `vos_ui_close`, `vos_hud_preview_title`, `vos_hud_preview_objective`, `vos_hud_more`, `vos_hud_more_pinned`).

**One correction to the brief.** "Quest map pins" do not exist. `QuestPins` pins a quest to the SCREEN (the HUD readout).
Nothing in the export draws on the map or the minimap.

## 3. What it leaned on in VikingOS

| It used | From | What a standalone mod does instead |
|:--|:--|:--|
| `UI.VosWindow` (one window: frame, drag, saved spot, clamp, scroll body, Close, footer, tooltip, queued changes) | `BarrkUI\UI\VosWindow.cs`, itself a port of Njord 2.1.2's `NjordWindow.cs` | its own copy of that class (Menus schema v2.1 says copy; it is not in `SharedUI` yet) |
| `UI.VosWindows` (the registry: modal input, the wheel, Esc closes one thing, closes under a vanilla menu, one window at a time) | `BarrkUI\UI\VosWindows.cs` | its own copy, with `libs-Tools\SharedUI\UIFocus.cs` linked |
| `SharedUI.GiltFrameTheme` (the gilt frame and every style) | `libs-Tools\SharedUI\GiltFrameTheme.cs` | linked by `<Compile Include>`, never copied |
| `Skin.ValtimaTrim`, `Skin.ValtimaMode` (the VALtima look; "is this a VALtima world") | VikingOS, NOT exported (owner's verdict q02) | gone: the plain gilt frame; the VALtima source decides for itself whether it is present |
| `VosText.L / En / Language` (9L lookups), `VosEnglish` | `BarrkUI\Localization\VosLocalization.cs` (a port of Njord's loader) | its own copy of the loader, its own token prefix |
| `ConfigManager` (11 settings, `ApplyTheme`) | VikingOS `Configuration\ConfigManager.cs` | its own config class, with ServerSync |
| `HudWidgets` (widget id 4: the anchor, drag, grip, scale, the layout editor) | VikingOS `UI\HudWidgets.cs` | a small readout of its own (Menus schema: a readout takes rules 3 and 4 only) |
| `HallOfArms\UI\RuneActions` (the journal rune) | VikingOS | nothing: the journal key stays; a rune is VikingOS's to offer |
| `Trading.TradeWindow.IsOpen` (no journal over a live trade) | VikingOS | nothing, unless the frame question brings VikingOS back |
| `Diagnostics` (the status line, the console command) | VikingOS | its own console command |
| `Plugin.Log`, `Plugin.Update -> Tick`, `Plugin.OnGUI -> Draw`, `SessionState -> ResetSession` | VikingOS | its own plugin class |

Every hook, by file and line: `INTEGRATION.md`.

## 4. What `ValtimaQuestBridge.cs` expected from VALtimaOnline

Source: `Quests\ValtimaQuestBridge.cs` (the member list at lines 135 to 156) and `Quests\QuestModel.cs` (the documents).

- **A facade type** `VALtimaOnline.ValtimaQuests`, `ApiVersion == 1`, every member present or the whole facade refused.
- **Two reads, as JSON text:** `GetJournalJson()` (the player's active and finished quests, the cap, the tracked quest) and
  `GetDialogJson()` (the open giver: its name, role, town, the player's title, and one entry per quest in one of five states:
  offer, progress, report, locked, cooldown). Plus `Ready` (the journal has arrived from the server) and `UiOwner`.
- **Six commands,** each "true when SENT", none an answer: `Accept(id)`, `Decline(id)`, `Abandon(id)`, `TurnIn(id, rewardChoice)`,
  `Track(id, on)`, `CloseDialog()`.
- **Three events:** `Changed`, `DialogChanged(npcId)`, `JournalRequested`.
- **A claim:** `ClaimUi("VikingOS")` hides VALtima's own plain windows; `ReleaseUi` gives them back.
- **VALtima's journal key,** read from its config file by the setting's name ("Journal Key").

**What the server decided (all of it):** which quests exist and who gives them, whether a player may take one (locked, and
why; cooldown, and how long), the objectives and their counting (kinds seen in the pinned documents: talk, collect, kill),
the time limit, when a quest is ready, whether a hand-in is accepted, which reward a choice gives, what a reward is (kinds:
item, skill_xp, flag, key, boost, random, choose; a chance under 100 percent), the cap on active quests, and the list of
finished quests. The client never held any of it. `libs-Tools\IMPLEMENTATIONS\VALtimaOnline.md` names the server side: a
YAML quest catalog, a KG Marketplace importer, and Nomadicwar's 286 community quests, stored per world.

**That code is not here.** VALtimaOnline's repository is not under the studio's mods folder (listed
2026-12-13). Its home is TheWall, which this session did not read.

## 5. What a quest mod needs that the export never had

| Need | Why | Depends on the owner's answers? |
|:--|:--|:--|
| A project, a plugin class, the ServerSync handshake and synced settings | hard rules 2 and 4 | no: groundwork |
| A window class, the registry, the 9L loader and checker of its own | Menus v2.1, 9L | no: groundwork |
| **A quest source behind an interface** | the windows call the VALtima bridge directly in 30 places | no: groundwork |
| **A quest model on the server:** what a quest is, who gives it, its objectives, its rewards | none exists | **yes** (where quests come from) |
| **Quest state on the server:** taken, progress, finished, per player, saved per world | hard rule 3 | the shape yes; the rule (server owns it) no |
| **A channel** client to server (ask) and server to client (the two documents) | none exists; VALtima's was inside that mod | no: groundwork. Per connection, never keyed to a routed RPC's claimed sender (`libs-Tools\ROUTED-RPC-SENDER-AND-COMPANION-LINK-FACTS.md` section 1) |
| **Who a player is, on the server** | the bank and quests in VALtima were keyed to the Steam account | no: the connection's platform id (`ZNetPeer.m_socket.GetHostName()`, `ZNet.cs:1005`) is the only id the client does not write itself; the character id is the client's claim (`ZNet.RPC_CharacterID`, `ZNet.cs:2118`) |
| **Objective tracking** (kills, collecting, talking, reaching a place) | none exists | yes. Kills cannot be counted by a server alone (`ROUTED-RPC-...-FACTS.md` section 7: `Character.OnDeath` runs on the creature's owner), so "the server decides" needs a design for kills |
| **Rewards actually given** (items, skill, keys) | none exists | yes |
| **Quest givers in the world** (an NPC, a board, a stone) | none exists; VALtima had townsfolk | yes, and any model is custom 3D art (the four art steps) |
| **Admin tools** (reload quests, give, reset, inspect a player) | none exists | yes |
| **A "treasure" side** | the working name says it; nothing in the export is about treasure. VALtima had `TreasureMaps\` (seven levels, guardians, dig rules), not exported | yes |
| The HUD readout as a real widget | the extract is half a file | partly: it can be a plain readout now |
| Rigs: server smoke, client autotest, translation checker, chain script; `DESIGN.md`, `DESIGN-CHECK.tsv` | Autotester v2.2, Order of Ops v1, SSRG | no: groundwork |
| A two-player test | the server refusing a client's claim is exactly what it is for (Autotester Standard section 5) | no, but it needs the screen and the owner's go |
| A store page, an icon, a name | README schema v4.1 | yes (the name) |

## 6. Faults and loose ends found while reading

1. **5 words in every translation file have no English in this folder.** `vos_ui_close`, the two `vos_hud_preview_*` and the
   two `vos_hud_more*` are in the ten `quests.json` files and not in `English.Quests.cs`: the checker would fail on them until
   the compiled English has them.
2. **3 words the window class needs were not exported:** `vos_ui_footer`, `vos_ui_close_tip` (VikingOS `VosWindow.cs:126-127`)
   and `vos_ui_close`'s English. They are in VikingOS's `vikingos.json` in all ten languages and can be read from there.
3. **Two of the 11 settings describe VALtima by name** ("VALtima Quest Windows", and the tracker's text). They need new
   names and words once the mod has its own.
4. **The token prefix is `vos_`**, VikingOS's. A mod of its own needs its own prefix (9L: `$<modprefix>_<area>_<name>`), which
   means renaming 72 keys in ten files. That waits for the name.
5. **`QuestSelfTest` quotes VALtimaOnline's text word for word** (place and people names from its quest files). Fine as a
   pinned contract test; not something to show a player.
6. **Nothing here was ever tested outside VikingOS.** The VikingOS rig only checked that the two window ids were registered
   (`tools\vos-autotest\src\PhasesUL.cs:107`).

---

# Part 2: the server half that was not exported (read 2026-12-13)

Added after the lead made one paced copy of VALtimaOnline's quest and treasure-map code to
`..\_ref-VALtimaOnline-quests-2026-12-13\` (155 files; reference only, never built in place). Every source below is a path
inside that folder with its line. Three reading passes were done by subagents (the quest core, the treasure maps, the quest
data and tests) and their key facts were checked against the files; the wire, the identity and the kill counting were read
directly. **Nothing here was built or run:** every statement is "by reading".

## 7. In one paragraph

The old server half is real, large and mostly independent of the rest of VALtimaOnline. The quest rules are a pure C# engine
with its own tests; the part that touches the game is a quarter of the size; and by its own header "nothing in Quests/
references another module's types" (`Quests\Game\QuestHooks.cs:6-7`). It already did what the survey's part 1 listed as
missing: quest files, a validator, saved state per world, rewards, kill credit, admin commands, and quest givers that need
no NPC. The treasure maps are a second, smaller system that is tied to VALtimaOnline's own world by one data file.

## 8. How big it is

| Piece | Files | Lines | What |
|:--|--:|--:|:--|
| `Quests\Core` without the importer | 39 | 7,679 | the model, the quest-file reader, the validator, the rules, the store, the wire's packing, the two documents. No game, no Unity: only Newtonsoft.Json and YamlDotNet |
| `Quests\Core\Import\Kg` | 18 | 5,159 | a converter from another mod's quest files (KG Marketplace) into this format (`Quests\Core\Import\Kg\KgImporter.cs:12-17`) |
| `Quests\Game` | 16 | 3,750 | where the engine meets the game: the server, the client, the RPCs, identity, the player's pack, plain windows, commands, a self-test, stand-in givers |
| `ValtimaQuests.cs` | 1 | 147 | the facade VikingOS drew from (the one `ValtimaQuestBridge.cs` binds to) |
| `TreasureMaps` | 13 | 3,325 | the treasure maps |
| `tools\VALtima.Quests.Tests` | 15 | | 81 test methods, 1,009 assertion calls, 49 mutations; .NET 8; compiles the `Quests\Core` sources directly (`VALtima.Quests.Tests.csproj:10, 22`) |
| `tools\VALtimaTreasure` | 2 | 933 | the tool that made the treasure spots file from Ultima Online's data |
| `NOMAD-QUESTS` | 48 | | the community author's 286 quests in 32 files, his tools, and his handoff note |

## 9. The quests: who decided what

- **The server owned every decision and every character's progress** (`Quests\Game\QuestServer.cs:28-30`). It ran on a
  dedicated server, a listen host and in single player.
- **Requests a client could send** (`Quests\Game\QuestRpc.cs:15-25`): sync, talk, accept, decline, abandon, turnin, track,
  taken, ack, kill, bind. **Answers** (`:28-35`): journal, dialog, take, grant, acked, notice, denied, markers.
- **Every request started the same way** (`QuestServer.cs:531-550`): the server is running, the sender is genuine, the
  character is known, and the player has sent fewer than 40 requests in 5 seconds.
- **A talk, an accept, a decline and a hand-in needed the player to stand within reach of the giver,** measured by the
  server from the positions it holds itself (`QuestServer.cs:666-684`).
- **The catalog went to clients through ServerSync** as one locked synced value (`Quests\Game\CatalogSync.cs:6-12, 26-28`).

### The wire, and whether it trusted the routed sender id

It used **routed RPCs** (`QuestRpc.cs:6-12, 78-81`), which hand a handler the sender id the client wrote. **It did not trust
that id.** A prefix on `ZRpc.HandlePackage` remembered which connection the package arrived on, and a request was accepted
only when the peer the sender id named was that connection (`Quests\Game\Identity.cs:66-88, 138-150`). So the old code kept
the same rule this mod's groundwork keeps, by another road: the old one checks a routed RPC against its connection, the new
one uses a method on the connection itself and has no sender field to check. The two are compatible; the engine does not
care which road a request came by.

### Who a player was

`<platform id>:<character id>`: the socket's host name, which Steam's ticket verified, plus `s_playerID` from the
character's ZDO (`Identity.cs:8-10, 34-48`). So progress belonged to **one character under one account**: a client could
reach only characters under its own account.

### Objectives: what could be written and what actually ran

- The quest files could describe eleven kinds: talk, kill, collect, deliver, loot, craft, harvest, build, reach, skill,
  escort (`Quests\Core\Model\ObjectiveDef.cs:9-22`).
- **Only three ever ran: talk, kill and collect** (`Quests\Game\GameIndex.cs:94`). A quest using any other kind was switched
  off by the validator with "cannot run yet" (`Quests\Core\Validate\Validator.cs:123-124`).
- Talk and kill were counted as they happened (`Quests\Core\Rules\Progress.cs:44, 62`); collect was settled at the hand-in.
- Also parsed and not enforced or not run: `fail_on_death` (`Validator.cs:99`), the reward kind skill boost
  (`Quests\Core\Rules\RewardResolver.cs:68`), and five actions (add a pin, ping, take an item, spawn, teleport:
  `Quests\Core\Model\ActionDef.cs:50-70`).
- What did run beside objectives: chains, repeat and cooldown, time limits, a choice of reward, flags, requirements
  (finished quests, flags, world keys, and four kinds the CLIENT reports about itself: player keys, skill, title, items:
  `Quests\Core\Model\RequirementDef.cs:126-137`), and a cap of 10 active quests (`Quests\Core\Rules\QuestEngine.cs:11`).

### How kills were counted, and what that trusted

1. The creature's death runs on the machine that owns the creature, usually a player's. There a prefix on
   `Character.OnDeath` read vanilla's own "who damaged it" flags from the creature's ZDO and sent a kill report: the prefab,
   its level, the place, the creature's ZDO id, and the attackers (`Quests\Game\Hooks\DeathHook.cs:13-47`).
2. The server then checked, from its OWN copy of the world (`QuestServer.cs:689-738`): the report came on the reporter's
   real connection (`:645`); this creature had not been reported in the last 60 seconds (`:51, 694`); the creature exists,
   or was destroyed in the last 15 seconds (`:706-728, 858`); it is the kind the report says (`:730`); and the reporter
   owns it or stands within 100 m of it (`:731, 776-780`).
3. Credit went to every attacker within the kill radius of the death, and to their party within the party radius
   (`Quests\Core\Rules\KillCredit.cs:40-71`; 64 m and 100 m in the tests, `RulesTests.cs:628-647`), each at most 40 kills in
   10 seconds (`QuestServer.cs:50, 754`).

**What it trusted:** the owner's word that the creature died, who hit it, and its level. By reading, nothing in
`HandleKill` checks that the creature is dead when its ZDO still exists (`QuestServer.cs:706-716`): a modified client that
owns a live creature could report it. The cheat is bounded (a real creature of the right kind, near the reporter, once a
minute per creature, rate-capped) and it is not zero.

### The player's pack is the player's: hand-ins and rewards

A Valheim server cannot see or change a player's inventory, so both ends of a quest that touch items were done by the
client on the server's order:

- **Hand-in, in two steps:** the server issued a token and a list of items to take; the client checked its own pack, took
  them, and answered "taken"; the server then completed the quest (`Quests\Game\QuestInventory.cs:8-10, 27-40`;
  `QuestEngine.cs:233, 269`; the client's note survives a crash in `Player.m_customData`,
  `Quests\Core\State\PendingHandIn.cs:6-9`). **This trusts the client's word that the items left the pack.**
- **Rewards:** the server rolled every chance and choice (`RewardResolver.cs:37-70`) and sent numbered grants; the client
  applied each once and acknowledged it, the server re-sending every 10 seconds until then
  (`Quests\Core\State\GrantLedger.cs:13-54`, `Quests\Core\State\ClientLedger.cs:7-15`, `QuestServer.cs:38`).

**This corrects part 1 and the first decisions page,** which said a server "can check items handed in". It cannot. A
"bring 5 trophies" quest trusts the client exactly as a kill quest does.

### Quest files

- **YAML,** read through the YamlDotNet library by a strict hand-written reader: an unknown key is an error with a "did you
  mean" (`Quests\Core\Format\YamlReader.cs:9-13, 368-386`). In the game YamlDotNet came from a shared package the mod
  depended on (`YamlReader.cs:13`); `libs-Tools\YamlDotNet.dll` exists.
- **Two folders, layered:** quests shipped beside the plugin, then the server's own under
  `BepInEx\config\VALtimaOnline\quests`, which replace shipped ones by id (`QuestServer.cs:90-99, 316-324`;
  `Quests\Core\Format\CatalogCompiler.cs:79-86`). A file watcher and `vq reload` read them again.
- **The validator** checks givers, chains, prefab names against the live game, cycles and more, and switches off a quest
  with an error together with everything that depends on it (`Validator.cs:33-58`).

### Quest givers

- **Meant to be NPCs** from VALtimaOnline's NPC module (townsfolk with a role in a town), reached through one seam of three
  delegates and never by type (`Quests\Game\Npcs\GiverBinding.cs:8-30`). That module was not copied and is not needed.
- **A stand-in that needs no NPC already exists:** an admin looks at ANY placed object and types `vq bind <id>`; the server
  keeps the binding and writes the id into the object's ZDO; a player looking at it sees a talk prompt and presses a key
  (`Quests\Game\Npcs\BoundGivers.cs:6-9, 13`). No model, no art.

### Saving

One JSON file per world beside the world's save, `<world>.valtima-quests.json` (`QuestServer.cs:183`), written to a
temporary file and swapped, with a `.bak` and five rotating copies; an unreadable file is set aside and a copy used, else
the store goes read-only (`Quests\Core\State\StoreFile.cs:16-17, 94-151, 180-251`). Written every 60 seconds when changed,
with every world save, and at shutdown (`QuestServer.cs:39`; `DeathHook.cs:59-93`).

### Admin tools

One command, `vq`: status, reload, why, give, complete, reset, flag, dump, dumpprefabs, selftest, store accept-empty, bind,
unbind, journal (`Quests\Game\Commands\QuestCommands.cs:104-117`). `vq selftest` ran a whole quest on a live server with a
pretend player (`Quests\Game\QuestSelfTest.cs:9-13`).

### What it leaned on from the rest of VALtimaOnline

| It used | For | If the code came here |
|:--|:--|:--|
| `VALtimaConfig` (15 quest settings) and `VALtimaSync` (the one ConfigSync) | settings, the synced catalog | this mod's `QuestConfig` |
| `PackReach` (9 uses) | counting and taking items in backpacks too | plain inventory, or a small copy |
| `ValtimaMode` (4 uses) | "is this a VALtima world" | gone |
| `QuestHooks.PartyOf`, wired to the Groups mod | party kill credit | stays a hook; the default is "the player alone" |
| `QuestNpcLink` (the NPC module's seam) | NPC givers | stays empty; bound givers serve |
| `GiltFrameTheme` (48 uses) | its own plain windows (`Quests\Game\Ui\QuestUi.cs`, 522 lines) | not needed: the exported windows replace them |
| `Plugin.Log`, `Plugin.Instance` | logging, the plugin's folder | this mod's plugin |

### What its tests cover

81 test methods and 1,009 assertion calls in a console harness of its own, no test framework: the reader (16 methods), the
validator (10), the rules with eligibility, rewards, kill credit, the collect hand-in and chains (22), the server guards
(7), the store (8), the wire's packing (3), the two documents (5), and the 286 community quests loaded and played off-game
(10); plus 49 mutations. **Not covered, in its own words: "No Valheim, no Unity, no network."**
(`tools\VALtima.Quests.Tests\Program.cs:7`). Everything in `Quests\Game` was covered only by the in-game self-test.

## 10. The treasure maps

**What a player did** (sources: `TreasureMaps\`):

1. A creature a player struck had a 1% chance to drop a map where it died, a boss 25%, more per star
   (`TreasureConfig.cs:36, 40`; `TreasureRules.cs:260-263`). Seven levels, by biome, Meadows 0 to Ashlands and Deep North 6
   (`TreasureRules.cs:86-87, 127-141`).
2. Reading the map put a pin on the player's own map (`TreasureClient.cs:148-160`).
3. At the spot the player dug: 6 blows with a pickaxe, hoe or cultivator, each within 6 seconds of the last, without moving
   more than 3 m (`TreasureConfig.cs:47`; `TreasureServer.cs:36-38, 639-653`).
4. A chest rose out of the ground over 8 seconds (`TreasureChest.cs:28, 30`), guardians arrived (3 at level 0, none at level
   1, 4 above: `TreasureRules.cs:160-164`), and the chest opened only for the digger and their party once the guardians were
   dead (`TreasurePatches.cs:88-90`).
5. Loot by level: 25 to 60 coins at level 0 up to 700 to 1,200 at level 6, plus gems, materials, meads and upgrade idols
   (`TreasureRules.cs:352-361, 399-410`). The chest lived 180 minutes (`TreasureConfig.cs:50`).

**Who decided:** the server rolled the drop, chose the spot, made the map, counted the dig blows, and made the chest
already filled and the guardians (`TreasureServer.cs:358-392, 522, 598-658, 721-745, 866-875`). The client decided which
blows to send, and the open rules ran on the client that opened the chest (`TreasurePatches.cs:75-101`). The server did not
check the tool, or that the digger held the map (not found in `TreasureServer.cs`).

**The wire:** three routed RPCs (kill, dig, reply: `TreasureWire.cs:15-19`). The handlers take `long sender` and resolve it
through `RpcGuard.Origin`, "the connection's peer, not whoever the message claims to be" (`TreasureServer.cs:284-288`).
`RpcGuard` itself is not in the copied folder.

**State:** `<world>.valtima-treasure.json` beside the world's save, written safely (`TreasureServer.cs:179`;
`TreasureStore.cs:144-197`). A map is keyed by its own id, not by player.

**Art:** none needed. The maps are runtime clones of a vanilla item and the chests of vanilla chests
(`TreasureItems.cs:29, 34-43, 172-173, 211-212`).

**What ties it to VALtimaOnline's world, and would have to be replaced:**

- **The dig spots.** They are read from a data file made from Ultima Online's own treasure list by `tools\VALtimaTreasure`,
  which needs VALtimaOnline's compiled world. With no file there are no drops (`TreasureSpots.cs:39`;
  `TreasureServer.cs:191, 356`). A plain world needs spots generated from the world itself: new code.
- **Its settings were not synced.** All 14 are plain local settings, and the client read its own dig distance and lock
  level (`TreasureConfig.cs:8, 33-74`; `TreasureClient.cs:179`). Hard rule 4 makes them server-owned.
- **Its words are English literals,** not tokens (`TreasureRules.cs:95-99, 334-348`). 9L makes them tokens in ten languages.
- `RpcGuard`, the party lookup (`Reputation.ValtimaReputation.PartyOf`), `WorldFiles`, `NpcJson`, `PackReach`,
  `ValtimaMode`: six outside pieces, each small.

## 11. The quest data that exists

- **286 quests in 32 files** by one community author, in the old engine's YAML, grouped by 15 Ultima towns and a story
  folder; 26 chains (`NOMAD-QUESTS\VALtima Quests\VALtima-quests\README.md:3`; pinned by
  `tools\VALtima.Quests.Tests\NomadTests.cs:28`).
- **Objectives:** 184 collect, 161 kill, 40 talk; only vanilla creature and item names (`README.md:22`).
- **Every one of the 286 is offered by a "job in a town" giver** (161 givers, all `role: <Job>@<town>`), so as written
  **none works in a world without those towns' NPCs.** Rebound to stand-in givers, 252 use nothing but vanilla creatures
  and items; 34 also have talk tasks at such NPCs.
- **English only,** in an old-fashioned "thee and thou" voice, with Ultima's town and place names in the text
  (`README.md:58`).
- **Permission:** the handoff note states no licence and no permission to reuse the quests in another mod
  (`NOMAD-QUESTS\VALtima Quests Handoff for Wu'Barrk.md`). The importer records that the author gave them personally "for
  VALtima" and adds an in-game credit (`tools\quest-import\import-community-quests.py:48-54, 199-216`). The same note says
  the author and the owner make mods together as one studio, so the ask is a short one; it is still the owner's to make, and
  the leave given was for that project by name.
- The note of 2026-10-11 says "Nothing has been loaded in game yet" (handoff, line 34).

## 12. What this changes

1. **Bringing the old quest engine over is a port, not a rewrite.** About 11,400 lines would come (the core without the
   importer, and the game-facing files), about 5,700 stay behind (the importer, its plain windows), and four seams are
   rewritten: the wire (onto this mod's per-connection channel), the settings, the party hook, and the windows' link (the
   exported windows already read its two documents, version 1). Its 81 tests come with it. It adds one outside package,
   YamlDotNet.
2. **This mod's groundwork fits it.** `IQuestBook` is the shape of what `QuestEngine` plus the store offer; the test book
   would be replaced by an adapter over the engine; the channel and the player key stay as built.
3. **Givers need no art:** the bound-giver stand-in exists.
4. **Kill quests have a working, bounded answer** already written, with one known hole (a live creature can be reported).
5. **Treasure maps are a second port with one real hole:** where the spots come from.
6. **The 286 quests are not ready to ship in another mod:** permission, givers, the Ultima names, and nine languages.

---

# Part 3: Peons & Peasants as the quest givers (read 2026-12-13)

The owner's answer to q06 was "the old townsfolk", with the note "Peons and Peasant mod": the givers are the people of his
own released mod, Peons & Peasants. Sources are paths inside the lead's reference copy,
`..\_ref-PeonsPeasants-2026-12-13\` (60 files; read only, never built in place). By reading; nothing was run.

## 13. What a Peons & Peasants person is

- **A town NPC that stands at its post or walks about:** a clone of Haldor's or Hildir's body, not a Character; nothing hits
  it or targets it (`Npcs\PeonsNpc.cs:7-10`). Plugin id `wubarrk.peonspeasants`, version 0.1.1 released on three stores
  (`Plugin.cs:20`; `STATUS.md:3-6`).
- **Its whole identity is its ZDO:** a stable id unique in the world (`harbourtown.towncrier`, `placed.3`), a name, a title,
  a ROLE (`Baker`, `TownCrier`), a TOWN id, a body (`Npcs\NpcKeys.cs:13-21`). The same person on every client and after
  every restart.
- **The server makes them, as data only:** a persistent ZDO written when a zone is generated, never an instantiated object;
  clients build the person from the ZDO when they come near (`Npcs\NpcSeeder.cs:3-5`). Behaviour (greeting, turning the
  head, the speech bubble) runs on each client by itself (`Npcs\PeonsNpc.cs:12-14`).
- **Two ways a person comes to exist:**
  1. from a world's NPC file, `peonspeasants-npcs.json`, which a world takes only while it is new (`README.src.md:45-46`);
  2. **placed by hand by an admin, in any world,** with a console command (`pp_here <role>`, `pp_place ...`) or an Infinity
     Hammer tool; the server alone decides, and keeps them in `peonspeasants-placed.json` in the world's folder
     (`Npcs\PlaceCommands.cs:6-20`; `Npcs\PlacedPeople.cs:6-13`). A placed person gets the town its spot lies in, or none
     (`Npcs\PlacedPeople.cs:109`).
- **Settings:** ServerSync, locked, `ModRequired = false` (`PeonsSync.cs:14-20`).

## 14. It already has the surface a quest mod needs

`PeonsPeasants.PeonsNpcs` is a public static class written for exactly this ("a quest mod, a bank, a reputation system":
`Npcs\PeonsNpcs.cs:40-49`), documented on its store page (`README.src.md:210-220`), and present in the released 0.1.1:

| Member | Side | What a quest mod does with it |
|:--|:--|:--|
| `InteractHandler` (`Func<NpcRef, bool, bool>`) | client | takes the use key on a person: return true and open the quest dialog. Asked before the person's shop on E; the shop stays on Shift+E (`:62-66, 188-193`) |
| `Interacted` (event) | client | hears every use-key press on a person (`:56-60`) |
| `UseItemHandler` | client | an item used on a person: a hand-in (`:68-69`) |
| `HoverExtra`, `UseVerb` | client | a line under the name ("Has work for you"); the word after the key ("Talk") (`:71-78`) |
| `MarkerFor` (`Func<string, int>`) | client | 0 none, 1 an offer, 2 ready to hand in, 3 in progress (`:80-81`). **Declared, and nothing in the copied files draws it** (the only other mention is a comment, `Plugin.cs:12`) |
| `All()`, `TryGet(id)` | server | every person of the world, file and placed, even in zones never generated (`:85-103`) |
| `TryGetZdo(id)`, `TryGetPosition(id)` | server | where a person stands now: "the server's way to measure a reach" (`:105-115`) |
| `Near(point, range)` | client | the people this client has around a point (`:119-133`) |

`NpcRef` carries Id, Role, Town, Name, Title, Female, the ZDO id and the position (`:12-38`).

**This is the same seam the old quest code was built against.** VALtimaOnline's quests reached townsfolk through three
delegates (`Quests\Game\Npcs\GiverBinding.cs:8-30` in the other reference folder): the compiled NPC list, a live position,
and "the player pressed E on one". `PeonsNpcs.All()`, `TryGetPosition` and `InteractHandler` are those three. The old quest
files named a giver as a job in a town, `role: TownCrier@britain`, or by NPC id; `NpcRef.Role` and `NpcRef.Town` are what
that matched.

## 15. What follows for the design

1. **No Peons & Peasants release is needed first** for a person to give quests: 0.1.1 has the hooks. The one thing with no
   drawer is the marker above a giver's head.
2. **It can be an optional partner.** The members are plain statics on a public class, so this mod can find them by
   reflection through the plugin id and never compile against that DLL (a method that takes `object` binds to a delegate
   that takes `NpcRef`). With Peons & Peasants absent, the old code's marked-object giver serves.
3. **The server's reach check keeps working:** `TryGetPosition` gives the server a person's place without trusting the client.
4. **Who a quest's giver is has to be decided again.** The 286 quests say "a job in a town", and the towns are Ultima's.
   A placed person has a role, and a town only when the world has towns. By role alone, one Baker would give every town's
   baker quests.
5. **Two mods on one server is a joint test** (Order of Ops step 7): Peons & Peasants from its packed zip, this mod's build.
