# Quest givers: townsfolk by job and quest set, with a marked object as the fallback

2026-12-13, from the owner's three answers on page 2 (read back from its database: 3 of 3, no notes):
`f01-peons-required` = optional, with the marked object as the fallback; `f02-giver-marker` = Peons & Peasants draws the
mark, in its own 0.1.2; `f03-giver-matching` = by job AND quest set, mapped by an admin in a small file.
It is milestone 4 of `PLAN.md`. **Written 2026-12-13, not yet run in a game** (the offline checks, group N, run it; see `STATUS.md`). Where the build differs from the
words below: the admin command is `quest_sets` (the mod's commands are `quest_<verb>`); an entry may also have `areas` (a list of circles); the set names are the
placeholders `set01`, `set02`, ... until the owner's names page; the shipped example is `quest-sets.example.json`, written once beside the quest folder when that folder is first
made; the range is the server-owned setting `Giver Range`, default 8 m; the people come from `QuestingQuestAPI.RegisterGivers` (`docs\QUESTINGQUEST-API.md`), not from reading
Peons & Peasants' own class.

> **CHANGED 2026-12-14, the owner: "no, i want it to work out of the box".** A quest set that no `quest-sets.json` entry and no area another mod registered
> (`QuestingQuestAPI.RegisterAreas`, `QUESTINGQUEST-API.md` section 14) maps is **open**: every giver whose job a quest of it names offers it, wherever they stand.
> `quest-sets.json` is optional and only narrows. Where this page below says an unmapped set is not offered, read "is open"; sections 3, 4 and 7 are marked where they
> changed. Where the rule lives: `SetMap.OpenSets` (Server/QuestSets.cs), stamped on each person by `GiverDirectory` (`NpcInfo.OpenSets`) and on each marked object by
> `NpcDirectory`, and read by `RoleRef.Matches` (Engine/Model/ObjectiveDef.cs).

## 1. Two kinds of giver, one rule for both

A written quest names its giver as **a job in a quest set**, in the old files' own form: `role: Baker@<set>`. The old
engine already resolves `Role@town` against a list of people who each have a role and a town (`SURVEY.md` section 9). So
the engine does not change: **the quest set's name goes where the town's name was,** and the only new code is at the seam
that builds the list of people.

| Giver | When | Its job | Its set |
|:--|:--|:--|:--|
| A Peons & Peasants townsperson | that mod is installed | the role it already has | worked out by the mapping file (section 3) |
| A marked object | always available | given when an admin marks it: `quest bind <id> <job> <set>` | given in the same command |

With Peons & Peasants absent the first row is simply empty and everything else works. Both kinds are built and both are
tested (the owner's answer to f01).

## 2. The quest sets

- The 286 quests are in 15 town folders and one story folder (`SURVEY.md` section 11). **Each town folder becomes one quest
  set.** The story folder's quests are given by people of several towns and stay with those sets.
- **The sets need names, and the names are the owner's:** they replace the Ultima town names, which come out. They go on
  the review page already planned for the Ultima names, before any text changes. Until then the design says `set01` to
  `set15`.
- A set is only a name on quests and givers. A server may also write its own sets for its own quest files.

## 3. The mapping file

`quest-sets.json`, in the server's own quest folder beside its quest files. Server-owned; read with the quest files and
read again whenever they are (`quest reload`, or a file change). An example is shipped beside it.

```json
{
  "format": 1,
  "sets": [
    { "set": "set01", "town": "harbourtown" },
    { "set": "set02", "towns": ["northwatch", "saltmarsh"] },
    { "set": "set03", "area": { "x": 1200, "z": -340, "radius": 250 } }
  ],
  "elsewhere": "set01"
}
```

- `town` / `towns`: Peons & Peasants town ids (a person's own `Town`).
- `area`: a circle in world metres, for a world with no towns, or for people placed by hand outside one.
- `elsewhere`: optional. The set for every townsperson that no entry claims.
- One set may be given several towns or areas: the people of all of them give that set's quests.

**Which set a townsperson belongs to,** in this order, the first that fits:

1. the entry that names the person's town;
2. the smallest `area` the person's post lies in;
3. `elsewhere`, when the file has it;
4. none.

**So a person placed by hand with only a job** (no town) belongs to the area they stand in, else to `elsewhere`, else to
no set, and then gives the quests of the OPEN sets only (section 4; generated bounties and a server's own unset quests are another matter). The post is
where the server's table says the person stands, never a position a client reports.

## 4. A world with no mapping, or a wrong one

- **A set nobody is mapped to is OPEN (2026-12-14; it used to be "not offered").** Every giver whose job a quest of it names offers it, wherever they stand and whatever town or set they are
  in, a registered person and a marked object alike; a giver whose job no quest names offers nothing. A set is mapped by an entry of the file (a town, an area or `elsewhere`) or by an area
  another mod registered; the moment it is mapped, only the people inside its towns and areas offer it. A file that cannot be read maps nothing, so every set is open until it is mended.
- The server says so once, in plain words, when the quests load: how many sets are mapped, which are not, and the command
  that lists them.
- `quest sets` (an admin command, answered by the server) lists each set: the towns and areas it has, how many of its
  givers have a person standing for them, and which jobs it still lacks ("set03 needs a Baker and a Town Crier: nobody of
  those jobs stands in its area").
- The validator refuses, with the line and a reason in plain words: a set name no quest uses (with the nearest names that
  do exist), a town Peons & Peasants does not have in this world (with the ones it has), an area with no size, two entries
  claiming the same town, a file that is not JSON. **A mistake in one entry switches off that entry, not the file.**
- With the file missing: every set open, one log line saying the file is optional, and the example file's path in it.

## 5. What the player sees at a townsperson

- The use key opens the quest dialog when the person has anything for this player (through `InteractHandler`); the
  person's shop, if they keep one, stays on Shift+E, as Peons & Peasants already arranges.
- A line under the name through `HoverExtra`, and the word after the key through `UseVerb`.
- The mark: with Peons & Peasants 0.1.2 this mod adds itself as a mark source (`AddMarkSource`) and calls `MarkersChanged()`
  when its answers change; on 0.1.1 it sets `MarkerFor` only if nobody holds it, and no mark is drawn. The surface is in
  `docs\PEONS-MARKER-NOTE.md`, "Answered".

## 6. The server's checks, unchanged in kind

A talk, an accept and a hand-in need the player within reach of the giver, measured by the server: from
`PeonsNpcs.TryGetPosition` for a townsperson, from the marked object's own ZDO for an object. A client's word about where
anybody stands is never used.

## 7. Tests

- Offline: the mapping rules (town, smallest area, elsewhere, none), every validator message, a set with no mapping is
  open (N3, N6, N28), a mapped set is still narrowed (N29, N30), the registered areas (N30 to N35).
- Joint test (Order of Ops step 7): this mod with **Peons & Peasants 0.1.1 from its packed zip** on one headless server:
  a placed Baker in a mapped area is found, the set's baker quest is offered at that person; with no quest-sets.json the Tanner still offers (J2b).
- Client autotest: a townsperson gives a quest; and with Peons & Peasants absent, a marked object gives the same quest.
- **NOT ASSESSED until then:** everything about Peons & Peasants here is by reading its source. Drawn marks are NOT ASSESSED
  until its 0.1.2 exists.
