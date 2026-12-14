// QuestyMcTreasureface (the notice board, ASSET-001): shared helpers for the editor steps. COPIED from GuildyMcWarface's
// Unity/Assets/Editor/GmwCommon.cs (Report and Shots unchanged but for the namespace; Kit holds this project's own paths).
// Every step is run in batch mode WITH a graphics device (never -nographics: renders and bakes come back empty):
//   Unity.exe -batchmode -projectPath <Unity> -executeMethod Qmb.Board.All -logFile <log>
// Each step writes Reports/<step>.txt, ends it with "VERDICT: PASS|FAIL (n failed of m checks)" and exits 0 or 1.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Qmb
{
    public static class Kit
    {
        public const string Models = "Assets/NoticeBoard/Models";
        public const string Textures = "Assets/NoticeBoard/Textures";
        public const string Materials = "Assets/NoticeBoard/Materials";
        public const string Prefabs = "Assets/NoticeBoard/Prefabs";
        public const string BundleName = "questmod_noticeboard";      // the file beside QuestMod.dll (Quests/Server/NoticeBoardRules.BundleFile)
        public const string PrefabName = "QuestMod_NoticeBoard";      // permanent from the first release (art/notice-board/HANDOVER.md)
        public const string Fbx = "notice_board";
        public const string ColliderFbx = "notice_board_collider";
        public const string IconName = "icon_QuestMod_NoticeBoard";   // the Piece's build-menu icon (Quests/Server/NoticeBoardRules.IconName)
        public const int IconPx = 64;                                  // the game's own piece icons are 64 px

        // art/notice-board/export/export.json and notice_board.json: 5,789 triangles, 1.398 x 2.591 x 0.637 m (w, h, d), six meshes
        public const int Tris = 5789;
        public const float SizeX = 1.398f, SizeY = 2.591f, SizeZ = 0.637f;

        // material, texture stem (art/notice-board/HANDOVER.md, "Slot to maps"): tiling 1, wrap repeat, no tint, no emission
        public static readonly (string name, string tex)[] Mats =
        {
            ("Board_Wood", "board_wood"), ("Board_WoodDark", "board_wooddark"), ("Board_Iron", "board_iron"),
            ("Board_Parchment", "board_parchment"), ("Board_Rope", "board_rope"), ("Board_Stone", "board_stone"),
        };

        // the boxes from the hand-over's table (Unity frame: x right, y up, z back; the face looks to -z)
        public static readonly (string name, Vector3 centre, Vector3 size)[] Boxes =
        {
            ("col_post", new Vector3(0f, 1.155f, 0f), new Vector3(0.32f, 2.31f, 0.26f)),
            ("col_face", new Vector3(0f, 0.935f, -0.145f), new Vector3(1.21f, 1.87f, 0.14f)),
            ("col_back", new Vector3(0.015f, 0.835f, 0.1415f), new Vector3(0.87f, 1.67f, 0.047f)),
        };

        public static readonly Vector3 InteractionPoint = new Vector3(-0.21f, 1.465f, -0.2285f);
        public static readonly Vector3 DrawAreaCentre = new Vector3(0.29f, 1.4425f, -0.2025f);

        public static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
        public static string ReportDir { get { string d = Path.Combine(ProjectRoot, "Reports"); Directory.CreateDirectory(d); return d; } }

        public static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string parent = Path.GetDirectoryName(assetPath).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(assetPath));
        }

        public static Bounds RendererBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        public static int Triangles(GameObject go) =>
            go.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).Sum(f => f.sharedMesh.triangles.Length / 3);
    }

    /// <summary>One step's report: lines, checks with a denominator, a verdict, an exit code.</summary>
    public sealed class Report
    {
        private readonly StringBuilder _sb = new StringBuilder();
        private readonly string _name;
        public int Checks, Failed, NotAssessed;

        public Report(string name) { _name = name; Line($"# {name}  {DateTime.Now:yyyy-MM-dd HH:mm:ss}  Unity {Application.unityVersion}  graphics {SystemInfo.graphicsDeviceType}"); }
        public void Line(string s) { _sb.AppendLine(s); }
        public bool Check(bool ok, string what) { Checks++; if (!ok) Failed++; Line((ok ? "PASS  " : "FAIL  ") + what); return ok; }
        public void Skip(string what) { NotAssessed++; Line("NOT ASSESSED  " + what); }

        public static int FailedSteps;

        public void Finish(bool exit = true)
        {
            string v = Failed > 0 ? "FAIL" : "PASS";
            Line($"VERDICT: {v} ({Failed} failed of {Checks} checks; {NotAssessed} not assessed)");
            File.WriteAllText(Path.Combine(Kit.ReportDir, _name + ".txt"), _sb.ToString());
            Debug.Log(_sb.ToString());
            if (Failed > 0) FailedSteps++;
            if (exit && Application.isBatchMode) EditorApplication.Exit(FailedSteps > 0 ? 1 : 0);
        }

        public void Crash(Exception ex, bool exit = true)
        {
            Line("EXCEPTION: " + ex);
            Checks++; Failed++;
            Finish(exit);
        }
    }

    public static class Shots
    {
        /// <summary>Renders an instance of <paramref name="source"/> framed on its renderers. Yaw 0 looks along +Z (at the model's -Z face, the board's front).</summary>
        public static Texture2D Render(GameObject source, float yaw, float pitch, int px, Color? background = null, Action<GameObject> prepare = null, bool ortho = false)
        {
            var pru = new PreviewRenderUtility();
            GameObject go = null;
            try
            {
                go = UnityEngine.Object.Instantiate(source);
                go.transform.position = Vector3.zero;
                go.transform.rotation = Quaternion.identity;
                prepare?.Invoke(go);
                pru.AddSingleGO(go);
                Bounds b = Kit.RendererBounds(go);
                float radius = Mathf.Max(0.2f, b.extents.magnitude);
                pru.ambientColor = new Color(0.55f, 0.55f, 0.55f);
                pru.lights[0].intensity = 1.25f;
                pru.lights[0].transform.rotation = Quaternion.Euler(42f, yaw + 35f, 0f);
                pru.lights[1].intensity = 0.45f;
                pru.lights[1].transform.rotation = Quaternion.Euler(20f, yaw - 120f, 0f);
                Camera cam = pru.camera;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = background ?? new Color(0.36f, 0.42f, 0.48f);
                cam.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 200f;
                if (ortho)
                {
                    cam.orthographic = true;
                    cam.orthographicSize = radius * 1.02f;
                    cam.transform.position = b.center - cam.transform.forward * (radius + 5f);
                }
                else
                {
                    cam.orthographic = false;
                    cam.fieldOfView = 30f;
                    float dist = radius / Mathf.Sin(15f * Mathf.Deg2Rad) * 1.02f;
                    cam.transform.position = b.center - cam.transform.forward * dist;
                }
                pru.BeginStaticPreview(new Rect(0, 0, px, px));
                cam.Render();
                return pru.EndStaticPreview();
            }
            finally
            {
                pru.Cleanup();
                if (go != null) UnityEngine.Object.DestroyImmediate(go);
            }
        }

        /// <summary>Tiles equal-sized square images into one sheet, row by row, and writes it as a PNG.</summary>
        public static void Sheet(IList<Texture2D> tiles, int columns, string file)
        {
            if (tiles.Count == 0) return;
            int px = tiles[0].width;
            int rows = (tiles.Count + columns - 1) / columns;
            var sheet = new Texture2D(px * columns, px * rows, TextureFormat.RGBA32, false);
            var fill = new Color32[sheet.width * sheet.height];
            for (int i = 0; i < fill.Length; i++) fill[i] = new Color32(20, 20, 20, 255);
            sheet.SetPixels32(fill);
            for (int i = 0; i < tiles.Count; i++)
            {
                int cx = i % columns, cy = rows - 1 - i / columns;
                sheet.SetPixels(cx * px, cy * px, px, px, tiles[i].GetPixels());
            }
            sheet.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllBytes(file, sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
        }

        public static void Png(Texture2D t, string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllBytes(file, t.EncodeToPNG());
        }

        public static float Coverage(Texture2D t, Color background)
        {
            var px = t.GetPixels32();
            Color32 bg = background;
            int n = 0;
            foreach (var p in px) if (Mathf.Abs(p.r - bg.r) + Mathf.Abs(p.g - bg.g) + Mathf.Abs(p.b - bg.b) > 12) n++;
            return n / (float)px.Length;
        }
    }
}
