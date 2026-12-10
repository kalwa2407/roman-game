using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ImperialRome.EditorTools
{
    /// Renders review shots of the open scene to <project>/Captures without touching the editor UI.
    /// Triggered by creating <project>/Captures/request.txt (each line: name px py pz yaw pitch fov), or the menu.
    [InitializeOnLoad]
    public static class RomeCapture
    {
        static string Dir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Captures"));
        static double next;

        static RomeCapture() { EditorApplication.update += Poll; }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < next) return;
            next = EditorApplication.timeSinceStartup + 2.0;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlaying) return;
            string breq = Path.Combine(Dir, "build.txt");
            if (File.Exists(breq)) { File.Delete(breq); BuildWindows(); return; }
            string req = Path.Combine(Dir, "request.txt");
            if (!File.Exists(req)) return;
            var lines = File.ReadAllLines(req);
            File.Delete(req);
            foreach (var l in lines) if (!string.IsNullOrWhiteSpace(l)) Shot(l.Trim());
            File.WriteAllText(Path.Combine(Dir, "done.txt"), System.DateTime.Now.ToString("HH:mm:ss"));
        }

        [MenuItem("Imperial Rome/Build Windows Game")]
        public static void BuildWindows()
        {
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Build", "Windows"));
            Directory.CreateDirectory(outDir);
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/ImperialRome/Scenes/Rome_Main.unity" },
                locationPathName = Path.Combine(outDir, "ImperialRome.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            var report = UnityEditor.BuildPipeline.BuildPlayer(opts);
            var sum = report.summary;
            File.WriteAllText(Path.Combine(Dir, "build_result.txt"),
                $"{sum.result} errors={sum.totalErrors} warnings={sum.totalWarnings} size={sum.totalSize / (1024 * 1024)}MB time={sum.totalTime} path={opts.locationPathName}");
            Debug.Log($"[ImperialRome] Windows build: {sum.result}, {sum.totalSize / (1024 * 1024)} MB -> {opts.locationPathName}");
        }

        [MenuItem("Imperial Rome/Capture Main Camera")]
        static void MenuShot() { Directory.CreateDirectory(Dir); Shot("main"); }

        static void Shot(string spec)
        {
            var p = spec.Split(' ');
            var main = Camera.main;
            if (main == null) { Debug.LogWarning("[ImperialRome] capture: no main camera"); return; }
            var go = new GameObject("_CaptureCam") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(main);
            var src = main.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            var dst = cam.GetUniversalAdditionalCameraData();
            if (src != null) { dst.renderPostProcessing = src.renderPostProcessing; dst.antialiasing = src.antialiasing; dst.antialiasingQuality = src.antialiasingQuality; }
            if (p.Length >= 7)
            {
                var f = System.Globalization.CultureInfo.InvariantCulture;
                cam.transform.position = new Vector3(float.Parse(p[1], f), float.Parse(p[2], f), float.Parse(p[3], f));
                cam.transform.rotation = Quaternion.Euler(float.Parse(p[5], f), float.Parse(p[4], f), 0f);
                cam.fieldOfView = float.Parse(p[6], f);
            }
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
            RenderTexture.active = null;
            Directory.CreateDirectory(Dir);
            File.WriteAllBytes(Path.Combine(Dir, p[0] + ".png"), tex.EncodeToPNG());
            cam.targetTexture = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
        }
    }
}
