# Changelog

## [0.1.1] - 2026-12-14

- Fix: once a quest set was mapped (by an area another mod registered with `RegisterAreas`, or by a `quest-sets.json` area), a giver bound with `quest_bind` or `quest_bindzdo` with no town
  (`-`) offered that set nowhere, not even standing inside the circle. A marked object bound with no town now counts as standing in the area its place falls in, as a registered person does
  (where its object stands now when that is loaded, else where it was bound), and follows the areas when they are registered, replaced or cleared. A giver bound to an explicit town keeps that
  town: the admin's binding wins. A set nothing maps stays open to every giver of its jobs, as before. Found by TerritorySmellatory's client run; checked offline (N36 to N40) and shown in a real game with TerritorySmellatory 0.7.3 (22 of 22).
- README: the page now says Peons & Peasants 0.1.2 and VikingOS 0.13.0 call the API and were tested with this version (it still said they were not released).

## [0.1.0] - 2026-12-14

- Quests work out of the box, with no `quest-sets.json` (the owner, 2026-12-14: "i want it to work out of the box"). A quest set that no `quest-sets.json` entry and no registered area maps is
  now offered by every giver whose job a quest of that set names, wherever they stand (a Peons & Peasants townsperson of that job, or an object bound with `quest_bind <id> <job>`); it used
  to be offered by nobody until an admin mapped it. `quest-sets.json` is optional and only narrows: a mapped set is offered only inside its towns and areas, as before, and a giver whose job no quest
  names offers nothing. The three starter quests (the Herald, the Huntmaster and the Tanner of Meadowstead) therefore work on a world you already play with no file. The server's log line says which
  sets are open, the admin command `quest_sets` lists them, and a quest-sets.json that cannot be read now means every set is open (it used to mean none was offered).
- A new member for TerritorySmellatory, `QuestingQuestAPI.RegisterAreas(string owner, string areasJson)` (server only; the contract grows from 45 to 46 lines, `ApiVersion` stays 1, and
  `Has("areas")` is true): another mod registers circles on the ground that belong to quest sets, `{"format":1,"areas":[{"set","name","x","z","radius"}]}`. A registered area maps its set as an
  `area` entry of `quest-sets.json` does; a second call from the same owner replaces that owner's areas and `"[]"` clears them; where the file maps the same set the file's entries win;
  a call from a client answers false and changes nothing, and a document with any mistake is refused whole and leaves the owner's old areas. `quest_sets` also lists the registered areas with their
  owner. Written 2026-12-14; checked offline (N28 to N35); not yet run in a game.

- The notice board: the mod's own carved, tar-dark board (the owner's approved model, take B and treatment 23) is a quest giver. An admin places it with
  `quest_board_place <giver id> [role] [town] [name...]` (in front of the admin, facing them; the server checks its admin list) or builds it from the hammer's menu, where only an
  admin sees it, at no cost; one built from the menu is the giver `noticeboard.<number>` with the job Board until an admin rebinds it with `quest_bind`. Its name, the use key and what
  it has for you show under the crosshair, the use key opens its window, and quests are taken and handed in there. `quest_board_remove` takes the board you look at away. No player can
  take it down or damage it, and a board someone who is not an admin puts up is removed by the server and never becomes a giver. Its name, description and the two commands' answers are
  in all ten languages.

- Fix: a collect step ("bring five deer hides") always read 0 of N and the Complete button never opened, whatever the player carried. The server cannot see a player's pack, so it writes no count
  for a collect step; the client now counts its own pack into the step (journal, pinned panel, giver's window and the API's two documents) and refreshes it a few times a second. Display and the
  button only: the hand-in is still the server's two-step take. The documents' collect steps gain three additive fields, `item`, `quality` and (when exact) `exact`, which say what to count; a
  reader that does not know them ignores them. No member of the API contract changed.
- Fix: the journal's "Given by" line showed the giver's raw id ("meadowstead.huntmaster") where the dialog showed "Brann the Huntmaster". The server now keeps the giver's name beside the
  quest when it is taken (an optional `giverName` in the save; a save without it still reads) and writes that name in the journal's `giver.name`, falling back to the quest files' giver
  (its name or role) and never to an id; the client's reader also drops a name that is only the id, and the window then says "Giver unknown" (new 9L token `qst_given_by_unknown`).
