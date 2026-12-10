using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ImperialRome.EditorTools
{
    /// Realistic look for Rome_Main:
    ///  - URP quality (4K shadows, 180 m shadow distance, MSAA 4x, HDR grading, stronger SSAO)
    ///  - physically-based procedural sky, aerial-perspective fog, warm sun, skybox ambient/reflections
    ///  - ACES post stack (bloom, grading, white balance, vignette)
    ///  - CC0 Poly Haven PBR sets (Textures/PBR/<id>) remapped onto the FBX materials by name;
    ///    a material whose set is not downloaded keeps its baked stylized texture.
    public static class RomeRealism
    {
        const string Root = "Assets/ImperialRome";
        const string PbrDir = Root + "/Textures/PBR";
        const string MatDir = Root + "/Materials/Realistic";
        const string FbxDir = Root + "/Models/FBX";

        // FBX material name (prefix match, longest first) -> Poly Haven set, tiling (UV unit = 4 m), tint, smoothness mul
        struct Def { public string set; public float tile; public Color tint; public float smooth; public float metal;
            public Def(string s, float t, Color c, float sm = 1f, float m = 0f) { set = s; tile = t; tint = c; smooth = sm; metal = m; } }

        static readonly Dictionary<string, Def> Defs = new Dictionary<string, Def>
        {
            { "MAT_Plaster_Roman_Aged_V02", new Def("worn_plaster_wall",       1.3f, new Color(1.00f, 0.93f, 0.80f)) },
            { "MAT_Plaster_Roman_Aged_V03", new Def("red_plaster_weathered",   1.3f, new Color(1.00f, 0.88f, 0.82f)) },
            { "MAT_Plaster_Roman_Aged_V04", new Def("yellow_plaster_02",       1.3f, new Color(1.00f, 0.86f, 0.70f)) },
            { "MAT_Plaster_Roman_Aged_V05", new Def("worn_plaster_wall",       1.3f, new Color(0.96f, 0.96f, 0.93f)) },
            { "MAT_Plaster_Roman_Aged_V06", new Def("red_plaster_weathered",   1.3f, new Color(0.95f, 0.75f, 0.62f)) },
            { "MAT_Plaster_Roman_Aged",     new Def("yellow_plaster_02",       2f, Color.white) },
            { "MAT_Roof_Terracotta_Tiles_V03", new Def("clay_roof_tiles",      2f, new Color(0.95f, 0.85f, 0.80f)) },
            { "MAT_Roof_Terracotta_Tiles_V04", new Def("clay_roof_tiles",      2f, Color.white) },
            { "MAT_Roof_Terracotta_Tiles",  new Def("clay_roof_tiles_02",      2f, Color.white) },
            { "MAT_Stone_Limestone_Blocks", new Def("large_sandstone_blocks_01", 0.6f, new Color(1.00f, 0.97f, 0.90f)) },
            { "MAT_Stone_Travertine_Blocks",new Def("white_sandstone_blocks_02", 0.6f, Color.white) },
            { "MAT_Stone_CityWall_Ashlar",  new Def("sandstone_blocks_08",     0.6f, new Color(0.95f, 0.92f, 0.86f)) },
            { "MAT_Stone_Marble_Weathered", new Def("marble_01",               1f,  Color.white, 1.4f) },
            { "MAT_Stone_Paving_Basalt",    new Def("cobblestone_floor_08",    2f,  new Color(0.80f, 0.80f, 0.82f)) },
            { "MAT_Stone_Paving_Slabs",     new Def("rock_tile_floor",         2f,  Color.white) },
            { "MAT_Stone_Roman_Concrete_Faced", new Def("plaster_brick_01",    2f,  Color.white) },
            { "MAT_Sand_Arena",             new Def("coast_sand_01",           3f,  new Color(0.88f, 0.82f, 0.72f)) },
            { "MAT_Soil_Path",              new Def("dry_ground_01",           2f,  Color.white) },
            { "MAT_Soil_Field",             new Def("brown_mud_dry",           2f,  Color.white) },
            { "MAT_Garden_Grass",           new Def("sparse_grass",            2f,  Color.white) },
            { "MAT_Wood_Dark_Aged",         new Def("weathered_brown_planks",  2f,  new Color(0.80f, 0.75f, 0.70f)) },
            { "MAT_Ship_Deck_Planks",       new Def("weathered_brown_planks",  2f,  Color.white) },
            { "MAT_Ship_Hull_Planks",       new Def("dark_wooden_planks",      2f,  Color.white) },
            { "MAT_Bark_Tree",              new Def("bark_brown_02",           2f,  Color.white) },
        };
        const string TerrainMat = "MAT_Terrain_Main";
        const string TerrainDetailSet = "rocky_terrain_02";

        [MenuItem("Imperial Rome/Apply Realism Pass (assets)")]
        public static void PrepareAssets()
        {
            ConfigurePipeline();
            int n = RemapMaterials();
            Debug.Log($"[ImperialRome] Realism assets: pipeline tuned, {n} materials remapped to PBR (sets present: {AvailableSets().Count}).");
        }

        static HashSet<string> AvailableSets() =>
            Directory.Exists(PbrDir) ? new HashSet<string>(Directory.GetDirectories(PbrDir).Select(Path.GetFileName)
                .Where(s => File.Exists($"{PbrDir}/{s}/{s}_diff_2k.jpg"))) : new HashSet<string>();

        // ---------------- pipeline ----------------
        static void ConfigurePipeline()
        {
            var rp = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/PC_RPAsset.asset");
            if (rp != null)
            {
                var so = new SerializedObject(rp);
                void SetI(string p, int v) { var x = so.FindProperty(p); if (x != null) x.intValue = v; }
                void SetF(string p, float v) { var x = so.FindProperty(p); if (x != null) x.floatValue = v; }
                SetF("m_ShadowDistance", 180f);
                SetI("m_MainLightShadowmapResolution", 4096);
                SetI("m_ShadowCascadeCount", 4);
                SetI("m_MSAA", 1);   // TAA on the camera needs MSAA off
                SetI("m_ColorGradingMode", 1);   // HDR grading
                SetI("m_SoftShadowQuality", 3);
                SetI("m_SoftShadowsSupported", 1);
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath("Assets/Settings/PC_Renderer.asset"))
            {
                if (o == null || o.name != "ScreenSpaceAmbientOcclusion") continue;
                var so = new SerializedObject(o);
                so.FindProperty("m_Settings.Intensity").floatValue = 1.1f;
                so.FindProperty("m_Settings.Radius").floatValue = 0.5f;
                so.FindProperty("m_Settings.DirectLightingStrength").floatValue = 0.35f;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.SaveAssets();
        }

        // ---------------- materials ----------------
        static int RemapMaterials()
        {
            var sets = AvailableSets();
            if (sets.Count == 0) return 0;
            Directory.CreateDirectory(MatDir);
            foreach (var s in sets) ConfigureSetImport(s);

            int count = 0;
            foreach (var fbx in Directory.GetFiles(FbxDir, "*.fbx"))
            {
                string path = fbx.Replace('\\', '/');
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) continue;
                bool changed = false;
                // names of every source material: still-embedded ones plus those already remapped
                var names = new HashSet<string>(AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => m.name));
                foreach (var kv in imp.GetExternalObjectMap()) if (kv.Key.type == typeof(Material)) names.Add(kv.Key.name);
                Bounds terrainBounds = default;
                if (names.Contains(TerrainMat)) terrainBounds = BoundsOfMaterial(path, TerrainMat);
                foreach (var srcName in names)
                {
                    var src = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = srcName };
                    Material dst = null;
                    if (src.name == TerrainMat && sets.Contains(TerrainDetailSet)) dst = TerrainMaterial(src, terrainBounds);
                    else
                    {
                        var key = Defs.Keys.Where(k => src.name.StartsWith(k)).OrderByDescending(k => k.Length).FirstOrDefault();
                        if (key != null && sets.Contains(Defs[key].set)) dst = PbrMaterial(src.name, Defs[key]);
                    }
                    Object.DestroyImmediate(src);
                    if (dst == null) continue;
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), srcName), dst);
                    changed = true; count++;
                }
                if (changed) imp.SaveAndReimport();
            }
            return count;
        }

        static void ConfigureSetImport(string set)
        {
            void Imp(string file, bool normal, bool srgb)
            {
                var ti = AssetImporter.GetAtPath($"{PbrDir}/{set}/{file}") as TextureImporter;
                if (ti == null) return;
                bool dirty = false;
                if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
                if (ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; dirty = true; }
                if (!normal && !srgb && !ti.isReadable) { ti.isReadable = true; dirty = true; }
                if (ti.anisoLevel != 8) { ti.anisoLevel = 8; dirty = true; }
                if (dirty) ti.SaveAndReimport();
            }
            Imp($"{set}_diff_2k.jpg", false, true);
            Imp($"{set}_nor_gl_2k.jpg", true, false);
            Imp($"{set}_arm_2k.jpg", false, false);
        }

        // URP Lit wants metallic in R, occlusion in G (via _OcclusionMap) and smoothness in A: repack the ARM map once.
        static Texture2D MaskMap(string set)
        {
            string outPath = $"{PbrDir}/{set}/{set}_mask_urp.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
            if (existing != null) return existing;
            var arm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PbrDir}/{set}/{set}_arm_2k.jpg");
            if (arm == null || !arm.isReadable) return null;
            var px = arm.GetPixels32();
            var o = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++)
                o[i] = new Color32(px[i].b, px[i].r, 0, (byte)(255 - px[i].g));
            var t = new Texture2D(arm.width, arm.height, TextureFormat.RGBA32, true, true);
            t.SetPixels32(o); t.Apply();
            File.WriteAllBytes(outPath, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(outPath);
            var ti = (TextureImporter)AssetImporter.GetAtPath(outPath);
            ti.sRGBTexture = false; ti.anisoLevel = 8; ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
        }

        static Material NewOrLoad(string name)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            else m.shader = Shader.Find("Universal Render Pipeline/Lit");
            return m;
        }

        static Material PbrMaterial(string name, Def d)
        {
            var m = NewOrLoad(name);
            string b = $"{PbrDir}/{d.set}/{d.set}";
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(b + "_diff_2k.jpg"));
            m.SetTextureScale("_BaseMap", Vector2.one * d.tile);
            m.SetColor("_BaseColor", d.tint);
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(b + "_nor_gl_2k.jpg");
            if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", 1.2f); m.EnableKeyword("_NORMALMAP"); }
            var mask = MaskMap(d.set);
            if (mask != null)
            {
                m.SetTexture("_MetallicGlossMap", mask); m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_Smoothness", Mathf.Clamp01(0.9f * d.smooth));
                m.SetFloat("_SmoothnessTextureChannel", 0);
                m.SetTexture("_OcclusionMap", mask); m.SetFloat("_OcclusionStrength", 1f); m.EnableKeyword("_OCCLUSIONMAP");
            }
            else m.SetFloat("_Smoothness", 0.2f);
            m.SetFloat("_Metallic", d.metal);
            m.SetFloat("_Cull", 2f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        // Unique baked terrain colour + tiling rocky-ground detail (albedo x2 and normal) for close-up grain.
        static Material TerrainMaterial(Material src, Bounds bounds)
        {
            var m = NewOrLoad(src.name);
            Texture bc = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/T_Terrain_Main_BC.png");
            m.SetTexture("_BaseMap", bc);
            m.SetColor("_BaseColor", Color.white);
            var tn = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/T_Terrain_Main_N.png");
            if (tn != null) { m.SetTexture("_BumpMap", tn); m.EnableKeyword("_NORMALMAP"); }
            m.SetFloat("_Smoothness", 0.12f);
            m.SetFloat("_Metallic", 0f);

            string b = $"{PbrDir}/{TerrainDetailSet}/{TerrainDetailSet}";
            float size = Mathf.Max(bounds.size.x, bounds.size.z);
            float tile = size > 1f ? size / 3f : 400f;   // ~3 m per repeat
            var detailAlbedo = DetailAlbedo(TerrainDetailSet);
            if (detailAlbedo != null) m.SetTexture("_DetailAlbedoMap", detailAlbedo);
            var dn = AssetDatabase.LoadAssetAtPath<Texture2D>(b + "_nor_gl_2k.jpg");
            if (dn != null) { m.SetTexture("_DetailNormalMap", dn); m.SetFloat("_DetailNormalMapScale", 1f); }
            m.SetTextureScale("_DetailAlbedoMap", Vector2.one * tile);
            m.SetFloat("_DetailAlbedoMapScale", 1f);
            m.EnableKeyword("_DETAIL_MULX2");
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        // grey detail texture centred on 0.5 (URP mulx2) from the diffuse luminance
        static Texture2D DetailAlbedo(string set)
        {
            string outPath = $"{PbrDir}/{set}/{set}_detail_grey.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
            if (existing != null) return existing;
            string src = $"{PbrDir}/{set}/{set}_diff_2k.jpg";
            var ti = (TextureImporter)AssetImporter.GetAtPath(src);
            if (ti == null) return null;
            if (!ti.isReadable) { ti.isReadable = true; ti.SaveAndReimport(); }
            var diff = AssetDatabase.LoadAssetAtPath<Texture2D>(src);
            var px = diff.GetPixels32();
            double mean = 0; var lum = new float[px.Length];
            for (int i = 0; i < px.Length; i++) { lum[i] = (0.2126f * px[i].r + 0.7152f * px[i].g + 0.0722f * px[i].b) / 255f; mean += lum[i]; }
            mean /= px.Length;
            var o = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                byte v = (byte)Mathf.Clamp(Mathf.RoundToInt(255f * 0.5f * Mathf.Lerp(1f, lum[i] / (float)mean, 0.6f)), 0, 255);
                o[i] = new Color32(v, v, v, 255);
            }
            var t = new Texture2D(diff.width, diff.height, TextureFormat.RGBA32, true, true);
            t.SetPixels32(o); t.Apply();
            File.WriteAllBytes(outPath, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(outPath);
            var oi = (TextureImporter)AssetImporter.GetAtPath(outPath);
            oi.sRGBTexture = false; oi.anisoLevel = 8; oi.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
        }

        static Bounds BoundsOfMaterial(string fbxPath, string matName)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (root == null) return default;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
                if (r.sharedMaterials.Any(x => x != null && x.name == matName))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf && mf.sharedMesh) return new Bounds(Vector3.zero, Vector3.Scale(mf.sharedMesh.bounds.size, r.transform.lossyScale));
                }
            return default;
        }

        // ---------------- scene ----------------
        public static void SceneLighting()
        {
            const string skyPath = Root + "/Materials/Realistic/MAT_Sky_Procedural.mat";
            Directory.CreateDirectory(MatDir);
            var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
            if (sky == null) { sky = new Material(Shader.Find("Skybox/Procedural")); AssetDatabase.CreateAsset(sky, skyPath); }
            sky.SetFloat("_SunDisk", 2f);
            sky.SetFloat("_SunSize", 0.035f);
            sky.SetFloat("_SunSizeConvergence", 6f);
            sky.SetFloat("_AtmosphereThickness", 1.25f);
            sky.SetColor("_SkyTint", new Color(0.50f, 0.54f, 0.58f));
            sky.SetColor("_GroundColor", new Color(0.42f, 0.40f, 0.36f));
            sky.SetFloat("_Exposure", 1.0f);
            EditorUtility.SetDirty(sky);

            var sun = Object.FindFirstObjectByType<Light>();
            if (sun != null)
            {
                sun.name = "Sun";
                sun.type = LightType.Directional;
                sun.color = new Color(1f, 0.85f, 0.68f);
                sun.intensity = 2.3f;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = 1f;
                sun.shadowNormalBias = 0.4f;
                sun.transform.rotation = Quaternion.Euler(27f, -40f, 0f);
                RenderSettings.sun = sun;
            }
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 0.85f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 1f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.00022f;
            RenderSettings.fogColor = new Color(0.64f, 0.68f, 0.72f);
            DynamicGI.UpdateEnvironment();

            // the stylized painted sky dome would hide the physical sky
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
                if (r.name.StartsWith("SM_Sky") || r.name.StartsWith("SM_Cloud")) r.gameObject.SetActive(false);

            // global post volume
            const string profPath = Root + "/Materials/Realistic/VP_Rome_Realistic.asset";
            var prof = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profPath);
            if (prof == null) { prof = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(prof, profPath); }
            T Comp<T>() where T : VolumeComponent
            {
                if (!prof.TryGet(out T c)) { c = prof.Add<T>(true); AssetDatabase.AddObjectToAsset(c, prof); }
                c.active = true; return c;
            }
            var tm = Comp<Tonemapping>(); tm.mode.Override(TonemappingMode.ACES);
            var bl = Comp<Bloom>(); bl.threshold.Override(0.95f); bl.intensity.Override(0.6f); bl.scatter.Override(0.72f); bl.tint.Override(new Color(1f, 0.9f, 0.78f));
            var ca = Comp<ColorAdjustments>(); ca.postExposure.Override(0.05f); ca.contrast.Override(24f); ca.saturation.Override(-14f);
            var wb = Comp<WhiteBalance>(); wb.temperature.Override(-4f); wb.tint.Override(0f);
            var smh = Comp<ShadowsMidtonesHighlights>(); smh.shadows.Override(new Vector4(0.97f, 0.99f, 1.06f, 0f)); smh.highlights.Override(new Vector4(1.04f, 1.0f, 0.95f, 0f));
            var mb = Comp<MotionBlur>(); mb.mode.Override(MotionBlurMode.CameraOnly); mb.intensity.Override(0.18f); mb.quality.Override(MotionBlurQuality.Medium);
            var vg = Comp<Vignette>(); vg.intensity.Override(0.28f); vg.smoothness.Override(0.5f);
            // cinematic split: teal-grey shadows, warm highlights, light film grain
            var st = Comp<SplitToning>(); st.shadows.Override(new Color(0.36f, 0.46f, 0.55f)); st.highlights.Override(new Color(0.86f, 0.66f, 0.46f)); st.balance.Override(-15f);
            var fg = Comp<FilmGrain>(); fg.type.Override(FilmGrainLookup.Thin1); fg.intensity.Override(0.18f); fg.response.Override(0.8f);
            EditorUtility.SetDirty(prof);
            AssetDatabase.SaveAssets();

            RomeAtmosphere.Apply();
            RomeSky.Apply();

            var boot = GameObject.Find("GameBootstrap");
            if (boot == null) boot = new GameObject("GameBootstrap");
            if (boot.GetComponent<ImperialRome.GameBootstrap>() == null) boot.AddComponent<ImperialRome.GameBootstrap>();

            var volGo = GameObject.Find("PostFX_Realistic");
            if (volGo == null) volGo = new GameObject("PostFX_Realistic");
            var vol = volGo.GetComponent<Volume>();
            if (vol == null) vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true; vol.priority = 10; vol.sharedProfile = prof;

            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
            {
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.TemporalAntiAliasing;   // smooth, shimmer-free edges
                data.antialiasingQuality = AntialiasingQuality.High;
                data.taaSettings.quality = TemporalAAQuality.High;
                data.renderShadows = true;
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.allowHDR = true;
                // the Starter MainCamera is a prefab instance: changes made from script are only saved as recorded overrides
                if (PrefabUtility.IsPartOfPrefabInstance(cam))
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(cam);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(data);
                }
            }
        }
    }
}
