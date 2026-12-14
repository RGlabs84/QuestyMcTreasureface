# Generated quests: the design, before anything is built

2026-12-13. The owner's answer to q02 was "generated from the world", and to the lead's follow-up in the pop-up: "Both in
the first version" (relayed by the lead; it is not on a page this session can read back). So the first version has the 286
written quests AND bounties and errands made from what a world actually holds. This note says how, what is still his to
choose (page 3), and what is NOT ASSESSED. Nothing here is built.

Sources: `libs-Tools\VANILLA-SPAWN-TABLES-AND-BIOME-LOOKUP-FACTS.md` (spawn data, the three biome lookups),
`libs-Tools\CREATURE-DROPS-FACTIONS-AND-MINING-FACTS.md` (drops by level, defeat keys),
`libs-Tools\PROGRESSION-AND-RECIPE-DATA-FACTS.md` (what a boss gates, the tier rule, the data a server has at runtime),
`libs-Tools\1.0\ASSET-DATA\spawns-1.0.32\spawn_data_1.0.32.json` and `sim_tiers.tsv`, and `SURVEY.md` part 2 for the engine.

## 1. Where it sits

- **One engine, two feeders.** The ported engine keeps the rules, saving, kill credit, hand-ins and rewards. Quest files
  are one feeder of its catalog; the generator is a second. (On the SERVER: the client's `IQuestSource` is not involved, a
  client cannot tell a generated quest from a written one except by the tag the document carries.) The old engine already
  has the door: extra quest documents are asked for at every reload (`Quests\Game\QuestHooks.cs`, `ExtraDocuments`).
- **A generated quest is an ordinary quest.** It uses only the three task kinds that run: kill, bring items, talk.
- **The server generates (hard rule 3).** Which bounties exist, for whom, and what they pay is decided on the server. Its
  settings are server-owned through ServerSync (hard rule 4).

## 2. What the server knows about its world, and where from

Read at runtime from the game's own tables, never from a list baked into the mod, so a modded creature or item is included
without a new release:

| It needs | From | Source |
|:--|:--|:--|
| which creatures live in which biome, by day or night, and behind which world key | the spawn lists' entries (prefab, biome, key, day, night): 103 entries in vanilla 1.0.32 | fact sheet "The data is here"; the JSON's `spawnlists` |
| what a creature drops | the creature prefab's `CharacterDrop` list (item, amount, chance; the amount doubles per star) | drops sheet, section 1 |
| which items exist and how far along the game they are | `ObjectDB` recipes and items, the smelter and station tables, present on a dedicated server; the tier rule "the highest gated seed or station in the cheapest chain" | progression sheet, sections 3 and 4 |
| how far this world has come | the world's `defeated_*` keys | progression sheet, section 4 |
| which biomes this world really has | sampling the world generator over the map once at start (it answers any point without loading it) | biome lookup table: `WorldGenerator.GetBiome` |

**Two traps already written down, to keep:**

- "Which biome is this spot" has three answers; SPAWNING uses the zone's corner vote, not the point's own biome
  (fact sheet, "Three different answers"). The generator asks "does this world have Swamp at all", which the point lookup
  answers well enough; it never promises a creature at a particular spot.
- A creature behind a world key (Greydwarfs at night after Eikthyr) does not spawn before that key: a bounty for it is
  offered only once the key is set.

**NOT ASSESSED:** that the spawn lists can be read on a headless server at runtime as the bundle shows them (the fact
sheet read the bundle, not a running server), and how modded spawn mods (which replace or add lists) show up there. The
first thing milestone 8 builds is a dump of what a running server sees, checked against the exported JSON.

## 3. The two shapes, and a third that waits

| Shape | Task | Made from |
|:--|:--|:--|
| **Bounty** | kill N of a creature | a creature of a biome the world has, whose key (if any) is set |
| **Errand** | bring N of an item | something a creature of that tier drops, or a raw material of that tier |
| Message (later) | talk to another giver | needs two givers that know of each other; not in the first cut |

Numbers (N, the pay) come from the tier and a seeded roll, so the same giver on the same day offers the same thing to
everyone and after a restart. The seed is the world's seed, the giver's id and the day.

## 4. Words, in the player's language, with no sentence glued together

A written quest's text is sent as text. A generated quest has no author, so its words are **tokens with slots**, and the
slot is filled with a name the game already translates:

- The mod's own tokens, in ten languages like every other word of the mod: `qst_gen_bounty_title` = "Cull the $1",
  `qst_gen_errand_text` = "Bring me $1 $2." and so on. Each language orders the slots as it likes (the 9L recipe, trap 3).
