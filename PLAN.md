# QuestyMcTreasureface: the first version, as ordered milestones

Written 2026-12-13 from the owner's twelve saved answers (read back from the decisions page's database: 11 by button, the
name by note, 0 open of 12) and the three parts of `SURVEY.md`. Each milestone builds, and is tested, on its own; each ends
with the chain script (`tools\gate-run.ps1`) passing for what exists by then. Sizes are lines of the old code that come
over; they are counts, not promises of time.

**Stale when:** an answer on the follow-up page (Peons & Peasants) or the lead's open question to the owner (generated
quests) lands, or a milestone finds the old code does not do what `SURVEY.md` says it does (everything there is by reading).

## What his answers decided

| Question | Answer | What it means here |
|:--|:--|:--|
| q01 name | "QuestyMcTreasureface" (a note) | done: `ModInfo.cs`. The folder keeps its old name for now |
| q02 where quests come from | generated from the world; and, asked by the lead how that sits beside q03 and q08, "Both in the first version" (his words in the lead's pop-up, relayed; not on a page). Page 3: daily three, a new notice board, coins and a chance of a treasure map, the world's progress, a third journal tab | milestones 8 and 8a |
| q03 the server half | bring the old engine over, with the quest-file reader rewritten (no YamlDotNet) | milestones 1 to 3 |
| q04 treasure maps | in the first version | milestone 5 |
| q05 what it must do | what the old engine ran: talk, kill, bring items; chains, repeats, time limits, reward choices | milestones 1 to 3 |
| q06 givers | Peons & Peasants' people; page 2: optional with marked objects as the fallback, by job and quest set, that mod draws the mark | milestone 4 |
| q07 kills | the old way, and the server waits to see the creature gone | milestone 3 |
| q08 shipped quests | the 286 community quests, reworked | milestone 6, **after the author's leave** |
| q09 who installs | required on both | done: `ModRequired = true` |
| q10 VikingOS | join when present, for 0.13; then, typed in this session and answered in the pop-up: "API replaces the hooks" | milestone 7: `docs\QUESTINGQUEST-API.md`. VikingOS and Peons & Peasants call this mod; it calls nobody |
| q11 the old bridge | keep until the mod's own quests work, then remove | removed at the end of milestone 2 |
| q12 progress | per character | milestone 2: the key becomes platform id plus character id |

## The milestones

### 0. Groundwork (done)

The project, the plugin, ServerSync, the windows behind `IQuestSource`, the per-connection channel, the in-memory test
book, the rigs. Evidence: `STATUS.md`, "Checks".

### 1. The engine, with no game: `Quests\Engine`

- **Comes over:** `Quests\Core` without the importer: 7,679 lines in 39 files (model, rules, store, the wire's message
  classes, the two documents, the validator).
- **Rewritten (q03):** the quest-file reader. Today it walks a YamlDotNet node tree by hand through one strict wrapper
  (`YamlReader.cs`, 401 lines) that `QuestParser.cs` (935 lines) and `CatalogCompiler.cs` (448 lines) read from. The plan is
  to keep the wrapper's own surface and put JSON under it (Newtonsoft's tokens carry line and column, and the game ships
  Newtonsoft), so the parser above it changes little. Quest files become `.json`.
- **A converter,** YAML to JSON, as a tool outside the mod (it may use YamlDotNet; the mod does not): for the 286 quests
  and the old tests' fixtures.
- **Its tests come too:** the old harness's 81 methods join `tools\quest-offline`. The 16 reader tests are redone for JSON.
- **Done when:** the offline checks pass against the built DLL with the old counts restated (reader, validator, rules,
  store, wire, documents), and the build, the reference checks and the translation checker still pass.
- **Nothing a player sees changes.** The test book stays in force.

### 2. The engine behind the channel: real quests, end to end

- `EngineQuestBook`, an `IQuestBook` over the engine and its store, replaces the test book as the server's book. The test
  book stays as a fixture for the rigs.
- **The player key (q12):** platform id from the connection, plus the character id read from that peer's own character
  ZDO. A request before the character is known is answered "not ready".
- **The channel grows** by the messages the old wire had and the test book did not need: the two-step hand-in (take,
  taken), numbered rewards (grant, ack), notices, denials, markers. Still one method each way on the connection; still no
  sender in any packet.
- **The player's pack:** the old `QuestInventory` (hand-in, grants) with plain inventory in place of `PackReach`.
- **Saving:** `<world>.questmod.json` beside the world's save, the old store's safe writing, flushed with every world save
  and at shutdown.
