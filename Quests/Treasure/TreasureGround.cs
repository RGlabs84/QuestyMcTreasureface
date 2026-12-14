// Ground height for the chest and its guardians: the world as the dig left it, not as it was generated (found by the first game test, T5c: the risen chest stood
// 1.68 m above its own hole). The reader is a copy of TortalPortal 1.7.0's GroundProbe (libs-Tools TERRAIN-COMPILER-AND-OPS-FACTS.md sections 7 and 10), cut to what this
// mod asks of it: the height at a point.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace QuestMod.Quests.Treasure
{
    /// <summary>The one decision, pure so that the offline rig runs it: the live ground wins over the generated ground whenever the server could read it.</summary>
    internal static class TreasureGround
    {
        // THE BURIED-CHEST LOOK (owner, 2026-12-14: "vanilla buried chest"). Read from the game's own prefab TreasureChest_meadows_buried (libs-Tools has only its name; the
        // numbers were read out of the game's bundles c4210710/e6bae5dd with UnityPy, 1.0.32): the prefab root is stored at y -1.5 and turned (-0.088, -0.717, -0.104, 0.684) =
        // a yaw plus a 15.6 degree lean about the chest's own long (x) axis, and the chest model is 0.79 m tall with its feet at the root. Vanilla puts it there inside the
        // location ShipSetting01, under the sand: 1.5 m down it is wholly out of sight. A chest the digger must SEE and USE cannot be that deep, so the lean is vanilla's and
        // the depth is half the model: the feet ChestSunkMetres under the live ground (the body is 0.74 m tall, the lid 0.79 m).
        /// <summary>How far the chest's foot stands below the ground the dig left (about half its body).</summary>
        internal const float ChestSunkMetres = 0.40f;

        /// <summary>The lean of the buried chest about its own long axis, as the vanilla prefab has it (15.63 degrees measured, -0.9 degrees the other way ignored).</summary>
        internal const float ChestLeanDegrees = 15.6f;

        /// <summary>The lean as the DLL says it (a read through the member, so that an offline rig reads the shipped value and not a constant it compiled in).</summary>
        internal static float ChestLean() => ChestLeanDegrees;

        /// <summary>The depth as the DLL says it (see ChestLean).</summary>
        internal static float ChestSunk() => ChestSunkMetres;

        /// <summary>The height of a chest's foot on ground at <paramref name="ground"/>: set into it at once, the place the server writes into the chest's object.</summary>
        internal static float ChestFootHeight(float ground) => ground - ChestSunkMetres;

        /// <summary>The height to stand a chest or a guardian on. <paramref name="live"/> is null when the server could not read the ground (no world generator, a read that threw).</summary>
        internal static float Pick(float generated, float? live)
        {
            if (live.HasValue && !float.IsNaN(live.Value) && !float.IsInfinity(live.Value) && Math.Abs(live.Value) < 100000f) return live.Value;
            return generated;
        }
    }

    // WHERE THE GROUND IS NOW, read on the server with nothing loaded. WHAT IT RESTS ON (libs-Tools first, then the 1.0.32 decompile, assembly_valheim):
    //   - A DEDICATED SERVER HAS NO HEIGHTMAP AND NO TERRAIN COLLIDER where a player stands (TERRAIN-COMPILER-AND-OPS-FACTS.md section 7: its reference position is parked
    //     at 1e6,0,1e6 and it only ghost-generates zones), so ZoneSystem.GetGroundHeight (a raycast, ZoneSystem.cs:2738-2759) has nothing to hit and answers its fallback.
    //     So the server rebuilds the mesh height the way the game builds it, from data it does hold:
    //   - the generated mesh: HeightmapBuilder.Build (HeightmapBuilder.cs:149-215): a zone whose four corner biomes agree samples GetBiomeHeight for that biome, else the four
    //     corner biomes' heights are smoothstep-lerped across the 64 m zone. (WorldGenerator.GetHeight, which the old code used, is the un-blended single-biome height.)
    //   - the work done on it: a zone's terrain compiler is a persistent ZDO at the zone's centre carrying TCData (ZDOVars.cs:29); TerrainComp.Save (TerrainComp.cs:177-219)
    //     writes it as a gzip'd package, and TerrainComp.ApplyToHeightmap (:380-405) adds level + smooth to each vertex, clamped to base +/- 8. A pickaxe's terrain operation
    //     (TerrainOp.Awake, TerrainOp.cs) saves it on the machine that struck, in the same call, and the ZDO reaches the server with the next sync.
    //   - a point between four vertices is bilinear, as the collision mesh is, to within centimetres.
    // WHAT IT LACKS: the blow that is landing is in the server's table only once its ZDO has synced (one blow lowers the ground by about a quarter of a metre), and ground
    // changed by anything other than a terrain compiler (a mod that rewrites the mesh) is not seen. Where the read cannot be made, the caller keeps the generated height.
    // One instance per job: it remembers every zone and vertex it touched, so a later job reads the ground again.
    internal sealed class LiveGround
    {
        private const int ZoneSize = 64;
        private const int VertexPitch = ZoneSize + 1;
        private const float MaxTerraformDelta = 8f;   // TerrainComp.ApplyToHeightmap's own clamp

        private sealed class ZoneData
        {
            internal Heightmap.Biome B0, B1, B2, B3;
            internal bool SingleBiome;
            internal float[] Deltas;   // level + smooth per vertex, row-major (z * 65 + x), or null when nothing was worked here
        }

        private readonly Dictionary<long, ZoneData> _zones = new Dictionary<long, ZoneData>();
        private readonly Dictionary<long, float> _vertices = new Dictionary<long, float>();

        /// <summary>True when the generated mesh can be rebuilt at all (the world generator is up).</summary>
        internal static bool Ready => WorldGenerator.instance != null;

        /// <summary>The mesh height at a point, with the stored terrain work applied; null when it cannot be read.</summary>
        internal float? TryHeightAt(float x, float z)
        {
            if (!Ready || ZDOMan.instance == null) return null;
            try
            {
                int gx = Mathf.FloorToInt(x), gz = Mathf.FloorToInt(z);
                float fx = x - gx, fz = z - gz;
                float h00 = Vertex(gx, gz), h10 = Vertex(gx + 1, gz), h01 = Vertex(gx, gz + 1), h11 = Vertex(gx + 1, gz + 1);
                return Mathf.Lerp(Mathf.Lerp(h00, h10, fx), Mathf.Lerp(h01, h11, fx), fz);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning($"treasure: the live ground at {x:0} {z:0} could not be read, the generated ground is used there: {e.GetType().Name}: {e.Message}");
                return null;
            }
        }

        /// <summary>The height to stand on: the live ground when it can be read, else the generated ground.</summary>
        internal float HeightAt(float x, float z, float generated) => TreasureGround.Pick(generated, TryHeightAt(x, z));

        private float Vertex(int gx, int gz)
        {
            long key = Pack(gx, gz);
            if (_vertices.TryGetValue(key, out float cached)) return cached;

            // ZoneSystem.GetZone's arithmetic: floor((p + 32) / 64); a vertex on a shared edge resolves to the eastern or northern zone's first column, which holds the same value
            int zx = Mathf.FloorToInt((gx + 32) / (float)ZoneSize);
            int zz = Mathf.FloorToInt((gz + 32) / (float)ZoneSize);
            ZoneData zone = Zone(zx, zz);
            int vx = gx - (zx * ZoneSize - ZoneSize / 2);
            int vz = gz - (zz * ZoneSize - ZoneSize / 2);

            WorldGenerator wg = WorldGenerator.instance;
            float h;
            if (zone.SingleBiome)
            {
                h = wg.GetBiomeHeight(zone.B0, gx, gz, out _);
            }
            else
            {
                float t2 = DUtils.SmoothStep(0f, 1f, vx / (float)ZoneSize);
                float t = DUtils.SmoothStep(0f, 1f, vz / (float)ZoneSize);
                float h0 = wg.GetBiomeHeight(zone.B0, gx, gz, out _);
                float h1 = wg.GetBiomeHeight(zone.B1, gx, gz, out _);
                float h2 = wg.GetBiomeHeight(zone.B2, gx, gz, out _);
                float h3 = wg.GetBiomeHeight(zone.B3, gx, gz, out _);
                h = DUtils.Lerp(DUtils.Lerp(h0, h1, t2), DUtils.Lerp(h2, h3, t2), t);
            }
            if (zone.Deltas != null)
            {
                float delta = zone.Deltas[vz * VertexPitch + vx];
                if (delta != 0f) h = Mathf.Clamp(h + delta, h - MaxTerraformDelta, h + MaxTerraformDelta);
            }
            _vertices[key] = h;
            return h;
        }

        private ZoneData Zone(int zx, int zz)
        {
            long key = Pack(zx, zz);
            if (_zones.TryGetValue(key, out ZoneData known)) return known;

            // HeightmapBuilder.Build samples the four corners of the zone's vertex grid through GetBiome
            WorldGenerator wg = WorldGenerator.instance;
            float x0 = zx * ZoneSize - ZoneSize / 2, z0 = zz * ZoneSize - ZoneSize / 2;
            var zone = new ZoneData
            {
                B0 = wg.GetBiome(x0, z0),
                B1 = wg.GetBiome(x0 + ZoneSize, z0),
                B2 = wg.GetBiome(x0, z0 + ZoneSize),
                B3 = wg.GetBiome(x0 + ZoneSize, z0 + ZoneSize)
            };
            zone.SingleBiome = zone.B1 == zone.B0 && zone.B2 == zone.B0 && zone.B3 == zone.B0;
            zone.Deltas = LoadDeltas(zx, zz);
            _zones[key] = zone;
            return zone;
        }

        // The zone's terrain compiler sits at (zx*64, 0, zz*64), in the server's own sector list for that zone (nothing need be loaded).
        // Found by carrying TCData, not by prefab name, so a modded compiler prefab still resolves.
        private static float[] LoadDeltas(int zx, int zz)
        {
            var at = new Vector3(zx * ZoneSize, 0f, zz * ZoneSize);
            var raw = new List<ZDO>();
            ZDOMan.instance.FindObjects(ZoneSystem.GetZone(at), raw, new HashSet<ZoneSystem.SectorIndex>());
            foreach (ZDO zdo in raw)
            {
                if (zdo == null || !zdo.IsValid()) continue;
                byte[] data = zdo.GetByteArray(ZDOVars.s_TCData);
                if (data == null) continue;
                Vector3 p = zdo.GetPosition();
                if (Mathf.Abs(p.x - at.x) > 2f || Mathf.Abs(p.z - at.z) > 2f) continue;
                try
                {
                    return ParseDeltas(data);
                }
                catch (Exception e)
                {
                    Plugin.Log?.LogWarning($"treasure: the terrain work of zone {zx},{zz} could not be read, the untouched ground is used there: {e.GetType().Name}: {e.Message}");
                    return null;
                }
            }
            return null;
        }

        // TerrainComp.Load's read order (TerrainComp.cs:247-), the paint section ignored
        private static float[] ParseDeltas(byte[] data)
        {
            var pkg = new ZPackage(Utils.Decompress(data));
            pkg.ReadInt();       // the data version
            pkg.ReadInt();       // m_operations
            pkg.ReadVector3();   // m_lastOpPoint
            pkg.ReadSingle();    // m_lastOpRadius
            int count = pkg.ReadInt();
            if (count != VertexPitch * VertexPitch) return null;
            var deltas = new float[count];
            bool any = false;
            for (int i = 0; i < count; i++)
            {
                if (!pkg.ReadBool()) continue;
                float level = pkg.ReadSingle(), smooth = pkg.ReadSingle();
                deltas[i] = level + smooth;
                any |= deltas[i] != 0f;
            }
            return any ? deltas : null;
        }

        private static long Pack(int a, int b) => ((long)a << 32) | ((long)b & 0xFFFFFFFFL);
    }
}
