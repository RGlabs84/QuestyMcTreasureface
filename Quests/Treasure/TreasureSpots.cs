using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace QuestMod.Quests.Treasure
{
    // WHERE TO DIG: the server chooses a treasure spot from the world itself, with no game type in the code (docs/TREASURE-SPOTS.md is the design note and
    // says why each rule is there; this file is those rules, in that order). The game layer (TreasureGame.cs) gives it a terrain (WorldGenerator), the places
    // and the players' pieces; the offline rig (tools/quest-offline/TreasureTests.cs, group Z) gives it a made-up island.

    /// <summary>What the world generator answers for any point, without the point being loaded.</summary>
    internal interface ISpotTerrain
    {
        /// <summary>The biome's name as Heightmap.Biome spells it: Meadows, BlackForest, Swamp, Mountain, Plains, Mistlands, AshLands, DeepNorth, Ocean.</summary>
        string BiomeAt(float x, float z);

        /// <summary>The ground's height (world-space Y) at the point.</summary>
        float HeightAt(float x, float z);

        /// <summary>The sea's height (ZoneSystem.m_waterLevel, 30 m in the game).</summary>
        float WaterLevel { get; }
    }

    internal struct SpotPoint
    {
        internal float X, Z;

        internal SpotPoint(float x, float z)
        {
            X = x;
            Z = z;
        }

        internal float FlatDistanceTo(float x, float z)
        {
            float dx = X - x, dz = Z - z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }
    }

    /// <summary>A place to keep away from: a point and its radius (a location's exterior radius, say).</summary>
    internal struct SpotCircle
    {
        internal float X, Z, Radius;

        internal SpotCircle(float x, float z, float radius)
        {
            X = x;
            Z = z;
            Radius = radius;
        }
    }

    /// <summary>The numbers of the rules. The defaults are the design note's; three are server settings (QuestConfig: start clearance, building clearance, tries).</summary>
    internal sealed class SpotLimits
    {
        internal const int HardMaxTries = 20000;

        /// <summary>The habitable disc: WorldGenerator.worldSize.</summary>
        internal float WorldRadius = 10000f;
        internal float StartClear = 250f;
        internal float BuildingClear = 150f;
        internal int Tries = 1500;
        internal float BiomeMargin = 8f;
        internal float DryMargin = 1f;

        /// <summary>
        /// The dry margin of the Swamp map (level 2) alone. The marsh's ground is a flat 0.137 of the height scale 200 (27.4 m) plus a few metres of noise
        /// (WorldGenerator.GetMarshHeight, WorldGenerator.cs:1073-1086), so it lies within a metre or two of the 30 m sea: with the 1 m margin the first server run
        /// found 32 swamp points in 1500 tries and every one failed this rule. 0.3 m still turns away every point the sea covers or washes.
        /// </summary>
        internal float SwampDryMargin = 0.3f;

        /// <summary>The Swamp is about two points in a hundred of the disc (132 census points of 5000 on the first server run), so its search gets this many times the tries.</summary>
        internal int SwampTriesFactor = 3;
        internal float MaxSlopeDegrees = 25f;
        internal float LocationMargin = 20f;
        internal float SpotSpacing = 60f;

        /// <summary>How far from the point the four neighbours that tell dry ground and slope are read (a ring of four).</summary>
        internal const float Reach = 3f;
    }

    /// <summary>The rules, in the order the chooser applies them (and the order the counts are reported in).</summary>
    internal enum SpotReject
    {
        Start,
        Biome,
        Edge,
        Dry,
        Steep,
        Buildings,
        Places,
        Spacing
    }

    internal sealed class SpotResult
    {
        internal bool Found;
        internal float X, Z, Y;
        internal int Tries;
        internal ulong Seed;
        internal readonly int[] Rejected = new int[Enum.GetValues(typeof(SpotReject)).Length];

        /// <summary>One English line for the log: how many tries, and how many points each rule turned away.</summary>
        internal string Describe(int level)
        {
            var sb = new StringBuilder();
            sb.Append(Found ? "spot found for a level " : "no spot for a level ").Append(level.ToString(CultureInfo.InvariantCulture)).Append(" map");
            if (Found) sb.Append(" at ").Append(X.ToString("0", CultureInfo.InvariantCulture)).Append(' ').Append(Z.ToString("0", CultureInfo.InvariantCulture));
            sb.Append(" in ").Append(Tries.ToString(CultureInfo.InvariantCulture)).Append(" tries (rejected: ");
            for (int i = 0; i < Rejected.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(((SpotReject)i).ToString().ToLowerInvariant()).Append(' ').Append(Rejected[i].ToString(CultureInfo.InvariantCulture));
            }
            return sb.Append(')').ToString();
        }
    }

    /// <summary>Points kept in a grid so "is any of them within r of here" does not read every one (a world can have a hundred thousand pieces).</summary>
    internal sealed class SpotPointIndex
    {
        private const float Cell = 128f;
        private readonly Dictionary<long, List<SpotPoint>> _cells = new Dictionary<long, List<SpotPoint>>();

        internal int Count { get; private set; }

        private static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        internal void Add(float x, float z)
        {
            long key = Key((int)Math.Floor(x / Cell), (int)Math.Floor(z / Cell));
            if (!_cells.TryGetValue(key, out List<SpotPoint> list)) _cells[key] = list = new List<SpotPoint>();
            list.Add(new SpotPoint(x, z));
            Count++;
        }

        /// <summary>True when any point is closer than <paramref name="distance"/> (flat) to (x, z).</summary>
        internal bool AnyWithin(float x, float z, float distance)
        {
            if (Count == 0) return false;
            int cx0 = (int)Math.Floor((x - distance) / Cell), cx1 = (int)Math.Floor((x + distance) / Cell);
            int cz0 = (int)Math.Floor((z - distance) / Cell), cz1 = (int)Math.Floor((z + distance) / Cell);
            for (int cx = cx0; cx <= cx1; cx++)
                for (int cz = cz0; cz <= cz1; cz++)
                    if (_cells.TryGetValue(Key(cx, cz), out List<SpotPoint> list))
                        foreach (SpotPoint p in list)
                            if (p.FlatDistanceTo(x, z) < distance) return true;
            return false;
        }
    }

    internal static class SpotChooser
    {
        /// <summary>
        /// Chooses a spot for a map of <paramref name="level"/>, or says why not. Deterministic: the same arguments and the same seed give the same answer.
        /// <paramref name="start"/> is the world's start (the centre when it has none); <paramref name="buildings"/> the players' pieces, kept clear by
        /// limits.BuildingClear; <paramref name="places"/> the world's own places (each kept clear by its radius plus limits.LocationMargin);
        /// <paramref name="inUse"/> the spots of maps not dug yet (kept limits.SpotSpacing apart).
        /// </summary>
        internal static SpotResult Choose(ISpotTerrain terrain, int level, ulong seed, SpotPoint start, SpotPointIndex buildings, IList<SpotCircle> places,
            IList<SpotPoint> inUse, SpotLimits limits)
        {
            if (terrain == null) throw new ArgumentNullException(nameof(terrain));
            limits = limits ?? new SpotLimits();
            level = TreasureRules.ClampLevel(level);
            var result = new SpotResult { Seed = seed };
            var rng = new SeededRandom(seed);
            bool swamp = TreasureRules.TierOfLevel(level) == TreasureRules.TierOfBiome("Swamp");
            long asked = (long)limits.Tries * (swamp ? Math.Max(1, limits.SwampTriesFactor) : 1);
            int tries = (int)Math.Max(1L, Math.Min(asked, (long)SpotLimits.HardMaxTries));
            float water = terrain.WaterLevel;
            float tan = (float)Math.Tan(limits.MaxSlopeDegrees * Math.PI / 180.0);
            float reach = SpotLimits.Reach;

            for (int i = 0; i < tries; i++)
            {
                result.Tries = i + 1;

                // a point drawn uniformly over the disc's AREA (the square root of the draw is the radius: a plain radius would crowd the centre)
                double angle = rng.NextDouble() * Math.PI * 2.0;
                double radius = Math.Sqrt(rng.NextDouble()) * limits.WorldRadius;
                float x = (float)(Math.Cos(angle) * radius), z = (float)(Math.Sin(angle) * radius);

                // 2. away from the start
                if (start.FlatDistanceTo(x, z) < limits.StartClear) { result.Rejected[(int)SpotReject.Start]++; continue; }

                // 3. the map's own biome
                if (!TreasureRules.BiomeFitsLevel(terrain.BiomeAt(x, z), level)) { result.Rejected[(int)SpotReject.Biome]++; continue; }

                // 4. not at the edge of it: the same biome a margin away on each side
                float m = limits.BiomeMargin;
                if (!TreasureRules.BiomeFitsLevel(terrain.BiomeAt(x + m, z), level) || !TreasureRules.BiomeFitsLevel(terrain.BiomeAt(x - m, z), level)
                    || !TreasureRules.BiomeFitsLevel(terrain.BiomeAt(x, z + m), level) || !TreasureRules.BiomeFitsLevel(terrain.BiomeAt(x, z - m), level))
                { result.Rejected[(int)SpotReject.Edge]++; continue; }

                // 5. dry ground: the point and the ring round it above the water by the margin (the Swamp's own, smaller one: see SpotLimits.SwampDryMargin)
                float y = terrain.HeightAt(x, z);
                float east = terrain.HeightAt(x + reach, z), west = terrain.HeightAt(x - reach, z), north = terrain.HeightAt(x, z + reach), south = terrain.HeightAt(x, z - reach);
                float floor = water + (swamp ? limits.SwampDryMargin : limits.DryMargin);
                if (y < floor || east < floor || west < floor || north < floor || south < floor) { result.Rejected[(int)SpotReject.Dry]++; continue; }

                // 6. not steep: the gradient over the ring
                float gx = (east - west) / (2f * reach), gz = (north - south) / (2f * reach);
                if (Math.Sqrt(gx * gx + gz * gz) > tan) { result.Rejected[(int)SpotReject.Steep]++; continue; }

                // 7. away from the players' pieces
                if (buildings != null && buildings.AnyWithin(x, z, limits.BuildingClear)) { result.Rejected[(int)SpotReject.Buildings]++; continue; }

                // 8. away from the world's own places
                if (InPlace(places, x, z, limits.LocationMargin)) { result.Rejected[(int)SpotReject.Places]++; continue; }

                // 9. away from the spots already in use
                if (Near(inUse, x, z, limits.SpotSpacing)) { result.Rejected[(int)SpotReject.Spacing]++; continue; }

                result.Found = true;
                result.X = x;
                result.Z = z;
                result.Y = y;
                return result;
            }
            return result;
        }

        private static bool InPlace(IList<SpotCircle> places, float x, float z, float margin)
        {
            if (places == null) return false;
            for (int i = 0; i < places.Count; i++)
            {
                SpotCircle c = places[i];
                float dx = c.X - x, dz = c.Z - z, r = c.Radius + margin;
                if (dx * dx + dz * dz < r * r) return true;
            }
            return false;
        }

        private static bool Near(IList<SpotPoint> spots, float x, float z, float distance)
        {
            if (spots == null) return false;
            for (int i = 0; i < spots.Count; i++)
                if (spots[i].FlatDistanceTo(x, z) < distance) return true;
            return false;
        }

        // WHERE A GUARDIAN STANDS (2026-12-14: a Swamp chest rose with fewer guardians than its level promised, because every point of the
        // old ring was under water + 0.4 m). First the old ring, five to nine metres out, ten tries; then the NEAREST dry ground, outward from
        // 3 m to 15 m in 1 m steps on 16 bearings starting at 0 degrees, so the four 3 m ring points the chooser already found dry (rule 5) are
        // always reached; false only when nothing within 15 m is dry. `margin` is the ground's height over the water a guardian needs: the
        // chest's own margin for a Swamp map (0.3 m), else 0.4 m. Pure: the game passes its ground height and its dice.
        internal static bool GuardianSpot(float cx, float cz, Func<float, float, float> ground, float water, float margin, Func<double> dice, out float gx, out float gz)
        {
            float floor = water + margin;
            for (int tries = 0; tries < 10; tries++)
            {
                double a = dice() * Math.PI * 2.0, r = 5.0 + dice() * 4.0;
                gx = cx + (float)(Math.Cos(a) * r); gz = cz + (float)(Math.Sin(a) * r);
                if (ground(gx, gz) >= floor) return true;
            }
            for (int r = 3; r <= 15; r++)
                for (int k = 0; k < 16; k++)
                {
                    double a = k * Math.PI * 2.0 / 16.0;
                    gx = cx + (float)(Math.Cos(a) * r); gz = cz + (float)(Math.Sin(a) * r);
                    if (ground(gx, gz) >= floor) return true;
                }
            gx = cx; gz = cz;
            return false;
        }
    }
}