- The slot values are the game's own tokens: a creature's name token, an item's name token. The client resolves them; a
  dedicated server has no dictionary and must not build one (9L recipe, Better Continents' note).
- So the two documents gain one small, additive field: beside `title` and `text`, an optional token-and-slots form that
  the client composes. A reader that does not know it shows the plain fields, which the server fills with English.

**Known limit:** counted nouns. "5 Boar trophies" is right in English and wrong in a language that declines after a
number. The 9L recipe's answer is label forms that need no agreement ("Boar trophy: 5"); the generated texts are written
in that form from the start. Whether they read naturally in nine languages is NOT ASSESSED (no native reader).

## 5. Not farmed

A generator that pays for "bring 10 wood" for ever is a coin tap. What stops it, whichever options he picks:

- a generated quest is taken once per player per rotation, and the rotation is the server's clock;
- pay is sized from the tier and the count by one server-owned table, never from a client's word;
- a per-player cap on what generated quests pay per game day, server-owned;
- an errand never asks for an item of a lower tier than the world has reached, minus one;
- hand-ins trust the client that items left the pack (as every bring-items quest does: `SURVEY.md` section 9), so an
  errand's pay is kept below what selling those items would bring at the game's own traders.

## 6. What is his to choose (page 3)

1. How many are open at once and how they change.
2. Who gives them.
3. What they pay.
4. Whether they follow the world's progress or the player's.
5. How they sit beside written quests in the journal.

## 7. Where it goes in the order

Last, as the lead says, with one remark: it needs the engine (milestone 2) and kills (milestone 3), a giver (the marked
object from milestone 2 is enough), and nothing from the 286 quests. **If the author's leave is slow, milestone 8 can be
built before milestone 6** without redoing anything.

## 8. Tests it will need

- Offline: the same seed gives the same offers; nothing is offered for a biome the world lacks or behind an unset key; pay
  stays inside the table and under the cap; every generated quest passes the engine's own validator.
- Server smoke: a real server's dump of creatures, drops and keys; a rotation at the day's turn.
- Client: a bounty read in German, Russian and Japanese with the game's own creature name in the sentence.
- Two-player: a second character sees the same offers; the cap holds per player.

---

# Decided 2026-12-13: the owner's five answers on page 3

Read back from page 3's database: 5 answered of 5, no notes. Where an answer changes a section above, this part wins.

| Key | Answer | What it changes |
|:--|:--|:--|
| `g01-rotation` | `daily-three` | three offers per board, new at each game day's dawn; one a player has taken stays theirs until finished or dropped |
| `g02-giver` | `new-board` | a NEW notice board with its own model, which admins place. Custom art: `art\ASSETS.md`, ASSET-001, through the owner's four steps. Until its final look is approved the generator is built and tested against the admin-marked object, and the board swaps in when it exists |
| `g03-pay` | `treasure-map-chance` | coins, and a small chance of a treasure map of that biome's level |
| `g04-scaling` | `world-progress` | offers come from every biome up to the last boss fallen in this world; the same for everyone |
| `g05-journal` | `own-tab` | a third tab in the journal for bounties and errands |

## What the map reward adds (g03)

- **The generator now needs the treasure maps** (milestone 5): a map a bounty pays is made by the same server code that
  makes a dropped one, with a spot chosen the same way, at the level of the bounty's biome.
- **It is a reward like any other:** the server rolls the chance, and the map reaches the player by the same numbered
  receipt as coins do, so it is given once and only once.
- **Not farmed past the cap:** the chance and a per-player limit on maps from generated quests per game day are both
  server-owned settings; the limit is counted on the server per character, beside the coin limit, and a roll that would
  pass it pays coins only. With three offers a day per board, the number of boards an admin places is the other lever, so
  the limit is per player across ALL boards, never per board.

## What the third tab adds (g05)

- The journal has two tabs today (active, finished). A third, for bounties and errands, is a change to
  `Quests\QuestWindows.cs`'s header and list, and one more word in ten languages.
- **The window must stay inside the Menus schema's 13 rules with three tabs:** never taller than the screen, the tab row
  fitting its longest language (German and Russian are the long ones). The client rig checks the journal at 1920 x 1080
  and at a smaller screen, with the tab row measured in each language.
- Bounties and errands then have their own list and their own limit; the written quests' limit of ten is untouched.

## What world progress means exactly (g04)

The server reads its own world keys for fallen bosses and offers work from the Meadows up to the biome that the last
fallen boss opens, by the ledger order the progression fact sheet records. Nothing a client reports is used.
