// The notice board (ASSET-001) from the approved export to ONE LZ4 bundle beside QuestMod.dll, in one editor start:
//   import    the FBX, the collider FBX and the 18 maps; axis, scale, triangles, the empties and THE FACING measured
//   materials six Standard materials, by NAME (Unity reorders slots), keywords baked in (a property block cannot switch one on)
//   prefab    QuestMod_NoticeBoard: "model" (the FBX's objects, unlinked), "colliders" (the hand-over's three boxes ONLY: the
//             collider FBX draws nothing and is only measured against the table), "markers" (InteractionPoint, NoticeDrawArea)
//   bundle    BuildAssetBundles with ChunkBasedCompression (LZ4), then a probe of the BUILT file: null meshes, materials, textures,
//             shader, colliders, triangles, and renders made from what the file holds
// Modelled on GuildyMcWarface's Unity/Assets/Editor (GmwImport, GmwMaterials, GmwPrefabs, GmwBundle): the same importer settings,
// the same Standard material recipe, the same probe. No game component is in the bundle: the plugin hangs this under its own
// ZNetView at runtime (Quests/Server/NoticeBoardPrefab.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Qmb
{
    public static class Board
    {
        public static string OutDir => Path.Combine(Kit.ProjectRoot, "AssetBundles");

        public static void All()
        {
            Report.FailedSteps = 0;
            Step("import", Import);
            Step("materials", r => { BuildMaterials(r); AssetDatabase.SaveAssets(); });
            Step("prefab", BuildPrefab);
            Step("bundle", BuildBundle);
            if (Application.isBatchMode) EditorApplication.Exit(Report.FailedSteps > 0 ? 1 : 0);
        }

        private static void Step(string name, Action<Report> body)
        {
            var rep = new Report(name);
            try { body(rep); rep.Finish(false); }
            catch (Exception ex) { rep.Crash(ex, false); }
        }

        // ---- bounds of meshes, from the meshes themselves (works on an asset that is in no scene) ----
        private static Bounds MeshBounds(IEnumerable<MeshFilter> filters)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var f in filters)
            {
                if (f == null || f.sharedMesh == null) continue;
                Bounds mb = f.sharedMesh.bounds;
                Matrix4x4 m = f.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 w = m.MultiplyPoint3x4(c);
                    if (!any) { b = new Bounds(w, Vector3.zero); any = true; } else b.Encapsulate(w);
                }
            }
            return b;
        }

        private static string V(Vector3 v) => $"({v.x:0.000}, {v.y:0.000}, {v.z:0.000})";

        // ---- step 1: import ---------------------------------------------------------------------------------------------------
        public static void Import(Report rep)
        {
            if (PlayerSettings.colorSpace != ColorSpace.Linear) { PlayerSettings.colorSpace = ColorSpace.Linear; rep.Line("colour space set to Linear"); }   // Valheim renders in linear space
            AssetDatabase.Refresh();

            int texOk = 0;
            foreach (var m in Kit.Mats)
            {
                foreach (string suffix in new[] { "_d", "_n", "_m" })
                {
                    string path = $"{Kit.Textures}/{m.tex}{suffix}.png";
                    var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (ti == null) { rep.Check(false, $"texture {path} is missing"); continue; }
                    ti.textureType = suffix == "_n" ? TextureImporterType.NormalMap : TextureImporterType.Default;
                    ti.sRGBTexture = suffix == "_d";                          // _n and _m are linear data
                    ti.alphaSource = TextureImporterAlphaSource.FromInput;     // _m: smoothness in A
                    ti.alphaIsTransparency = false;
                    ti.mipmapEnabled = true;
                    ti.wrapMode = TextureWrapMode.Repeat;                      // the hand-over: tiling 1, wrap repeat
                    ti.anisoLevel = 4;
                    // a map that is one flat value is held at 64 px (measured on the file, not assumed)
                    bool flat = suffix == "_m" && IsFlat(Path.Combine(Kit.ProjectRoot, path));
                    ti.maxTextureSize = flat ? 64 : 1024;
                    // DXT with crunch at quality 75 on every map (the owner, 2026-12-14: "Compress textures", the DLL was 13.5 MB with BC7 albedo and plain DXT).
                    // Crunch works only on DXT, so the albedo leaves BC7 (CompressedHQ); the flat 64 px maps are left uncrunched (nothing to gain).
                    ti.textureCompression = TextureImporterCompression.Compressed;
                    ti.crunchedCompression = !flat;
                    ti.compressionQuality = 75;
                    ti.isReadable = false;
                    ti.SaveAndReimport();
                    var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    if (t != null) { texOk++; rep.Line($"  {Path.GetFileName(path)} {t.width}x{t.height} {t.format} sRGB={ti.sRGBTexture} type={ti.textureType}{(flat ? " (flat: 64 px)" : "")}"); }
                }
            }
            rep.Check(texOk == Kit.Mats.Length * 3, $"{Kit.Mats.Length * 3} maps imported ({texOk} of {Kit.Mats.Length * 3}: three per material, six materials)");

            foreach (string name in new[] { Kit.Fbx, Kit.ColliderFbx })
            {
                string path = $"{Kit.Models}/{name}.fbx";
                var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                if (mi == null) { rep.Check(false, $"model {path} is missing"); continue; }
                mi.globalScale = 1f;
                mi.useFileScale = true;
                mi.bakeAxisConversion = true;                 // no -90/180 node rotations left on the objects
                mi.importCameras = false; mi.importLights = false; mi.importAnimation = false;
                mi.animationType = ModelImporterAnimationType.None;
                mi.importBlendShapes = false; mi.importVisibility = false;
                mi.importNormals = ModelImporterNormals.Import;
                mi.importTangents = ModelImporterTangents.CalculateMikk;
                mi.meshCompression = ModelImporterMeshCompression.Off;
                mi.isReadable = false;
                mi.weldVertices = true;
                mi.indexFormat = ModelImporterIndexFormat.UInt16;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;   // keeps the slot NAMES; the real materials are assigned by name
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.SaveAndReimport();
            }

            var go = AssetDatabase.LoadAssetAtPath<GameObject>($"{Kit.Models}/{Kit.Fbx}.fbx");
            if (go == null) { rep.Check(false, "the board: no GameObject after import"); return; }
            var filters = go.GetComponentsInChildren<MeshFilter>(true);
            Bounds b = MeshBounds(filters);
            int tris = Kit.Triangles(go);
            bool unit = filters.All(f => (f.transform.lossyScale - Vector3.one).sqrMagnitude < 1e-8f);
            bool unrot = filters.All(f => Quaternion.Angle(f.transform.rotation, Quaternion.identity) < 0.01f);
            rep.Line($"board: size x {b.size.x:0.000} y {b.size.y:0.000} z {b.size.z:0.000}; min {V(b.min)} max {V(b.max)}; {tris} tris; {filters.Length} meshes");
            foreach (var f in filters.OrderBy(f => f.name))
                rep.Line($"    {f.name}  pos {V(f.transform.position)}  verts {f.sharedMesh.vertexCount}  slots {f.GetComponent<Renderer>().sharedMaterials.Length} ({string.Join(", ", f.GetComponent<Renderer>().sharedMaterials.Select(x => x != null ? x.name : "NULL"))})");
            rep.Check(Mathf.Abs(b.size.x - Kit.SizeX) < 0.02f && Mathf.Abs(b.size.y - Kit.SizeY) < 0.02f && Mathf.Abs(b.size.z - Kit.SizeZ) < 0.02f,
                $"Y is up and the scale is metres (width {b.size.x:0.000}/{Kit.SizeX}, height {b.size.y:0.000}/{Kit.SizeY}, depth {b.size.z:0.000}/{Kit.SizeZ})");
            rep.Check(b.min.y > -0.02f && b.min.y < 0.02f, $"the origin is on the ground: the lowest point is {b.min.y:0.000} m");
            rep.Check(Mathf.Abs(b.center.x) < 0.05f && Mathf.Abs(b.center.z) < 0.05f, $"the origin is on the post's axis: the bounds' centre is {b.center.x:0.000}, {b.center.z:0.000} on the ground");
            rep.Check(tris == Kit.Tris, $"{tris} triangles (export.json says {Kit.Tris})");
            rep.Check(filters.Length == 6, $"six meshes ({filters.Length})");
            rep.Check(unit && unrot, $"every mesh has scale 1 and no rotation (scale1={unit}, unrotated={unrot})");
            rep.Check(filters.All(f => f.GetComponent<Renderer>().sharedMaterials.Length == 1 && f.GetComponent<Renderer>().sharedMaterial != null && f.name.EndsWith(f.GetComponent<Renderer>().sharedMaterial.name, StringComparison.Ordinal)),
                "each mesh NoticeBoard_<Slot> carries the one material Board_<Slot> its name ends with");

            // THE FACING (the hand-over's first NOT ASSESSED): the notices are pinned on the face, and the face looks to -z
            var parchment = filters.Where(f => f.name.EndsWith("Parchment", StringComparison.Ordinal)).ToArray();
            Bounds pb = MeshBounds(parchment);
            rep.Check(parchment.Length == 1 && pb.center.z < -0.15f && pb.min.z < -0.2f, $"the face looks to -z: the pinned notices (NoticeBoard_Parchment) sit at z {pb.min.z:0.000} .. {pb.max.z:0.000}, in front of the face box (front at -0.215)");

            Transform ip = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "InteractionPoint");
            Transform da = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "NoticeDrawArea");
            rep.Check(ip != null && (ip.position - Kit.InteractionPoint).magnitude < 0.01f, $"the empty InteractionPoint is at {(ip != null ? V(ip.position) : "missing")} (hand-over {V(Kit.InteractionPoint)})");
            rep.Check(da != null && (da.position - Kit.DrawAreaCentre).magnitude < 0.01f, $"the empty NoticeDrawArea is at {(da != null ? V(da.position) : "missing")} (hand-over {V(Kit.DrawAreaCentre)})");

            // the collider FBX against the table the prefab is built from: the two must agree
            var cgo = AssetDatabase.LoadAssetAtPath<GameObject>($"{Kit.Models}/{Kit.ColliderFbx}.fbx");
            foreach (var box in Kit.Boxes)
            {
                var f = cgo != null ? cgo.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(x => x.name == box.name) : null;
                Bounds cb = f != null ? MeshBounds(new[] { f }) : new Bounds();
                bool ok = f != null && (cb.center - box.centre).magnitude < 0.005f && (cb.size - box.size).magnitude < 0.005f;
                rep.Check(ok, $"{box.name} in the collider FBX: centre {V(cb.center)} size {V(cb.size)} (table {V(box.centre)} {V(box.size)})");
            }

            var tiles = new List<Texture2D> { Shots.Render(go, 0f, 8f, 384), Shots.Render(go, 35f, 12f, 384), Shots.Render(go, 90f, 8f, 384), Shots.Render(go, 215f, 12f, 384) };
            Shots.Sheet(tiles, 4, Path.Combine(Kit.ReportDir, "import_sheet.png"));
            rep.Line("render: Reports/import_sheet.png (the FBX as imported, untextured: front yaw 0, front three-quarter yaw 35, side yaw 90, back three-quarter yaw 215)");
            AssetDatabase.SaveAssets();
        }

        private static bool IsFlat(string file)
        {
            if (!File.Exists(file)) return false;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!t.LoadImage(File.ReadAllBytes(file))) return false;
                Color32[] px = t.GetPixels32();
                Color32 a = px[0];
                foreach (var p in px) if (p.r != a.r || p.g != a.g || p.b != a.b || p.a != a.a) return false;
                return true;
            }
            finally { UnityEngine.Object.DestroyImmediate(t); }
        }

        // ---- step 2: materials ------------------------------------------------------------------------------------------------
        // Unity Standard (metallic workflow), as the sibling's kit: _MainTex albedo (sRGB), _BumpMap normal (linear), _MetallicGlossMap metal R, smoothness A.
        // libs-Tools BLENDER-UNITY-PIPELINE-KIT/VALHEIM-ASSET-INTEGRATION.md section 6: Standard works for props and pieces in Valheim (it ships in the game's
        // dependency bundles); bake the keywords in the editor.
        public static Material FindMat(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{Kit.Materials}/{name}.mat");

        public static void BuildMaterials(Report rep)
        {
            Kit.EnsureFolder(Kit.Materials);
            Shader standard = Shader.Find("Standard");
            rep.Check(standard != null, "the Standard shader is available");
            foreach (var m in Kit.Mats)
            {
                string path = $"{Kit.Materials}/{m.name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) { mat = new Material(standard) { name = m.name }; AssetDatabase.CreateAsset(mat, path); }
                mat.shader = standard;
                var d = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Kit.Textures}/{m.tex}_d.png");
                var n = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Kit.Textures}/{m.tex}_n.png");
                var g = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Kit.Textures}/{m.tex}_m.png");
                mat.SetTexture("_MainTex", d);
                mat.SetTexture("_BumpMap", n);
                mat.SetTexture("_MetallicGlossMap", g);
                mat.SetFloat("_BumpScale", 1f);
                mat.SetFloat("_GlossMapScale", 1f);
                mat.SetFloat("_SmoothnessTextureChannel", 0f);          // 0 = the metallic map's alpha
                mat.SetFloat("_Mode", 0f);                               // opaque
                mat.SetColor("_Color", Color.white);                     // no tint (the hand-over)
                mat.EnableKeyword("_NORMALMAP");
                mat.EnableKeyword("_METALLICGLOSSMAP");
                mat.DisableKeyword("_EMISSION");                         // no emission (the hand-over)
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
                mat.SetTextureScale("_MainTex", Vector2.one);            // tiling 1: 1 UV unit = 1 m
                mat.SetTextureOffset("_MainTex", Vector2.zero);
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);

                var ni = AssetImporter.GetAtPath($"{Kit.Textures}/{m.tex}_n.png") as TextureImporter;
                var gi = AssetImporter.GetAtPath($"{Kit.Textures}/{m.tex}_m.png") as TextureImporter;
                bool ok = d != null && n != null && g != null && ni != null && ni.textureType == TextureImporterType.NormalMap && gi != null && !gi.sRGBTexture
                          && mat.IsKeywordEnabled("_NORMALMAP") && mat.IsKeywordEnabled("_METALLICGLOSSMAP");
                rep.Check(ok, $"{m.name}: albedo {(d ? d.name : "-")}, normal {(n ? n.name : "-")} (linear normal map), metallic/smoothness {(g ? g.name : "-")} (linear), tiling 1, keywords {string.Join(" ", mat.shaderKeywords)}");
            }
        }

        /// <summary>Gives every renderer the material named like the one it imported with; never by slot index.</summary>
        public static void Assign(GameObject root, out int assigned, out int total)
        {
            assigned = 0; total = 0;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var src = r.sharedMaterials;
                var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    total++;
                    string name = src[i] != null ? src[i].name : "";
                    Material mine = Kit.Mats.Any(m => m.name == name) ? FindMat(name) : null;
                    if (mine == null)
                    {
                        // the object's own name ends with its slot (NoticeBoard_<Slot>, material Board_<Slot>); longest first, so WoodDark is never Wood
                        var hit = Kit.Mats.Where(m => r.name.EndsWith(m.name, StringComparison.Ordinal)).OrderByDescending(m => m.name.Length).FirstOrDefault();
                        if (hit.name != null) mine = FindMat(hit.name);
                    }
                    dst[i] = mine != null ? mine : src[i];
                    if (mine != null) assigned++;
                }
                r.sharedMaterials = dst;
            }
        }

        // ---- step 3: the prefab -----------------------------------------------------------------------------------------------
        private static GameObject Child(GameObject parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            return go;
        }

        public static void BuildPrefab(Report rep)
        {
            Kit.EnsureFolder(Kit.Prefabs);
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{Kit.Models}/{Kit.Fbx}.fbx");
            if (src == null) { rep.Check(false, "the board's model is missing"); return; }

            var root = new GameObject(Kit.PrefabName);
            var model = UnityEngine.Object.Instantiate(src);          // a plain copy: no link back to the FBX (a linked prefab drags the FBX into the bundle)
            model.name = "model";
            model.transform.SetParent(root.transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            Assign(model, out int assigned, out int total);
            var cols = Child(root, "colliders");
            var markers = Child(root, "markers");
            // the two empties leave the model for "markers", where the plugin reads them
            foreach (string e in new[] { "InteractionPoint", "NoticeDrawArea" })
            {
                Transform t = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == e);
                if (t != null) t.SetParent(markers.transform, true);
            }
            foreach (var box in Kit.Boxes)
            {
                var go = Child(cols, box.name);
                go.transform.localPosition = box.centre;
                go.AddComponent<BoxCollider>().size = box.size;
            }

            string path = $"{Kit.Prefabs}/{Kit.PrefabName}.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
            UnityEngine.Object.DestroyImmediate(root);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!saved || prefab == null) { rep.Check(false, "the prefab was not saved"); return; }

            var colliders = prefab.GetComponentsInChildren<Collider>(true);
            var mats = prefab.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).ToList();
            string mk = string.Join(", ", prefab.transform.Find("markers").Cast<Transform>().Select(t => $"{t.name} {V(t.localPosition)}"));
            rep.Line($"{Kit.PrefabName}: {colliders.Length} colliders; markers: {mk}");
            rep.Check(colliders.Length == 3 && colliders.All(c => c is BoxCollider), $"three colliders, all boxes ({colliders.Count(c => c is BoxCollider)} of {colliders.Length})");
            rep.Check(Kit.Boxes.All(bx => { var t = prefab.transform.Find("colliders/" + bx.name); var c = t != null ? t.GetComponent<BoxCollider>() : null; return c != null && (t.localPosition - bx.centre).magnitude < 0.001f && (c.size - bx.size).magnitude < 0.001f; }),
                "each box is where the hand-over's table puts it, at its size");
            rep.Check(assigned == total && total == 6 && mats.All(m => m != null && Kit.Mats.Any(k => k.name == m.name)), $"every renderer uses one of the six materials, by name ({assigned} of {total})");
            rep.Check(Kit.Triangles(prefab) == Kit.Tris && prefab.GetComponentsInChildren<MeshFilter>(true).All(f => f.sharedMesh != null), $"{Kit.Triangles(prefab)} triangles, no missing mesh");
            rep.Check(prefab.transform.Find("markers/InteractionPoint") != null && prefab.transform.Find("markers/NoticeDrawArea") != null, "markers/InteractionPoint and markers/NoticeDrawArea are there");
            rep.Check(prefab.GetComponentsInChildren<Component>(true).All(c => c is Transform || c is MeshFilter || c is MeshRenderer || c is BoxCollider),
                "nothing but transforms, meshes, renderers and boxes: no game component and no script in the bundle");
            AssetDatabase.SaveAssets();
        }

        /// <summary>Hides the model and draws every collider as a solid, so a render shows what the game will hit.</summary>
        public static void ShowColliders(GameObject inst)
        {
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            var solid = new Material(Shader.Find("Standard")) { color = new Color(0.85f, 0.45f, 0.25f) };
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            foreach (var col in inst.GetComponentsInChildren<Collider>(true))
            {
                var go = new GameObject("viz");
                go.transform.SetParent(col.transform, false);
                var mf = go.AddComponent<MeshFilter>();
                if (col is BoxCollider b) { mf.sharedMesh = cube; go.transform.localPosition = b.center; go.transform.localScale = b.size; }
                go.AddComponent<MeshRenderer>().sharedMaterial = solid;
            }
        }

        // ---- the build-menu icon: 64 px like the game's own piece icons, transparent, from the approved model ---------------------------
        // GuildyMcWarface's way (GmwBundle.cs:47-79): two renders of the same view, on black and on white; alpha is what the background changed.
        // Rendered at 256 px and averaged down to 64 (a render straight at 64 px is jagged), the front three-quarter view (yaw 35) with the notices showing.
        public const string Icons = "Assets/NoticeBoard/Icons";
        public static string IconPath => $"{Icons}/{Kit.IconName}.png";

        public static void BuildIcon(Report rep, GameObject prefab)
        {
            Kit.EnsureFolder(Icons);
            const int big = 256, px = Kit.IconPx, k = big / px;
            Texture2D onBlack = Shots.Render(prefab, 35f, 12f, big, Color.black), onWhite = Shots.Render(prefab, 35f, 12f, big, Color.white);
            Color[] kb = onBlack.GetPixels(), kw = onWhite.GetPixels();
            var full = new Color[kb.Length];
            for (int i = 0; i < full.Length; i++)
            {
                float alpha = Mathf.Clamp01(1f - Mathf.Max(kw[i].r - kb[i].r, Mathf.Max(kw[i].g - kb[i].g, kw[i].b - kb[i].b)));
                full[i] = alpha > 0.004f ? new Color(kb[i].r / alpha, kb[i].g / alpha, kb[i].b / alpha, alpha) : new Color(0, 0, 0, 0);
            }
            var small = new Color[px * px];
            int solid = 0;
            for (int y = 0; y < px; y++)
                for (int x = 0; x < px; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    for (int j = 0; j < k; j++)
                        for (int i = 0; i < k; i++)
                        {
                            Color c = full[(y * k + j) * big + x * k + i];
                            r += c.r * c.a; g += c.g * c.a; b += c.b * c.a; a += c.a;      // premultiplied, so the edge does not go dark
                        }
                    small[y * px + x] = a > 0f ? new Color(r / a, g / a, b / a, a / (k * k)) : new Color(0, 0, 0, 0);
                    if (a / (k * k) > 0.5f) solid++;
                }
            var icon = new Texture2D(px, px, TextureFormat.RGBA32, false);
            icon.SetPixels(small); icon.Apply();
            File.WriteAllBytes(Path.Combine(Kit.ProjectRoot, IconPath), icon.EncodeToPNG());
            File.WriteAllBytes(Path.Combine(Kit.ReportDir, "icon_64.png"), icon.EncodeToPNG());
            AssetDatabase.ImportAsset(IconPath, ImportAssetOptions.ForceUpdate);
            var ti = (TextureImporter)AssetImporter.GetAtPath(IconPath);
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.sRGBTexture = true;
            ti.maxTextureSize = px;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.textureCompression = TextureImporterCompression.Uncompressed;      // crunch and block compression ruin small UI icons
            ti.SaveAndReimport();
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(IconPath);
            rep.Check(sprite != null && sprite.texture.width == px && sprite.texture.height == px && solid > px * px / 20 && solid < px * px * 0.9f,
                $"icon {Kit.IconName}: a {px} x {px} sprite with a transparent background, {100f * solid / (px * px):0}% of it the board (Reports/icon_64.png)");
        }

        // ---- step 4: the bundle, and a probe of the BUILT file ----------------------------------------------------------------
        public static void BuildBundle(Report rep)
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { UnityEngine.Rendering.GraphicsDeviceType.Direct3D11, UnityEngine.Rendering.GraphicsDeviceType.Vulkan });
            string p = $"{Kit.Prefabs}/{Kit.PrefabName}.prefab";
            AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);     // re-baked meshes leave dead references until a prefab is reimported (GOTCHAS.md)
            BuildIcon(rep, AssetDatabase.LoadAssetAtPath<GameObject>(p));
            AssetDatabase.Refresh();
            Directory.CreateDirectory(OutDir);
            string file = Path.Combine(OutDir, Kit.BundleName);
            if (File.Exists(file)) File.Delete(file);
            var build = new AssetBundleBuild { assetBundleName = Kit.BundleName, assetNames = new[] { p, IconPath } };
            AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(OutDir, new[] { build }, BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64);
            rep.Check(manifest != null && manifest.GetAllAssetBundles().Contains(Kit.BundleName), "BuildAssetBundles (ChunkBasedCompression = LZ4) returned a manifest that lists the bundle");
            long size = File.Exists(file) ? new FileInfo(file).Length : 0;
            rep.Check(size > 1 * 1024 * 1024 && size < 40 * 1024 * 1024, $"bundle file {Kit.BundleName}: {size / 1048576f:0.00} MB, {size} bytes (expected 1 to 40 MB: 18 maps at up to 1024 px, 5,789 triangles)");
            string mf = file + ".manifest";
            string mfText = File.Exists(mf) ? File.ReadAllText(mf) : "";
            rep.Check(mfText.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0, $"the manifest lists the prefab {p}");
            rep.Check(mfText.IndexOf(".fbx", StringComparison.OrdinalIgnoreCase) < 0, "the manifest names no FBX as an asset (the prefab is an unlinked copy)");
            if (size > 0)
            {
                byte[] head = File.ReadAllBytes(file).Take(64).ToArray();
                string sig = System.Text.Encoding.ASCII.GetString(head.Take(7).ToArray());
                rep.Check(sig == "UnityFS", $"the file is a UnityFS bundle (first bytes '{sig}')");
            }

            // ---- probe the BUILT file ----
            if (size == 0) { rep.Check(false, "no bundle to probe"); return; }
            AssetBundle.UnloadAllAssetBundles(true);
            AssetBundle ab = AssetBundle.LoadFromFile(file);
            if (ab == null) { rep.Check(false, "the built bundle does not load"); return; }
            try
            {
                string[] all = ab.GetAllAssetNames();
                rep.Line($"built bundle holds {all.Length} named asset(s): {string.Join(", ", all)}");
                var go = ab.LoadAsset<GameObject>(Kit.PrefabName);
                if (go == null) { rep.Check(false, $"{Kit.PrefabName}: NOT in the built bundle"); return; }
                var filters = go.GetComponentsInChildren<MeshFilter>(true);
                var rends = go.GetComponentsInChildren<Renderer>(true);
                var cols = go.GetComponentsInChildren<Collider>(true);
                int nullMesh = filters.Count(f => f.sharedMesh == null);
                int nullMat = rends.Sum(r => r.sharedMaterials.Count(m => m == null));
                var matsUsed = rends.SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().ToList();
                int nullTex = matsUsed.Sum(m => new[] { "_MainTex", "_BumpMap", "_MetallicGlossMap" }.Count(pp => m.GetTexture(pp) == null));
                int badShader = matsUsed.Count(m => m.shader == null || m.shader.name != "Standard");
                int t = filters.Where(f => f.sharedMesh != null).Sum(f => (int)(f.sharedMesh.GetIndexCount(0) / 3));
                bool parts = go.transform.Find("model") != null && go.transform.Find("colliders") != null && go.transform.Find("markers") != null;
                rep.Check(nullMesh == 0 && filters.Length == 6, $"{filters.Length} meshes in the BUILT bundle, {nullMesh} null");
                rep.Check(nullMat == 0 && nullTex == 0 && badShader == 0 && matsUsed.Count == 6, $"{rends.Length} renderers: {nullMat} null materials, {matsUsed.Count} materials ({string.Join(", ", matsUsed.Select(m => m.name).OrderBy(s => s))}), {nullTex} null maps, {badShader} not Standard");
                rep.Check(matsUsed.All(m => m.IsKeywordEnabled("_NORMALMAP") && m.IsKeywordEnabled("_METALLICGLOSSMAP")), "every material keeps both keywords in the built file");
                rep.Check(t == Kit.Tris, $"{t} triangles in the built bundle ({Kit.Tris} in the art audit)");
                rep.Check(cols.Length == 3 && cols.All(c => c is BoxCollider), $"{cols.Length} colliders in the built bundle, all boxes {cols.All(c => c is BoxCollider)}");
                rep.Check(parts && go.transform.Find("markers/InteractionPoint") != null, "model, colliders, markers and markers/InteractionPoint are there");
                var icon = ab.LoadAsset<Sprite>(Kit.IconName);
                rep.Check(icon != null && icon.texture != null && icon.texture.width == Kit.IconPx && icon.texture.height == Kit.IconPx && Mathf.Approximately(icon.rect.width, Kit.IconPx),
                    $"the icon sprite {Kit.IconName} is in the built bundle at {(icon != null ? $"{icon.texture.width} x {icon.texture.height} px (rect {icon.rect.width} x {icon.rect.height})" : "nothing: missing")}");
                Bounds b = MeshBounds(filters);
                Bounds pb = MeshBounds(filters.Where(f => f.name.EndsWith("Parchment", StringComparison.Ordinal)));
                rep.Check(Mathf.Abs(b.size.y - Kit.SizeY) < 0.02f && pb.center.z < -0.15f, $"the built prefab stands {b.size.y:0.000} m and its notices face -z (parchment centre z {pb.center.z:0.000})");

                // renders FROM the built bundle: what the file holds, not what the project holds
                var bg = new Color(0.36f, 0.42f, 0.48f);
                var tiles = new List<Texture2D> { Shots.Render(go, 0f, 8f, 512), Shots.Render(go, 35f, 12f, 512), Shots.Render(go, 90f, 8f, 512), Shots.Render(go, 215f, 12f, 512) };
                float cover = tiles.Min(x => Shots.Coverage(x, bg));
                rep.Check(cover > 0.05f, $"the four renders from the built bundle are not empty (the least covered is {cover * 100f:0}% the board)");
                Shots.Sheet(tiles, 2, Path.Combine(Kit.ReportDir, "bundle_sheet.png"));
                Shots.Png(Shots.Render(go, 35f, 12f, 1024), Path.Combine(Kit.ReportDir, "bundle_front34.png"));
                Shots.Sheet(new List<Texture2D> { Shots.Render(go, 35f, 12f, 512), Shots.Render(go, 35f, 12f, 512, null, ShowColliders), Shots.Render(go, 215f, 12f, 512, null, ShowColliders) }, 3,
                    Path.Combine(Kit.ReportDir, "bundle_colliders.png"));
                rep.Line("render: Reports/bundle_sheet.png (from the BUILT bundle: front yaw 0, front three-quarter yaw 35, side yaw 90, back three-quarter yaw 215); Reports/bundle_front34.png (1024 px); Reports/bundle_colliders.png (the model, then its colliders alone from the front and from behind)");
            }
            finally { ab.Unload(true); }
        }
    }
}