- Fix: a collect-only quest said "Ready - hand in" (journal tag, pinned panel, the dialog's "Ready to hand in") while its counted step read "2/5", because the server settles collect steps at
  the hand-in. The client now also judges the state from the counts it filled: a quest the server calls ready with a short collect step is shown in progress (journal `active`, dialog `progress`) and
  is ready again as the pack fills. Nothing is sent; the server still decides at the hand-in.
- Fix: the mark over the hand-in person said "ready" (and the hover line "Quest ready to hand in", the use key "Hand in") while the collect step read "2/5". `MarkFor`, `HoverLine` and `UseVerb` now show in progress
  while the counted journal proves no quest the player holds can truly be handed in (every quest the server called ready is a collect quest the count lowered, no quest has an undone talk step, no step is unreadable),
  and `MarksChanged` fires when the pack moves that. A mark is never raised, offer, none and in progress are untouched, and with no journal the server's mark stands. No member of the API contract changed.
- Kills (owner's answer q07, "the old way plus the server waits to see the creature gone"): the server credits kills. A creature's owner
  reports its death; the server checks it against its own copy of the creature and counts it only once it has seen the creature go, for
  every connected player the server places within range of the death, hit or not (the owner's "radius from death", like BlightedHeart). The starter set's boars quest is now on. Two new server-owned settings:
  `Kill Credit Range` (100 m: every player within it of the death is credited, hit or not, as BlightedHeart does) and `Kill Wait Seconds` (8 s).
- The three starter quests are rewritten in our own words, with our own place and giver names (the town Meadowstead; the Herald, the Huntmaster and the Tanner), by the owner's decision (2026-12-13, d05); no Ultima-derived name is left in what ships. The old two-copies-of-every-town rule is removed from the engine.
- The old VALtimaOnline bridge is removed (owner's answer q11): the mod's own channel is the only quest source.
- Windows: a window that has shut no longer leaves its tooltip to the next window while the pointer stays where it was
  (Menus schema rule 7, as amended 2026-12-13: the one global tooltip string is cleared first in each window's own pass).
- Givers (milestone 4): an object an admin marks with `quest_bind` opens its quest window on the use key, and a line under it says what it has for the player
  (work to take, a quest ready to hand in, a quest under way, or a quest that sent the player there). A quest names its giver as a job in a quest set (`Job@set`);
  `quest-sets.json` (beside the quest folder, with `quest-sets.example.json` written beside it) maps the people other mods register to sets, and the admin command
  `quest_sets` lists what is mapped, which jobs a set lacks and every mistake in the file. The server refuses a window, an accept or a hand-in from a player who is
  not within `Giver Range` (8 m, 3 to 30) of the giver, by its own place for both. Four new server-owned settings: `Giver Range`, `Outside Quests`, `Outside Quest Coin Ceiling`
  (1,000 coins) and `Outside Quest Owners Off`.
- The API's giver half and outside quests are real (milestone 4): a mod registers its people (`RegisterGivers`, `GiversChanged`) and its own quests (`RegisterQuests`,
  `UnregisterQuests`, `QuestsChanged`, with an `outside` task counted by `ReportProgress`), reads the marks and lines for its givers (`Talk`, `HasWork`, `MarkFor`,
  `HoverLine`, `UseVerb`, `MarksChanged`) and hears `QuestAccepted`, `QuestCompleted` and `QuestAbandoned`. A registered quest goes through the same validator as a file,
  carries its owner's prefix and pays coins only, up to the ceiling. `Has` answers true for journal, pinned, givers, marks, quests and outside-tasks. The 45 lines of the
  contract are unchanged. Peons & Peasants does not call it yet, so its townsfolk do not give quests in this version.
- The treasure chest is the game's own buried chest, there at once (the owner's decision, 2026-12-14, "vanilla buried chest"; it had risen out of the ground over eight seconds): the server puts it
  into the ground at the dug spot on the live ground, half sunk (its foot 0.40 m under the ground, about half its body) and leaning 15.6 degrees as the prefab `TreasureChest_meadows_buried` does,
  and the game's loot-spawn effect (`vfx_lootspawn`, `sfx_lootspawn`, `sfx_secretfound`, the ones its own LootSpawner makes) plays when it appears. The Meadows chest is made from that prefab; the other
  six levels keep their biome's chest, set into the ground the same way. The guardians come two seconds after the chest (they came after the eight-second rise). The server's rules for opening are
  unchanged (the digger and party only, not while a guardian lives, once); the refusal "the chest is still rising" and its words are gone, and the line said at the last blow now reads
  "You dug up a buried chest!" in all ten languages.
- Treasure maps (milestone 5): a creature the server saw die now and then drops a map to one of the players credited for it (a boss one level higher); the server chooses the
  spot from the world itself (the biome of the map's level, dry and not steep ground, clear of the start, of players' buildings and of the world's own places); reading the
  map pins the spot on the player's map; a run of blows with a pickaxe or a hoe, counted only where the server places the player, digs up a chest with guardians; only the one who
  dug it opens it, once, and the loot (coins, gems, the biome's materials, meads, crafting idols) comes as a numbered grant and grows with the level. One dig for each map. Seven levels.
  Fourteen new server-owned settings and two personal ones (`Open Map When Read`, `Pin Icon`), the admin commands `quest_treasure` and its `_give`, `_chest`, `_guards`,
  `_clear`, `_status`, `_spots` and `_unlock`, its own save file beside the world, and ten languages for every word. Built and tested offline; not yet run in a game.
