# Where to dig: how the server chooses a treasure spot (milestone 5)

Written 2026-12-13, before the code (`PLAN.md` milestone 5: "this needs a short design note and its own offline checks before it is
built"). The code is `Quests\Treasure\TreasureSpots.cs` (pure, no game type) and the thin game layer in `Quests\Treasure\TreasureGame.cs`.
Its checks are `tools\quest-offline\TreasureTests.cs`, group Z.

**Stale when:** `TreasureSpots.cs` changes a number below, or a game update changes `WorldGenerator`, `ZoneSystem` or the piece
creator key (re-check the sources in section 6).

## 1. What was wrong with the old way

VALtimaOnline read its dig spots from a file made for its own world (`tools\VALtimaTreasure`, from Ultima Online's treasure list). With no
file there were no maps (`SURVEY.md` section 10). A plain world has no such file, and nothing in this mod may need one: the SERVER chooses the
spot, from the world itself.

## 2. The rules

A spot is a point (x, z) on the ground. It is accepted only if every rule holds. The rules are in this order, cheapest first, and the
first one that fails rejects the point (the counts per rule are kept, section 4).

| # | Rule | Default | Why |
|:--|:--|:--|:--|
| 1 | The point is on the habitable disc: inside 10,000 m of the world's centre | `WorldRadius` 10000 | `WorldGenerator.worldSize` is 10000; past it is open sea |
| 2 | **Start clearance:** at least this far (flat) from the world's start (the `StartTemple` location, or the centre when the world has none) | 250 m, setting `Spot Start Clearance` | a map must not send a new player's first night to the temple's doorstep |
| 3 | **The biome of the map's level** at the point: level 0 Meadows, 1 Black Forest, 2 Swamp, 3 Mountain, 4 Plains, 5 Mistlands, 6 Ashlands or Deep North | fixed | the old tier table (`TreasureRules.TierOfBiome`) |
| 4 | **Not at a biome's edge:** the same biome at 4 points 8 m away (N, E, S, W) | `BiomeMargin` 8 m | the game votes a zone's biome from its corners; a point at an edge can be judged another biome by the spawn code |
| 5 | **Dry ground:** the ground height at the point and at 4 points 3 m away is at least 1 m above the water level (30 m); **for the Swamp map (level 2) 0.3 m** | `DryMargin` 1 m, `SwampDryMargin` 0.3 m | a chest under water, or on a shore that floods, cannot be dug. The marsh ground is 27.4 m plus a few metres of noise (`WorldGenerator.GetMarshHeight`, `WorldGenerator.cs:1073-1086`), so it lies within a metre or two of the sea and almost none of it is 1 m dry: the 2026-12-13 server run found no swamp spot. 0.3 m still refuses every point the sea covers |
| 6 | **Not steep:** the slope over the same ring of 4 points (6 m across) is at most 25 degrees | `MaxSlopeDegrees` 25 | digging a cliff face is not digging |
| 7 | **Away from players' buildings:** at least this far (flat) from every piece a player placed (every ward and build piece) | 150 m, setting `Spot Building Clearance` | nobody finds treasure in a neighbour's kitchen, and nobody can wall one in |
| 8 | **Away from the world's own places:** outside every placed location's radius plus 20 m (crypts, camps, runestones, the start) | `LocationMargin` 20 m | the chest would stand in a wall or on a doorstep |
| 9 | **Not on another undug map's spot:** at least 60 m from every spot of a map that is not dug yet | `SpotSpacing` 60 m | two maps would otherwise share one chest |

**Deterministic.** The points are drawn from a small generator written for this (SplitMix64), not `System.Random`, so the same inputs give
the same spot on every machine and runtime. The inputs are: the world's seed, the map's serial number (the count of maps this world has made)
and the level. `SpotSeed(worldSeed, serial, level)` mixes them. Same world, same serial, same level, same buildings, same answer: a test can
say exactly which point is chosen, and an admin can ask the server to explain a refusal.

**Pure.** The chooser knows no game type. It is given: a terrain (`ISpotTerrain`: biome name and ground height at a point, the water level),
the start, a list of circles to keep away from (buildings, locations), the spots already in use, and the numbers above. The game layer
builds those from `WorldGenerator`, `ZoneSystem` and the ZDO table. The offline rig gives it a synthetic island and checks each rule.

## 3. How the points are drawn

Each try draws a point uniformly over the area of the whole disc (not over the radius: a point drawn by radius would crowd the centre); rule 2
then turns away what is near the start. Rules 3 to 9 reject most points: the biome rule alone rejects most of the disc for any one level. The
default is **1500 tries**, setting `Spot Search Tries`, hard cap 20,000; the **Swamp map gets three times as many** (`SwampTriesFactor`, the swamp is about 2 points in 100 of the disc).

Cost, **estimated and NOT measured**: a biome lookup is a few noise reads, a height lookup is more (`WorldGenerator.GetHeight` calls `GetBiome`
first). Heights are asked only for the few points that pass the biome rule. 1500 tries should cost a few tens of milliseconds on the
server's main thread, and a search happens once per map made (about one kill in a hundred, or one quest reward), never per frame. The admin command `quest_treasure_spots` runs the search once for every level on the
real world, records nothing, and prints what it found and how many milliseconds each took: that is the first thing to run in a game. If it shows a
hitch, lower the tries or move the search to a coroutine; the pure code does not change.

## 4. When no spot is found

After the last try the chooser returns "not found" with the count of points each rule rejected. The caller then:

- **makes no map.** Nothing is recorded, nothing is granted, the player is told nothing (a map that does not fall is not a loss they can see);
- **logs one line** per level per ten minutes, in English: `treasure: no spot for a level 3 map in 1500 tries (rejected: biome 1388, edge 61, dry 12, steep 31, start 0, buildings 6, places 2, spacing 0)`;
- leaves a **quest reward** that asked for a map unpaid in that line and says so in the quest's own log line (the generator, milestone 8, decides what to
  pay instead; the map is only ever a bonus there).

A world without a biome (a small world with no Mistlands) therefore gives no level 5 map: nothing breaks, and the log says why.

## 5. Where each input comes from, and what is NOT shown

| Input | Source in the game | Status |
|:--|:--|:--|
| Biome at a point | `WorldGenerator.instance.GetBiome(x, z)` (noise only, no zone loaded) | read in the decompile, never run here |
| Ground height at a point | `WorldGenerator.instance.GetHeight(x, z)` (world-space Y) | read in the decompile, never run here. It is the generated ground, **not** terraforming: a player who dug a pit leaves it unchanged |
| Water level | `ZoneSystem.instance.m_waterLevel` (30 m) | read |
| Start | the `StartTemple` entry of `ZoneSystem.m_locationInstances` (position `m_position`) | read; the fallback is the centre |
| Places | every `ZoneSystem.m_locationInstances` value: `m_position` and `max(m_location.m_exteriorRadius, m_interiorRadius)` | read |
| Players' pieces | every ZDO in `ZDOMan.m_objectsByID` whose `ZDOVars.s_creator` is not 0; read once, kept 5 minutes, thinned to one point per 16 m cell | read; **not run**; the scan's cost on a big world is unknown |

What this does NOT promise: that a spot is reachable on foot (a spot may be on an island, or on a plateau no path leads to), that the ground
there is not a terraformed player work (only buildings are avoided), or that a spot is still free on the day it is dug (buildings can be
raised on it meanwhile: the dig refuses a spot where a chest already stands, and nothing else).

## 6. Sources (libs-Tools first, then the decompile)

- libs-Tools: `VANILLA-SPAWN-TABLES-AND-BIOME-LOOKUP-FACTS.md` (`GetBiome(x, z)` is exact noise at the point; `Heightmap.GetBiome` is a corner vote),
  `IMPLEMENTATIONS\MistsofAvalor.md:651` ("`WorldGenerator.GetHeight(x, z)` is noise math, needs no colliders, answers on any machine, and
  returns world-space Y"), `VALHEIM-1.0.15-LOCATION-PLACEMENT-FACTS.md` (`ZoneSystem.m_locationInstances`, the start temple), and the sibling mods'
  reading of the same calls.
- Decompile 1.0.32 (`libs-Tools\Decompiled_1.0.32\assembly_valheim`): `WorldGenerator.cs:172` (`worldSize` 10000), `:746` and `:779` (`GetBiome`),
  `:998` (`GetHeight`); `Heightmap.cs:16-30` (the `Biome` enum: Meadows 1, Swamp 2, Mountain 4, BlackForest 8, Plains 16, AshLands 32,
  DeepNorth 64, Ocean 256, Mistlands 512); `ZoneSystem.cs:264` (`LocationInstance`), `:472` (`m_waterLevel` 30), `:549` (`m_locationInstances`),
  `:2658` (`GetLocationIcon`), `:193` (`m_exteriorRadius`); `ZDOVars.cs:69` (`s_creator`); `ZDOMan.cs:98` (`m_objectsByID`).

## Where the guardians stand (2026-12-14)

First a ring five to nine metres from the chest, ten tries; if all of it is water, the NEAREST dry ground, outward from 3 m to 15 m in
1 m steps on 16 bearings from 0 degrees, so the four 3 m ring points rule 5 already found dry are always reached and a chest gets its full
guardians. A Swamp chest's guardians need the Swamp's own margin (0.3 m over the water), every other level's 0.4 m. Nothing dry within 15 m:
no guardian (cannot happen for a spot the chooser admitted). `SpotChooser.GuardianSpot`; offline Z66.
