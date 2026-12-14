<!-- README schema v4.1 -->
<!--
  SOURCE of the store README (README schema v4.1, written 2026-12-13 for 0.1.0, the first version (the owner chose 0.1.0 on 2026-12-14)). Edit THIS file, then forge the store page:
    python -X utf8 ..\libs-Tools\readme-forge\forge_readme.py README.src.md HexiumDist\README.md --schema 4
  Never edit HexiumDist/README.md. The pictures are recorded in screenshots/shots.json: at the time of writing NONE is taken (the file
  says "planned" on each), so the forge refuses to write the page until the client autotest has taken them on the release build and the
  owner has approved each on a review page.
  What this page may claim is what the code does TODAY (DESIGN.md, DESIGN-CHECK.tsv, PLAN.md milestones 1 to 5; milestones 4 and 5 are built and
  tested offline, and have not run in a game yet). Planned and unbuilt: the Peons & Peasants townsfolk as givers (waits on that mod's next
  version calling the API), the 286 community quests (6, waits on the author's leave: NOT in this version and not named as included), the VikingOS
  and Peons & Peasants halves of the API (7), generated bounties and the notice board (8). They appear below only in "NOT YET", as planned.
  Every number the page quotes from the code comes through {{gen ...}} (readme_gen.py reads Configuration/QuestConfig*.cs and a few constants); the
  offline line G3 fails until every setting of QuestConfig*.cs is on the page as {{key ...}}. The starter quests' and givers' names are another
  hand's work: leave them as they are written.
-->
# 📜 QuestyMcTreasureface

{{rune ᚱ | QUESTYMCTREASUREFACE | QUESTS THAT KEEP THEIR WORD | 2f6f5e}}
{{badge VERSION | {{version}} | 8b1e1e}}
{{badge CLIENT + SERVER | REQUIRED ON BOTH | 1f4e79}}

| 📜 **Files** | 📖 **J** | 🌍 **10** | 🔒 **Server** |
|:-:|:-:|:-:|:-:|
| quests an admin writes as plain text | opens your journal | languages for every window | counts every kill and every hand-in |

> *The board had a dozen notices pinned to it, each with a wax seal, and a Viking in a very good helmet was reading them all aloud to nobody. "Five boars," he said. "Five deer hides. A word to carry to the hunting lodge. And every one of them pays." He patted the sack at his back. It jingled.*

### Take a quest, pin it to your screen, hand it in, get paid.

A giver offers you quests. You take one, and it goes in your **journal**. Tick it and it is **pinned to your screen**, so you can see what is left to do while you are out doing it. When it is done you go back to the giver, hand in what was asked, and the reward arrives.

Quests are plain text files an admin edits, so a server can have any quests it likes. A set of three starter quests comes with the mod. Creatures you kill now and then drop a **treasure map**, and the server keeps the spot it marks. The server keeps every quest and counts every kill, so a quest cannot be faked from a client.

{{shot screenshots/01-pinned-quests-in-the-world.jpg | A hunter in a meadow with two quests pinned in a panel at the right edge of the screen, one with its count part filled | Pinned quests stay on your screen: each one's name, its steps and how far along you are.}}

---

{{rune ᛞ | NEW IN {{version}} | THE FIRST QUESTS | 8b1e1e}}

**This is the first version.** Everything below is new.

| You get | |
|---|---|
| 🧾 **Quests from files an admin edits** | one text file, or many, in a folder on the server. The server reads them again on its own when you save, or when an admin types `quest_reload`. A starter set of three quests (a word to carry, a hunt, a delivery) is written there the first time the server runs |
| 💰 **Hand in what was asked, and be paid** | the giver's window shows what is done and what you will get. Press Complete and the items leave your pack and the reward comes into it: coins, items, skill experience |
| ⚔️ **The server counts the kills** | a creature's death is credited only once the server has seen it gone, to every player within a set distance of it ({{gen kill_range}} unless the server changes it), whether they landed a blow or not |
| 🌍 **Ten languages** | every word the mod draws and says is in English and nine languages, in your game's language. The nine are machine translations, so corrections are welcome |
| 🔒 **Settings the server owns** | which quests the server serves, how kills are credited, how far you may stand from a giver and how the treasure maps work are the server's. The windows' places, your journal key and the pinned quests' look are yours |
| 🔌 **An API for other mods** | a short public door other mods can call to read your journal, draw your pinned quests, bring their own givers and offer quests of their own. It is for mod authors, and nothing shows in the game |

{{shot screenshots/02-hand-in-ready.png | A quest window with five of five deer hides counted, the reward of forty coins shown and a Complete button | A delivery ready to hand in: the five hides are counted and the reward is shown.}}

{{shot screenshots/03-dialog-in-german.png | The quest giver's window with every word in German, an offer with Annehmen and Ablehnen buttons | The same window in German, set by the game's own language.}}

| Also new | |
|---|---|
| 🗺️ **Treasure maps** | a creature now and then drops one. Read it and the spot it marks is pinned on your map; dig there with a pickaxe or a hoe and you dig up a buried chest, half sunk in the ground as the game's own buried chests are, with guardians coming for it a moment later. Only the one who dug it opens it, and the loot grows with the map's level |
| 🪧 **A notice board you open with the use key** | the mod's own carved notice board, which an admin places, is a quest giver: walk up, read the line under its name and press the use key. Any other object an admin marks works the same way. Quests can name a job in a quest set, and you must stand near a giver to deal with it |

{{shot screenshots/04-chest-dug-up.jpg | A treasure chest dug up, half buried in the dug ground, the digger beside it holding a pickaxe | The chest is there the moment the last blow lands, half buried in the ground.}}

{{shot screenshots/05-marked-object-hover.jpg | The carved notice board under the crosshair: its name, the use key, the word Quests and that it has work for you | The notice board under the crosshair: its name, the use key and what it has for you.}}

---

{{rune ᚾ | BEFORE YOU INSTALL | READ THIS | b8860b}}

| | If… | Then… |
|---|---|---|
| 🤝 | you play on a **server** | the server **and every player** need QuestyMcTreasureface at the same version. Anyone without it, or with another version, is refused at the door. |
| 🧍 | you play **single player** or host your own world | your own game is the server: install it as you would for yourself. |
| 🗣️ | you wonder how a giver is **opened** | an admin turns a placed object into a giver; you walk up to it and press the use key, and a line under it says what it has for you. The console command `quest_talk` opens the same window. See "The givers" below. |
| 📂 | you run a **server** and want quests | do nothing: the starter set is written to the server's quest folder the first time. Add your own files beside it. |
| 🧑‍🌾 | you want **townsfolk** to give the quests | Peons & Peasants is recommended, never required. This mod's side is built: a mod can register its people as givers through the API. Peons & Peasants does not yet, so for now an admin marks objects. Not yet. |
| 💾 | you worry about **progress** | it is saved beside the world, per character, and survives a restart. |

---

{{rune ᚹ | I | THE GIVERS | 2f6f5e}}

**A giver is a placed object an admin has named: the mod's own notice board, or any object an admin marks. It tells you what it has for you, and you press the use key on it.**

| An admin | It |
|---|---|
| 🪧 **types `quest_board_place` and a giver's id** | a notice board stands in front of them, facing them, and the server keeps it as that giver |
| 🔨 **builds a notice board from the hammer's menu** | it costs nothing and only admins see it there. The server makes it a giver of its own, `noticeboard.` and a number, with the job Board, so a quest set can name `Board` |
| 👀 **looks at a placed object and types `quest_bind`** | the server keeps it as a giver, with a job and a quest set as the quests name them. The object can be the notice board (to give it another giver), a sign, a statue, a chair |
| 🧹 **looks at a notice board and types `quest_board_remove`** | the board and its giver go |
| 🗑️ **types `quest_unbind`** | the giver goes; the object stays |
| 🗂️ **types `quest_sets`** | the server lists the quest sets its quests use, which are open and which are mapped, which of them have people, which jobs a set still lacks, the areas other mods registered (with their owner), and every mistake in `quest-sets.json` |

| You | It |
|---|---|
| 👀 **look at a marked object that has something for you** | a line under it says what: it has work for you, a quest is ready to hand in, your quest is under way, or your quest sent you here. The word after the use key is Quests, or Hand in when a quest is ready. An object with nothing for you shows nothing of this mod's and keeps its own use |
| 🛡️ **try to take a notice board down** | you cannot: the hammer does not remove it and nothing damages it. A board a player who is not an admin puts up some other way is taken away by the server and is never a giver |
| 🔑 **press the use key** | the giver's window opens. Esc closes it, and you can drag it by any empty part. `quest_talk` and the giver's id opens the same window from the console |
| 📋 **read the list** | one entry for each quest the giver has for you, in one of five states: an offer, in progress, ready to hand in, locked (with the reason) or on cooldown (with the time left) |
| ✅ **press Accept** | the quest goes into your journal. Decline leaves it as it was |

The giver's window shows what the quest says, its steps with a count and a bar, and its rewards. A click only asks the server: the picture changes when the server answers, never before. What the line under the object says is the server's word about you, sent to your game; your game cannot make an object say it has work.

**You must stand near.** Opening a giver's window, taking a quest at it and handing one in all need you to be within {{key Giver Range}} of the giver ({{gen giver_range}} unless the server changes it). The server measures it on the ground from where it places you and where it places the giver. A request from farther is refused, whatever your game says.

{{shot screenshots/06-giver-window-offer.png | The quest giver's window offering a quest with its story, its steps, its reward and Accept and Decline buttons | The giver's window: the story, the steps, the reward, and the two buttons.}}

<details>
<summary>🗂️ <b>Quest sets</b> — which giver gives which quests, and the one small file an admin writes</summary>

A quest names its giver as a job in a quest set, written `Job@set` (the set takes the place a town's name had). A set is only a name that quests and givers share. **Out of the box, with no file at all, every set is open:** the server offers a set's quests at everyone who holds the job it names (a Herald, a Baker, a Tanner), wherever they stand, a townsperson of another mod or a marked object alike. Nothing needs mapping. The starter quests (the Herald, the Huntmaster and the Tanner of Meadowstead) work this way on a world you already play. `quest-sets.json` is optional and only **narrows**: once a set is mapped, only the people inside its towns and areas offer it.

| Who | How they get a set |
|---|---|
| 🪧 **a marked object** | the job it was bound with, in the `quest_bind` command (`quest_bind <id> <job>`; a set after the job is optional). It needs nothing in the file |
| 🧑‍🌾 **a person another mod registers** | the job the other mod gives them. To limit a set to some towns or areas, the admin writes `quest-sets.json`, a small file in the server's config folder, **beside** the `quests` folder (never inside it: every file in that one is read as a quest), or another mod registers areas for a set. An example, `quest-sets.example.json`, is written beside the quests folder when it is first made; copy it |

In `quest-sets.json` an entry gives a set one or more **towns** (the town a registering mod says a person stands in), or one or more **areas** (a circle on the ground, in metres: x, z and a radius, for a world with no towns). An `elsewhere` line names the set of everyone no entry claims. A person is in the first that fits: the entry that names their town, then the smallest area their post lies in, then `elsewhere`, then none, and then they give the quests of the open sets only (the sets nothing maps). The post is where the server's own table says they stand.

```
{ "format": 1, "sets": [ { "set": "set01", "town": "harbourtown" } ], "elsewhere": "set01" }
```

**Nothing is guessed, and nothing is needed.** A set nobody is mapped to is open: everyone who holds the job it names offers it, and the server says which sets are open once when the quests load. A mistake in one entry switches off that entry, not the file, and `quest_sets` says which line and why. The file is read again when it changes, as the quest files are.

</details>

---

{{rune ᚨ | II | THE JOURNAL AND THE PINS | 2f6f5e}}

**Everything you have taken, and what is left of it.**

| You | It |
|---|---|
| 📖 **press J** (or type `quest_journal`) | the journal opens. It lists the quests you are on and, on a second tab, the ones you have finished |
| 🔎 **pick a quest** | its giver, where to hand it in, its story, its steps with counts, its rewards and the time left |
| 📌 **tick a quest** | it is pinned to your screen: its name, up to four steps with counts, and a line for how it stands |
| 🗑️ **abandon a quest** | the button asks a second time before it does anything |

{{shot screenshots/07-the-journal.png | The journal window open on a quest in progress, with its giver, its steps, a bar part filled and its reward | The journal, open on a quest that is on its way.}}

Pins are yours: they are kept with your character and never sent to anyone. Up to eight are drawn, and a last line counts the rest. A quest that is finished, abandoned or failed unpins itself. The panel is not drawn when the HUD is hidden, in the pause menu or on the map. You can drag it while the cursor is free, make it bigger or smaller, and make its panel see-through or solid.

<details>
<summary>🌏 <b>The journal in Japanese</b> — the same window, a different script</summary>

{{shot screenshots/08-journal-in-japanese.png | The journal window with its tabs, buttons and quest details all in Japanese script | The journal in Japanese: the words are the game language's, and they fit.}}

</details>

---

{{rune ᚷ | III | HAND IN, AND BE PAID | 2f6f5e}}

**The server checks the hand-in, and your pack pays it.**

| You | It |
|---|---|
| 📦 **have everything a quest asks for** | its step fills, and the quest is ready to hand in at its giver |
| ✅ **press Complete** | the items leave your pack, exactly as many as were asked, and the reward comes in |
| 🪙 **are asked for five and carry four** | nothing leaves, no coin arrives, the quest stays as it was, and the window tells you why |
| 🎁 **are offered a choice** | a quest can offer rewards to pick from: the window draws them as options, and the one you pick is the one you get |
| 🔁 **do it again** | a quest that repeats comes back after the time its file sets, and the window shows the time left until then |

A reward can be coins, an item, or skill experience. A reward is given once: the server remembers what it has sent until your game says it arrived.

---

{{rune ᛊ | IV | THE SERVER COUNTS THE KILLS | 2f6f5e}}

**A kill counts when the server has seen the creature gone.**

| You | It |
|---|---|
| ⚔️ **kill a creature a quest asks for** | the player whose game holds the creature reports its death. That report names the creature and nothing else counts |
| 👀 **nobody is watching the server** | the server looks at its own copy of the creature. A report for a creature that is still there waits {{key Kill Wait Seconds}} ({{gen kill_wait}} unless the server changes it) and is then dropped |
| 🎯 **stand near it when it dies** | every player the server places within {{key Kill Credit Range}} of where it died is credited, whether they hit it or not. {{gen kill_range}} unless the server changes it, as in BlightedHeart and LordsLadies |
| 🔂 **kill the same one twice** | a creature counts once for a player, however often it is reported |

<details>
<summary>📖 <b>Read the saga</b> — why the radius, and what a client cannot do</summary>

**A fight spreads further than one swing.** Archers stand back, and a friend may take the last hit. The distance is the server's own, so a group shares a hunt without anyone having to be the one who struck.

**A client's word is not the server's word.** The server reads the creature's kind, its place of death and its owner from its own copy, and ignores a report that disagrees. It also limits a character to forty kills in ten seconds.

</details>

---

{{rune ᚲ | V | QUESTS FROM FILES | 2f6f5e}}

**Write a quest. Save it. The server reads it.**

| An admin | It |
|---|---|
| 📂 **puts `.json` files in the quest folder** | every file there is read. The folder is under the server's config, in the folder named after the mod, as `quests` |
| 💾 **saves a changed file** | the server notices within a few seconds, or `quest_reload` reads the files at once |
| 🧪 **saves a file the reader cannot read** | the quests stay as they were, and the log says why |
| 🌱 **starts a fresh server** | the starter set is written into the folder, once. Delete a quest and it stays deleted |

A quest says who gives it, what to do (talk to someone, kill some creatures, bring some items), what it pays, whether it follows another quest, whether it repeats and after how long, and whether it has a time limit. The starter file is a worked example, with the three kinds side by side.

<details>
<summary>🛠️ <b>What a quest looks like</b></summary>

A delivery quest, as the starter set writes it, in outline:

```
{
  "id": "meadowstead_tanner_hides",
  "title": "Hides for the Drying Racks",
  "giver": "meadowstead_tanner",
  "text": { "offer": "...", "refuse": "...", "progress": "...", "complete": "..." },
  "objectives": [ { "id": "hides", "collect": { "item": "DeerHide", "count": 5 } } ],
  "repeat": { "after": "1h" },
  "rewards": [ { "coins": 40 } ]
}
```

The text is whatever the author writes, in whatever language they write it. It is sent to every player as written.

</details>

---

{{rune ᛈ | VI | TREASURE MAPS | 2f6f5e}}

**Kill, read, dig, open. The server keeps every step.**

| You | It |
|---|---|
| ⚔️ **kill creatures** | now and then one drops a map: {{gen treasure_drop}} of the time for an ordinary creature ({{key Map Drop Chance Percent}}), a little more for each star it carries, and {{gen treasure_boss}} for a boss ({{key Boss Map Drop Chance Percent}}). Animals, summons and tamed creatures never do. A creature is one roll however many fought it, and the map goes to one of the players credited for the kill. It reaches that player's pack the way a quest reward does, once |
| 🗺️ **use the map** | its spot is pinned on your map, and the large map opens on it ({{key Open Map When Read}}). The server chose the spot when the map was made; the map in your pack carries nothing but its picture and its level. A map works only for the player it was given to |
| ⛏️ **dig there with a pickaxe or a hoe** (a cultivator works too) | stand within {{gen dig_distance}} of the spot ({{key Dig Distance}}), not right on top of it, and strike the ground {{gen dig_blows}} times ({{key Dig Blows}}), each blow within {{gen dig_pause}} of the last, without wandering off. The server counts a blow only where it places you |
| 📦 **land the last blow** | you dig up a buried chest, there at once and half sunk in the ground, and its guardians come about {{gen guardian_delay}} later. The map is used up: one dig for each map |
| 🔓 **use the chest** | within {{gen chest_open_reach}} of it, and only if you are the one who dug it. While one of its guardians lives it stays shut ({{key Guardians Lock Chest To Level}}). The loot arrives in your pack as one grant, and the chest goes. A chest nobody opens crumbles after {{gen chest_minutes}} ({{key Chest Lifetime Minutes}}) |

{{shot screenshots/09-treasure-map-pin.png | The large map open with a pin on a marked spot, the pin named after the treasure map that was read | Reading the map pins its spot and opens the large map there.}}

**{{gen treasure_levels}} levels, one for each biome.** A map's level is its biome's, from the Meadows to the Ashlands (the Deep North counts with the Ashlands), and its spot lies in that biome. Each map is named for its land, from the Meadows Treasure Map to the Far Lands Treasure Map. A boss gives a map one level above its own biome's. A map's tooltip names its biome and level.

**The chest.** Its guardians are creatures of the map's biome, and how many come depends on the level ({{key Guardian Scale}} multiplies it; 0 brings none). Its loot is coins, gems, the biome's own materials, a few meads and a few of the tier's crafting idols ({{key Loot Includes Idols}}); the amounts grow with the level, and {{key Loot Scale}} multiplies them. The top level adds an ancient gemstone, and a Meadows chest often holds another Meadows map. The chest object holds no loot: the server rolls the loot when it is opened, checks who is opening, and gives it once.

**Only the digger.** The chest opens for the one who dug it. The mod has a place for a party to share a chest; no party mod is connected to it in this version, so for now it is the digger alone.

<details>
<summary>📍 <b>Where the server puts a spot</b> — chosen from the world itself, with no file to write</summary>

The server draws points over the world and keeps the first that passes every rule:

| The spot is | Why |
|---|---|
| in the biome of the map's level, and not at the edge of it | the game decides a spot's biome from its corners; a point at an edge can be judged another biome |
| on dry ground, and not steep | a chest under water, or on a cliff face, cannot be dug |
| at least {{gen start_clear}} from the world's start ({{key Spot Start Clearance}}) | a new player's first night is not spent at the start's doorstep |
| at least {{gen building_clear}} from every piece a player placed ({{key Spot Building Clearance}}) | nobody finds treasure in a neighbour's kitchen, and nobody can wall one in |
| clear of the world's own places, and of another unfinished map's spot | the chest would stand in a wall, or two maps would share one |

It tries up to {{key Spot Search Tries}} points. When none fits (a world without that biome, say), no map is made, the player is told nothing, and the server's log says why. **What a spot does not promise:** that it can be reached on foot (it may lie on an island or a plateau), or that the ground there is not an earlier work of players' terraforming. The server saves its maps and chests in a file of its own beside the world, so a restart keeps them.

</details>

<details>
<summary>🔒 <b>What the server will not take on trust</b></summary>

The server decides who gets a map and what it names. It places the digger itself, from its own record of where they stand, and counts a blow only if you are at the spot and the map is yours. It decides whether the chest may open, rolls the loot and gives it once. It limits how many maps one player can be given in a short while and how many unfinished ones it keeps for one player, so no request can flood it. Turn {{key Treasure Maps On}} off and none of it runs; it also needs {{key Quest Book}} to be Files.

</details>

---

{{rune ᛉ | VII | THE SERVER IS LAW | 2f6f5e}}

**A client asks. The server checks and answers.**

| The law | What it means |
|---|---|
| 🔒 **Locked from the start** | only the server and the admins in its admin list can change a server setting |
| 🧾 **The server keeps the state** | what you have taken, how far along you are and what you have finished live on the server. Your game holds a copy of two documents and nothing else |
| 🚫 **A request carries no name** | the server knows who sent it from the connection, not from anything in the request. One player cannot read or change another's quests |
| 🧍 **Progress is per character** | not per account: a second character starts with nothing |
| 📏 **You must be near** | a giver's window, an accept and a hand-in need you within the giver's reach by the server's own reckoning of where you and it stand |
| 🗺️ **Treasure is the server's** | the spot, the dig, the chest, the guardians and the loot are all decided on the server; your game only says what you did |
| 🌊 **No flooding** | past sixty requests in ten seconds from one player, the rest are dropped; the other players are served as before |

---

{{rune ᛁ | NOT YET | PLANNED, AND NOT IN THIS VERSION | 3d3d3d}}

Everything here is planned. None of it is in 0.1.0.

| Planned | State |
|---|---|
| 🧑‍🌾 **townsfolk as givers** | people from Peons & Peasants giving the quests, marked so you can see who has one. This mod's side is built and waits for Peons & Peasants' next version to register its people |
| 📋 **bounties made from the world, on the notice board** | three offers a day, paid in coins and sometimes a treasure map. The board itself is in 0.1.0; the bounties are not |
| 🔌 **VikingOS** | reading the journal and drawing the pinned quests in its own widget, through the API. The API's side is there; VikingOS's is not released |

---

{{rune ᚠ | THE TOOLBOX | QUICK START · COMMANDS · HOW-TO | 1b1b1b | 8b1e1e | e8c35a}}

**First ten minutes, as an admin:** install on the server and every player → start the server once, which writes the starter quests → look at a placed object and bind it as a giver with `quest_bind` (the starter file's own header says which line suits each of its three givers) → walk up to it and press the use key → take the quest → press J.

| Command | Who | What it does |
|---|---|---|
| `quest_bind <giver id> [role] [town] [name...]` | admin | makes the placed object you are looking at a giver. The town slot is the quest set the quests name after the `@`. A dash stands for a role or town you leave out. The server keeps the binding |
| `quest_unbind <giver id>` | admin | removes a giver |
| `quest_board_place <giver id> [role] [town] [name...]` | admin | puts a notice board in front of you, facing you, bound as that giver. The server checks its admin list |
| `quest_board_remove` | admin | removes the notice board you are looking at, and its giver |
| `quest_reload` | admin | reads the quest files again now |
| `quest_sets` | admin | lists the quest sets the quests use, which are open, how `quest-sets.json` and the areas other mods registered map the rest to towns and areas, which jobs a set still lacks, and every mistake the file has |
| `quest_talk <giver id>` | anyone | opens a giver's window by its id, as the use key does on a marked object. The server decides what it shows, and you must be within reach of the giver |
| `quest_check` | anyone | says what the quest windows, the quest source and the server half are doing |
| `quest_journal` | anyone | opens or closes the journal, like the journal key |
| `quest_treasure` | anyone | lists the treasure commands and a few of the server's treasure settings |
| `quest_treasure_give <level> [player]` | admin | gives a player (you by default) a map of the level, as a numbered grant; the server chooses its spot from the world |
| `quest_treasure_chest <level>` | admin | raises a chest of the level in front of you, which anyone may open |
| `quest_treasure_guards <level>` | admin | brings the level's guardians round you |
| `quest_treasure_clear` | admin | removes every treasure chest and guardian |
| `quest_treasure_status` | admin | the server's treasure record: maps made and dug for each level, chests, guardians |
| `quest_treasure_spots` | admin | runs the spot search once for each level on this world and says what it found and how long it took; nothing is recorded |
| `quest_treasure_unlock` | admin | makes a read-only treasure file writable again, empty. The unreadable file is set aside |

The treasure commands that make or remove things (`give`, `chest`, `guards`, `clear`, `unlock`) are not cheat commands and need no `devcommands`: the server checks its admin list, so they work from an admin on a dedicated server too. The server answers an admin's command in its log, on lines that start with `treasure:`, as well as on its console.

Two more commands exist: `quest_bindzdo`, which `quest_bind` uses and you never type, and `quest_test`, which belongs to the made-up test quests behind {{key Test Quests}} and is for testing only.

<details>
<summary>🛠️ <b>Move, hide or resize the windows and the pins</b></summary>

Drag a window by any empty part and it remembers its place ({{key Quest Dialog X}}, {{key Quest Dialog Y}}, {{key Quest Journal X}}, {{key Quest Journal Y}}). Turn {{key Quest Windows}} off to hide the dialog, the journal and the pins. Drag the pins while the cursor is free, or set {{key Pinned Quests Size}} and {{key Pinned Quests Opacity}}. {{key Pinned Quests On Screen}} hides them alone.

</details>

<details>
<summary>🛠️ <b>Turn the quests off on a server</b></summary>

Set {{key Quest Book}} to Off. A server may carry the mod only because everyone who joins must have it: Off serves no quests at all, and players see none. Leave {{key Test Quests}} off on a real server.

</details>

<details>
<summary>🌐 <b>Fix a word, or add your language</b></summary>

1. Open `BepInEx/config/QuestyMcTreasureface/Translations/`. The mod keeps the current English there as `TEMPLATE-English.json`.
2. Make a folder named after Valheim's language, such as `German`, `Swedish` or `Portuguese_Brazilian`, and put a `.json` file in it with the lines you want to change.
3. Restart the game. Your lines win over the built-in ones; every line you leave out stays as it was.

A file the mod cannot read is skipped with a warning in the log, never an error. Built in: English, German, French, Spanish, Portuguese (Brazil), Russian, Polish, Chinese, Korean and Japanese. ⚠️ **The nine translations are machine translations**, a starting point until native speakers correct them.

**What stays English:** the lines an admin sees in the console (the answers to `quest_bind` and most other commands; the notice board's two commands answer in your language), the names and descriptions of settings, the log, and every quest's own words, which are whatever its author wrote. The starter quests are in English.

</details>

<details>
<summary>🔌 <b>For mod authors: QuestingQuestAPI</b> — read the journal, bring your own givers and offer quests of your own</summary>

One public class, `QuestMod.QuestingQuestAPI`, in this mod's DLL, found by reflection through the plugin id `wubarrk.questymctreasureface`. You never compile against it, so your mod installs alone and cannot break this one's load. Check `ApiVersion` first, then ask `Has` which members are live: `journal`, `pinned`, `givers`, `marks`, `quests`, `outside-tasks` and `areas` all answer true. This mod looks for no other mod and calls none. The server decides everything; a client can only ask.

| You want to | You call | The server |
|---|---|---|
| read the journal, toggle it, draw the pinned quests your own way | `GetJournalJson`, `ToggleJournal`, and `ClaimPinned` with `MeasurePinned` and `DrawPinned` | nothing to decide: it is the player's own journal, as the server sent it. When you claim the pins this mod's own panel stands down |
| **bring your own people as givers** | `RegisterGivers` with a function that lists them (id, job, town, name, post) and another that says where one stands now, then `GiversChanged` when the list changes | asks your function when quests load and after `GiversChanged`, believes a live place only near the person's post, and puts each person in a quest set from the admin's `quest-sets.json` or from your `RegisterAreas`; a set nothing maps is offered by everyone of its job |
| **say which part of the world a quest set belongs to** (the server only) | `RegisterAreas(owner, areasJson)`: `{"format":1,"areas":[{"set","name","x","z","radius"}]}`; a second call with your owner name replaces your areas, `"[]"` clears them | works as an `area` entry of `quest-sets.json`, and where the file maps the same set the file wins. A client's call, or a document with a mistake, answers false and changes nothing |
| **draw a mark or a prompt on your givers** | `Talk`, `HasWork`, `MarkFor`, `HoverLine` and `UseVerb`, with the `MarksChanged` event | `MarkFor` and the lines come from a table the server sent for this player; `Talk` asks the server to open the giver's window, and it checks the player is within `Giver Range` |
| **offer quests of your own** | `RegisterQuests` with a function that answers a quest document in the quest-file format, `UnregisterQuests`, `QuestsChanged` | reads it with the same reader and validator as an admin's file. Its ids must begin with your prefix, it pays **coins only, up to the admin's ceiling**, and its actions are messages and notices only. A quest with a mistake is switched off and the log names your mod |
| count something only your mod can see | an `outside` task in your quest, and `ReportProgress` | counts it only for a quest of yours that the player has, and never past what the task asks. A client can never report |
| react to what the server decided | the `QuestAccepted`, `QuestCompleted` and `QuestAbandoned` events | raised after the decision is made and recorded; a subscriber cannot change it |

An admin can switch off every registered quest with {{key Outside Quests}}, or one mod's with {{key Outside Quest Owners Off}}, and sets the coin ceiling with {{key Outside Quest Coin Ceiling}}. If your mod gives anything but coins, it gives it itself when it hears `QuestCompleted`. The full contract is `docs/QUESTINGQUEST-API.md` in the source.

</details>

---

{{rune ᚷ | MULTIPLAYER | WHO NEEDS WHAT | 1f4e79}}

| 🏰 The server | 🤝 Every player | 🧍 Single player |
|---|---|---|
| installs it, keeps the quests and every kill, and sets the rules | installs the same version | your own game is the server, and your own config file rules |

**Versions:** a player without it, or with another version, is refused at the door. Update the server and the players together.

---

{{rune ᛗ | COMPATIBILITY | OTHER MODS | 2e5e3a}}

| Mod | How they get on |
|---|---|
| 🧑‍🌾 **Peons & Peasants** | **recommended, not required.** This mod runs alone, with givers an admin marks. Its townsfolk can give the quests once its next version registers them through the API; this mod's side is built, and that version is not released |
| 🪟 **VikingOS** | not needed. This mod calls no other mod. A VikingOS that reads quests through the API can draw the journal and the pins itself; that version is not released |
| ⚙️ **Configuration Manager** | settings show there. The server's are locked for anyone who is not an admin |

---

{{rune ᛚ | SETTINGS | CONFIGURATION MANAGER · F1 | b8860b}}

<details>
<summary>🔒 <b>Server-owned</b> — set on the server, locked to admins</summary>

| Setting | Default | What it does |
|---|---|---|
| {{key Lock Configuration}} | on | only an admin can change the server's settings, and the server's values apply to every player |
| {{key Quest Book}} | Files | which quests the server serves: Files (the quest folder, with each character's progress saved beside the world), Off (none), or Test (three made-up quests, for testing only) |
| {{key Test Quests}} | off | for testing only: three made-up quests that pay nothing. Leave it off on a real server |
| {{key Kill Credit Range}} | {{gen kill_range_full}} | how near a player must be to where a creature died to be credited with it, hit or not |
| {{key Kill Wait Seconds}} | {{gen kill_wait_full}} | how long the server waits to see a reported creature gone, before it drops the report |
| {{key Giver Range}} | {{gen giver_range_full}} | how close a player must be to a giver to open its window, take a quest or hand one in, measured by the server from where it places both |
| {{key Outside Quests}} | on | offers quests that other mods register through the mod's API; off offers none of them |
| {{key Outside Quest Coin Ceiling}} | {{gen outside_coin_ceiling_full}} | the most coins one quest from another mod may pay; such a quest pays coins only |
| {{key Outside Quest Owners Off}} | empty | mods whose registered quests are switched off, by the name each registers under |

</details>

<details>
<summary>🗺️ <b>Treasure maps, server-owned</b> — set on the server, locked to admins</summary>

| Setting | Default | What it does |
|---|---|---|
| {{key Treasure Maps On}} | on | the treasure maps at all: drops, reading, digging, chests and guardians. Off: none of it runs. It needs {{key Quest Book}} to be Files |
| {{key Map Drop Chance Percent}} | {{gen treasure_drop_full}} | the chance that a creature of a biome gives a map of that biome's level when players kill it, one roll for each creature. Each star it carries adds to it. Animals, summons and tamed creatures never give one |
| {{key Boss Map Drop Chance Percent}} | {{gen treasure_boss_full}} | the chance that a boss gives a map one level above its biome's. 0 gives bosses no maps |
| {{key Dig Distance}} | {{gen dig_distance_full}} | how far from the spot the digger may stand, by the server's own place for them, for a blow to count |
| {{key Dig Blows}} | {{gen dig_blows_full}} | how many blows at the spot raise the chest, each within a few seconds of the last and without leaving the place |
| {{key Chest Lifetime Minutes}} | {{gen chest_minutes_full}} | how long a raised chest stays, in minutes of the world's time, if nobody opens it. An opened chest goes at once |
| {{key Guardian Scale}} | {{gen guardian_scale_full}} | how many guardians a chest brings, as a multiple of the number its level sets, rounded. 0 brings none |
| {{key Guardians Lock Chest To Level}} | {{gen lock_level_full}} | a chest of this level or lower will not open while one of its guardians lives. The highest value locks every chest; the lowest locks none |
| {{key Loot Scale}} | {{gen loot_scale_full}} | a multiple of the amounts in a chest (coins, gems, materials, meads). The number of stacks stays |
| {{key Loot Includes Idols}} | on | a chest holds a few of its tier's crafting idols. Off: coins, gems, materials and meads only |
| {{key Log Treasure Events}} | off | writes every drop, read, blow, chest and guardian to the server's log, for testing |
| {{key Spot Start Clearance}} | {{gen start_clear_full}} | a spot is at least this far from the world's start |
| {{key Spot Building Clearance}} | {{gen building_clear_full}} | a spot is at least this far from every piece a player placed |
| {{key Spot Search Tries}} | {{gen search_tries_full}} | how many points the server tries when it looks for a spot for a new map. When none fits, no map is made and the log says why |

</details>

<details>
<summary>🖥️ <b>Yours alone</b> — personal choices about your own screen, never synced</summary>

| Setting | Default | What it does |
|---|---|---|
| {{key Quest Windows}} | on | draws the giver's window, the journal and the pins |
| {{key Journal Key}} | J | opens and closes the journal |
| {{key Quest Dialog X}}, {{key Quest Dialog Y}} | -1 (the middle) | where the giver's window was left |
| {{key Quest Journal X}}, {{key Quest Journal Y}} | -1 (the middle) | where the journal was left |
| {{key Pinned Quests On Screen}} | on | shows the quests you ticked |
| {{key Pinned Quests X}}, {{key Pinned Quests Y}} | right edge, 30% down | where the pins sit |
| {{key Pinned Quests Size}} | {{gen pin_size_full}} | how big the pins are drawn |
| {{key Pinned Quests Opacity}} | {{gen pin_opacity}} | how solid the panel behind the pins is; 0 draws only the words |
| {{key Open Map When Read}} | on | reading a treasure map opens your large map on its spot |
| {{key Pin Icon}} | Hildir1 | the icon of the pin a read map puts on your map (Icon0 to Icon4, Hildir1 to Hildir3, Boss and the like, by the game's own pin names). Takes effect at once |

</details>

---

{{rune ᛟ | CREDITS | THANK YOU | 1b1b1b | c9a227 | 1b1b1b}}

**Needs:** BepInExPack for Valheim · **Carries:** ServerSync by blaxxun · *Made by Wubarrk.* · **License:** MIT. Use it, fork it, repackage it, ship it in a modpack; keep the copyright notice with it. The full text is in `LICENSE.md`.

<details>
<summary>ᛟ <b>The runes on this page</b> — every banner is sealed with one</summary>

{{runes}}

</details>