- **The catalog to clients** through ServerSync (a locked synced value), as before.
- **Settings:** the old 15, server-owned through `QuestConfig`, except the two that are about one screen.
- **Admin commands:** the old `vq` set under this mod's `quest` name, run where the server is.
- **Givers for now:** the old marked-object giver (an admin looks at a placed object and types a command).
- **Tests:** the server smoke runs a whole quest from a JSON file on stand-in connections; the client autotest's phase Q
  runs the same quest in a real client; and **the two-player rig is written here** (`run-mp.ps1`, copied from Njord's):
  the first real client against a real server, the server refusing a claim. That is hard rule 3's own evidence.
- **Carried from milestone 1's hand-over** (`W9-m1-engine-HANDOVER.md` in the shared notes): the engine's player-visible English
  literals become 9L tokens before any reaches a player; `quest-sets.json` stays OUT of the quest folder (the loader reads
  every `*.json` under it); this mod's own save keys replace the old `valtima.q1.*` named in two state files' comments;
  several documents in one quest file is now an error (the converter splits them); and the old harness's 49 mutation
  checks get a `.ps1` driver for the same Python, since the Linux script could not run here.
- **Then (q11):** the VALtima bridge is removed. **Done 2026-12-13** (`Quests\ValtimaQuestBridge.cs` and `Quests\ValtimaQuestSource.cs` deleted, `IQuestSource.cs` and the docs updated; `DESIGN-CHECK.tsv` D4.3 is kept as a dated `#` line).

### 3. Kills (q07)

**Written 2026-12-13, not yet run in a game.** What was built: the server's own check of the creature (`Quests\Server\KillRules.cs`: pure
decisions; `KillGame.cs`: the death hook, the destroy event, the ZDO reads), `QuestRequest.Kill = 13` on the existing channel (protocol stays 2),
two server-owned settings (`Kill Credit Range`, `Kill Wait Seconds`), `ServeRules.KillsAreCredited = true` (the boars quest is on), and 20 offline
checks (`tools\quest-offline\KillTests.cs`, group X). Two differences from the line below: the server reads WHO HIT the creature from its own copy
of the creature (vanilla's per-player flags on its ZDO) instead of trusting the report's list, and only the reporter's own "I hit it" is taken from
the report; and the party hook is a `Func` on `KillRegistry` that nothing sets (default: the player alone). Still to do: the two-player rig's
kill cases and the client autotest's kill phase (both need a game).

- The old death hook and kill report, over the channel. The server's checks as they were (its own copy of the creature,
  the right kind, the reporter owns it or is near, once per creature, a rate cap), and **one more: the kill is counted only
  once the server has seen the creature go.** A report for a creature that is still there waits a few seconds and is then
  dropped.
- Credit to every attacker nearby; the party hook stays, with "the player alone" as its default.
- **Tests:** the old kill-credit tests offline; a spawned creature killed in the client autotest; in the two-player rig, a
  report for a live creature, and a report by a player nowhere near, both refused.

### 4. Givers: Peons & Peasants townsfolk by job and quest set, marked objects as the fallback (q06, page 2)

**Settled again 2026-12-13, not to be reopened:** the owner raised making Peons & Peasants a hard dependency; reminded of
his page-2 answer, he chose "Keep optional" in the lead's pop-up (relayed by the lead, not on a page). So: no `BepInDependency`
and no manifest dependency on Peons & Peasants; the quest mod runs alone with admin-bound givers and the notice board, and that
path stays a real, tested way to run; the store page RECOMMENDS Peons & Peasants and does not require it.

The owner's answers on page 2 (3 of 3, read back): Peons & Peasants is optional, with the marked object as the fallback
(f01); that mod draws the mark above a giver's head in its own 0.1.2 (f02); a quest's giver is a job in a quest set, and
an admin maps sets to towns or areas in a small file (f03). The design is `docs\GIVERS-DESIGN.md`.

**Written 2026-12-13, not yet run in a game** (worktree branch `worktree-agent-aea92fe50dc869a8c`). Built: the giver half of `QuestingQuestAPI` (`Has("givers")`, `"marks"`, `"quests"`, `"outside-tasks"`),
the quest sets mapping (`Server\QuestSets.cs`, `quest-sets.json` beside the quest folder, the shipped `quest-sets.example.json`, the admin command `quest_sets`; placeholder set names `set01`..),
the server's reach check (setting `Giver Range`, default 8 m), the marks table over the channel (server frame kind 20, protocol stays 2), marked objects as givers (use key and hover line,
`Quests\Client\GiverObjects.cs`), the quest events, and quests other mods register with their "outside" task. Offline: group N, 27 checks. Needs a game: the ZDO reads, the
object patches, the real Peons & Peasants 0.1.2, drawn marks. What each member does and who decides: `docs\QUESTINGQUEST-API.md` section 13.

- **Peons & Peasants plugs itself in through QuestingQuestAPI** (the owner's "API replaces the hooks", 2026-12-13;
  `docs\QUESTINGQUEST-API.md`): on the server it registers its people as givers; on a client its own interaction calls
  `Talk`, its hover text reads `HoverLine` and `UseVerb`, and the marks it draws read `MarkFor`. This mod builds that half
  of the API and reaches into no other mod. The earlier design (this mod reading `PeonsNpcs` by reflection) is superseded.
- **Quest sets:** the 15 town folders become 15 sets; their names replace the Ultima town names and are the owner's, on
  the names review page of milestone 6. A quest says `Baker@<set>`, in the old files' own form, so the engine is unchanged.
- **The mapping file** `quest-sets.json`: sets to Peons & Peasants towns, to areas, and an optional "elsewhere"; server-owned;
  read with the quest files; an example shipped. A person placed by hand with only a job belongs to the area they stand
  in, else to "elsewhere", else to no set.
- **No mapping, or a wrong one (changed 2026-12-14, the owner: "i want it to work out of the box"):** an unmapped set is OPEN: every giver whose job a quest of it names offers it, wherever they
  stand; the mapping (file or registered areas) only narrows a set; one plain log line; `quest sets` lists what is mapped, which sets are open and which jobs each set still lacks; a mistake
  switches off one entry, not the file.
- **Marked objects** are built and tested as givers in their own right (they come with milestone 2).
- **The townsfolk half now waits for Peons & Peasants 0.1.2.** With the API replacing the hooks, 0.1.1 calls nothing, so
  with it only marked objects give quests; a townsperson gives one once 0.1.2 ships the calls. This mod's own half (the
  giver API, the set mapping, marked objects) waits on nobody and is tested against a stand-in caller. Who changes and
  publishes Peons & Peasants is the lead's to arrange; it is not this repository.
- **Tests:** offline, the mapping rules and every validator message; a joint test (Order of Ops step 7) with Peons &
  Peasants 0.1.1 from its packed zip on one headless server; the client autotest, with a townsperson and with a marked
  object. Until those run, everything about Peons & Peasants is by reading, and drawn marks are NOT ASSESSED until 0.1.2.

### 5. Treasure maps (q04)

- **Comes over:** `TreasureMaps`, 3,325 lines. The old sender check (`RpcGuard`, which was not copied) is not needed: the
  channel already gives the server the connection.
- **New code, the one real hole:** where to dig. The old spots came from a file built for VALtimaOnline's world. The
  server must now choose a spot from the world itself: in the right biome for the map's level, on dry ground that is not
  steep, away from the start, away from players' buildings. The world generator answers biome and height for any point
  without loading it, so a server can do this alone. **This needs a short design note and its own offline checks before it
  is built;** nothing like it exists in the old code.
- **Changed:** its 14 settings become server-owned (hard rule 4); its words become tokens in ten languages (9L); its kill
  report is milestone 3's, already checked.
- **Tests:** the old code had no offline tests for treasure, only an in-game self-test. New offline checks for the rules
  and the spot chooser; a smoke line; a client phase that reads a map, digs, and opens the chest; the two-player rig for
  "only the digger and their party may open it".
- **Art:** none. The maps and chests are the game's own, reused.

### 6. The 286 community quests, reworked (q08; waits for the author's leave)

**Nothing of the author's is shipped, converted into the mod's folders or translated until the owner says his leave is
given for this mod.** The ask is the owner's to send; a short text for it is at the end of this file.

When it is given:

1. **Convert** the 32 files to the new JSON with milestone 1's converter; the old test that loads all 286 is restated.
2. **Givers** change to what the follow-up page decides.
3. **The Ultima names come out.** A script lists every Ultima town, place and character name found in the texts; each is
   a decision (a new name, or a rewrite of the sentence), so the list goes to the owner on a review page before any text
   is changed. The thee-and-thou voice is the author's and stays unless he says otherwise.
   **The starter set no longer carries Ultima names (2026-12-13, owner's decision d05):** the three starter quests are rewritten in our own
   words with our own names (Meadowstead; the Herald, the Huntmaster, the Tanner), and the engine's Felucca/Trammel town rule and the other
   Ultima names in shipped code are gone. What this item still covers is the 286 old quests, not the starter set.
4. **Ten languages.** 286 quests, each with a title and up to four texts and its objectives' labels: about 2,574 quest
   translations for nine languages.
   - **A design change it forces:** quest text is sent by the server, and players on one server speak different languages.
     The client will say its language when it says hello, and the server builds that player's documents from that
     language's texts. Creature and item names are not translated at all: the client already has the game's own words.
   - **How it is done:** per language, in batches by quest file, by translator subagents given the English, the 9L recipe's
     rules and the game's own terms (the method the 9L recipe records for Njord and Better Continents).
   - **How it is checked, by a script:** every quest and every field present in all ten languages; no text left in
     English by accident; no Ultima name from the list left; nothing that reads as a missing token; lengths within reason.
   - **NOT ASSESSED, and said on the store page:** whether any translation is good. They are machine translations; no
     native speaker has read them; an old-fashioned English voice does not carry into nine languages, and nobody here can
     judge what it became.

### 7. QuestingQuestAPI, the client half (q10, and the owner's "API replaces the hooks")

The owner chose on 2026-12-13 that everything between this mod and others goes through one public API that the others
call: `docs\QUESTINGQUEST-API.md`. This mod calls nobody. This milestone builds what VikingOS needs from it: reading the
journal and the dialog, the journal toggle for a rune, and the pinned quests measured and drawn for a host that has
claimed them. The API is for any mod, the studio's or a stranger's: section 7 of the design lets a mod bring its own quests and count a
task only it can see, section 8 makes it fit for a public mod (a copy-in client file, feature words, a frozen contract the
rig checks), and section 9 says who depends on whom and the matrix every release is tested against. The server half for
outside quests comes with milestone 2; its "outside" task kind was added on the owner's words about outside quests, not on
q05. **The contract is a DRAFT until frozen:** both partner workers answer through the lead, this session says the member list
is final, the list is written from the built DLL into the repository and the rig checks every build against it, and a packed
DLL with its sha256 goes to the lead for the partners' mirror rows. This client half needs only the windows and the readout that exist today, so **it can be built first**, and it gives the
VikingOS worker a real DLL to test against. Tested offline and in the client rig against a stand-in host; the joint check
with the real VikingOS 0.13 is NOT ASSESSED until that build exists. The earlier design (this mod calling `VikingRunes`
and `VikingWidgets`) is superseded.

### 8. Generated quests (q02, page 3): bounties and errands from the world

The owner's answers on page 3 (5 of 5, read back): three offers per board, new each game day (g01); given at a NEW notice
board with its own model, which admins place (g02); they pay coins and a small chance of a treasure map (g03); they follow
the world's progress (g04); they have their own third tab in the journal (g05). The design and what each answer changes:
`docs\GENERATOR-DESIGN.md`.

- **Needs:** milestone 2 (the engine), 3 (kills), and now **5 (treasure maps), for its pay**.
- **First thing built:** a dump of what a running server really sees of its spawn lists and drops, checked against the
  exported data. That the lists can be read on a headless server as the bundle shows them is NOT ASSESSED.
- **The map reward** is made by milestone 5's server code and reaches the player by the same numbered receipt as any
  reward. The chance, the coin limit and the limit on maps are server-owned and counted per character across all boards.
- **The third tab** keeps the journal inside the Menus schema: checked by the rig at 1920 x 1080 and at a smaller screen,
  with the tab row measured in ten languages.
- **Built and tested against an admin-marked object** as the board, so it does not wait on the art.
- **Tests:** in the design note, section 8, plus: the map limit holds across two boards; a map from a bounty opens like a
  dropped one.

### 8a. The notice board's art (g02): the owner's four steps, beside the code

`art\ASSETS.md`, ASSET-001. A spec card, then three takes of the SHAPE on a review page (flat colours, a 1.8 m figure, the
measured audit), his pick, then textures and a final-look page, his pick, and only then a bundle. Nothing is baked or
wired before the final look is approved. It runs beside milestones 1 to 8 and blocks none of them: the board swaps in for
the marked object when its final look is approved. Admins place it with a command; the server decides; players never
build or damage it.

**Baked and wired 2026-12-14** (both looks approved 2026-12-13): the bundle is embedded in the DLL; `quest_board_place` and
`quest_board_remove`; and, on the owner's word that day ("make sure the piece is proper in the build menu too", "Admins only"),
a hammer piece only admins see, at no cost. Shown offline (NB1 to NB11); the game run is phase B and shot 05 (DESIGN-CHECK D12.9).

### 9. The release

Store page (README schema v4.1, shots on a review page), an icon (the owner's art review), the package and its fold, the
whole chain with the screen steps, the design check with no broken row, the release gate.

## Next version (decided 2026-12-14)

The owner, relayed by the lead: "most of the questie suggestions should to-do for next version". So the first release ships with what is
built today (the recommended answer on every card of the questions page "givers and treasure maps, 13 questions",
https://claude.ai/artifact/AWveZx5iQ2LDmGt3eQELoC, slug 4d0fe0fc-aedd-48f4-8bec-fff0f44a07bb), and the alternatives below are for the
next version. The page stays up: a card he answers differently there overrides the built answer for THIS release ("most", not all), so
the page is read back before the release and only saved answers are acted on. 0 answers saved on 2026-12-14.

| Card | Built (ships) | Alternatives for the next version |
|:--|:--|:--|
| g01 mark over a talk target | the "ready" mark | the offer mark; a fourth mark of its own |
| g02 in-progress counts as work | yes | no: only an offer or a hand-in counts |
| g03 other mods' quest rewards | coins only, up to the server's ceiling | coins and items with a cap; coins, items and skill XP, each capped |
| g04 progress on a finished outside task | answers false | answers true (heard, nothing moved) |
| g05 a player too far from a giver | silent | a "Come closer." line in ten languages |
| g06 a mark over admin-bound objects | none, the hover line is enough | this mod draws a mark (new art, on a review page) |
| g07 how reach is measured | on the ground | in three dimensions |
| t01 who gets a map from a kill | one roll per kill, to one random credited player | a roll for every credited player |
| t02 trading maps | a map works only for its finder | a map works for whoever holds it |
| t03 no dig spot exists | no map falls | a lower level's map; coins worth the map |
| t04 the chest over a dug pit | answered by the first game test: the chest stood 1.68 m above its dug hole (client run 20261214-004314, T5c); now placed at the live ground (0.1.0); the owner chose the vanilla buried chest (2026-12-14): there at once, half sunk in that ground, no rise | none left: answered |
| t05 clearances (start, buildings) | 250 m and 150 m (Swamp: 0.3 m above water) | 500 m and 300 m; 150 m and 75 m |
| t06 treasure needs the real quest book | yes | treasure on its own ledger, whatever the book |

Also for the next version, seen on the store pictures (shots page "store page pictures (final)", 2026-12-14) and left as they are for
0.1.0 by the owner's word, relayed by the lead ("Leave 03's English quest texts and 05's two hover lines as they are: put them on the
next-version list"):

| Seen | Ships as | For the next version |
|:--|:--|:--|
| shot 03, the dialog in German | the quest's own texts and its reward item's name ("Coins") stay English: the admin writes them in one language | per-language quest texts in the quest files (a `text` block per language, English the fallback), and the reward item's name from the game's own localisation |
| shot 05, a sign bound as a giver | its hover offers two lines on the same key: "[E] Use" (the sign's own) and "[E] Quests" (this mod's) | one line: the giver's line replaces the object's own when it is bound, or a second key for quests |

## The order, and what waits on whom

`1 -> 2 -> 3`, then `5` (treasure maps, which milestone 8 now needs for its pay) and `4` in either order, then `8`, `6`, `9`. `7` (VikingOS) and `8a` (the board's art) run beside the rest and block nothing. `6` moves to wherever the author's leave lands: nothing else needs it.

| Waits on | Milestone |
|:--|:--|
| nobody | 1, 2, 3, 5 |
| nobody (page 2 is answered); the set names wait on the names review page of milestone 6 | 4 |
| the author's leave, which the owner asks for | 6 |
| nobody, to build and test against a stand-in host; VikingOS 0.13's real build, for the joint check | 7 |
| nobody (page 3 is answered); the owner's two art approvals | 8; 8a |

## The ask the owner can send to the quests' author

> The quests you wrote for VALtimaOnline: that mod is not going on, and I am moving its quest system into a new mod of
> ours, QuestyMcTreasureface. I would like to ship your 286 quests with it. They would be changed in three ways: the
> givers become Peons & Peasants townsfolk instead of Britannia's, the Ultima town and place names come out, and the text
> is machine-translated into nine languages beside your English. Your credit stays on every quest, in game and on the
> store page. Are you happy for them to be used this way? If you want to see the renamed texts or the name list first,
> say so and I will send it.

## What is NOT ASSESSED about this plan

- **Every size and every "comes over" is by reading.** Nothing of the old code has been compiled or run here.
- **The old engine never ran in a game under its own tests** ("No Valheim, no Unity, no network"); its game-facing 3,750
  lines were covered only by an in-game self-test.
- **The old handoff note says "Nothing has been loaded in game yet"** about the 286 quests.
- **The treasure dig-spot chooser does not exist.**
- **Peons & Peasants' hooks are read, not called:** its own status says 0.1.1's multiplayer was not assessed.
